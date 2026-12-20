using System;

namespace Ff8.Accessibility.Navigation;

internal enum ChaseBeat { Approach, Jump, Land }
internal enum BridgeTurn { None, Left, Right }

internal readonly record struct ChaseCue(string Speech, bool Urgent, ChaseBeat? Beat, int Pan);

// Playable fields and two scripted camera pans only. A battle, menu or
// focus change drops the last sighting. The timer alone cannot locate the robot.
internal sealed class DolletChase
{
    private int field, lastSide = -1, lastPosition = -1;
    private long nextBeat, nextReport, nextPosition;
    private bool seen, airborne, close;
    private double? previousX;
    private int jumpDirection;
    private bool scripted;

    // Retain the most recent observed turn across camera pans. Movement
    // consumes the same landing and takeoff events as the spoken warnings.
    internal BridgeTurn Turn { get; private set; }
    internal static int? BridgeDestination(int field, int script, int story) =>
        (field, script, story) == (321, 86, 125) ? 333 : null;
    internal static bool TownExit(int destination) => destination is 330 or 331 or 333;

    internal static bool Active(int field, int story) => story == 125 && field is
        310 or 308 or 326 or 327 or 324 or 328 or 322 or 321 or 333 or 344 or 342 or 340 or 315;

    // Each field has its own Kani model and default script. The dummy in
    // dotown_1 and the car collision line in dotown_3 are not visible robots.
    internal static bool MachineActor(int field, short model, ushort script) => (field, model, script) is
        (308, 6, 30) or (326, 6, 25) or (327, 6, 38) or (324, 6, 31) or
        (328, 12, 61) or (322, 14, 100) or (321, 12, 54) or (333, 6, 82) or
        (344, 4, 28) or (342, 5, 67);

    private static readonly string[] Directions =
        { "Up", "Up right", "Right", "Down right", "Down", "Down left", "Left", "Up left" };

    private static readonly string[] Positions =
        { "upper left", "upper center", "upper right", "middle left", "center",
          "middle right", "lower left", "lower center", "lower right" };

    private static int Position(FieldSnapshot frame)
    {
        if (!frame.Camera.TryProject(frame.Player.Position, out double x, out double y) ||
            x is < 0 or > 320 || y is < 0 or > 224) return -1;
        return (x < 107 ? 0 : x > 213 ? 2 : 1) + (y < 75 ? 0 : y > 149 ? 6 : 3);
    }

    private static string Route(FieldSnapshot frame)
    {
        switch (frame.Id)
        {
            case 328: return "Walk down. Hold Cancel while moving.";
            case 324: return "Run left.";
            case 321: return "Bridge. Run right. Turn left after it lands.";
        }
        var exits = StoryNavigation.Targets(frame);
        var target = exits.Find(t => t.Kind == CueKind.Exit);
        if (target == null) return "Escape to the beach.";
        var path = frame.Mesh?.FindRoute(frame.Player, target.Location, frame.Locks, frame.Reachable, target.Waypoints);
        if (path is not { Count: > 0 }) return target.Label + ".";
        int sector = (int)Math.Round(frame.Azimuth(path[0]) / 45) & 7;
        return Directions[sector] + ". " + target.Label + ".";
    }

    internal void Reset()
    {
        field = 0;
        lastSide = lastPosition = -1;
        nextBeat = nextReport = nextPosition = 0;
        seen = airborne = close = false;
        previousX = null;
        jumpDirection = 0;
        scripted = false;
        Turn = BridgeTurn.None;
    }

    internal ChaseCue Update(FieldSnapshot frame, long now)
    {
        if (!Active(frame.Id, frame.StoryProgress))
        {
            if (field != 0) Reset();
            return default;
        }
        bool entering = field != frame.Id || scripted != frame.ScriptedJump;
        if (entering) { Reset(); field = frame.Id; scripted = frame.ScriptedJump; }
        int position = Position(frame);
        string report = entering && !scripted ? Route(frame) : null;
        bool urgent = false;
        ChaseBeat? beat = null;
        int pan = 0;
        // A shown jump followed by its audible landing is sufficient even if
        // the camera has scrolled. Do not track an off-screen model.
        if (field == 321 && airborne && frame.BridgeImpact != 0 &&
            (jumpDirection == 0 || jumpDirection == frame.BridgeImpact) && now <= nextBeat + 1800)
        {
            airborne = false;
            seen = false;
            nextBeat = now + 350;
            nextReport = now + 1700;
            bool right = frame.BridgeImpact > 0;
            Turn = right ? BridgeTurn.Left : BridgeTurn.Right;
            return new ChaseCue(right ? "Run left. Landed right." : "Landed left. Keep right.",
                right, ChaseBeat.Land, right ? 4 : 12);
        }
        if (frame.Machine is FieldPoint machine && frame.Camera.Contains(machine))
        {
            double distance = frame.Player.Position.PlanarDistance(machine);
            double bearing = frame.Azimuth(machine);
            pan = (int)Math.Round(bearing / 22.5) & 15;
            int side = (int)Math.Round(bearing / 45) & 7;
            bool near = distance < (close ? 980 : 780);
            // Movement state 2 is the live JUMP3 arc, including the last
            // airborne frame at deck height. Never extrapolate a timer.
            bool jumping = frame.MachineJump;
            bool lift = jumping && !airborne;
            bool landed = airborne && !jumping;
            if (lift || landed || !scripted && now >= nextBeat)
            {
                beat = lift ? ChaseBeat.Jump : landed ? ChaseBeat.Land : ChaseBeat.Approach;
                nextBeat = now + (long)Math.Clamp(distance * .25, 195, 710);
            }
            string warning = null;
            if (lift)
            {
                jumpDirection = previousX.HasValue ? Math.Sign(machine.X - previousX.Value) : 0;
                if (field == 321 && jumpDirection == 0)
                    jumpDirection = machine.X < 0 ? 1 : -1;
                if (field == 321 && jumpDirection < 0) Turn = BridgeTurn.Right;
                warning = field != 321 ? "X-ATM092. Jump." : jumpDirection > 0 ?
                    "Jumping right." : "Run right. Jumping left.";
                urgent = !scripted;
            }
            else if (landed)
            {
                if (field == 321 && jumpDirection > 0) Turn = BridgeTurn.Left;
                warning = field == 321 && jumpDirection > 0 ? "Run left. Landed right." :
                    "Landed. " + Directions[side] + ".";
                urgent = !scripted;
            }
            else if (!scripted && !jumping && (entering || !seen && now >= nextReport ||
                near && !close && now >= nextReport - 850 || side != lastSide && now >= nextReport))
            {
                warning = "X-ATM092. " + Directions[side] + "." + (near ? " Close." : "");
                urgent = !entering && near && !close;
            }
            if (warning != null)
            {
                report = urgent || report == null ? warning : report + " " + warning;
                lastSide = side;
                nextReport = now + 1400;
            }
            previousX = machine.X;
            seen = true;
            close = near;
            airborne = jumping;
        }
        else
        {
            // No bearing, pulse or inferred landing while off camera.
            seen = false;
            close = false;
            previousX = null;
            if (field != 321 || now > nextBeat + 1800) airborne = false;
        }
        if (!scripted && !urgent && position >= 0 && position != lastPosition && now >= nextPosition)
        {
            report = (report == null ? "" : report + " ") + "You. " + Positions[position] + ".";
            lastPosition = position;
            nextPosition = now + 2600;
        }
        return new ChaseCue(report, urgent, beat, pan);
    }
}
