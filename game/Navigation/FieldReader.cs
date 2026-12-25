using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Ff8.Accessibility.Navigation;

internal sealed class FieldTarget
{
    internal readonly int Id;
    internal readonly string Label;
    internal readonly CueKind Kind;
    internal readonly MeshLocation Location;
    internal readonly double InteractionDistance;
    internal readonly FieldPoint? Approach;
    internal readonly FieldPoint[] Waypoints;
    internal readonly bool StopAtInteractionRange;
    internal readonly double ProximityRadius;
    internal readonly FieldPoint? GateA, GateB;
    internal int InteractionActor = -1;
    internal int ActorModel = -1;
    internal bool CanConfirm;
    internal int Script = -1;
    internal int Destination = -1;
    internal bool StoryOnly;
    internal bool InWorldCamera;
    internal FieldPoint? CuePoint;

    internal FieldTarget(int id, string label, CueKind kind, MeshLocation location, double interactionDistance,
        FieldPoint? approach = null, FieldPoint[] waypoints = null, bool stopAtInteractionRange = false,
        double proximityRadius = 0, FieldPoint? gateA = null, FieldPoint? gateB = null)
    {
        Id = id;
        if (id is >= 100 and < 164) InteractionActor = id - 100;
        Label = label;
        Kind = kind;
        Location = location;
        InteractionDistance = interactionDistance;
        Approach = approach;
        Waypoints = waypoints;
        StopAtInteractionRange = stopAtInteractionRange;
        ProximityRadius = proximityRadius;
        GateA = gateA;
        GateB = gateB;
    }
}

internal sealed class FieldSnapshot
{
    internal int Id;
    internal string Name;
    internal MeshLocation Player;
    internal byte FieldYaw;
    internal Walkmesh Mesh;
    internal byte[] Locks;
    internal HashSet<int> Reachable;
    internal List<FieldObstacle> Obstacles;
    internal List<FieldTarget> Targets;
    internal int StoryProgress = -1;
    internal int TrainStep = -1;
    internal bool TrainCrossed;
    internal int DormitoryCostume = -1;
    internal bool CidGiftReceived;
    internal bool? TicketBought, ContactMet;
    internal int JuliaStep = -1;
    // A hidden runner never enters Targets. Only an existing selection can
    // use this identity to pause between laps without steering or pinging.
    internal int HiddenRunner = -1;
    internal FieldCamera Camera;
    internal FieldTarget ContinuedBeacon;
    internal WorldTerrain Terrain;
    internal int WorldYaw;
    internal bool OnFoot = true;
    internal bool ExamCar;
    internal bool BellInReach;
    internal bool GalleryClockVisible;
    internal int ChicobosInView;
    internal FieldPoint? Machine;
    internal bool MachineJump;
    internal int BridgeImpact;
    internal bool ScriptedJump;

    // A walkable doorway can be just behind the camera at either end of
    // a crossing. Still require local range, height and traversability.
    internal bool CanPlayProximity(FieldTarget target) => !target.StoryOnly &&
        (Id == -2 ? target.InWorldCamera :
            target.Kind == CueKind.Exit && Player.Position.PlanarDistance(target.Location.Position) < GameNavigation.NearRadius ||
            Camera.Contains(target.CuePoint ?? target.Location.Position));

    // Labels used for route decisions stay unchanged. Number the final list
    // of distinct, reachable crossings by native identity, never by distance.
    internal string SpokenLabel(FieldTarget target)
    {
        if (target.Kind == CueKind.Exit && !target.StoryOnly && Id != -2 && Targets != null)
        {
            int ordinal = 1;
            bool repeated = false;
            foreach (var other in Targets)
            {
                if (other.Id == target.Id || other.Kind != CueKind.Exit || other.StoryOnly ||
                    !string.Equals(other.Label, target.Label, StringComparison.OrdinalIgnoreCase)) continue;
                repeated = true;
                if (other.Id < target.Id) ordinal++;
            }
            if (target.Label == "Exit") return "Exit " + ordinal;
            return repeated ? target.Label + ", " + ordinal : target.Label;
        }
        if (target.Kind != CueKind.Person ||
            !Camera.TryProject(target.Location.Position, out double x, out double y)) return target.Label;
        int left = 0, right = 0, above = 0, below = 0;
        foreach (var other in Targets)
        {
            if (other == target || other.Kind != CueKind.Person ||
                !string.Equals(target.Label, other.Label, StringComparison.OrdinalIgnoreCase) ||
                !Camera.TryProject(other.Location.Position, out double ox, out double oy)) continue;
            if (ox < x - 1) ++left;
            if (ox > x + 1) ++right;
            if (oy < y - 1) ++above;
            if (oy > y + 1) ++below;
        }
        if (left + right + above + below == 0 && target.Label != "Person") return target.Label;
        string horizontal = x < 107 ? "left" : x > 213 ? "right" : "center";
        string vertical = y < 75 ? "upper" : y > 149 ? "lower" : "middle";
        return target.Label + ", " + (left + right > 0 && left + right >= above + below
            ? left == 0 ? "leftmost" : right == 0 ? "rightmost" : "from the left, " + (left + 1)
            : above + below > 0 ? above == 0 ? "topmost" : below == 0 ? "bottommost" : "from the top, " + (above + 1)
            : vertical + " " + horizontal);
    }

    internal double Azimuth(FieldPoint point)
    {
        double bearing = Math.Atan2(point.X - Player.Position.X, Player.Position.Y - point.Y) * 180 / Math.PI;
        double relative = Terrain == null ? FieldYaw * 360 / 256.0 - bearing : bearing - WorldYaw * 360 / 4096.0;
        return Math.IEEERemainder(relative, 360);
    }
}

internal sealed partial class FieldReader
{
    // Guest offsets from the translated field director, UCON/UCOFF, model
    // renderer, gateway collision routine and walkmesh movement resolver.
    private const uint Mode = 0x01CD8FC6;
    private const uint CurrentField = 0x01CD2FC0;
    private const uint FieldFlow = 0x01CE4A64;
    private const uint UserControlOff = 0x01CE4775;
    private const uint Transition = 0x01CE4760;
    private const uint MapJumpOff = 0x01CE4902;
    private const uint FieldDirection = 0x01CE4908;
    private const uint ActorDirectionOffset = 0x23E;
    private const uint NativeInf = 0x01CDC744;
    private const uint NativeVertices = 0x01CF3D68;
    private const uint NativeAdjacency = 0x01CF3D88;
    private const uint NativeLocks = 0x01CE4918;
    private const uint MissileBaseFlags = 0x01CFEB9C;
    private const uint PlayerIndex = 0x01CD8FD0;
    private const uint ActorArray = 0x01D9CF88;
    private const uint FieldModelInstances = 0x01DCB340;
    private const uint ActorCount = 0x01D9D019;
    private const uint LineArray = 0x01D9D0F0;
    private const uint LineCount = 0x01D9D0E0;
    private const uint FieldScriptEntries = 0x01D9D0E4;
    private const uint FieldScriptInstructions = 0x01D9CF50;
    private const uint GardenCardSpecialIntroductions = 0x01CFEB93;
    private const uint GardenCardIntroductions = 0x01CFEB94;
    private const uint LibraryPickupFlags = 0x01CFEC4D;
    private const uint GardenEventFlags = 0x01CFEDB9;
    private const uint StoryProgress = 0x01CFEAB8;
    private const uint TrabiaVisitStage = 0x01CFEC28;
    private const uint RehearsalStep = 0x01CFEB0C;
    private const uint ZellInstrument = 0x01CFEB12;
    private const uint DelingStudyFlags = 0x01CFEB09;
    private const uint DelingSewerState = 0x01CFEB0C;
    private const uint DelingLadderFlags = 0x01CFEB29;
    private const uint WinhillPatrolProgress = 0x01CFEB3B;
    private const uint DefeatedPropagators = 0x01CFEB76;
    private const uint TearsPointPickups = 0x01CFEB11;
    private const uint EstharPalacePickups = 0x01CFEC61;
    private const uint PandoraPhase = 0x01CFEC58;
    private const uint RagnarokLandingFlags = 0x01CFECA8;
    private const uint ResearchCenterLowerAccess = 0x01CFEC09;
    private const uint ResearchCenterSteamRoom = 0x01CFEC12;
    private const uint ResearchCenterExcavationDoor = 0x01CFEC15;
    private const uint ResearchCenterTowerStage = 0x01CFEC1E;
    private const uint MoveFindActive = 0x01CFEA10;
    private const uint CastleLidState = 0x01CFEB05;
    private const uint CastleKeyFlags = 0x01CFEB2D;
    private const uint CastlePuzzleFlags = 0x01CFEB2F;
    private const uint CastleWaterState = 0x01CFEB30;
    private const uint CastleSparkleEmitter = 0x01CE48FF;
    private const uint FieldBackgrounds = 0x01D9CF8C;
    private const uint FieldBackgroundCount = 0x01D9D0E8;
    private const uint FieldEntitySlots = 0x01D9D020;
    private const uint DrawnBackgroundFrames = 0x01A7723B;
    internal const ushort TreasureVault = 587;
    private const ushort GalleryBalcony = 559;
    private const ushort BellTower = 563;
    internal const string GalleryClockDescription = "A clock is painted on the floor. The hour hand points to eight, V I I I. " +
        "The minute hand points to four, written as four I's. The second hand points to six, V I.";
    private const uint FieldInputLocked = 0x01CE4903;
    private const uint BellRightWindow = 0x01CFEDB9;
    private const uint BellLeftWindow = 0x01CFEDBA;
    private const string LeftBellPlatform = "Left bell platform. Hold Confirm on the line.";
    private const string RightBellPlatform = "Right bell platform. Hold Confirm on the line.";
    private const int BackgroundSize = 436;
    private const uint BalambRailFlags = 0x01CFEC3B;
    private const uint FieldSequenceProgress = 0x01CFEBC8;
    private const uint PandoraPassageFlags = 0x01CFEBD1;
    private const uint LagunaExcavationFlags = 0x01CFEBD2;
    private const uint PandoraRightDoorFlags = 0x01CFEBD3;
    private const uint EstharLabConsoleState = 0x01CFEC64;
    private const uint OdineConversationActive = 0x01CFEDB8;
    private const uint ShumiStoneRequest = 0x01CFEC19;
    private const uint ShumiStoneCarried = 0x01CFEC1A;
    private const int ActorSize = 612;
    private const int LineSize = 416;
    private static readonly double[] GateSamples = { 0, 0.25, 0.5, 0.75, 1 };
    private static readonly (string, FieldPoint)[] GardenTurnstiles =
    {
        ("Leftmost turnstile", new FieldPoint(-131, -182, 0)),
        ("Left turnstile", new FieldPoint(112, 216, 0)),
        ("Middle turnstile", new FieldPoint(324, -181, 0)),
        ("Right turnstile", new FieldPoint(564, 173, 0)),
        ("Rightmost turnstile", new FieldPoint(767, -183, 0))
    };

    // A rendered grate and its Confirm collision actor are separate field entities.
    private readonly record struct SewerGrate(ushort Field, ushort Story, byte Section, ushort Actor,
        uint Layer, ushort BackgroundOwner, uint Flags, byte Mask, ushort BlockedLine,
        FieldPoint Location, FieldPoint Approach);

    private static readonly SewerGrate[] SewerGrates =
    {
        new(764, 384, 0, 132, 3, 181, DelingStudyFlags, 4, 84, new(-291, 799, 293), new(-291, 716, 293)),
        new(765, 388, 2, 90, 8, 148, DelingStudyFlags, 32, 50, new(-274, 48, 58), new(-255, -45, 58)),
        new(765, 388, 2, 94, 1, 120, DelingStudyFlags, 64, 50, new(-1104, 676, 57), new(-1020, 614, 60)),
        new(764, 388, 3, 136, 4, 185, DelingStudyFlags, 128, 100, new(298, 786, 294), new(356, 706, 294)),
        new(765, 388, 5, 98, 7, 144, DelingStudyFlags + 1, 1, 66, new(289, 56, 58), new(262, -34, 60)),
        new(765, 388, 5, 102, 3, 128, DelingStudyFlags + 1, 2, 66, new(1093, 668, 58), new(1015, 601, 58)),
        new(766, 388, 6, 124, 7, 166, DelingStudyFlags + 1, 4, 84, new(262, -60, 60), new(269, 85, 58)),
        new(766, 388, 7, 128, 5, 158, DelingStudyFlags + 1, 8, 68, new(256, 708, 294), new(270, 811, 294)),
        new(766, 388, 7, 124, 7, 166, DelingStudyFlags + 1, 16, 84, new(262, -60, 60), new(269, 85, 58)),
        new(765, 388, 2, 106, 5, 136, DelingStudyFlags + 1, 64, 82, new(270, 670, 294), new(283, 785, 294)),
        new(765, 388, 2, 110, 7, 144, DelingStudyFlags + 1, 32, 58, new(261, -76, 60), new(276, 76, 58)),
        new(764, 388, 0, 140, 4, 185, DelingStudyFlags + 2, 1, 92, new(268, 671, 294), new(257, 788, 294)),
        new(764, 388, 0, 144, 5, 189, DelingStudyFlags + 2, 2, 92, new(1062, 634, 58), new(967, 674, 58)),
        new(764, 388, 9, 132, 3, 181, DelingStudyFlags + 2, 4, 84, new(-291, 799, 293), new(-238, 706, 293))
    };

    private readonly GuestMemory memory;
    private readonly byte[] actors = new byte[ActorSize * 64];
    private readonly byte[] camera = new byte[40];
    private readonly byte[] modelRoot = new byte[12];
    private readonly byte[] inf = new byte[484];
    private readonly byte[] markers = new byte[24 * 8];
    private readonly byte[] markerStates = new byte[8];
    private readonly byte[] lineState = new byte[30];
    private readonly byte[] lineScript = new byte[76];

    private Walkmesh currentMesh;
    private uint meshAddress;
    private ushort meshField;

    internal FieldReader(GuestMemory memory) => this.memory = memory;

    internal bool IsChangingField() =>
        memory.Word(Mode, out ushort mode) && mode == 1 &&
        (memory.Byte(Transition, out byte transition) && transition is 1 or 7 ||
         memory.Dword(FieldFlow, out uint flow) && flow == 6);

    // Some arrivals immediately start dialogue, before Squall is controllable.
    // Don't enumerate targets or accept inputs while the scene has control.
    internal bool TryLoadedZone(out ushort current)
    {
        current = 0;
        return memory.Word(Mode, out ushort mode) && mode == 1 &&
            memory.Dword(FieldFlow, out uint flow) && flow == 4 &&
            memory.Byte(Transition, out byte transition) && transition == 0 &&
            memory.Word(CurrentField, out current) && current >= 74 && current != 75;
    }

    // On the mountainside FFVIII locks movement and pans to the jump.
    // Observe only the shown model. Do not expose navigation or input here.
    internal bool TryReadScriptedJump(ushort field, out FieldSnapshot frame)
    {
        frame = null;
        if (field is not (308 or 322) || LoadedStory() != 125 ||
            !memory.Byte(UserControlOff, out byte locked) || locked != 1 ||
            !memory.Word(PlayerIndex, out ushort player) ||
            !memory.Byte(ActorCount, out byte count) || player >= count || count > 64 ||
            !memory.Dword(ActorArray, out uint address) ||
            !memory.Read(address, actors, count * ActorSize) ||
            !memory.Byte(FieldDirection, out byte yaw) ||
            !FieldCamera.TryRead(memory, camera, out FieldCamera view, out _)) return false;
        for (int i = 0; i < count; i++)
        {
            int offset = i * ActorSize;
            if (!DolletChase.MachineActor(field, Short(actors, offset + 0x218), Word(actors, offset + 0x178)) ||
                !ModelShown(offset)) continue;
            FieldPoint point = ActorPosition(offset);
            if (!view.Contains(point) || !TryLoadedZone(out ushort current) || current != field ||
                !memory.Dword(ActorArray, out uint live) || live != address || LoadedStory() != 125) return false;
            frame = new FieldSnapshot
            {
                Id = field, StoryProgress = 125, Camera = view, ScriptedJump = true,
                Machine = point, MachineJump = actors[offset + 0x23c] == 2,
                Player = new MeshLocation(ActorPosition(player * ActorSize), 0),
                FieldYaw = unchecked((byte)(yaw + actors[player * ActorSize + ActorDirectionOffset]))
            };
            return true;
        }
        return false;
    }

    internal int LoadedStory() => memory.Word(StoryProgress, out ushort stage) ? stage : -1;

    internal bool IsStreetPause() =>
        TryLoadedZone(out ushort id) && id == 340 &&
        memory.Word(StoryProgress, out ushort story) && story == 70 &&
        memory.Word(0x01CE4868, out ushort modal) && modal != 4 &&
        memory.Byte(UserControlOff, out byte control) && control == 1;

    private bool IsPlayable() =>
        memory.Word(Mode, out ushort mode) && mode == 1 &&
        memory.Dword(FieldFlow, out uint flow) && flow == 4 &&
        memory.Byte(UserControlOff, out byte control) && control == 0 &&
        memory.Byte(Transition, out byte transition) && transition == 0 &&
        memory.Word(0x01CE4868, out ushort fieldModalState) && fieldModalState != 4;

    internal bool TryRead(out FieldSnapshot frame)
    {
        frame = null;
        if (!IsPlayable() || !memory.Word(CurrentField, out ushort field) || field < 74 || field == 75 ||
            !memory.Word(PlayerIndex, out ushort playerIndex) ||
            !memory.Byte(ActorCount, out byte count) || playerIndex >= count || count > 64 ||
            !memory.Dword(ActorArray, out uint actorAddress) ||
            !memory.Read(actorAddress, actors, count * ActorSize) ||
            !memory.Dword(NativeInf, out uint infAddress) || !memory.Read(infAddress, inf, inf.Length) ||
            !memory.Byte(FieldDirection, out byte fieldDirection) ||
            !FieldCamera.TryRead(memory, camera, out FieldCamera view, out _) ||
            !memory.Dword(NativeVertices, out uint vertexAddress) || !ReadMesh(field, vertexAddress))
            return false;

        int playerOffset = playerIndex * ActorSize;
        var reportedPlayer = new MeshLocation(ActorPosition(playerOffset), Word(actors, playerOffset + 0x1FA));
        if (!ModelShown(playerOffset) || actors[playerOffset + 0x23C] != 0) return false;

        var locks = new byte[64];
        if (!memory.Read(NativeLocks, locks, locks.Length) ||
            !currentMesh.TryResolvePlayer(reportedPlayer, locks, out MeshLocation player)) return false;
        var reachable = currentMesh.Connected(player.Triangle, locks);
        var targets = new List<FieldTarget>();
        var obstacles = new List<FieldObstacle>();
        bool haveProgress = memory.Word(StoryProgress, out ushort progress);
        int stage = haveProgress ? progress : -1;
        AddPeople(field, playerIndex, count, player, view, locks, reachable, targets, obstacles);
        foreach (FieldTarget actor in targets)
            if (actor.Id >= 100 && actor.Id < 100 + count)
            {
                int offset = (actor.Id - 100) * ActorSize;
                actor.Script = Word(actors, offset + 0x178);
                actor.ActorModel = Short(actors, offset + 0x218);
            }
        int hiddenRunner = -1;
        if (field is 165 or 167 or 174)
            for (int index = 0; index < count; index++)
            {
                int offset = index * ActorSize;
                if (index != playerIndex && (actors[offset + 0x160] & 8) != 0 &&
                    ActorFollow.CardRunner(field, Word(actors, offset + 0x178), Short(actors, offset + 0x218)))
                    hiddenRunner = 100 + index;
            }
        FieldPoint? machine = null;
        bool machineJump = false;
        int impact = 0;
        if (DolletChase.Active(field, stage))
        {
            for (int i = 0; i < count; i++)
            {
                int offset = i * ActorSize;
                if (i == playerIndex || !DolletChase.MachineActor(field, Short(actors, offset + 0x218),
                    Word(actors, offset + 0x178))) continue;
                // The robot has a talk radius, but cannot be interviewed.
                // Keep its collision obstacle and suppress the generic Person cue.
                targets.RemoveAll(t => t.Id == 100 + i);
                var position = ActorPosition(offset);
                if (!ModelShown(offset)) break;
                bool jumping = actors[offset + 0x23c] == 2;
                if (view.Contains(position))
                {
                    machine = position;
                    machineJump = jumping;
                }
                // The bridge plays a panned impact at the end of each JUMP3.
                // The deck can scroll out of shot before the effect plays.
                if (field == 321 && !jumping && Math.Abs(position.Z - 18) < 1)
                    impact = Math.Abs(position.X - 3836) <= 2 ? 1 : Math.Abs(position.X + 3598) <= 2 ? -1 : 0;
                break;
            }
        }
        AddMarkers(field, locks, reachable, targets);
        if (memory.Byte(MapJumpOff, out byte stopped) && stopped == 0)
            AddExits(field, count, player, locks, reachable, obstacles, targets, stage);
        AddScriptedTargets(field, count, player.Position, view, locks, reachable, targets);
        AddScriptedLines(field, count, player, locks, reachable, obstacles, targets, stage);
        // At dismissal the active line takes over before the ordinary
        // office gateway. Do not offer a second way out behind that line.
        if (field == 251 && stage == 145 && targets.Exists(t => t.Kind == CueKind.Exit && t.Script == 103))
            targets.RemoveAll(t => t.Kind == CueKind.Exit && t.Destination == 249);
        // bgryo1_5 script 53 changes Squall's outfit and reloads the same
        // field without advancing story 145. In bgryo1_7 script 63 the
        // corridor only sends Squall back until he is in his SeeD uniform.
        int costume = -1;
        if (stage == 145 && field is 241 or 242 or 243 &&
            memory.Byte(0x01cfec88, out byte outfit) && outfit <= 2)
        {
            costume = outfit;
            if (field == 243 && costume != 2)
                targets.RemoveAll(t => t.Kind == CueKind.Exit && t.Script == 56);
        }
        ReadInteraction(playerIndex, count, actorAddress, targets);
        bool bellInReach = field == BellTower && ReadBellInReach(actorAddress, count, player.Position, view, targets);
        int chicobosInView = CountVisibleChicobos(field, count, view);

        // WEEP can begin loading a new field while the background reader is in
        // the middle of a snapshot. Recheck the same owner before using it.
        if (!IsPlayable() || !memory.Word(CurrentField, out ushort afterField) || afterField != field ||
            !memory.Dword(NativeInf, out uint afterInf) || afterInf != infAddress ||
            !memory.Dword(NativeVertices, out uint afterMesh) || afterMesh != vertexAddress ||
            !memory.Word(PlayerIndex, out ushort afterPlayer) || afterPlayer != playerIndex ||
            !memory.Byte(FieldDirection, out byte afterDirection) || afterDirection != fieldDirection ||
            !memory.Byte(actorAddress + (uint)playerOffset + ActorDirectionOffset, out byte playerDirection) ||
            playerDirection != actors[playerOffset + ActorDirectionOffset])
            return false;

        int end = Array.IndexOf(inf, (byte)0, 0, 9);
        frame = new FieldSnapshot
        {
            Id = field,
            Camera = view,
            DormitoryCostume = costume,
            HiddenRunner = hiddenRunner,
            // Station script 68 sells the ticket.
            TicketBought = field == 127 && stage == 205 && memory.Byte(StoryProgress + (661 - 256), out byte ticket)
                ? (ticket & 32) != 0 : null,
            ContactMet = field == 919 && stage == 235 ? StationContact(count) : null,
            TrainStep = field is >= 892 and <= 895 && memory.Word(FieldSequenceProgress, out ushort trainStep)
                ? trainStep : -1,
            TrainCrossed = field is 902 or 903 && CrossedEscortLine(field),
            JuliaStep = field == 738 && stage == 228 && memory.Byte(StoryProgress + (1025 - 256), out byte julia)
                ? julia : -1,
            // bgsido_2, Cid's interaction 78 sets B460 bit zero after the presentation.
            CidGiftReceived = field == 251 && stage == 145 &&
                memory.Byte(StoryProgress + (460 - 256), out byte gift) && (gift & 1) != 0,
            StoryProgress = haveProgress && memory.Word(StoryProgress, out ushort current) && current == progress
                ? progress : -1,
            Name = Encoding.ASCII.GetString(inf, 0, end < 0 ? 9 : end),
            Player = player,
            Mesh = currentMesh,
            // Keyboard and D-pad movement add the actor's offset to the live field heading.
            FieldYaw = unchecked((byte)(fieldDirection + playerDirection)),
            Locks = locks,
            Reachable = reachable,
            Obstacles = obstacles,
            Targets = targets,
            BellInReach = bellInReach,
            GalleryClockVisible = field == GalleryBalcony && GalleryClockInView(view),
            Machine = machine,
            MachineJump = machineJump,
            BridgeImpact = impact,
            ChicobosInView = chicobosInView
        };
        return true;
    }

    private bool? StationContact(int count)
    {
        for (int i = 0; i < count; ++i)
        {
            int offset = i * ActorSize;
            if (Word(actors, offset + 0x178) == 81 && Short(actors, offset + 0x218) == 9)
                return StationContactState(Word(actors, offset + 0x1F6), actors[offset + 0x249]);
        }
        return null;
    }

    // Both replies end with Watts reducing his push radius and turning
    // contact off. B535 changes only on one branch of his greeting.
    internal static bool? StationContactState(int radius, int pushOff) => (radius, pushOff) switch
    {
        (650, 0) => false,
        (1, 1) => true,
        _ => null
    };

    private int CountVisibleChicobos(ushort field, int count, FieldCamera view)
    {
        if (field is < 287 or 290 or > 293) return 0;
        int visible = 0;
        for (int index = 0; index < count; ++index)
        {
            int offset = index * ActorSize;
            ushort entity = Word(actors, offset + 0x178);
            short model = Short(actors, offset + 0x218);
            if (!IsChicobo(field, model, entity) || IsWhistleThief(field, entity) || !ModelShown(offset)) continue;

            // A chick is still drawn while it sinks. The native animation
            // and end offset mark it as leaving the puzzle before HIDE.
            if (actors[offset + 0x245] == 1 && Short(actors, offset + 0x1F0) != 0) continue;
            byte modelSlot = actors[offset + 0x256];
            if (modelSlot >= 32 || !memory.Dword(FieldModelInstances + modelSlot * 4u, out uint instance) ||
                instance < 0x00400000 || !memory.Byte(instance + 0x60, out byte flags) || (flags & 1) != 0 ||
                !memory.Read(instance + 0x44, modelRoot, modelRoot.Length) ||
                !view.TryProjectModelRoot(BitConverter.ToInt32(modelRoot, 0), BitConverter.ToInt32(modelRoot, 4),
                    BitConverter.ToInt32(modelRoot, 8), out _, out _))
                continue;

            visible++;
        }
        return visible;
    }

    private bool ReadBellInReach(uint actorAddress, int count, FieldPoint player, FieldCamera view,
        List<FieldTarget> targets)
    {
        const int clockEntitySlot = 6;
        // The VM's bell entity owns the model at a separate index in the packed actor array.
        if (!memory.Dword(FieldEntitySlots + clockEntitySlot * 4, out uint owner) || owner < actorAddress ||
            (owner - actorAddress) % ActorSize != 0 || (owner - actorAddress) / ActorSize >= count ||
            !memory.Byte(FieldInputLocked, out byte locked) || locked != 0)
            return false;
        int offset = (int)(owner - actorAddress);
        if (!ModelShown(offset) || Short(actors, offset + 0x218) != 6 || Word(actors, offset + 0x178) != 102)
            return false;

        foreach (var target in targets)
        {
            bool left = target.Label == LeftBellPlatform;
            if ((!left && target.Label != RightBellPlatform) || player.Distance(target.Location.Position) > 105)
                continue;

            // The bell's body is below the model origin. Use the scene's native landing point.
            FieldPoint landing = left ? new FieldPoint(-357, -260, 9595) : new FieldPoint(353, 178, 9595);
            if (view.Contains(landing) && memory.Byte(left ? BellLeftWindow : BellRightWindow, out byte open) && open == 1)
                return true;
        }
        return false;
    }

    private bool ReadMesh(ushort field, uint vertices)
    {
        if (currentMesh != null && field == meshField && vertices == meshAddress) return true;
        if (vertices < 0x00400004 || !memory.Dword(vertices - 4, out uint count) || count < 1 || count > 2048 ||
            !memory.Dword(NativeAdjacency, out uint neighbors) || neighbors != vertices + count * 24)
            return false;

        var positions = new byte[count * 24];
        var adjacency = new byte[count * 6];
        if (!memory.Read(vertices, positions, positions.Length) || !memory.Read(neighbors, adjacency, adjacency.Length))
            return false;

        currentMesh = new Walkmesh(positions, adjacency);
        meshField = field;
        meshAddress = vertices;
        return true;
    }

    private static bool IsChicobo(ushort field, short model, ushort entity) => (field, model) switch
    {
        (287, 6) => entity is 50 or 58 or 66 or 74 or 82,
        (288, 6) => entity is 48 or 56 or 64 or 72 or 80 or 88,
        (289, 6) => entity is 48 or 54 or 64 or 72,
        (289, 7) => entity == 80,
        (290, 6) => entity == 39,
        (291, 6) => entity is 48 or 55 or 63 or 69 or 76 or 84,
        (292, 6) => entity is 52 or 62,
        (293, 6) => entity is 48 or 57 or 66 or 75 or 84 or 96,
        _ => false
    };

    private static bool IsWhistleThief(ushort field, ushort entity) => (field, entity) is
        (287, 82) or (288, 88) or (289, 80) or (291, 84) or (292, 62) or (293, 96);

    private static bool IsCardQueen(ushort field, short model, ushort entity) => (field, model, entity) is
        (127, 14, 180) or (336, 10, 96) or (347, 8, 32) or (532, 8, 161) or
        (541, 9, 109) or (542, 9, 52) or (612, 8, 44) or (651, 8, 54) or
        (736, 14, 111) or (938, 7, 65);

    private bool ModelShown(int offset) =>
        Short(actors, offset + 0x218) >= 0 && (actors[offset + 0x160] & 8) == 0;

    private static int InstrumentProp(short model, ushort entity) => (model, entity) switch
    {
        (6, 48) => 1,
        (8, 60) => 2,
        (9, 66) => 3,
        (10, 72) or (11, 78) => 5,
        (12, 84) => 6,
        (7, 54) => 7,
        _ => 0
    };

    private string RehearsalPerformer(string name, byte step, ushort entity, int count, FieldPoint point, FieldCamera view)
    {
        // The stage actor, rather than the same character elsewhere in the scene, owns the preview.
        if ((step, entity) is not ((1, 31) or (2, 35) or (3, 40) or (4, 44)) ||
            !memory.Byte(RehearsalStep, out byte liveStep) || liveStep != step ||
            !memory.Byte(ZellInstrument + step - 1u, out byte instrument))
            return name;

        if (instrument == 4) return name + ", Piano";
        if (instrument == 8) return name + ", Tap";

        string label = instrument switch
        {
            1 => "Guitar",
            2 => "Sax",
            3 => "Electric Guitar",
            5 => "Violin",
            6 => "Flute",
            7 => "Bass Guitar",
            _ => null
        };
        if (label == null) return name;
        for (int index = 0; index < count; index++)
        {
            int offset = index * ActorSize;
            // The held instrument is a field actor attached to the visible performer.
            if (InstrumentProp(Short(actors, offset + 0x218), Word(actors, offset + 0x178)) != instrument ||
                !ModelShown(offset)) continue;
            FieldPoint prop = ActorPosition(offset);
            if (prop.Distance(point) <= 64 && view.Contains(prop)) return name + ", " + label;
        }
        return name;
    }

    private FieldPoint ActorPosition(int offset) =>
        new FieldPoint(BitConverter.ToInt32(actors, offset + 0x190) / 4096.0,
            BitConverter.ToInt32(actors, offset + 0x194) / 4096.0, BitConverter.ToInt32(actors, offset + 0x198) / 4096.0);

    private void AddPeople(ushort field, int playerIndex, int count, MeshLocation player, FieldCamera view,
        byte[] locks, ISet<int> reachable, List<FieldTarget> targets, List<FieldObstacle> obstacles)
    {
        int playerRadius = Word(actors, playerIndex * ActorSize + 0x1F6);
        for (int index = 0; index < count; index++)
        {
            int offset = index * ActorSize;
            if (index == playerIndex) continue;
            if (!ModelShown(offset))
            {
                // The hidden draw point still has a collision body on the route to Elevator 1.
                if (field == 371 && Word(actors, offset + 0x178) == 81 && Short(actors, offset + 0x218) == 6 &&
                    actors[offset + 0x24C] == 0)
                {
                    FieldPoint position = ActorPosition(offset);
                    int radius = (playerRadius + Word(actors, offset + 0x1F6)) / 2;
                    if (radius is > 0 and <= 1024 && position.Distance(new FieldPoint(-971, -3007, 0)) < 16)
                        obstacles.Add(new FieldObstacle(100 + index, position, radius));
                }
                continue;
            }

            int triangle = Word(actors, offset + 0x1FA);
            var point = new MeshLocation(ActorPosition(offset), triangle);
            int id = 100 + index;
            short model = Short(actors, offset + 0x218);
            ushort entity = Word(actors, offset + 0x178);
            var (pilot, pilotFlag) = (field, model, entity) switch
            {
                (968, 1, 14) => ("Zell", 0x01CFEDBAu),
                (968, 4, 63) => ("Selphie", 0x01CFEDBDu),
                (968, 5, 80) => ("Quistis", 0x01CFEDBEu),
                _ => (null, 0u)
            };
            if (pilot != null && point.Position.Distance(new FieldPoint(-49, -777, 41)) <= 12)
            {
                // The pilot is seated off the walkmesh, with the model base below the viewport.
                // The top of the aisle is within Confirm range.
                const double arrival = 16;
                var aisle = new FieldPoint(-49, -506, 25);
                int interactionRadius = playerRadius + Word(actors, offset + 0x1F8);
                if (actors[offset + 0x24B] == 0 && (actors[offset + 0x160] & 4) == 0 &&
                    memory.Byte(RagnarokLandingFlags, out byte landing) && (landing & 8) != 0 &&
                    memory.Byte(pilotFlag, out byte onDuty) && onDuty == 1 &&
                    currentMesh.TryLocate(aisle, locks, reachable, out var approach, 12) &&
                    approach.Position.Distance(point.Position) + arrival <= interactionRadius)
                    targets.Add(new FieldTarget(id, pilot + ", pilot. Face the pilot and press Confirm.",
                        CueKind.Person, approach, arrival));
                continue;
            }

            // Camera scrolling does not change the model, talk flags or walkable floor.
            if ((field, model, entity) is (595, 7, 48) or (568, 6, 54))
            {
                AddCastleSparkle(index);
                continue;
            }
            if ((field, model, entity) == (572, 6, 46))
            {
                // The key sparkles above the floor. Confirm reaches it from the walkway below.
                const double arrival = 20;
                var key = new FieldPoint(-1, -294, 94);
                var floor = new FieldPoint(0, -145, 0);
                int interactionRadius = playerRadius + Word(actors, offset + 0x1F8);
                if (point.Position.Distance(key) <= 12 && actors[offset + 0x24B] == 0 &&
                    (actors[offset + 0x160] & 4) == 0 && interactionRadius is > 0 and <= 1024 &&
                    memory.Byte(CastleKeyFlags, out byte keys) && (keys & 8) == 0 &&
                    currentMesh.TryLocate(floor, locks, reachable, out var approach, 12) &&
                    approach.Position.Distance(point.Position) + arrival <= interactionRadius)
                    targets.Add(new FieldTarget(id, "Prison key. Use Confirm", CueKind.Object, approach, arrival));
                continue;
            }
            if ((field, model, entity) == (912, 8, 56))
            {
                // The Timber card player stands on a separate mesh behind the counter.
                const double arrival = 34;
                var counter = new FieldPoint(-1202, 1475, -14);
                var aisle = new FieldPoint(-1067, 1200, -14);
                if (actors[offset + 0x24B] == 0 && (actors[offset + 0x160] & 4) == 0 &&
                    point.Position.Distance(counter) <= 20 &&
                    currentMesh.TryLocate(aisle, locks, reachable, out var stance, 12) &&
                    stance.Position.Distance(point.Position) + arrival <= playerRadius + Word(actors, offset + 0x1F8))
                    targets.Add(new FieldTarget(id, "Card player in the pub. Use the Card button from the aisle",
                        CueKind.Person, stance, arrival));
                continue;
            }
            if ((field, model, entity) == (887, 4, 20) &&
                memory.Word(StoryProgress, out ushort trabiaStory) && trabiaStory is >= 765 and < 800 &&
                memory.Byte(TrabiaVisitStage, out byte visit) && visit == 106)
            {
                // Selphie remains visible above the locked graves. The scene starts from the lower path.
                var path = new FieldPoint(-119, 1142, 0);
                if (point.Position.Distance(new FieldPoint(-411, 2012, 71)) < 32 &&
                    currentMesh.TryLocate(path, locks, reachable, out var stance, 12))
                    targets.Add(new FieldTarget(id, "Selphie by the graves", CueKind.Person, stance, 14));
                continue;
            }
            if ((field, model, entity) == (631, 6, 45))
            {
                // The Fisherkid stands on a boat. The field script checks for Confirm on the dock.
                var boat = new FieldPoint(-911, 1788, 56);
                var dock = new FieldPoint(-155, 1100, 266);
                if (point.Position.Distance(boat) <= 24 &&
                    currentMesh.TryLocate(dock, locks, reachable, out var stance, 12))
                    targets.Add(new FieldTarget(id, "Fisherkid. Use Confirm from the dock.", CueKind.Person, stance, 32));
                continue;
            }
            if ((field, model, entity) == (179, 9, 64) &&
                memory.Word(StoryProgress, out ushort infirmaryStory) && infirmaryStory is >= 482 and < 570)
            {
                // Kadowaki stands beyond the exam bed during the Garden riot.
                // Confirm reaches her from the connected floor in front of it.
                const double arrivalDistance = 14;
                var doctor = new FieldPoint(84, -612, 0);
                var floor = new FieldPoint(80, -180, 0);
                if ((actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24b] == 0 &&
                    point.Position.Distance(doctor) < 24 &&
                    currentMesh.TryLocate(floor, locks, reachable, out var stance, 12) &&
                    stance.Position.Distance(point.Position) + arrivalDistance <= playerRadius + Word(actors, offset + 0x1f8))
                    targets.Add(new FieldTarget(id, "Dr. Kadowaki", CueKind.Person, stance, arrivalDistance));
                continue;
            }
            if ((field, model, entity) == (180, 9, 50) &&
                memory.Word(StoryProgress, out ushort cidStory) && cidStory == 612)
            {
                // Confirm reaches Cid from the floor at the foot of his bed.
                const double arrivalDistance = 12;
                var cid = new FieldPoint(-160, 805, 0);
                var floor = new FieldPoint(-174, 639, 0);
                if ((actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24b] == 0 &&
                    point.Position.Distance(cid) < 24 &&
                    currentMesh.TryLocate(floor, locks, reachable, out var stance, 12) &&
                    stance.Position.Distance(point.Position) + arrivalDistance <= playerRadius + Word(actors, offset + 0x1f8))
                    targets.Add(new FieldTarget(id, "Headmaster Cid", CueKind.Person, stance, arrivalDistance));
                continue;
            }
            if (!currentMesh.Contains(point)) continue;

            var (propagator, deadBit) = Propagator(field, model, entity);
            if (propagator != null && ((actors[offset + 0x160] & 2) == 0 ||
                !memory.Byte(DefeatedPropagators, out byte defeated) || (defeated & deadBit) != 0))
                continue;
            bool ring = (field, model, entity) is (481 or 482 or 483, 7, 76);
            bool palaceMagazines = (field, model, entity) == (533, 7, 29);
            if ((field, model, entity) == (470, 5, 63) &&
                (!memory.Word(FieldSequenceProgress, out ushort dreamSequence) || dreamSequence < 1050 ||
                 !memory.Byte(LagunaExcavationFlags, out byte dreamItems) || (dreamItems & 128) != 0))
                continue;
            if (ring && (!memory.Byte(TearsPointPickups, out byte tearsItems) || (tearsItems & 4) != 0) ||
                palaceMagazines && (!memory.Byte(EstharPalacePickups, out byte palaceItems) || (palaceItems & 64) != 0))
                continue;
            if ((field, model, entity) == (591, 6, 32) &&
                (!memory.Byte(CastlePuzzleFlags, out byte puzzleFlags) || (puzzleFlags & 32) != 0)) continue;
            // Julia is seated beyond locked triangles on Laguna's first
            // approach. Project only a visible, enabled actor onto reachable
            // floor within the game's own interaction radius.
            if ((field, model, entity) == (738, 8, 117) &&
                memory.Word(StoryProgress, out ushort hotel) && hotel == 228)
            {
                if ((actors[offset + 0x160] & 4) != 0 || actors[offset + 0x24B] != 0 ||
                    !memory.Byte(StoryProgress + (1025 - 256), out byte phase) || phase is not (0 or 2))
                    continue;
                int reach = playerRadius + Word(actors, offset + 0x1F8);
                if (reach <= 0 || reach > 1536) continue;
                if (!reachable.Contains(triangle))
                {
                    if (!TryJuliaApproach(point.Position, player.Position, reach, locks, reachable, out point)) continue;
                }
                targets.Add(new FieldTarget(id, "Julia", CueKind.Person, point, 8,
                    stopAtInteractionRange: true) { CuePoint = ActorPosition(offset) });
                continue;
            }
            if (!reachable.Contains(triangle))
            {
                if ((field, model, entity) == (473, 4, 105) &&
                    (actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24B] == 0 &&
                    memory.Word(FieldSequenceProgress, out ushort prisonStage) && prisonStage == 1012)
                {
                    // Confirm reaches the Moomba from the walkway across the railing.
                    const double arrivalDistance = 18;
                    var walkway = new FieldPoint(1185, -35, 0);
                    if (point.Position.Distance(new FieldPoint(1204, -265, 43)) < 24 &&
                        currentMesh.TryLocate(walkway, locks, reachable, out var moombaApproach, 12) &&
                        moombaApproach.Position.Distance(point.Position) + arrivalDistance <=
                            playerRadius + Word(actors, offset + 0x1F8))
                        targets.Add(new FieldTarget(id, "Moomba", CueKind.Person, moombaApproach, arrivalDistance));
                    continue;
                }

                if (field == 633 && (actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24b] == 0)
                {
                    var (performer, step) = (model, entity) switch
                    {
                        (1, 31) => ("Zell, Piano", 1u),
                        (4, 40) => ("Selphie, Piano", 3u),
                        (5, 44) => ("Quistis, Piano", 4u),
                        _ => (null, 0u)
                    };
                    // The stage closes two triangles when the visible performer uses the piano.
                    // The player can still press Confirm from the aisle in front.
                    var floor = new FieldPoint(854, -3642, -8037);
                    const double arrivalDistance = 24;
                    if (performer != null && memory.Byte(RehearsalStep, out byte phase) && phase == step &&
                        memory.Byte(ZellInstrument + step - 1, out byte instrument) && instrument == 4 &&
                        Walkmesh.Locked(locks, 41) && Walkmesh.Locked(locks, 81) &&
                        point.Position.Distance(new FieldPoint(847, -3524, -8037)) < 32 &&
                        currentMesh.TryLocate(floor, locks, reachable, out var pianoApproach, 12) &&
                        pianoApproach.Position.Distance(point.Position) + arrivalDistance <=
                            playerRadius + Word(actors, offset + 0x1f8))
                        targets.Add(new FieldTarget(id, performer, CueKind.Person, pianoApproach, arrivalDistance));
                }

                if ((field, model, entity) == (611, 2, 14) &&
                    (actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24b] == 0 &&
                    memory.Word(StoryProgress, out ushort concertStory) && concertStory == 721 &&
                    point.Position.Distance(new FieldPoint(204, -648, 130)) < 24 &&
                    currentMesh.TryLocate(new FieldPoint(243, -756, 92), locks, reachable, out var concertApproach, 12) &&
                    concertApproach.Position.Distance(point.Position) + 24 <= playerRadius + Word(actors, offset + 0x1f8))
                    targets.Add(new FieldTarget(id, "Irvine", CueKind.Person, concertApproach, 24));

                // The son waits beyond the counter on a separate mesh. Confirm reaches him from the dining aisle.
                if ((field, model, entity) == (154, 14, 148) &&
                    (actors[offset + 0x160] & 4) == 0 && actors[offset + 0x24b] == 0 &&
                    point.Position.Distance(new FieldPoint(303, 646, 0)) < 24 &&
                    currentMesh.TryLocate(new FieldPoint(430, 1000, 0), locks, reachable, out var diningAisle, 12) &&
                    diningAisle.Position.Distance(point.Position) + 36 <= playerRadius + Word(actors, offset + 0x1f8))
                    targets.Add(new FieldTarget(id, "Cafeteria Lady's Son. Use Confirm from the aisle.", CueKind.Person,
                        diningAisle, 36));

                // The maintenance soldier stands on a locked triangle while he waits.
                // The player can still talk to him from the other side of the track.
                if ((field, model, entity) == (777, 6, 97) && actors[offset + 0x24B] == 0 &&
                    point.Position.Distance(new FieldPoint(393, -578, 0)) < 8 &&
                    memory.Word(StoryProgress, out ushort story) && story == 468 &&
                    currentMesh.TryLocate(new FieldPoint(326, -649, 0), locks, reachable, out var stance, 12))
                {
                    FieldPoint[] approach = player.Position.Y >= -435 && player.Position.X >= 110
                        ? new[] { new FieldPoint(225, -387, 0), new FieldPoint(64, -375, 0), new FieldPoint(64, -617, 0) }
                        : player.Position.Y >= -545 ? new[] { new FieldPoint(64, -617, 0) } : null;
                    targets.Add(new FieldTarget(id, "Maintenance soldier near the entrance", CueKind.Person, stance,
                        34, waypoints: approach));
                }
                continue;
            }

            // The native movement test uses the mean of the two collision
            // radii, and ignores bodies with pass-through enabled.
            int collisionRadius = (playerRadius + Word(actors, offset + 0x1F6)) / 2;
            // Walking party members follow through the same doorway. Treating
            // them as fixed obstacles can block the whole return route.
            bool follower = (actors[offset + 0x160] & 4) != 0 && actors[offset + 0x255] < 11;
            if (!follower && actors[offset + 0x24C] == 0 && collisionRadius is > 0 and <= 1024)
                obstacles.Add(new FieldObstacle(id, point.Position, collisionRadius));

            if ((field, model, entity) == (950, 10, 52))
            {
                // The dragon starts the battle on contact after the player returns from the save point.
                if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024 &&
                    memory.Word(StoryProgress, out ushort rubyStory) && rubyStory == 1220)
                    targets.Add(new FieldTarget(id, "Ruby Dragon. Walk closer.", CueKind.Person, point,
                        Math.Max(4, collisionRadius - 8)));
                continue;
            }

            if ((field, model, entity) == (862, 3, 34))
            {
                if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024 &&
                    memory.Word(StoryProgress, out ushort rinoaStory) && rinoaStory == 2532)
                    targets.Add(new FieldTarget(id, "Rinoa. Walk closer.", CueKind.Person, point,
                        Math.Max(4, collisionRadius - 8)));
                continue;
            }

            if ((field, model, entity) == (968, 6, 97))
            {
                if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024 &&
                    memory.Byte(RagnarokLandingFlags, out byte docking) && (docking & 8) != 0)
                    targets.Add(new FieldTarget(id, "Cabin lift. Walk closer", CueKind.Object, point,
                        Math.Max(4, collisionRadius - 8)));
                continue;
            }

            if ((field, model, entity) is (282, 6, 78) or (283, 6, 108))
            {
                if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024)
                    targets.Add(new FieldTarget(id, "Lift platform. Walk onto it.", CueKind.Object, point,
                        Math.Max(4, collisionRadius - 8)));
                continue;
            }

            if ((field, model, entity) == (588, 6, 24))
            {
                // The storeroom key responds to Confirm at the edge of its body collision.
                if (memory.Byte(CastleKeyFlags, out byte keys) && (keys & 1) == 0)
                    targets.Add(new FieldTarget(id, "Floodgate key. Face the key and press Confirm", CueKind.Object, point, 90));
                continue;
            }

            string contactBoss = (field, model, entity) switch
            {
                (277, 6, 24) => "Odin",
                (557, 6, 24) => "Trauma",
                (560, 6, 24) => "Gargantua",
                (564, 6, 48) => "Tiamat",
                (570, 6, 24) => "Sphinxaur",
                (586, 6, 24) => "Krysta",
                (587, 6, 24) => "Catoblepas",
                (592, 6, 24) => "Tri-Point",
                (593, 6, 24) => "Omega Weapon",
                _ => null
            };
            if (contactBoss != null)
            {
                if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024)
                    targets.Add(new FieldTarget(id, contactBoss + ". Walk closer.", CueKind.Person, point,
                        Math.Max(4, collisionRadius - 8)));
                continue;
            }

            // Rinoa's large push radius on the first roof starts the briefing.
            // Script 18 disables it, jumps to the next car and hides the model.
            if ((field, model, entity) == (930, 3, 15) && Word(actors, offset + 0x1F6) == 300 &&
                actors[offset + 0x24C] == 0 && memory.Word(StoryProgress, out ushort roof) && roof == 255)
            {
                targets.Add(new FieldTarget(id, "Rinoa", CueKind.Person, point, collisionRadius - 16)
                    { InteractionActor = -1 });
                continue;
            }
            // Both actors advance their scenes through physical contact.
            // Their ordinary talk scripts do not advance these objectives.
            if (actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024 &&
                (field, model, entity) is (717, 7, 67) or (919, 9, 81) &&
                memory.Word(StoryProgress, out ushort encounter) &&
                (field == 717 && encounter == 226 || field == 919 && encounter == 235 &&
                    StationContactState(Word(actors, offset + 0x1F6), actors[offset + 0x249]) == false))
            {
                targets.Add(new FieldTarget(id, field == 717 ? "Kiros" : "Man at the station",
                    CueKind.Person, point, Math.Max(4, collisionRadius - 16)) { InteractionActor = -1 });
                continue;
            }
            string walkUp = (field, model, entity) switch
            {
                (500, 7, 76) or (504, 5, 27) => "Young boy",
                (501, 1, 5) => "Selphie",
                (501, 2, 12) => "Quistis",
                (501, 3, 19) => "Irvine",
                (501, 4, 25) => "Young Zell",
                (501, 5, 34) => "Young Irvine",
                (501, 6, 39) => "Young Seifer",
                _ => null
            };
            if (walkUp != null && actors[offset + 0x249] == 0 && collisionRadius is > 0 and <= 1024 &&
                memory.Word(StoryProgress, out ushort memoryStory) &&
                (memoryStory is >= 776 and < 780 || field == 501 && memoryStory == 780))
            {
                targets.Add(new FieldTarget(id, walkUp + ". Walk closer.", CueKind.Person, point,
                    Math.Max(4, collisionRadius - 8)));
                continue;
            }
            if ((field, model, entity) == (253, 11, 126) && actors[offset + 0x249] == 0 &&
                collisionRadius is > 0 and <= 1024 && memory.Word(StoryProgress, out ushort bridgeStory) &&
                bridgeStory is >= 800 and < 850)
            {
                targets.Add(new FieldTarget(id, "Bridge lift", CueKind.Object, point, Math.Max(4, collisionRadius - 8)));
                continue;
            }

            // In the crane room the Moombas speak as the player approaches.
            bool moomba = field == 812 && model == 6;
            bool conversationDisabled = actors[offset + 0x24B] != 0;
            bool sonWalking = (field, model, entity) == (154, 14, 148) && conversationDisabled;
            if ((actors[offset + 0x160] & 4) != 0 || conversationDisabled && !moomba && !sonWalking ||
                field == 633 && InstrumentProp(model, entity) != 0) continue;
            // The marine animals outside the glass are scenery with looping movement scripts.
            if ((field, model, entity) is (301, 6, 81 or 85 or 90) or (302, 6, 75) or (302, 7, 80) or
                (302, 8, 85 or 90) or (303, 6, 76) or (304, 6, 66 or 71) or (305, 6, 71)) continue;
            if ((field, model, entity) == (847, 6, 64) &&
                (!memory.Byte(ResearchCenterLowerAccess, out byte lowerAccess) || lowerAccess != 1)) continue;
            if ((field, model, entity) == (299, 6, 73) &&
                (!memory.Byte(MoveFindActive, out byte moveFind) || moveFind == 0)) continue;
            double interaction = playerRadius + Word(actors, offset + 0x1F8);
            if (interaction <= 0 || interaction > 1024) continue;
            string objectName = (field, model) switch
            {
                (110, 11) or (165, 24) or (218, 9) or (237 or 243 or 245, 11) or (309, 5) or (310, 8) or
                    (265, 6) or (315, 7) or (318, 8) or (336, 9) or (357, 3) or
                    (267 or 727 or 733, 6) or (726 or 747 or 790, 7) or (788 or 792, 8) or
                    (736, 13) or (778 or 795, 10) or (781, 13) or (816, 6) or
                    (894, 8) or (897, 14) or (900, 15) or (965, 8) => "Save point",
                (104, 15) or (110 or 245, 10) or (319 or 764 or 895, 6) or (336, 8) or (737, 12) or
                    (904, 9) or (965, 7) => "Magazine",
                (215, 9) when entity == 39 => "Magazine",
                (254, 6) when entity == 82 => "Bridge lift",
                (246, 7) when entity == 35 => "Magazine",
                (394 or 395, 8) when entity == 36 => "Magazine",
                (470, 5) when entity == 63 => "Magazine on the floor",
                (502, 7) when entity == 50 => "Magazine",
                (965, 6) => "Item box",
                (117, 8) when entity == 105 => "Save point",
                (169, 11) when entity == 53 => "Save point",
                (682, 7) when entity == 62 => "Save point",
                (685, 11) when entity == 66 => "Save point",
                (714, 8) when entity == 76 => "Save point",
                (612, 6) when entity == 24 => "Save point",
                (616, 8) when entity == 110 => "Magazine",
                (617, 9) when entity == 116 => "Magazine",
                (622, 6) when entity == 36 => "Magazine",
                (849, 11) when entity == 88 => "Save point",
                (851, 9) when entity == 38 => "Magazine",
                (886, 9) when entity == 70 => "Magazine",
                (887, 7) when entity == 33 => "Magazine",
                (888, 13) when entity == 56 => "Save point",
                (474, 9) when entity == 112 => "Save point",
                (455, 10) when entity == 174 => "Save point",
                (520, 7) when entity == 32 => "Save point",
                (349, 6) when entity == 40 => "Save point",
                (380, 8) when entity == 66 => "Save point",
                (401, 7) when entity == 32 => "Save point",
                (556, 7) when entity == 28 => "Save point",
                (562, 6) when entity == 24 => "Save point",
                (583, 6) when entity == 74 => "Save point",
                (596, 7) when entity == 82 => "Save point",
                (847, 6) when entity == 64 => "Save point",
                (294, 6) when entity == 30 => "Save point",
                (299, 6) when entity == 73 => "Save point",
                // The additional lights appear with the same model after the first save point is reached.
                (976, 7) when entity is 95 or 108 or 123 or 138 or 153 or 168 or 183 or 198 or 213 or 228 => "Save point",
                (825, 4) when entity == 35 => "Save point",
                (838, 8) when entity == 53 => "Save point",
                (840, 2) when entity == 11 && memory.Byte(DefeatedPropagators, out byte cleared) && cleared == byte.MaxValue => "Cockpit lift",
                (827, 6) when entity == 93 => "Cabin lift. Press Confirm",
                (841, 6) when entity == 42 => "Cockpit lift",
                (863, 8) when entity == 38 => "Escape pod elevator",
                (866, 9) when entity == 48 => "Spacesuit cabinets",
                (528, 8) when entity == 140 => "Laboratory lift",
                (529, 3) when entity == 79 => "Laboratory lift",
                (530, 7) when entity == 140 => "Return lift",
                (531, 3) when entity == 60 => "Return lift",
                (529, 7) when entity == 137 => "Save point",
                (867, 9) when entity == 45 => "Save point",
                (870, 4) when entity == 27 => "Save point",
                (949, 9) when entity == 40 => "Save point",
                (716, 6) => "Rifle",
                (747, 6) => "Manhole",
                (784, 6) => "Sword",
                (337, 7) when index == 4 => "Right magazine stack",
                (337, 7) when index == 5 => "Back-left magazine stack",
                (337, 7) when index == 6 => "Magazine stack by the door",
                (481 or 482 or 483, 7) when ring => "Ring at the statue",
                (533, 7) when palaceMagazines => "Magazine stack",
                (908, 7) => "Magazine stack",
                (309, 3) or (310, 6) => "Lift",
                (640, 6 or 7) => "Military car",
                (642, 5) when entity == 50 => "Train cab",
                (561, 6) when entity == 53 => "Armory key, walk on the bridge",
                (591, 6) when entity == 32 => "Book on the floor. Face the book and press Confirm",
                _ => null
            };
            if (objectName != null)
            {
                double distance = objectName switch
                {
                    "Magazine" when (field, entity) == (215, 39) => Math.Min(64, interaction),
                    "Magazine" => interaction * 0.82,
                    "Item box" => Math.Min(108, interaction),
                    _ when (field, model, entity) == (591, 6, 32) => Math.Min(90, interaction),
                    _ => 72
                };
                targets.Add(new FieldTarget(id, objectName, CueKind.Object, point, distance));
            }
            else
            {
                string label = propagator ?? (BalambDog(field, model, entity) ? "Dog" : null) ??
                    (IsChicobo(field, model, entity) ? "Chicobo" : null) ??
                    (IsCardQueen(field, model, entity) ? "Queen of Cards" : null) ??
                    RagnarokCardClubName(field, model, entity) ?? ((field, model) switch
                {
                    (320, 6) or (341, 9) => "Boy",
                    (331 or 341, 10) or (333, 5) or (343, 8) => "Dog",
                    (328, 13) => "Galbadian Soldier",
                    (331, 7) => "Dollet Soldier",
                    (336, 6) => "Pub Owner",
                    (336, 7) => "Card player",
                    (103, 8) when entity == 48 => "Big Bad Rascal",
                    (106, 13) when entity == 180 => "Girl by the gas station",
                    (107, 6) when entity == 78 => "Woman beside the gate",
                    (107, 7) when entity == 83 => "Man beside the gate",
                    (107, 8) when entity == 89 => "Big Bad Rascal",
                    (107, 9) when entity == 95 => "Galbadian soldier at the gate",
                    (108, 11) when entity == 86 => "Hotel clerk",
                    (113, 6) when entity == 29 => "Little girl",
                    (113, 8) when entity == 39 => "Big Bad Rascal",
                    (114, 11) => "Ma Dincht",
                    (115, 6) when entity == 59 => "Ma Dincht",
                    (119, 6) when entity == 62 => "Ma Dincht",
                    (119, 7) when entity == 72 => "Rascal's mother",
                    (119, 8) when entity == 79 => "Big Bad Rascal",
                    (121, 6) when entity == 65 => "Garden student by the water",
                    (121, 9) when entity == 92 => "Garden student",
                    (122, 11) when entity == 49 => "Tabloid Guy",
                    (124, 7) when entity == 33 => "Galbadian soldier at the harbor",
                    (124, 7) when entity == 37 => "Galbadian soldier by the dock",
                    (125, 12) when entity == 64 => "Hotel Owner",
                    (126, 10) when entity is 119 or 147 => "Galbadian soldier outside the hotel",
                    (127, 10) => "Gift Shop Employee",
                    (137, 10) when entity == 76 =>
                        GardenCardName(GardenCardIntroductions, 16, "Spade", "Student"),
                    (140, 7) when entity == 30 => "MG Junior Classman",
                    (140, 7) when entity == 44 => "Junior Classman",
                    (144, 6) when entity == 39 && memory.Word(StoryProgress, out ushort rescueStory) &&
                        rescueStory == 892 => "Mark, junior classman",
                    (165, 18) when entity == 97 => "Running boy",
                    (171, 11) when entity == 57 => "Boy by the corridor",
                    (174, 11) when entity == 63 => "Running boy",
                    (473, 3) when entity == 83 => "Man in green",
                    (473, 4) when entity == 105 => "Moomba",
                    (434, 7) when entity == 36 => "Research assistant",
                    (524, 8) when entity == 84 => "Dr. Odine",
                    (533, 8) when entity == 34 => "Presidential secretary",
                    (534, 7) when entity == 87 => "Dr. Odine",
                    (534, 8) when entity == 98 => "Presidential aide",
                    (861, 7) when entity == 45 => "Piet",
                    (861, 8) when entity == 53 => "Medical staff",
                    (862, 6) when entity is 65 or 76 => "Controller",
                    (862, 8) when entity == 95 => "Crew member",
                    (862, 9) when entity == 99 => "Piet",
                    (862, 10) when entity == 108 => "Ellone",
                    (865, 6) when entity == 38 => "Ellone",
                    (871, 5) when entity == 33 => "Ellone",
                    (827, 1) when entity == 14 => "Zell",
                    (827, 2) when entity == 31 => "Selphie",
                    (827, 3) when entity == 49 => "Quistis",
                    (827, 4) when entity == 64 => "Rinoa",
                    (827, 5) when entity == 78 => "Irvine",
                    (968, 1) when entity == 14 => "Zell",
                    (968, 2) when entity == 31 => "Irvine",
                    (968, 3) when entity == 47 => "Rinoa",
                    (968, 4) when entity == 63 => "Selphie",
                    (968, 5) when entity == 80 => "Quistis",
                    (834, 6) when entity == 47 => "Laguna",
                    (834, 7) when entity == 60 => "Kiros",
                    (834, 8) when entity == 65 => "Ward",
                    (867, 7) when entity == 28 => "Piet",
                    (867, 8) when entity == 32 => "Medical staff",
                    (347, 6) when entity == 24 => "Piet",
                    (347, 7) when entity == 28 => "Medical staff",
                    (572, 7) when entity == 50 => "Red Giant",
                    (502, 6) when entity == 36 => "Headmaster Cid",
                    (499, 6) when entity == 112 => "Headmaster Cid",
                    (499, 7) when entity == 124 => "Edea",
                    (506, 5) when entity == 91 => "Rinoa",
                    (506, 6) when entity == 107 => "Angelo",
                    (539, 6) when entity == 92 => "Laguna",
                    (170, 15) when entity == 87 => "Student by the library",
                    (171, 10) when entity == 53 => "Student by the library",
                    (742, 7) when entity == 82 => "Man in black",
                    (849, 7) when entity == 36 => "Watts",
                    (849, 8) when entity == 48 => "Zone",
                    (851, 7) when entity == 28 => "Zone",
                    (853, 11) when entity == 83 => "White SeeD student",
                    (857, 7) when entity == 57 => "White SeeD leader",
                    (547, 7) when entity == 104 => "Sorceress Edea",
                    (624, 1) when entity == 10 => "Rinoa",
                    (685, 9) when entity == 50 => "Cerberus",
                    (703, 7) when entity == 36 => "Student",
                    (706 or 707, 6) when entity == 24 => "Student",
                    (145, 9) when entity == 117 => "Library Girl with a Pigtail",
                    (148, 9) when entity == 49 => "Library Girl with a Pigtail",
                    (154, 14) when entity == 148 => sonWalking ? "Cafeteria Lady's Son, walking" : "Cafeteria Lady's Son",
                    (184, 4) when entity == 22 => "Selphie",
                    (231, 7) when entity == 36 => "Rinoa",
                    (233, 8) when entity == 35 && memory.Word(StoryProgress, out ushort classroomStory) &&
                        classroomStory == 880 => "SeeD student",
                    (162, 7) => "Headmaster Cid",
                    (170, 11) => "Seifer",
                    (175, 2) => "Quistis",
                    (175, 9) => "Headmaster Cid",
                    (175, 10) => "Xu",
                    (160, 10) when entity == 54 => "Garden faculty member",
                    (162, 8) when entity == 75 => "Garden faculty member",
                    (163, 10) when entity == 59 => "Student by the entrance",
                    (167, 12) when entity == 64 =>
                        GardenCardName(GardenCardIntroductions, 3, "Jack", "Student"),
                    (167, 9) when entity == 44 =>
                        GardenCardName(GardenCardIntroductions, 8, "Diamond", "Student by the directory"),
                    (167, 10) when entity == 52 =>
                        GardenCardName(GardenCardIntroductions, 8, "Diamond", "Student by the directory"),
                    (174, 12) when entity == 68 =>
                        GardenCardName(GardenCardIntroductions, 4, "Club", "SeeD"),
                    (179, 9) when entity == 64 => "Dr. Kadowaki",
                    (146, 9) when entity == 63 => "Library student",
                    (155, 8) when entity == 61 => "Cafeteria student",
                    (183, 8) when entity == 46 => "Quad student",
                    (214, 11) when entity == 57 => "Training Center student",
                    (217, 9) when entity == 39 =>
                        GardenCardName(GardenCardSpecialIntroductions, 24, "Joker", "Man at the pier"),
                    (220, 11) when entity == 63 => "Parking lot student",
                    (224 or 225 or 230, 9) when entity == 42 => "Garden faculty member",
                    (227, 9) when entity == 47 => "Garden faculty member",
                    (228, 10) when entity == 46 => "Garden faculty member",
                    (246, 6) when entity == 30 =>
                        GardenCardName(GardenCardSpecialIntroductions, 32, "Quistis, Card King", "Quistis"),
                    (251, 9) when entity == 76 => "Headmaster Cid",
                    (257, 7) when entity == 82 => "Nida",
                    (257, 3) when entity == 37 =>
                        GardenCardName(GardenCardSpecialIntroductions, 32, "Quistis, Card King", "Quistis"),
                    (257, 8) when entity == 88 =>
                        GardenCardName(GardenCardIntroductions, 32, "Xu, Heart", "Xu"),
                    (600, 7) when entity == 104 => "Lift operator",
                    (611, 2) when entity == 14 => "Irvine",
                    (611, 3) when entity == 19 => "Rinoa",
                    (613, 6) when entity == 36 => "Master Fisherman",
                    (615, 6) when entity == 28 => "Hotel receptionist",
                    (625, 7) when entity == 204 => "Lift operator",
                    (616, 6) when entity == 93 => "Master Fisherman",
                    (631, 8) when entity == 98 => "Master Fisherman",
                    (631, 7) when entity == 72 => "Shopkeeper",
                    (617, 6) when entity == 65 => "Grease Monkey",
                    (617, 7) when entity == 86 => "Moomba",
                    (617, 8) when entity == 93 => FishermansHorizonOfficer(actors, offset),
                    (628, 2) when entity == 41 => "Rinoa",
                    (628, 7) when entity == 97 => "Mayor Dobe",
                    (629, 4) when entity == 60 => "Rinoa",
                    (632, 6) when entity == 35 => "Mayor Dobe",
                    (637, 6) when entity == 42 => "Mayor Dobe",
                    (632, 7) when entity == 41 => "Flo",
                    (637, 7) when entity == 53 => "Flo",
                    (628, 11) when entity == 114 => "Young Man",
                    (633, 1) when entity is 4 or 31 =>
                        RehearsalPerformer("Zell", 1, entity, count, point.Position, view),
                    (633, 2) when entity is 8 or 35 =>
                        RehearsalPerformer("Irvine", 2, entity, count, point.Position, view),
                    (633, 3) when entity == 15 => "Rinoa",
                    (633, 4) when entity is 21 or 40 =>
                        RehearsalPerformer("Selphie", 3, entity, count, point.Position, view),
                    (633, 5) when entity is 27 or 44 =>
                        RehearsalPerformer("Quistis", 4, entity, count, point.Position, view),
                    (>= 294 and <= 306 or 847, 1) => "Zell",
                    (>= 294 and <= 306 or 847, 2) => "Selphie",
                    (>= 294 and <= 306 or 847, 3) => "Quistis",
                    (>= 294 and <= 306 or 847, 4) => "Rinoa",
                    (>= 294 and <= 306 or 847, 5) => "Irvine",
                    (935, 10) when entity == 106 => "Shumi Elder",
                    (935, 11) when entity == 125 => "Elder's Attendant",
                    (937, 6) when entity == 61 => "Specialist",
                    (940, 7) when entity == 80 => "Shumi Elder",
                    (940, 8) when entity == 101 => "Master Fisherman",
                    (941, 6) when entity == 90 => "Sculptor",
                    (941, 6) when entity == 98 => "Elder's Attendant",
                    (941, 6) when entity == 108 => "Artisan",
                    (942, 6) when entity == 42 => "Artisan",
                    (943, 6) when entity == 74 => "Moomba",
                    (944, 6) when entity == 52 => "Master Fisherman",
                    (408, 8) when entity == 228 => "Esthar soldier",
                    (544, 6) when entity == 72 => "Lunar Gate staff",
                    (464, 7) when entity == 217 => "Presidential aide",
                    (287, 7) when entity == 88 => "Mother chocobo",
                    (288, 7) when entity == 94 => "Mother chocobo",
                    (289, 8) when entity == 86 => "Mother chocobo",
                    (290, 7) when entity is 46 or 55 or 63 or 69 or 76 or 83 or 89 => "Chocobo",
                    (291, 7) when entity == 90 => "Mother chocobo",
                    (292, 7) when entity == 68 => "Mother chocobo",
                    (293, 7) when entity == 102 => "Mother chocobo",
                    (287, 8) when entity == 97 => "Chocoboy",
                    (288, 8) when entity == 103 => "Chocoboy",
                    (289, 9) when entity == 95 => "Chocoboy",
                    (290, 8) when entity == 95 => "Chocoboy",
                    (291, 8) when entity == 99 => "Chocoboy",
                    (292, 8) when entity == 77 => "Chocoboy",
                    (293, 8) when entity == 111 => "Chocoboy",
                    (226, 7) => "Quistis",
                    (251, 9) => "Headmaster Cid",
                    (263 or 264 or 265 or 640, 1) => "Zell",
                    (263 or 264 or 265 or 640, 2) => "Selphie",
                    (265 or 640, 3) => "Rinoa",
                    (265 or 640, 4) => "Quistis",
                    (640, 5) => "Irvine",
                    (642, 5) => "Galbadian soldier",
                    (646 or 648 or 654 or 657, 3) or (669, 2) => "Ellone",
                    (654, 1) => "Kiros",
                    (654 or 657, 4) => "Raine",
                    (677 or 679 or 702 or 712 or 721 or 722 or 723 or 753, 1) => "Zell",
                    (677 or 712 or 753, 2) => "Irvine",
                    (679, 2) or (677 or 702 or 712 or 753, 3) => "Rinoa",
                    (679, 3) or (677 or 702 or 712 or 721 or 722 or 723 or 753, 5) => "Quistis",
                    (677 or 679 or 702 or 712 or 721 or 722 or 723 or 753, 4) => "Selphie",
                    (708, 6) => "Station attendant",
                    (721 or 722 or 723 or 724 or 726 or 728 or 729 or 744 or 751, 6) or (743, 8) or (761, 10) => "General Caraway",
                    (721 or 722 or 723 or 724 or 725 or 726, 3) => "Rinoa",
                    (756, 9) => point.Position.Y > 18000 ? "Bus attendant near the station" : "Bus attendant by the arch",
                    (761, 9) when point.Position.PlanarDistance(new FieldPoint(1441, 474, 0)) <= 50 => "Mansion guard",
                    (772, 13) when entity == 101 => "Maintenance soldier in front",
                    (772 or 779, 13) when entity is 88 or 128 => "Maintenance soldier",
                    (777, 6) when entity == 97 => "Maintenance soldier near the entrance",
                    (777, 6) => "Maintenance soldier",
                    (779, 13) when entity == 136 => "Circuit room guard",
                    (781, 10) when entity == 90 => "Guard at the control room stairs",
                    (781, 10) when entity == 99 && memory.Byte(MissileBaseFlags, out byte missile) &&
                        (missile & 0x80) != 0 => "Wounded Galbadian soldier",
                    (781, 10) => "Galbadian soldier",
                    (782, 11) => "Galbadian soldier",
                    (792, 6 or 7) => "Galbadian student",
                    (717, 7) => "Kiros",
                    (717, 8) => "Ward",
                    (717, 9) or (738, 8) => "Julia",
                    (717, 10) => "Waitress",
                    (736, 7) => "Receptionist",
                    (799 or 801 or 803, 1) => "Selphie",
                    (799 or 801 or 803, 2) => "Quistis",
                    (799 or 801, 3) => "Rinoa",
                    (812, 6) when entity == 43 => "Moomba by the door",
                    (811 or 812 or 813, 6) => "Moomba",
                    (879, 1) when entity == 23 => "Zell",
                    (879, 2) when entity == 41 => "Quistis",
                    (879, 3) when entity == 55 => "Rinoa",
                    (879, 5) when entity == 93 => "Irvine",
                    (883, 3) when entity == 35 => "Rinoa",
                    (885, 4) when entity == 21 => "Selphie",
                    (885, 8) when entity == 44 => "Boy by the walkway",
                    (885, 9) when entity == 53 => "Girl by the walkway",
                    (886, 6) when entity == 53 => "Selphie's friend",
                    (889, 6) when entity == 40 => "Lank",
                    (889, 7) when entity == 49 => "Port",
                    (508, 5) when entity == 30 => "Irvine",
                    (509, 1) when entity == 13 => "Zell",
                    (509, 2) when entity == 25 => "Selphie",
                    (509, 3) when entity == 38 => "Quistis",
                    (509, 5) when entity == 63 => "Irvine",
                    (965, _) when entity is 66 or 70 or 74 => "Card player",
                    (965, _) when entity == 62 => "Shop prisoner",
                    (892, 1) => "Zell",
                    (892, 2) => "Selphie",
                    (892, 3) => "Rinoa",
                    (892, 4) => "Watts",
                    (892, 5) => "Zone",
                    (893, 1) => "Rinoa",
                    (893, 4) => "Watts",
                    (893, 5) => "Zone",
                    (895, 5) => "Dog",
                    (899, 10) => "Security Guard",
                    (899, 11) => "Galbadian Soldier",
                    (900, 9) => "Receptionist",
                    (910, 6) => "Woman",
                    (910, 7) => "Girl",
                    (911, 1) => "Zell",
                    (911, 2) => "Selphie",
                    (911, 3) => "Rinoa",
                    (911, 4) => "Quistis",
                    (912, 7) when entity == 52 => "Woman in the pub",
                    (912, 9) when entity == 60 => "Pub owner",
                    (912, 10) => "Seated patron",
                    (912, 11) => "Drifter",
                    (919, 9) => "Man at the station",
                    (920, 9) => "Galbadian Soldier",
                    (920, 10) => "Man by Timber Maniacs",
                    (902 or 930 or 931 or 932, 3) or (903, 1) => "Rinoa",
                    _ => FieldCast.Find(field, entity, model) ?? "Person"
                });
                targets.Add(new FieldTarget(id, label, CueKind.Person, point, interaction * 0.82));
            }
        }

        void AddCastleSparkle(int index)
        {
            bool fountain = field == 595;
            int source = index * ActorSize;
            if ((actors[source + 0x160] & 6) != 2 || actors[source + 0x256] != index ||
                !memory.Byte(CastleSparkleEmitter, out byte emitter) || emitter != (0x80 | index) ||
                !memory.Byte(CastleKeyFlags, out byte keys) || (keys & (fountain ? 2 : 4)) != 0 ||
                !fountain && (!memory.Byte(CastleWaterState, out byte water) || water != 2)) return;

            // The particle is visible at the model. The native script accepts
            // Confirm at a separate invisible actor on the adjacent floor.
            ushort interactionEntity = fountain ? (ushort)53 : (ushort)59;
            short interactionModel = fountain ? (short)8 : (short)6;
            for (int candidate = 0; candidate < count; candidate++)
            {
                int offset = candidate * ActorSize;
                if (Word(actors, offset + 0x178) != interactionEntity || Short(actors, offset + 0x218) != interactionModel ||
                    (actors[offset + 0x160] & 12) != 8 || actors[offset + 0x24B] != 0) continue;
                var where = ActorPosition(offset);
                int distance = playerRadius + Word(actors, offset + 0x1F8);
                // The Armory Key accepts Confirm from the near side of the channel.
                // The invisible interaction actor's centre is inside its collision radius.
                FieldPoint stance = fountain ? where : new FieldPoint(700, -92, 1);
                double arrival = fountain ? Math.Min(32, distance / 2.0) : 18;
                if (distance is > 0 and <= 1024 &&
                    currentMesh.TryLocate(stance, locks, reachable, out var approach, 12) &&
                    approach.Position.Distance(where) + arrival < distance)
                {
                    string label = fountain ? "Sparkle by the fountain" :
                        "Sparkle in the drained channel. Face the channel and press Confirm";
                    targets.Add(new FieldTarget(100 + index, label, CueKind.Object, approach, arrival));
                }
                return;
            }
        }
    }

    private string GardenCardName(uint address, byte mask, string introduced, string visible) =>
        memory.Byte(address, out byte introductions) && (introductions & mask) != 0 ? introduced : visible;

    internal string RagnarokCardClubName(ushort field, short model, ushort entity)
    {
        string name = (field, model, entity) switch
        {
            (824, 3, 12) => "Quistis, Card King",
            (830, 6, 37) => "Xu, Heart",
            (837, 6, 24) => "Diamond, right twin",
            (837, 7, 31) => "Diamond, left twin",
            (838, 6, 32) => "Spade",
            (841, 7, 47) => "Joker",
            (843, 6, 24) => "Jack",
            (845, 6, 24) => "Club",
            _ => null
        };
        return name != null && memory.Word(StoryProgress, out ushort story) && story >= 3900
            ? GardenCardName(GardenCardSpecialIntroductions, 32, name, null)
            : null;
    }

    internal static (string Label, byte DeadBit) Propagator(ushort field, short model, ushort entity) =>
        (field, model, entity) switch
        {
            (823, 2, 15) => ("Yellow Propagator", 1),
            (832, 2, 11) => ("Yellow Propagator", 128),
            (840, 3, 15) => ("Green Propagator", 2),
            (838, 7, 36) => ("Green Propagator", 32),
            (842, 2, 9) => ("Red Propagator", 4),
            (844, 3, 29) => ("Red Propagator", 8),
            (836, 2, 8) => ("Purple Propagator", 16),
            (829, 2, 8) => ("Purple Propagator", 64),
            _ => (null, 0)
        };

    private void AddMarkers(ushort field, byte[] locks, ISet<int> reachable, List<FieldTarget> targets)
    {
        // The draw-point renderer uses eight particles with a shared origin.
        // Idle particles draw when the point is visible. Active particles are
        // part of the native draw animation.
        if (!memory.Read(0x01CE0750, markerStates, markerStates.Length) ||
            !memory.Word(0x01CDBFEA, out ushort drawPointVisible) ||
            !memory.Read(0x01CDC620, markers, markers.Length))
            return;

        for (int slot = 0; slot < markerStates.Length; slot++)
        {
            if (markerStates[slot] != 2 && !(markerStates[slot] == 1 && drawPointVisible == 1)) continue;
            FieldPoint point = Position(markers, slot * 24);
            FieldPoint approach = field switch
            {
                309 or 310 when point.Distance(new FieldPoint(-1623, -605, 3909)) < 32 =>
                    new FieldPoint(-1504, -570, 3906),
                771 when point.Distance(new FieldPoint(36, 351, 0)) < 32 =>
                    new FieldPoint(130, 352, 0),
                199 when point.Distance(new FieldPoint(1375, 1990, 962)) < 32 =>
                    new FieldPoint(1446, 1930, 962),
                772 when point.Distance(new FieldPoint(-584, -1544, 0)) < 32 =>
                    new FieldPoint(-499, -1505, 0),
                559 when point.Distance(new FieldPoint(-183, -1420, 960)) < 32 =>
                    new FieldPoint(-86, -1440, 960),
                592 when point.Distance(new FieldPoint(-869, 1321, 0)) < 32 =>
                    new FieldPoint(-920, 1252, 0),
                857 when point.Distance(new FieldPoint(598, -250, 0)) < 32 =>
                    new FieldPoint(552, -180, 0),
                _ => point
            };
            if (!currentMesh.TryLocate(approach, locks, reachable, out MeshLocation location, 96) ||
                targets.Exists(target => target.Kind == CueKind.Object && target.Location.Position.Distance(location.Position) < 8))
                continue;

            double interactionDistance = approach.Distance(point) < 1 ? 48 : 24;
            targets.Add(new FieldTarget(200 + slot, "Draw point", CueKind.Object, location, interactionDistance));
        }
    }

    private void AddScriptedTargets(ushort field, int actorCount, FieldPoint player, FieldCamera view, byte[] locks,
        ISet<int> reachable, List<FieldTarget> targets)
    {
        // The scenery supplies these labels. Object targets use the reachable
        // side of the interaction. Scripted exits use their active crossing.
        (string label, CueKind kind, FieldPoint point) = field switch
        {
            102 when IsLineActive(0) => ("Junk shop", CueKind.Object, new FieldPoint(-842, 217, 0)),
            104 when IsLineActive(0) && memory.Word(StoryProgress, out ushort story) && story == 0xCD &&
                memory.Byte(BalambRailFlags, out byte railFlags) && (railFlags & 2) != 0 =>
                ("Train door", CueKind.Exit, new FieldPoint(-336, 826, 179)),
            // The staff member at (604,488) stands on the middle of the pier
            // crossing. Use the open part of that same active line.
            120 when IsLineActive(1) => ("Pier", CueKind.Exit, new FieldPoint(456, 500, 200)),
            123 when IsLineActive(1) => ("Board the vessel", CueKind.Exit, new FieldPoint(-320, 1974, 326)),
            106 when IsLineActive(1) => ("World map", CueKind.Exit, new FieldPoint(4, 5938, 0)),
            137 when IsLineActive(1) => ("Second-floor hallway", CueKind.Exit, new FieldPoint(-2, -5475, 8341)),
            145 when IsLineActive(1) &&
                memory.Byte(LibraryPickupFlags, out byte library) && (library & 2) == 0 &&
                memory.Byte(GardenEventFlags, out byte garden) && garden != 2 =>
                ("Bookshelf", CueKind.Object, new FieldPoint(-304, 1052, 0)),
            165 when IsLineActive(0) => ("Garden directory", CueKind.Object, new FieldPoint(19, -7480, 567)),
            168 when IsLineActive(2) => ("Garden lobby", CueKind.Exit, new FieldPoint(-2530, -5417, 582)),
            170 when IsLineActive(5) => ("Garden Hall", CueKind.Exit, new FieldPoint(2773, -5308, 566)),
            172 when IsLineActive(0) => ("Elevator doors", CueKind.Exit, new FieldPoint(0, -2638, 1344)),
            175 when IsLineActive(0) => (LoadedStory() switch
                { 36 => "Parking lot", 135 => "Garden Hall", _ => "Front gate" },
                CueKind.Exit, new FieldPoint(272, -9165, 567)),
            224 when IsLineActive(0) => ("Cafeteria entrance", CueKind.Exit, new FieldPoint(-3230, 0, -256)),
            228 when IsLineActive(1) => ("Dormitory entrance", CueKind.Exit, new FieldPoint(3765, 0, -23)),
            237 when IsLineActive(1) => ("Dormitory exit", CueKind.Exit, new FieldPoint(302, 5, 0)),
            240 or 241 when IsLineActive(0) => ("Bed", CueKind.Object, new FieldPoint(-755, 181, 0)),
            260 when IsLineActive(0) => ("Deck door", CueKind.Exit, new FieldPoint(177, -114, 0)),
            270 when IsLineActive(0) => ("Ladder up", CueKind.Object, new FieldPoint(-904, -145, 11)),
            307 when IsLineActive(1) => ("Tower entrance", CueKind.Exit, new FieldPoint(2225, -2, -48)),
            310 when IsLineActive(1) => ("Tower exit", CueKind.Exit, new FieldPoint(-1079, -1864, 3968)),
            312 when IsLineActive(0) => ("Lift down", CueKind.Object, new FieldPoint(915, -2043, 11038)),
            315 when IsLineActive(1) => ("Stairway", CueKind.Object, new FieldPoint(-562, -1520, 518)),
            320 when IsLineActive(0) => ("Painting", CueKind.Object, new FieldPoint(-70, -49, 0)),
            326 when IsLineActive(0) => ("Mountain path", CueKind.Exit, new FieldPoint(1194, -1075, 561)),
            327 when IsLineActive(1) => ("Path to the tower", CueKind.Exit, new FieldPoint(-2289, 4337, 231)),
            328 when IsLineActive(0) => ("Upper stairway", CueKind.Exit, new FieldPoint(-1094, 3945, 1179)),
            332 when IsLineActive(0) => ("Bridge", CueKind.Exit, new FieldPoint(-1391, 854, 0)),
            333 when IsLineActive(1) => ("Town street", CueKind.Exit, new FieldPoint(-953, -3703, 0)),
            336 when IsLineActive(0) => ("Private room door", CueKind.Object, new FieldPoint(866, 370, 0)),
            354 when IsLineActive(0) => ("Ladder up", CueKind.Object, new FieldPoint(-204, 2579, 138)),
            387 when IsLineActive(0) => ("Detonator", CueKind.Object, new FieldPoint(-517, 728, 147)),
            391 or 392 when memory.Byte(PandoraPassageFlags, out byte wall) && (wall & 128) != 0 =>
                ("Opening in the wall", CueKind.Object, new FieldPoint(-6426, -2552, 218)),
            396 or 397 when player.Z < 150 && memory.Byte(PandoraPassageFlags, out byte pipe) && (pipe & 2) != 0 =>
                ("Pipe opening", CueKind.Object, new FieldPoint(1300, -480, 130)),
            511 when player.Z >= 300 => ("Cliff ledge", CueKind.Object, new FieldPoint(-359, 722, 343)),
            665 when IsLineActive(0) => ("Shop door", CueKind.Object, new FieldPoint(3429, -718, 368)),
            717 when IsLineActive(0) && memory.Word(StoryProgress, out ushort clubStory) && clubStory == 0xE0 =>
                ("Piano", CueKind.Object, new FieldPoint(-197, -354.5, 11)),
            733 when IsLineActive(1) => ("Ladder", CueKind.Object, new FieldPoint(-1325, 652, 58)),
            734 when IsLineActive(0) => ("Ladder", CueKind.Object, new FieldPoint(-371, 532, 0)),
            752 when player.Z < -900 && IsLineActive(0) => ("Escalator up", CueKind.Exit, new FieldPoint(-395, 608, -1008)),
            752 when player.Z > 300 && IsLineActive(1) => ("Escalator down", CueKind.Exit, new FieldPoint(429, -1669, 405)),
            789 when IsLineActive(0) => ("Water lever", CueKind.Object, new FieldPoint(455, 108, 0)),
            790 when IsLineActive(0) => ("Gear wheel", CueKind.Object, new FieldPoint(-256, -170, 0)),
            911 when IsLineActive(0) => ("Upstairs window", CueKind.Object, new FieldPoint(-34, 395, 0)),
            919 when IsLineActive(1) => ("Pet Shop", CueKind.Object, new FieldPoint(-949, 1157, 5)),
            922 when IsLineActive(1) => ("Timber Shop", CueKind.Object, new FieldPoint(-917, -331, 0)),
            924 when IsLineActive(0) => ("Train boarding", CueKind.Exit, new FieldPoint(987, -3193, 224)),
            _ => default
        };
        if (label != null)
        {
            FieldPoint visible = field switch
            {
                240 or 241 => new FieldPoint(-858, 230, 0),
                320 => new FieldPoint(45, -41, 0),
                396 or 397 => new FieldPoint(740, -480, 340),
                665 => new FieldPoint(3379, -758, 379),
                790 => new FieldPoint(-256, -129, 0),
                919 => new FieldPoint(-915.5, 1197, 5),
                _ => point
            };
            AddReachable(400, label, kind, point, kind == CueKind.Exit ? 6 : 18, visible);
        }

        if (field == 123 && IsLineActive(0))
        {
            var harbour = new FieldPoint(676, 335, 200);
            AddReachable(403, "Balamb Harbour", CueKind.Exit, harbour, 6, harbour);
        }

        if (field is 165 or 167 && player.Y is > -5740 and < -3740 && Math.Abs(player.X) < 520)
        {
            FieldPoint foot = GardenHallStairFoot(player);
            if (currentMesh.TryLocate(foot, locks, reachable, out MeshLocation down))
                targets.Add(new FieldTarget(410, "Stairs down to the Garden Hall", CueKind.Object, down, 24,
                    waypoints: GardenHallStairWaypoints(player, throughHall: false)));
        }

        if (field == 127 && actorCount > 5 && !targets.Exists(target => target.Id == 105))
        {
            int clerk = 5 * ActorSize;
            if (ModelShown(clerk) && Short(actors, clerk + 0x218) == 10 && actors[clerk + 0x24B] == 0)
                AddReachable(105, "Gift Shop Employee", CueKind.Person, new FieldPoint(338, -904, -220), 60,
                    ActorPosition(clerk));
        }

        if (field == 154 && actorCount > 4)
        {
            AddCounter(401, "Left cafeteria lady", true, new FieldPoint(251, -1067, 0));
            AddCounter(402, "Right cafeteria lady", false, new FieldPoint(681, -847, 0));
        }

        if (field == 156)
        {
            // The visible students share a separate interaction at the edge of the table.
            bool tableCanBeChallenged = false;
            FieldPoint? groupie = null;
            for (int index = 0; index < actorCount; index++)
            {
                int offset = index * ActorSize;
                short model = Short(actors, offset + 0x218);
                ushort entity = Word(actors, offset + 0x178);
                if ((model, entity) == (17, 105) && actors[offset + 0x24B] == 0 &&
                    ActorPosition(offset).Distance(new FieldPoint(2322, 1195, 87)) < 16)
                    tableCanBeChallenged = true;
                if ((model, entity) == (18, 109) && ModelShown(offset))
                    groupie = ActorPosition(offset);
            }

            if (tableCanBeChallenged && groupie is FieldPoint visibleGroupie)
                AddReachable(401, "Trepe Groupie's table. Face the table and press Card", CueKind.Person,
                    new FieldPoint(2237, 1160, 87), 20, visibleGroupie);
        }

        if (field == 265)
            AddActorApproach(1, 1, "Zell", new FieldPoint(-337, -380, 0), new FieldPoint(-219, -368, 0));
        if (field == 318 && IsLineActive(0))
            AddActorApproach(3, 6, "Receptionist", new FieldPoint(-729, -364, 0), new FieldPoint(-446, -324, 0));
        if (field == 319 && IsLineActive(1))
            AddActorApproach(3, 6, "Magazine", new FieldPoint(389, -147, 0), new FieldPoint(357, -189, 0), CueKind.Object);
        if (field == 320)
        {
            AddActorApproach(3, 6, "Boy", new FieldPoint(240, -140, 0), new FieldPoint(100, -179, 0));
            AddActorApproach(3, 6, "Boy", new FieldPoint(483, 68, 0), new FieldPoint(488, -30, 0));
        }
        if (field == 331 && IsLineActive(0))
            AddActorApproach(4, 7, "Dollet Soldier", new FieldPoint(-900, -20, 0), new FieldPoint(-703, -548, 0));
        if (field == 336 && IsLineActive(1))
            AddActorApproach(5, 8, "Magazine", new FieldPoint(21, -842, 0), new FieldPoint(92, -884, 0), CueKind.Object);
        if (field == 341)
            AddActorApproach(3, 9, "Boy", new FieldPoint(289, -272, 0), new FieldPoint(105, -321, 0));
        if (field == 337)
        {
            AddActorApproach(3, 6, "Pub Owner", new FieldPoint(20, 118, 36), new FieldPoint(89, -256, 35));
            AddActorApproach(6, 7, "Magazine stack by the door", new FieldPoint(-164, -356, 12),
                new FieldPoint(-79, -322, 35), CueKind.Object);
        }

        if (field == 381)
        {
            if (IsLineActive(0))
                AddActorApproach(4, 3, "Middle hatch lever", new FieldPoint(-103, -328, 46),
                    new FieldPoint(108, -331, 13), CueKind.Object);
            if (IsLineActive(1))
                AddActorApproach(3, 3, "Left hatch lever", new FieldPoint(-840, -310, 42),
                    new FieldPoint(-594, -331, 32), CueKind.Object);
            if (IsLineActive(2))
                AddActorApproach(5, 3, "Right hatch lever", new FieldPoint(630, -310, -14),
                    new FieldPoint(853, -331, -56), CueKind.Object);
        }
        if (field is 382 or 383)
        {
            // Use the open doorway to describe each alcove and the connected floor for the beacon.
            if (memory.Byte(LagunaExcavationFlags, out byte leftDoor) && (leftDoor & 16) != 0)
                AddReachable(432, "Left alcove", CueKind.Object, new FieldPoint(-785, 734, 116), 18,
                    new FieldPoint(-863, 218, 116));
            if (memory.Byte(PandoraRightDoorFlags, out byte rightDoor) && (rightDoor & 16) != 0)
                AddReachable(433, "Right alcove", CueKind.Object, new FieldPoint(520, 625, 119), 18,
                    new FieldPoint(641, 256, 119));
        }
        if (field == 390)
            AddActorApproach(3, 3, "Boulder", new FieldPoint(62, -1788, -95), new FieldPoint(-64, -1460, -53),
                CueKind.Object);

        if (field == 679)
        {
            for (int i = 0; i < GardenTurnstiles.Length; i++)
            {
                if (!IsLineActive((uint)i)) continue;
                var (name, turnstile) = GardenTurnstiles[i];
                double offset = player.Y < turnstile.Y ? -24 : 24;
                var approach = new FieldPoint(turnstile.X, turnstile.Y + offset, turnstile.Z);
                AddReachable(420 + i, name, CueKind.Object, approach, 18, turnstile);
            }
        }

        if (field == 702)
            AddActorApproach(6, 5, "Quistis", new FieldPoint(-204, 517, 0), new FieldPoint(-200, 576, 0));

        if (field == 866 && memory.Word(StoryProgress, out ushort lockerStory) && lockerStory == 2538 &&
            !targets.Exists(target => target.Label == "Spacesuit cabinets"))
            AddActorApproach(3, 9, "Spacesuit cabinets", new FieldPoint(-114, 949, 0),
                new FieldPoint(-168, 498, 0), CueKind.Object);

        if (field == 871 && memory.Word(StoryProgress, out ushort podStory) && podStory == 2560)
            AddActorApproach(3, 5, "Ellone", new FieldPoint(117, 459, 29), new FieldPoint(142, 270, 0));

        if (field == 648)
        {
            if (IsLineActive(3))
                AddActorApproach(3, 5, "Save point", new FieldPoint(316, -350, 0), new FieldPoint(321, -307, 0), CueKind.Object);
            if (IsLineActive(2) && memory.Word(StoryProgress, out ushort dreamStory) && dreamStory == 395 &&
                memory.Byte(WinhillPatrolProgress, out byte patrol) && patrol == 26)
                AddReachable(418, "Bed", CueKind.Object, new FieldPoint(273, -215, 0), 24, new FieldPoint(240, -225, 0));
        }

        if (field == 722)
            AddActorApproach(3, 3, "Rinoa", new FieldPoint(-312, -106, 0), new FieldPoint(-411, -16, 0));

        if (field == 746 && actorCount > 3 && memory.Word(StoryProgress, out ushort hallwayStory) &&
            hallwayStory is >= 385 and <= 387 && memory.Byte(DelingStudyFlags, out byte residenceFlags) &&
            (residenceFlags & 2) == 0)
        {
            // The floor hatch uses an invisible actor to receive Confirm.
            int hatch = 3 * ActorSize;
            FieldPoint location = new FieldPoint(466, -14712, 2144);
            if (Word(actors, hatch + 0x178) == 30 && Short(actors, hatch + 0x218) == 6 &&
                (actors[hatch + 0x160] & 8) != 0 && actors[hatch + 0x24B] == 0 &&
                ActorPosition(hatch).Distance(location) < 24)
                AddReachable(416, "Floor hatch", CueKind.Object, new FieldPoint(402, -14772, 2141), 24, location);
        }

        if (field is >= 763 and <= 766 && memory.Word(StoryProgress, out ushort sewerStory) &&
            memory.Byte(DelingSewerState, out byte sewerSection))
        {
            for (int index = 0; index < SewerGrates.Length; index++)
            {
                var grate = SewerGrates[index];
                if (grate.Field != field || grate.Story != sewerStory || grate.Section != sewerSection ||
                    !TryReadSewerGrate(memory, grate, out bool open) || open) continue;

                for (int slot = 0; slot < actorCount; slot++)
                {
                    int offset = slot * ActorSize;
                    if (Word(actors, offset + 0x178) != grate.Actor || Short(actors, offset + 0x218) != 5 ||
                        (actors[offset + 0x160] & 8) == 0 || actors[offset + 0x24B] != 0 ||
                        ActorPosition(offset).Distance(grate.Location) > 24) continue;
                    AddReachable(650 + index, "Grated door", CueKind.Object, grate.Approach, 24, grate.Location);
                    break;
                }
            }

            if (sewerStory == 388 && memory.Byte(DelingLadderFlags, out byte ladders))
            {
                if (field == 763 && sewerSection == 16 && (ladders & 2) == 0)
                    AddActorApproach(3, 8, "Folded ladder", new(-317, -498, 63), new(-287, -410, 63), CueKind.Object);
                if (field == 764 && sewerSection == 0 && (ladders & 1) == 0)
                    AddActorApproach(3, 7, "Folded ladder", new(844, 699, 58), new(745, 674, 58), CueKind.Object);
            }
        }

        if (field == 767 && memory.Word(StoryProgress, out ushort residenceStory) && residenceStory == 377)
            AddActorApproach(1, 7, "Edea", new FieldPoint(-10, -60, 0), new FieldPoint(-26, 159, 0));

        if (field == 788 && IsLineActive(0) && actorCount > 6 && ModelShown(6 * ActorSize))
            AddReachable(425, "Statue", CueKind.Object, new FieldPoint(0, 250, 0), 12, ActorPosition(6 * ActorSize));
        if (field == 791 && IsLineActive(0) && actorCount > 6 && ModelShown(6 * ActorSize))
            AddReachable(425, "Central platform", CueKind.Object, new FieldPoint(0, -1135, 40), 12, ActorPosition(6 * ActorSize));

        if (field == 805 && memory.Word(StoryProgress, out ushort controlRoomStory) && controlRoomStory == 434)
        {
            // The button is drawn on the control panel while a separate actor handles Confirm.
            AddReachable(440, "Red button", CueKind.Object, new FieldPoint(0, 347, 0), 24,
                new FieldPoint(0, 422, 0));
        }

        if (field == 734 && IsLineActive(2))
        {
            var doorway = new FieldPoint(-548, 67, 0);
            AddReachable(406, "Gatehouse door", CueKind.Exit, doorway, 6, doorway);
        }

        if (field == 735 && !IsLineActive(0) &&
            memory.Word(StoryProgress, out ushort gateStory) && gateStory == 388)
        {
            var controls = new FieldPoint(-1121, -1024, 4796);
            AddReachable(417, "Gate controls", CueKind.Object, controls, 24, controls);
        }

        if (field == 736)
            AddActorApproach(0, 7, "Receptionist", new FieldPoint(-27, 967, 0), new FieldPoint(-52, 688, 0));
        if (field == 892 && IsLineActive(1) && memory.Word(FieldSequenceProgress, out ushort trainStage) && trainStage == 154 &&
            !targets.Exists(target => target.Label == "Second car"))
        {
            var stairs = new FieldPoint(262, -395, 0);
            AddReachable(408, "Stairs", CueKind.Object, stairs, 26, stairs);
        }
        if (field == 893)
        {
            var aisle = new FieldPoint(-126, -373, 0);
            if (memory.Word(FieldSequenceProgress, out ushort briefingStage) && briefingStage == 170)
                AddActorApproach(2, 1, "Rinoa", new FieldPoint(-138, -487, 0), aisle);
            if (!targets.Exists(target => target.Kind == CueKind.Exit || target.Location.Position.Distance(aisle) < 26))
                AddReachable(407, "Aisle beside the table", CueKind.Object, aisle, 35, aisle);
        }
        if (field == 895 && memory.Word(FieldSequenceProgress, out ushort owls) && owls < 102)
        {
            if (IsLineActive(0))
                AddActorApproach(1, 1, "Woman on the bed", new FieldPoint(138, 132, 0), new FieldPoint(545, 134, 0));
            else
                AddActorApproach(1, 1, "Woman", new FieldPoint(-287, -321, 0), new FieldPoint(-193, -348, 0));
        }
        if (field == 895 && IsLineActive(1))
            AddActorApproach(4, 6, "Magazine", new FieldPoint(-265, 402, 0), new FieldPoint(-300, 447, 0), CueKind.Object);

        if (field == 900 && IsLineActive(0))
            AddActorApproach(3, 9, "Receptionist", new FieldPoint(-732, -694, 0), new FieldPoint(-306, -856, 0));
        if (field == 901 && IsLineActive(1))
            AddActorApproach(4, 11, "Magazine on the table", new FieldPoint(535, -583, 0),
                new FieldPoint(585, -587, 0), CueKind.Object);

        if (field == 908)
            AddActorApproach(5, 7, "Magazine stack beside the reception counter", new FieldPoint(1002, -589, 0),
                new FieldPoint(924, -630, 0), CueKind.Object);

        if (field == 909)
        {
            if (IsLineActive(0))
                AddActorApproach(4, 7, "Old man", new FieldPoint(256, -545, 107), new FieldPoint(112, -539, 0));
            if (IsLineActive(1))
                AddReachable(409, "Cupboard", CueKind.Object, new FieldPoint(7, -156, 0), 24, new FieldPoint(0, -95, 0));
            if (IsLineActive(2))
                AddReachable(410, "Faucet", CueKind.Object, new FieldPoint(-223, -580, 0), 30, new FieldPoint(-293, -582, 0));
        }

        if (field == 926 && IsLineActive(0))
        {
            var crossing = new FieldPoint(1520, -970, 2555);
            var stairway = new FieldPoint(1832, -324, 2324);
            AddReachable(411, "Stairs to the outdoor TV", CueKind.Object, crossing, 22,
                view.Contains(crossing) ? crossing : stairway);
        }

        if (field == 821 && actorCount > 3)
        {
            int van = 3 * ActorSize;
            if (ModelShown(van) && Short(actors, van + 0x218) == 4 && actors[van + 0x24B] == 0)
                AddReachable(405, "Van", CueKind.Object, new FieldPoint(2, -337, -32), 42, ActorPosition(van), 3);
        }

        void AddCounter(int id, string name, bool left, FieldPoint approach)
        {
            var (worker, interaction) = CounterActors(actors, actorCount, left);
            if (worker < 0 || interaction < 0 || ActorPosition(interaction * ActorSize).Distance(approach) >= 120)
                return;
            AddReachable(id, name, CueKind.Person, approach, 25, ActorPosition(worker * ActorSize), interaction);
        }

        void AddActorApproach(int index, short model, string name, FieldPoint expected, FieldPoint approach,
            CueKind kind = CueKind.Person)
        {
            if (index >= actorCount) return;
            int offset = index * ActorSize;
            FieldPoint actor = ActorPosition(offset);
            if (Short(actors, offset + 0x218) != model || !ModelShown(offset) || actors[offset + 0x24B] != 0 ||
                actor.Distance(expected) > 24 ||
                !currentMesh.TryLocate(approach, locks, reachable, out MeshLocation onMesh)) return;

            int id = 100 + index;
            targets.RemoveAll(target => target.Id == id);
            targets.Add(new FieldTarget(id, name, kind, onMesh, 30));
        }

        if (field == GalleryBalcony)
        {
            var overlook = new FieldPoint(-60, -1420, 960);
            string overlookLabel = GalleryClockInView(view) ? "Balcony overlook. " + GalleryClockDescription.TrimEnd('.') : "Balcony overlook";
            AddReachable(473, overlookLabel, CueKind.Object, overlook, 32, overlook);
        }

        if (field == 590 && player.Z > 250)
        {
            // The waterway director locks both faces of the lower stair when it draws the flooded water.
            bool leftBlocked = (locks[54 / 8] & (1 << (54 % 8))) != 0;
            bool rightBlocked = (locks[98 / 8] & (1 << (98 % 8))) != 0;
            if (leftBlocked == rightBlocked)
            {
                var stairTop = new FieldPoint(336, -390, 307);
                var lowerLanding = new FieldPoint(360, 215, 0);
                AddReachable(400, leftBlocked ? "Flooded stairs" : "Stairs down into the waterway",
                    CueKind.Object, stairTop, 22, lowerLanding);
            }
        }

        if (field == 945 && memory.Byte(ShumiStoneRequest, out byte request) && request == 16 &&
            memory.Byte(ShumiStoneCarried, out byte carried) && carried != 8)
        {
            var shadows = new FieldPoint(674, -1484, 0);
            AddReachable(471, "Overlapping shadows beside the stairs", CueKind.Object, shadows, 18, shadows);
        }

        void AddReachable(int id, string name, CueKind targetKind, FieldPoint location, double distance,
            FieldPoint visible, int interaction = -1)
        {
            if (!currentMesh.TryLocate(location, locks, reachable, out MeshLocation onMesh)) return;
            var target = new FieldTarget(id, name, targetKind, onMesh, distance) { CuePoint = visible };
            if (id == 400 && targetKind == CueKind.Exit)
                target.Script = field switch { 137 => 97, 170 => 147, 172 => 91, 175 => 101, 224 => 70, _ => -1 };
            if (interaction >= 0) target.InteractionActor = interaction;
            targets.Add(target);
        }
    }

    // The complete clock face is painted into the upper gallery's base layer.
    private static bool GalleryClockInView(FieldCamera view) => view.ContainsBackgroundBox(-150, 60, 40, 160);

    // The boarding trigger disables itself on contact. The movie runs
    // before the field ID changes, so a missing target alone is ambiguous.
    private bool CrossedEscortLine(ushort field) =>
        memory.Byte(LineCount, out byte count) && count == 1 && memory.Dword(LineArray, out uint lines) &&
        lines != 0 && memory.Word(lines + 0x178, out ushort script) && script == (field == 902 ? 99 : 83) &&
        memory.Byte(lines + 0x194, out byte active) && active == 0 &&
        memory.Byte(StoryProgress + (1044 - 256), out byte aboard) && aboard == (field == 902 ? 4 : 2);

    private bool IsLineActive(uint index) =>
        memory.Byte(LineCount, out byte count) && index < count && memory.Dword(LineArray, out uint lines) &&
        lines != 0 && memory.Byte(lines + index * LineSize + 0x194, out byte active) && active == 1;

    private void AddExits(ushort field, int actorCount, MeshLocation player, byte[] locks, ISet<int> reachable,
        List<FieldObstacle> obstacles, List<FieldTarget> targets, int stage)
    {
        for (int index = 0; index < 12; index++)
        {
            int offset = 100 + 32 * index;
            ushort destination = Word(inf, offset + 18);
            if (destination >= 0x7FFF || Word(inf, offset + 16) == 0xFFFF ||
                field == 358 && destination == 273 && IsLineActive(0)) continue;
            if (field == 534 && destination == 533 &&
                memory.Word(StoryProgress, out ushort palaceStory) && palaceStory is >= 1900 and < 2000) continue;
            if (MissileBaseDoorLocked(field, destination, locks)) continue;
            if ((field, destination) == (303, 300) &&
                (!memory.Byte(ResearchCenterSteamRoom, out byte steamRoom) || steamRoom is not (16 or 32))) continue;
            if ((field, destination) == (306, 294) &&
                (!memory.Byte(ResearchCenterExcavationDoor, out byte excavationDoor) || excavationDoor < 2)) continue;
            // The closed transit tube on this road stops the party before the upper gate.
            if ((field, index, destination) == (424, 2, 453) && IsLineActive(0)) continue;
            if (field is 598 or 969 && destination is >= 40 and <= 43 && !PortalShown(field, destination, actorCount)) continue;
            // The roof exit runs across the end of the walkable passage.
            if (field == 815 && destination == 808 && index == 0) continue;
            FieldPoint a = Position(inf, offset), b = Position(inf, offset + 6);
            if (field == 720 && destination == 752)
            {
                // The out lane is on this side of the platform's turnstiles.
                a = new FieldPoint(-308, -1286, 0);
                b = new FieldPoint(-251, -1286, 0);
            }
            // The upper skeleton path is visible up to the right edge, just before its native exit line.
            FieldPoint? visibleApproach = (field, index, destination) == (512, 1, 513)
                ? new FieldPoint(2410, 3788, 1385) : null;
            // The examiners stand across this path until the trial begins.
            if (field == 129 && destination == 131 && stage < 21) continue;
            if (!TryExitApproach(a, b, player, locks, reachable, out var approach)) continue;

            // These boundaries have several adjoining native lines for one exit.
            int shared = (field, destination) switch
            {
                (355, 384) or (712, 6) => 302,
                (712, 677) or (743, 728) => 300,
                (728, 743) or (761, 743) => 302,
                (743, 761) => 303,
                (743, 742) or (761, 760) => 307,
                (879, 890) or (884, 886) or (886, 884) or (887, 886) or (888, 885) or (889, 888) => 300,
                (888, 889) => 302,
                (886, 887) => 303,
                (513, 511) when index < 2 => 300,
                (517, 520) or (520, 517) or (514, 517) => 300,
                (517, 514) or (514, 518) => 302,
                (517, 511) => 304,
                (518, 519) => 301,
                (518, 514) => 303,
                (570, 569) when index <= 4 => 300,
                (864, 866) => 301,
                (465, 462) => 305,
                (441, 450) => 302,
                (450, 441) => 300,
                _ => -1
            };
            int previous = shared == -1 ? -1 : targets.FindIndex(target => target.Id == shared);
            if (previous >= 0 && player.Position.Distance(approach.Position) >=
                player.Position.Distance(targets[previous].Location.Position)) continue;

            string label = GatewayName(field, destination, index) ?? "Exit";
            FieldPoint[] waypoints = null;
            // Follow the catwalk behind the guard before turning into the launcher doorway.
            if (field == 781 && destination == 777 && player.Position.X < 55 && player.Position.Y < 10 &&
                obstacles.Exists(guard => guard.Position.Distance(new FieldPoint(-75, -147, 0)) < 40))
            {
                var farSide = new FieldPoint(120, -277, 0);
                var behindGuard = new FieldPoint(-131, -282, 0);
                waypoints = player.Position.Y switch
                {
                    > -165 => new[] { new FieldPoint(-215, -180, 0), behindGuard, farSide },
                    > -259 => new[] { behindGuard, farSide },
                    _ => new[] { farSide }
                };
            }
            else if (field == 769 && destination == 770 && player.Position.X < -370 &&
                player.Position.Y is > -245 and < 105 &&
                obstacles.Exists(companion => companion.Position.PlanarDistance(new FieldPoint(-313, 23, 0)) < 32))
            {
                // After the party gathers at the left console, back out along the wall.
                waypoints = new[] { new FieldPoint(-420, -254, 0), new FieldPoint(-167, -333, 0), new FieldPoint(130, -333, 0) };
            }
            else if ((field, destination) == (873, 874) && player.Position.Y is > -100 and < 460 &&
                memory.Word(StoryProgress, out ushort lunarStory) && lunarStory == 2528 &&
                obstacles.Exists(staff => staff.Position.PlanarDistance(new FieldPoint(201, 348, 0)) < 16))
            {
                // Back away from the wall, then pass the fallen crew member on the open side.
                var passage = new FieldPoint(34, 508, 0);
                var across = new FieldPoint(34, 197, 0);
                waypoints = (player.Position.X, player.Position.Y) switch
                {
                    (<= 65, _) => new[] { passage },
                    (_, <= 210) => new[] { across, passage },
                    _ => new[] { new FieldPoint(player.Position.X, 197, 0), across, passage }
                };
            }
            else if (field == 125 && destination is 102 or 108)
                waypoints = BalambHotelStreetWaypoints(player.Position, obstacles, towardHarbor: false);
            // These descents occupy line indices 2 and 1 in their respective fields.
            else if (((field, destination) == (303, 302) && IsLineActive(2)) ||
                ((field, destination) == (304, 303) && IsLineActive(1)))
                waypoints = DeepSeaReturnWaypoints(field, player.Position);
            else if (field is 165 or 167 && approach.Position.Z <= 600)
                waypoints = GardenHallStairWaypoints(player.Position, throughHall: true);
            else if ((field, destination) == (717, 736))
                waypoints = HotelBarTurn(player.Position);
            var exit = new FieldTarget(shared == -1 ? 300 + index : shared, label, CueKind.Exit, approach, 6,
                waypoints: waypoints, gateA: a, gateB: b) { Destination = destination, CuePoint = visibleApproach };
            if (previous >= 0) targets[previous] = exit;
            else targets.Add(exit);
        }
    }

    private static readonly FieldPoint[] DeepSeaLevelThreeReturn =
    {
        new(755, -235, 0), new(1040, -230, 0), new(1390, -205, 0), new(1690, -150, 0), new(1990, -95, 0)
    };
    private static readonly FieldPoint[] DeepSeaLevelFourReturn =
    {
        new(835, -110, 0), new(935, -104, 0), new(1040, -100, 0), new(1150, -108, 0),
        new(1280, -115, 0), new(1450, -145, 0), new(1740, -130, 0), new(2020, -105, 0)
    };

    // Leaving Laguna's table on a diagonal catches the corner at (513, -1098).
    // Clear it on the aisle side before turning toward the lobby stairs.
    internal static FieldPoint[] HotelBarTurn(FieldPoint player) =>
        player.X >= 412 && player.Y < -910 && player.Z < 60
            ? new[] { new FieldPoint(513, -850, 0) } : null;

    private static FieldPoint[] DeepSeaReturnWaypoints(int field, FieldPoint player)
    {
        FieldPoint[] corridor = field == 303 ? DeepSeaLevelThreeReturn : DeepSeaLevelFourReturn;
        FieldPoint turn = corridor[0];
        if (player.Z >= 90 || player.X <= turn.X - 160 || player.X >= corridor[^1].X - 24 || player.Y > -42)
            return null;

        // Approach the corridor from the west, then stay clear of the descent line and the steam-room branch.
        double descentWestEdge = field == 303 ? 930 : 888;
        if (player.X < descentWestEdge && player.Y < turn.Y - 16)
            return corridor;
        if (player.Y < turn.Y - 140) return null;
        return corridor.Where(point => point.X > player.X + 20).ToArray();
    }

    private static FieldPoint GardenHallStairFoot(FieldPoint player) =>
        player.X < -10 ? new FieldPoint(-340, -5650, 567) : new FieldPoint(350, -5650, 567);

    private static FieldPoint[] GardenHallStairWaypoints(FieldPoint player, bool throughHall)
    {
        // The elevator drops the party on a narrow landing behind its entrance line.
        // Descend the stairs on that side of the line before crossing the hall.
        if (player.Y is >= -3740 or <= -5540 || player.Z <= 600 || Math.Abs(player.X) >= 520) return null;
        bool left = player.X < -10;
        var upper = new FieldPoint(left ? -290 : 290, -3960, 1323);
        var middle = left ? new FieldPoint(-330, -5190, 760) : new FieldPoint(330, -5177, 766);
        var waypoints = new List<FieldPoint>(3);
        if (player.Y > -3920) waypoints.Add(upper);
        if (player.Y > -5140) waypoints.Add(middle);
        if (throughHall) waypoints.Add(GardenHallStairFoot(player));
        return waypoints.Count > 0 ? waypoints.ToArray() : null;
    }

    private static FieldPoint[] BalambHotelStreetWaypoints(FieldPoint player, List<FieldObstacle> obstacles, bool towardHarbor)
    {
        // The movement probe reaches past Squall's feet. Leave room for the hotel owner on the seaward side.
        if (!obstacles.Exists(owner => owner.Position.Distance(new FieldPoint(522, -414, 281)) < 24)) return null;
        var westSide = new FieldPoint(280, -582, 314);
        var belowOwner = new FieldPoint(505, -664, 294);
        var eastSide = new FieldPoint(710, -654, 274);
        if (towardHarbor)
        {
            if (player.X < 225 || (player.X < 365 && player.Y > -528))
                return new[] { westSide, belowOwner, eastSide };
            if (player.X < 455 && player.Y > -595)
                return new[] { new FieldPoint(400, -664, 304), belowOwner, eastSide };
            if (player.X < 455) return new[] { belowOwner, eastSide };
            return player.X < 665 ? new[] { eastSide } : null;
        }
        if (player.X > 555 && player.Y > -595) return new[] { eastSide, belowOwner, westSide };
        if (player.X > 550) return new[] { belowOwner, westSide };
        return player.X > 350 ? new[] { westSide } : null;
    }

    private bool PortalShown(ushort field, ushort destination, int actorCount)
    {
        int entity = destination switch { 40 => 118, 41 => 98, 42 => 78, _ => 138 };
        if (field == 969) entity += 12;
        for (int index = 0; index < actorCount; index++)
        {
            int offset = index * ActorSize;
            if (Word(actors, offset + 0x178) == entity && Short(actors, offset + 0x218) == 6 && ModelShown(offset))
                return true;
        }
        return false;
    }

    internal static bool MissileBaseDoorLocked(ushort field, ushort destination, byte[] locks) =>
        (field, destination) switch
        {
            (770, 778) => Walkmesh.Locked(locks, 41),
            (778, 770) => Walkmesh.Locked(locks, 21),
            (778, 779) => Walkmesh.Locked(locks, 26),
            (779, 771) => Walkmesh.Locked(locks, 45),
            (781, 769) => Walkmesh.Locked(locks, 104) || Walkmesh.Locked(locks, 106),
            _ => false
        };

    private void AddScriptedLines(ushort field, int actorCount, MeshLocation player, byte[] locks,
        ISet<int> reachable, List<FieldObstacle> obstacles, List<FieldTarget> targets, int stage)
    {
        if (!memory.Byte(LineCount, out byte count) || count == 0 || count > 64 ||
            !memory.Dword(LineArray, out uint lines) || lines == 0 ||
            !memory.Dword(FieldScriptEntries, out uint entries) || !memory.Dword(FieldScriptInstructions, out uint code) ||
            entries < 0x00400000 || code <= entries || code - entries > 0x10000) return;

        ushort story = 0;
        byte sewerState = byte.MaxValue;
        bool glassAvailable = false;
        bool launcherMoved = false;
        if (field is >= 721 and <= 767)
        {
            memory.Word(StoryProgress, out story);
            if (field is >= 762 and <= 766 && memory.Byte(DelingSewerState, out byte state)) sewerState = state;
            glassAvailable = field == 721 && memory.Byte(DelingStudyFlags, out byte study) && (study & 1) == 0;
        }
        else if (field == 777)
        {
            memory.Word(StoryProgress, out story);
            launcherMoved = memory.Byte(MissileBaseFlags, out byte missileFlags) && (missileFlags & 32) != 0;
        }
        else if (field == 795 && !memory.Word(StoryProgress, out story)) return;
        int vaultLids = field == TreasureVault && TryReadTreasureLids(memory, out int lids) ? lids : -1;
        bool pandoraApproach = field is 402 or 404 or 408 or 414 or 431 &&
            memory.Word(PandoraPhase, out ushort phase) && phase == 19;

        for (uint index = 0; index < count; index++)
        {
            uint line = lines + index * LineSize;
            if (!memory.Read(line + 0x178, lineState, lineState.Length) || lineState[0x1c] != 1) continue;

            ushort entity = Word(lineState, 0);
            if (field == 781 && entity == 164 && targets.Exists(target => target.Id == 301)) continue;
            if (field == 127 && entity == 85 && targets.Exists(target => target.Id == 301)) continue;
            if (field is >= 764 and <= 766 && SewerGrates.Any(grate =>
                grate.Field == field && grate.Story == story && grate.Section == sewerState &&
                grate.BlockedLine == entity && (!TryReadSewerGrate(memory, grate, out bool open) || !open))) continue;
            if (field == 764 && story == 388 && sewerState == 0 && entity == 92 &&
                (!memory.Byte(DelingLadderFlags, out byte ladders) || (ladders & 1) == 0)) continue;
            if (field == 795 && entity == 105 && story is >= 436 and < 438) continue;
            var (label, kind) = DelingLine(field, entity, story, sewerState, glassAvailable);
            if (label == null)
                (label, kind) = GardenLine(field, entity);
            // Walking across these active lines starts the scene. They are not
            // ordinary exits and should never add an ambient doorway sound.
            // These lines have a fixed, reachable landmark for the same trigger.
            // Keep its ID even as the nearest point along the line slides.
            if ((field, entity) is (137, 97) or (170, 147) or (172, 91) or (175, 101) or (224, 70) &&
                targets.Exists(t => t.Id == 400 && t.Kind == CueKind.Exit)) continue;
            if (field == 175 && entity is 101 or 109 or 118 && stage is 36 or 135)
                (label, kind) = (stage == 36 ? "Parking lot" : "Garden Hall", CueKind.Exit);
            if (field == 251 && entity == 103 && stage == 145)
                (label, kind) = ("Second-floor hallway", CueKind.Exit);
            if (field == 104 && entity == 81 && stage == 205 &&
                (!memory.Byte(StoryProgress + (643 - 256), out byte boarded) || (boarded & 2) != 0)) continue;
            if (field == 264 && entity == 115 && stage == 205 &&
                (!memory.Word(StoryProgress + (592 - 256), out ushort train) || train >= 6)) continue;
            string crossing = StoryNavigation.SceneCrossing(field, entity, stage);
            if (crossing != null) (label, kind) = (crossing, CueKind.Exit);
            if ((field, entity) is (188, 70 or 78 or 86) or (166, 70 or 78) or (700, 52) or (502, 42) or (499, 135) or
                (602, 81) or (514, 37) or (518, 60) or (544, 91) or (550, 45) or (553, 68) or
                (491, 51) or (505, 54) or (537, 77) or (555, 73) or (687, 27) or (825, 27) or
                (831, 83) or (861, 59) or (862, 114) or
                (871, 52) or (346, 112))
            {
                if (!memory.Word(StoryProgress, out ushort lineStory)) continue;
                (label, kind) = (field, entity, lineStory) switch
                {
                    (188, 70, 856 or 862) => ("Path back from the Quad", CueKind.Exit),
                    (188, 86, 864) => ("Far side of the Quad", CueKind.Exit),
                    (188, 78, 866) => ("Quad edge", CueKind.Exit),
                    (166, 70, 874) => ("Hallway ahead", CueKind.Exit),
                    (166, 78, 876) => ("Walkway to the classroom", CueKind.Exit),
                    (700, 52, 894) => ("Card lock", CueKind.Object),
                    (502, 42, 912) => ("Path inside the house", CueKind.Exit),
                    (499, 135, 1091 or 1092 or 1095) => ("Backyard path", CueKind.Exit),
                    (491, 51, 3220) => ("Path toward the capsule. Walk closer", CueKind.Object),
                    (505, 54, >= 3500 and < 3600) => ("Path toward the front gate. Walk closer", CueKind.Object),
                    (537, 77, >= 3600 and < 3606) => ("Presidential office", CueKind.Exit),
                    (602, 81, 1570) => ("Path to the railway", CueKind.Exit),
                    (514, 37, 1715) => ("Path across the salt flats", CueKind.Exit),
                    (518, 60, 1725) => ("Flickering cliffside. Press Confirm", CueKind.Object),
                    (544, 91, 2120) => ("Launch capsule", CueKind.Exit),
                    (550, 45, 1745) => ("Lift entrance", CueKind.Exit),
                    (553, 68, 1745) => ("Exit from the lift", CueKind.Exit),
                    (555, 73, 1730 or 1740) => ("Console. Press Confirm", CueKind.Object),
                    (687, 27, 895) => ("Auditorium entrance", CueKind.Exit),
                    (825, 27, 3002) => ("Hatch controls. Walk closer", CueKind.Object),
                    (831, 83, 3160) => ("Cabin doorway", CueKind.Exit),
                    (861, 59, 2502 or 2503) => ("Airlock passage", CueKind.Exit),
                    (862, 114, 2514 or 2532) => ("Control room monitor", CueKind.Object),
                    (871, 52, 2556) => ("Escape capsule", CueKind.Exit),
                    (346, 112, 3150) => ("Ragnarok boarding ramp", CueKind.Exit),
                    (346, 112, > 3150) => ("World map", CueKind.Exit),
                    _ => (null, CueKind.Exit)
                };
                if (label == null) continue;
            }
            if ((field, entity) is (470, 72 or 80 or 88) or (473, 171 or 179) or (526, 38 or 46) or (529, 129) or (534, 107))
            {
                if (!memory.Word(StoryProgress, out ushort estharStory) ||
                    !memory.Word(FieldSequenceProgress, out ushort dreamStage)) continue;
                (label, kind) = (field, entity) switch
                {
                    (470, 72) when estharStory == 1750 => ("Passage to the prison floor", CueKind.Exit),
                    (470, 80) when estharStory == 1750 => ("Passage out of the laboratory", CueKind.Exit),
                    (470, 88) when estharStory == 1750 && dreamStage == 1030 &&
                        memory.Byte(OdineConversationActive, out byte conversation) && conversation == 1 =>
                        ("Path beside Dr. Odine", CueKind.Exit),
                    (473, 171) when estharStory == 1750 && dreamStage >= 1020 =>
                        ("Lift to the laboratory", CueKind.Exit),
                    (473, 179) when estharStory == 1750 && dreamStage == 1060 =>
                        ("Across the prison floor", CueKind.Exit),
                    (526, 38 or 46) when estharStory == 1750 &&
                        memory.Byte(EstharLabConsoleState, out byte panel) && panel is >= 1 and <= 3 =>
                        (entity == 38 ? "Lower-right panel. Press Confirm" : "Upper-left panel. Press Confirm",
                            CueKind.Object),
                    (529, 129) when estharStory == 1750 &&
                        memory.Byte(EstharLabConsoleState, out byte console) && console == 2 =>
                        ("Passage at the far end of the laboratory", CueKind.Exit),
                    (534, 107) when estharStory is >= 1900 and < 2000 =>
                        ("Walkway into the palace", CueKind.Exit),
                    _ => (null, CueKind.Exit)
                };
                if (label == null) continue;
            }
            label ??= PandoraLine(field, entity, pandoraApproach);
            if ((field, entity) is (396 or 397, 49 or 57) or (369, 76 or 84 or 92 or 100))
                (label, kind) = (entity is 49 or 92 or 100 ? "Ladder down. Press Confirm" : "Ladder up. Press Confirm",
                    CueKind.Object);
            if ((field, entity) is (431, 292) or (432, 43 or 55 or 63))
                (label, kind) = ("Shopping directory", CueKind.Object);
            if ((field, entity) == (424, 45))
                (label, kind) = ("Closed transit tube", CueKind.Object);
            if ((field, entity) == (866, 52))
                (label, kind) = ("Airlock door", CueKind.Object);
            if ((field, entity) == (830, 46))
            {
                if (!memory.Byte(RagnarokLandingFlags, out byte landing) || (landing & 0x4f) == 0) continue;
                label = (landing & 8) != 0 ? "Lunatic Pandora entrance" : "Boarding ramp";
            }
            if ((field, entity) == (840, 23))
                (label, kind) = ("Door at the end of the corridor. Walk closer", CueKind.Object);
            if ((field, entity) == (841, 55))
            {
                if (!memory.Byte(RagnarokLandingFlags, out byte cabinFlags) || (cabinFlags & 8) != 0) continue;
                label = "Passenger cabin";
            }
            if (label == null && (field is >= 294 and <= 306 || field is 846 or 847 or 848))
                (label, kind) = ResearchCenterLine(field, entity);
            if (label == null && field is >= 277 and <= 286)
                (label, kind) = CentraRuinsLine(field, entity);
            if (label == null && field is >= 557 and <= 595)
                (label, kind) = CastleLine(field, entity);
            if (label == null && field is 598 or 969)
            {
                // The portal warp is on the landing. Each jump uses a separate active line.
                (int destination, bool returning) = (field, entity) switch
                {
                    (598, 82) or (969, 94) => (42, false),
                    (598, 102) or (969, 114) => (41, false),
                    (598, 122) or (969, 134) => (40, false),
                    (598, 142) or (969, 155) => (43, false),
                    (598, 90 or 110 or 130 or 150) or (969, 102 or 122 or 142 or 163) => (0, true),
                    _ => (0, false)
                };
                if (returning)
                    (label, kind) = ("Back to the chain. Press Confirm to jump", CueKind.Exit);
                else if (destination != 0)
                {
                    if (!PortalShown(field, (ushort)destination, actorCount)) continue;
                    (label, kind) = (ExitName(field, (ushort)destination) + ". Press Confirm to jump", CueKind.Exit);
                }
            }
            if (label == null && field is >= 935 and <= 945)
                (label, kind) = ShumiLine(field, entity);
            if (vaultLids >= 0 && entity is 29 or 38 or 47 or 56)
                label += (vaultLids & (1 << ((entity - 29) / 9))) != 0 ? ", open" : ", closed";
            if (label == null && field is >= 769 and <= 782)
            {
                (label, kind) = (field, entity) switch
                {
                    (769, 200) => ("Control room floor", CueKind.Object),
                    (769, 218) => ("Left console", CueKind.Object),
                    (769, 227) => ("Back console", CueKind.Object),
                    (769, 236) => ("Right console", CueKind.Object),
                    (770, 51) => ("Control panel on the left", CueKind.Object),
                    (771, 70) => ("Circuit panel", CueKind.Object),
                    (775, 147 or 156) or (776, 94 or 103) => ("Across the parking lot", CueKind.Exit),
                    (776, 112) => ("Far side of the parking lot", CueKind.Exit),
                    (776, 122 or 132) => ("Middle of the parking lot", CueKind.Exit),
                    (776, 142) => ("Base gate side of the parking lot", CueKind.Exit),
                    (777, 109) => ("Side of the missile launcher", CueKind.Object),
                    (777, 117) when story >= 463 && launcherMoved => ("Passage out of the launcher room", CueKind.Exit),
                    (778, 99) when Walkmesh.Locked(locks, 26) => ("Locked left door", CueKind.Object),
                    (778, 108) when Walkmesh.Locked(locks, 21) => ("Locked right door", CueKind.Object),
                    (778, 117) => ("Left card reader", CueKind.Object),
                    (778, 125) => ("Right card reader", CueKind.Object),
                    (781, 123 or 131) => ("Passage to the launcher room", CueKind.Exit),
                    (781, 139) when targets.All(target => target.Label != "Guard at the control room stairs") =>
                        ("Guard at the control room stairs", CueKind.Person),
                    (781, 156) => ("Missile control terminal", CueKind.Object),
                    (781, 164) => ("Missile launcher room", CueKind.Exit),
                    (782, 117) => ("Missile Base junction, left passage", CueKind.Exit),
                    (782, 125) => ("Missile Base junction, right passage", CueKind.Exit),
                    (782, 133) => ("Missile control terminal", CueKind.Object),
                    _ => (null, CueKind.Exit)
                };
            }
            if ((field, entity) == (807, 39))
                (label, kind) = ("Basement door", CueKind.Object);
            if ((field, entity) == (127, 85))
                (label, kind) = ("Train platform ticket check", CueKind.Object);
            if ((field, entity) == (891, 102))
                (label, kind) = ("Green net. Press Confirm to climb", CueKind.Object);
            label ??= (field, entity) switch
            {
                (121, 133) => "Uphill street",
                (120, 155) or (121, 141) => "Harbor docks",
                (122, 77) => "Harbor docks",
                (123, 141) or (124, 56) => "Harbor approach",
                (125, 93) => "Harbor approach",
                (126, 185) => "Hotel entrance",
                (883, 63 or 71) => "Path across the court",
                (890, 53) => "Basketball court",
                (641, 57) => "Train platform",
                (794, 93) or (795, 105) => "Stairs down",
                (528, 159) => "Laboratory exit",
                (533, 52) => "Palace corridor",
                (378, 57) => "Ramp into Lunatic Pandora",
                (380, 58) => "Walkway through Lunatic Pandora",
                (369, 64) => "Lift to the control room",
                (375, 36) => "Elevator 2 down",
                (569, 60 or 68) => "Bridge outside the castle",
                (596, 66 or 74) => "Castle entrance",
                (597, 37) when memory.Word(StoryProgress, out ushort beachStory) && beachStory == 4000 => "Across the beach",
                (838, 45) => "Cargo bay",
                (866, 60) => "Dock airlock",
                (976, 243) => "Far end of the hall",
                (545, 105) => "World map",
                (795, 113) => "Stairs up",
                (795, 97) or (797, 52) => "Cell door",
                (811, 76) => "Crane room",
                (812, 111) => "Cell door",
                (800, 96) or (965, 36) => "Cell exit",
                (808, 60) => "Bridge walkway",
                _ => null
            };
            // These doors call a scene script before changing fields.
            label ??= (field, index) switch
            {
                (159, 2) => "World map",
                (163, 3) => "Front gate",
                (145, 3) => "Library exit",
                (170, 6) => "Library entrance",
                (170, 7) => "Training Center entrance",
                (230, 0) => "Library",
                (230, 1) => "Garden Hall",
                (174, 3) => "Dormitory corridor",
                (214, 1) or (215 or 217, 0) => "Training Center exit",
                (215 or 217, 1) => "Training Center clearing",
                (218, 0) => "Back path",
                (218, 1) => "Left training path",
                (218, 2) => "Right training path",
                (222, 0) => "Ballroom exit",
                (226, 1) => "Garden Hall",
                (231, 1) => "Dormitory entrance",
                (243, 0 or 1) => "Dormitory exit",
                (245, 1) => "Dormitory exit",
                (263, 0) => "Passenger car",
                (265, 0) => "Train corridor",
                (269 or 271, 0) => "Ladder down",
                (358, 0) => "Cliff path",
                (733, 0) => "Sewer",
                (750, 0 or 1) or (792, 0) => "World map",
                (783 or 784, 0) => "Passage ahead",
                (784, 1) or (785, 0) => "Right passage",
                (784, 2) or (786, 0) => "Left passage",
                (783 or 785 or 786 or 787, 1) or (784, 3) => "Passage back",
                (787, 0) => "Bridge",
                (902 or 903 or 930 or 931 or 932, 0) => "Next train car",
                _ => null
            };
            int nextField = -1;
            // domt1_1 disables ordinary map jumps. Its active ljl line
            // branches to several versions of town in script 93. During
            // the evacuation the far end of the deck leads to Central Square.
            if (DolletChase.BridgeDestination(field, entity, stage) is int square)
            {
                nextField = square;
                (label, kind) = ("Central Square", CueKind.Exit);
            }
            else if (label == null)
            {
                if (!TryReadScriptedExit(field, entries, code, entity, out ushort destination)) continue;
                nextField = destination;
                label = ExitName(field, destination);
            }
            FieldPoint a = Position(lineState, 0x10), b = Position(lineState, 0x16);
            // The marked line can sit beyond the connected walkmesh. Use the adjoining landing.
            FieldPoint? floorApproach = (field, entity) switch
            {
                (127, 85) => new FieldPoint(0, 311, 0),
                (195, 31) => new FieldPoint(289, 561, 51),
                (202, 66) => new FieldPoint(2, -71, -36),
                (206, 31) => new FieldPoint(1782, 131, -1751),
                (232, 209) => new FieldPoint(804, 407, 0),
                (526, 38) => new FieldPoint(620, 175, 0),
                (526, 46) => new FieldPoint(620, 586, 0),
                (625, 165) => new FieldPoint(3885, 4108, 2677),
                (630, 43) => new FieldPoint(3065, 5945, 6194),
                (889, 61) => new FieldPoint(1390, 355, 0),
                (245, 83) => new FieldPoint(30, 496, 0),
                (891, 102) => new FieldPoint(164, -488, 13),
                _ => null
            };
            MeshLocation approach;
            bool storyOnly = crossing != null;
            bool towerDescent = (field, entity) is (303, 52) or (304, 42);
            FieldPoint midpoint = FieldPoint.Between(a, b, 0.5);
            FieldPoint? visibleApproach = null;
            if (towerDescent &&
                currentMesh.TryLocate(midpoint, locks, reachable, out MeshLocation towerLanding, 16))
                approach = towerLanding;
            else if (floorApproach is FieldPoint floor)
            {
                if (!currentMesh.TryLocate(floor, locks, reachable, out approach, 12)) continue;
            }
            else
            {
                // Use the visible floor leading into a crossing that extends offscreen.
                visibleApproach = (field, entity) switch
                {
                    (505, 54) => new FieldPoint(-205, -324, 0),
                    (533, 52) => new FieldPoint(-1100, 0, 0),
                    // The side hangar floor runs to the lower edge of the
                    // picture. Line 45 crosses it below the camera at Y=-507.
                    (838, 45) => new FieldPoint(-348, 128, 36),
                    (861, 59) => new FieldPoint(-620, -1800, -798),
                    (866, 52) => new FieldPoint(-390, -330, 0),
                    _ => null
                };
                if (!TryExitApproach(a, b, player, locks, reachable, out approach)) continue;
            }
            // The character's collision radius leaves them in front of these wall-mounted objects.
            FieldPoint? stance = (field, entity) switch
            {
                (721, 59) => new FieldPoint(-656, -244, 0),
                (725, 29) => new FieldPoint(-642, 215, 0),
                (769, 200) => new FieldPoint(-84, -427, 0),
                (770, 51) => new FieldPoint(-279, 221, 0),
                (781, 139) => new FieldPoint(518, -883, 0),
                _ => null
            };
            if (stance is FieldPoint spot && currentMesh.TryLocate(spot, locks, reachable, out var reachableSpot))
                approach = reachableSpot;
            // The sliding sample on line 64 can merge with landmark 400
            // midway through walking. Keep the stable entrance throughout.
            if (((field, entity) is (237, 64) or (120, 155)) && targets.Exists(t => t.Id == 400 && t.Kind == CueKind.Exit))
                continue;
            if (targets.Exists(target => target.Kind == kind && target.Location.Position.Distance(approach.Position) < 12))
                continue;

            double distance = kind == CueKind.Exit ? 6 : stance != null ? 24 : 42;
            if ((field, entity) is (825, 27) or (840, 23) or (862, 114)) distance = 6;
            if (field == BellTower && entity is 106 or 114) distance = 14;
            if (floorApproach.HasValue) distance = 22;
            if ((field, entity) is (891, 102) or (526, 38 or 46)) distance = 12;
            // The adjacent lines turn the party back even when the descent is open.
            // Approach the intended crossing from the western side of each line.
            FieldPoint[] waypoints = (field, entity) switch
            {
                (717, 178) when nextField == 736 => HotelBarTurn(player.Position),
                (125, 93) => BalambHotelStreetWaypoints(player.Position, obstacles, towardHarbor: true),
                (303, 52) when player.Position.X >= 1180 && player.Position.Y >= -360 =>
                    new[] { new FieldPoint(1132, -190, 0) },
                (304, 42) when player.Position.X >= 1020 && player.Position.Y >= -315 =>
                    new[] { new FieldPoint(960, -195, 0), new FieldPoint(948, -340, 0) },
                (304, 42) when player.Position.Y >= -290 => new[] { new FieldPoint(948, -340, 0) },
                _ => null
            };
            bool courtPath = (field, entity) is (883, 63 or 71);
            int id = courtPath ? 500 : 500 + (int)index;
            var target = new FieldTarget(id, label ?? "Exit", kind, approach, distance,
                waypoints: waypoints, gateA: a, gateB: b) { Script = entity, Destination = nextField, StoryOnly = storyOnly, CuePoint = visibleApproach };
            int previous = courtPath ? targets.FindIndex(item => item.Id == id) : -1;
            if (previous < 0) targets.Add(target);
            else if (player.Position.Distance(approach.Position) < player.Position.Distance(targets[previous].Location.Position))
                targets[previous] = target;
        }
    }

    internal static bool BalambDog(ushort field, short model, ushort entity) => (field, model, entity) is
        (103, 9, 52) or (105, 8, 92) or (122, 9, 40) or (124, 6, 29) or (126, 8, 95) or (128, 7, 32);

    internal static (string, CueKind) GardenLine(ushort field, ushort entity) => (field, entity) switch
    {
        (136, 53) => ("World map", CueKind.Exit),
        (103, 66) => ("Junk shop", CueKind.Object),
        (117, 118) => ("Bed, press Confirm", CueKind.Object),
        (137, 89) or (249, 82) => ("Elevator", CueKind.Exit),
        (137, 97) or (143, 91) => ("Classroom hallway", CueKind.Exit),
        (138, 93) or (173, 48) => ("Elevator", CueKind.Exit),
        (140, 68) => ("Classroom entrance", CueKind.Exit),
        (143, 108) => ("Balcony", CueKind.Exit),
        (143, 116) => ("Hallway from the balcony", CueKind.Exit),
        (604, 94) or (605, 95) => ("Second-floor hallway", CueKind.Exit),
        (606, 30) => ("Hallway", CueKind.Exit),
        (145, 194) or (146, 67) or (147, 131) => ("Library exit", CueKind.Exit),
        (145, 210 or 218) or (147, 147 or 155) => ("Back of the library", CueKind.Exit),
        (150, 156 or 164) => ("Library reading room", CueKind.Exit),
        (154, 213) => ("Cafeteria exit", CueKind.Exit),
        (167, 89) => ("Main hall walkway", CueKind.Exit),
        (167, 97 or 105) => ("Directory walkway", CueKind.Exit),
        (168, 96) or (170, 147) or (171, 94) => ("Main hall", CueKind.Exit),
        (168, 104) => ("Quad corridor", CueKind.Exit),
        (168, 112) => ("Infirmary corridor", CueKind.Exit),
        (170, 155) or (171, 102) => ("Library corridor", CueKind.Exit),
        (170, 163) or (171, 110) => ("Training Center corridor", CueKind.Exit),
        (172, 91) => ("Elevator", CueKind.Exit),
        (172, 100 or 108 or 116) => ("Garden Hall", CueKind.Exit),
        (174, 124) => ("Dormitory corridor", CueKind.Exit),
        (174, 132) => ("Parking lot corridor", CueKind.Exit),
        (174, 140) => ("Cafeteria corridor", CueKind.Exit),
        (174, 166) => ("Main hall walkway", CueKind.Exit),
        (174, 174) => ("East hallway", CueKind.Exit),
        (176, 78) => ("Entrance walkway", CueKind.Exit),
        (176, 87 or 96) => ("Main hall", CueKind.Exit),
        (179, 77) => ("Infirmary exit", CueKind.Exit),
        (179, 85) => ("Back of the infirmary", CueKind.Exit),
        (185, 52) => ("Quad stage", CueKind.Exit),
        (180, 58) => ("Front of the infirmary", CueKind.Exit),
        (183, 55) or (186, 33) => ("Quad walkway", CueKind.Exit),
        (192, 160) => ("Basement walkway", CueKind.Exit),
        (192, 176) => ("Master Room stairs", CueKind.Exit),
        (192, 184) => ("Elevator to Garden Hall", CueKind.Exit),
        (214, 71) => ("Training area path", CueKind.Exit),
        (214, 79) => ("Training Center exit", CueKind.Exit),
        (220, 80) => ("Parking lot exit", CueKind.Exit),
        (195, 31) or (196, 40) or (204, 64) => ("Ladder down", CueKind.Object),
        (196, 32) or (200, 81) or (205, 74) or (207, 29) => ("Ladder up", CueKind.Object),
        (197, 73 or 82) => ("Valve", CueKind.Object),
        (198, 31) or (206, 31) => ("Ladder", CueKind.Object),
        (199, 24) => ("Left catwalk", CueKind.Exit),
        (199, 32) => ("Right catwalk", CueKind.Exit),
        (202, 66) => ("Control panel", CueKind.Object),
        (202, 74) => ("Ladder down", CueKind.Object),
        (204, 72) => ("Green lamp", CueKind.Object),
        (205, 82) => ("Lever", CueKind.Object),
        (208, 148) => ("Console walkway", CueKind.Exit),
        (209, 72) => ("Middle console", CueKind.Object),
        (209, 80) => ("Left console", CueKind.Object),
        (209, 88) => ("Right console", CueKind.Object),
        (210, 48 or 57) => ("Maintenance ladder", CueKind.Object),
        (210, 66) => ("Elevator panel", CueKind.Object),
        (213, 39) => ("Floor hatch", CueKind.Object),
        (145, 202) or (147, 139) => ("Library back room", CueKind.Exit),
        (148, 121) => ("Main library", CueKind.Exit),
        (224, 70) => ("Cafeteria", CueKind.Exit),
        (226, 79) or (230, 79) => ("East hallway", CueKind.Exit),
        (227, 101) => ("Infirmary walkway", CueKind.Exit),
        (228, 89) => ("North hallway", CueKind.Exit),
        (228, 97) => ("Dormitory", CueKind.Exit),
        (230, 71) => ("Library", CueKind.Exit),
        (232, 155 or 164) => ("Aisle to the front of the classroom", CueKind.Exit),
        (232, 173 or 182) => ("Back of the classroom", CueKind.Exit),
        (232, 209) => ("Study panel, face the desk and press Confirm", CueKind.Object),
        (232, 217) => ("Bulletin board, press Confirm", CueKind.Object),
        (245, 83) => ("Bed. Face the bed and press Confirm.", CueKind.Object),
        (237, 64) or (245, 91) or (246, 47) => ("Dormitory exit", CueKind.Exit),
        (249, 90) => ("Walkway ahead", CueKind.Exit),
        (449, 158) or (450, 159) => ("Presidential Palace lift. Press Confirm", CueKind.Object),
        (532, 153) => ("Lift to the city", CueKind.Exit),
        (547, 132) => ("Station exit to the world map", CueKind.Exit),
        (252, 146 or 154) => ("Bridge lift", CueKind.Object),
        (254, 95) => ("Lift to the hallway", CueKind.Exit),
        (250, 58) => ("Second-floor hallway", CueKind.Exit),
        (257, 120) or (258, 124) => ("Bridge lift, press Confirm", CueKind.Object),
        (287, 111) or (288, 117) or (289, 109) or (290, 108) or
            (291, 113) or (292, 92) or (293, 125) => ("World map", CueKind.Exit),
        (616, 77) => ("Hotel lobby", CueKind.Exit),
        (619, 37) => ("Festival grounds", CueKind.Exit),
        (617, 100) or (626, 129 or 137) => ("Residential district", CueKind.Exit),
        (625, 117) => ("Ladder to the overlook", CueKind.Exit),
        (625, 125 or 141 or 157) => ("Ladder down", CueKind.Object),
        (625, 133 or 149 or 165) => ("Ladder up", CueKind.Object),
        (625, 173) => ("Roof walkway", CueKind.Exit),
        (630, 35) => ("Garden deck", CueKind.Exit),
        (630, 43) => ("Ladder to the roof", CueKind.Exit),
        (636, 24) => ("Front of the mayor's house", CueKind.Exit),
        (676, 30) or (714, 56) => ("Elevator", CueKind.Object),
        (680, 24) or (711, 44) => ("Track door", CueKind.Object),
        (685, 54) or (693, 24) or (696, 24) or (697, 35) or
            (699, 24 or 32) or (700, 60) => ("Card lock", CueKind.Object),
        (711, 36) => ("Drop to the track", CueKind.Exit),
        (714, 64) => ("Passage to the sorceress's room", CueKind.Exit),
        (715, 67) => ("Return to the elevator", CueKind.Exit),
        (889, 61) => ("Classroom console. Press Confirm", CueKind.Object),
        _ => (null, CueKind.Exit)
    };

    internal static string PandoraLine(ushort field, ushort entity, bool duringApproach) => (field, entity) switch
    {
        (402, 229) or (408, 210) => duringApproach ? "First contact point approach" : "City center skyway",
        (404, 153) or (414, 165) => duringApproach ? "Second contact point approach" : "Lower skyway crossing",
        (414, 173) or (431, 242) => duringApproach ? "Third contact point approach" : "Road north of the shopping mall",
        (370, 92) or (371, 73) => "Elevator 1",
        (370, 84) or (371, 65) => "Elevator 2",
        (370, 76) or (371, 57) => "Elevator 3",
        (398 or 399, 50) or (391 or 392, 36) => "Elevator to the lower hall",
        _ => null
    };

    private (string, CueKind) ResearchCenterLine(ushort field, ushort script)
    {
        // These crossings request a scene script before the actual map jump. The active
        // line persists on the upper levels even while the steam-powered route is closed.
        var (requiredStage, passage) = (field, script) switch
        {
            (301, 103) => (8, "Passage to level 2"),
            (302, 43) => (16, "Passage to level 3"),
            (303, 52) => (32, "Passage to level 4"),
            (304, 42) => (64, "Passage to level 5"),
            (305, 92) => (128, "Lift to level 6"),
            _ => (0, (string)null)
        };
        if (requiredStage != 0)
            return (memory.Byte(ResearchCenterTowerStage, out byte level) && level >= requiredStage
                ? passage : null, CueKind.Exit);

        return (field, script) switch
        {
            (848, 56) => ("Research center entrance", CueKind.Exit),
            (848, 72) => ("World map", CueKind.Exit),
            (846, 78) or (847, 40 or 48) => ("Research center landing", CueKind.Exit),
            (846, 105) => ("Blue pillar", CueKind.Object),
            (847, 56) when memory.Byte(ResearchCenterLowerAccess, out byte hole) && hole == 1 =>
                ("Hole to the lower levels", CueKind.Exit),
            (301, 95) => ("Climb to the core. Press Confirm", CueKind.Exit),
            (301, 135) => ("Steam pressure terminal. Press Confirm", CueKind.Object),
            (303, 44) => ("Left terminal, steam room door. Press Confirm", CueKind.Object),
            (303, 36) => ("Right steam pressure terminal. Press Confirm", CueKind.Object),
            (300, 32) => ("Steam reserve terminal. Press Confirm", CueKind.Object),
            (306, 108 or 116 or 124) => ("Lift to level 5", CueKind.Exit),
            (299, 65) or (302, 35) or (304, 34) or (305, 76) or (306, 100) =>
                ("Steam pressure terminal. Press Confirm", CueKind.Object),
            _ => (null, CueKind.Exit)
        };
    }

    internal static (string, CueKind) CentraRuinsLine(ushort field, ushort entity) => (field, entity) switch
    {
        (279, 30) => ("Power switch", CueKind.Object),
        (280, 66) => ("Ladder to the rooftop statue. Press Confirm", CueKind.Object),
        (280, 74) => ("Ladder back to the stairs. Press Confirm", CueKind.Object),
        (280, 82) => ("Rooftop statue", CueKind.Object),
        (283, 114) or (284, 114) => ("Left ladder", CueKind.Object),
        (283, 122) or (284, 138) => ("Right ladder", CueKind.Object),
        (284, 122) => ("Ladder up to the power switch. Press Confirm", CueKind.Object),
        (284, 130) => ("Ladder down from the power switch. Press Confirm", CueKind.Object),
        (283, 130) => ("Tower console", CueKind.Object),
        (285, 72) => ("Ladder up", CueKind.Object),
        (285, 80) => ("Ladder down", CueKind.Object),
        (285, 88) => ("Statue beside the door", CueKind.Object),
        _ => (null, CueKind.Exit)
    };

    private static string FishermansHorizonOfficer(byte[] actors, int offset)
    {
        // The officer's field animation holds its final collapsed pose after the scripted fall.
        int frame = Word(actors, offset + 0x206) / 16;
        bool collapsed = actors[offset + 0x24e] == 3 && frame is >= 107 and <= 108 &&
            (Word(actors, offset + 0x160) & 0x1000) != 0;
        return collapsed ? "Collapsed Galbadian Officer" : "Galbadian Officer";
    }

    private static (string, CueKind) ShumiLine(ushort field, ushort entity) => (field, entity) switch
    {
        (937, 45 or 53) => ("Boulder beside the hotel", CueKind.Object),
        (941, 131) => ("Blue rock beside the statue", CueKind.Object),
        (942, 60) => ("Sink", CueKind.Object),
        (942, 88) => ("Magazine on the bed", CueKind.Object),
        (943, 93) => ("Tree roots", CueKind.Object),
        (944, 44) => ("Edge of the pond", CueKind.Object),
        _ => (null, CueKind.Exit)
    };

    private static (string, CueKind) CastleLine(ushort field, ushort entity) => (field, entity) switch
    {
        (557, 28 or 76) => ("Large painting", CueKind.Exit),
        (557, 44 or 52 or 60 or 68) or (558, 24 or 32 or 40) or (559, 24 or 32 or 40 or 48 or 56) =>
            ("Painting", CueKind.Exit),
        (561, 82) => ("Ladder down from the bridge. Press Confirm", CueKind.Object),
        (BellTower, 106) => (LeftBellPlatform, CueKind.Object),
        (BellTower, 114) => (RightBellPlatform, CueKind.Object),
        (566, 54) => ("Ladder down from the clock face. Walk onto it", CueKind.Object),
        (566, 62) => ("Ladder back to the clock face. Press Confirm", CueKind.Object),
        (566, 70) => ("Lower ladder. Press Confirm", CueKind.Object),
        (568, 63) => ("Floodgate lever", CueKind.Object),
        (568, 71) => ("Armory door", CueKind.Object),
        (569, 44) or (574, 40) or (582, 60) or (585, 40) or (595, 40) => ("Party switch point", CueKind.Object),
        (572, 30) => ("Right prison door", CueKind.Object),
        (572, 38) => ("Left prison door", CueKind.Object),
        (575, 103 or 111) => ("Left lift switch point", CueKind.Object),
        (575, 126) => ("Right lift switch point", CueKind.Object),
        (576, 76) => ("Chandelier lever and switch point", CueKind.Object),
        (576, 84) => ("Floor hatch", CueKind.Object),
        (577, 32 or 40) => ("Chandelier edge", CueKind.Object),
        (578, 24) => ("Treasure vault door", CueKind.Object),
        (582, 48) => ("Bell rope", CueKind.Object),
        (583, 42) => ("Ladder back to the clock tower. Press Confirm", CueKind.Object),
        (583, 66) => ("Approach to the master room", CueKind.Exit),
        (587, 29) => ("Leftmost coffin", CueKind.Object),
        (587, 38) => ("Left coffin", CueKind.Object),
        (587, 47) => ("Right coffin", CueKind.Object),
        (587, 56) => ("Rightmost coffin", CueKind.Object),
        (594, 36) => ("Organ", CueKind.Object),
        _ => (null, CueKind.Exit)
    };

    internal static bool TryReadTreasureLids(GuestMemory memory, out int lids)
    {
        lids = 0;
        if (!memory.Byte(FieldBackgroundCount, out byte count) || count != 12 ||
            !memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds < 0x00400000)
            return false;

        for (uint i = 0; i < 4; i++)
        {
            uint layer = backgrounds + i * BackgroundSize;
            uint slot = FieldEntitySlots + (15 + i) * 4;
            // The renderer draws phase >> 6. Its temporary frame table also serves field projection.
            if (!memory.Dword(slot, out uint owner) || owner != layer ||
                !memory.Word(layer + 0x178, out ushort script) || script != 77 + 6 * i ||
                !memory.Word(layer + 0x160, out ushort flags) || (flags & 0xf000) != 0x1000 ||
                !memory.Word(layer + 0x188, out ushort phase) ||
                !memory.Word(layer + 0x18e, out ushort end))
                return false;

            // BGDRAW holds the first tick of one frame. Finished animations hold their end tick,
            // including reverse animations whose completion bit clears on the next field update.
            if (phase != end &&
                (!memory.Word(layer + 0x18c, out ushort start) || phase != start || end != start + 63))
                return false;

            int frame = phase >> 6;
            if (frame is not (0 or 7)) return false;
            if (frame == 7) lids |= 1 << (int)i;
        }

        // The field script initializes and animates the lids separately. Wait until all drawings agree
        // with its complete lid pattern before reporting a room entry or a linked change.
        return memory.Dword(FieldBackgrounds, out uint live) && live == backgrounds &&
            memory.Byte(CastleLidState, out byte expected) && lids == expected;
    }

    internal static byte ReadTrabiaMonitorFrame(GuestMemory memory)
    {
        if (!memory.Byte(FieldBackgroundCount, out byte count) || count != 6 ||
            !memory.Dword(FieldBackgrounds, out uint backgrounds) || backgrounds < 0x00400000 ||
            !memory.Dword(FieldEntitySlots + 12 * 4, out uint panel) || panel != backgrounds ||
            !memory.Dword(FieldEntitySlots + 13 * 4, out uint overlay) || overlay != backgrounds + BackgroundSize ||
            !memory.Word(panel + 0x178, out ushort panelScript) || panelScript != 69 ||
            !memory.Word(overlay + 0x178, out ushort overlayScript) || overlayScript != 77 ||
            !memory.Word(panel + 0x160, out ushort flags) || (flags & 0xf000) != 0x1000 ||
            !memory.Word(panel + 0x188, out ushort panelPhase) ||
            !memory.Word(overlay + 0x188, out ushort overlayPhase) ||
            !memory.Byte(DrawnBackgroundFrames, out byte frame) || frame is not (2 or 3) || panelPhase != frame * 64 ||
            !memory.Byte(DrawnBackgroundFrames + 4, out byte cover) || cover is not (0 or 0xff) ||
            (byte)(overlayPhase >> 6) != cover || (frame == 2 && cover != 0) ||
            !memory.Byte(DrawnBackgroundFrames, out byte liveFrame) || liveFrame != frame ||
            !memory.Byte(DrawnBackgroundFrames + 4, out byte liveCover) || liveCover != cover ||
            !memory.Dword(FieldBackgrounds, out uint live) || live != backgrounds)
            return byte.MaxValue;

        // The portrait holds with the status bar visible. The failed login flashes it without the bar.
        return frame;
    }

    internal static void ReadDelingGrates(GuestMemory memory, ushort field, out int closed, out int opened)
    {
        closed = 0;
        opened = 0;
        if (field is < 764 or > 766 || !memory.Word(StoryProgress, out ushort story) ||
            !memory.Byte(DelingSewerState, out byte section)) return;

        for (int index = 0; index < SewerGrates.Length; index++)
        {
            var grate = SewerGrates[index];
            if (grate.Field != field || grate.Story != story || grate.Section != section ||
                !TryReadSewerGrate(memory, grate, out bool open)) continue;
            if (open) opened |= 1 << index;
            else closed |= 1 << index;
        }
    }

    private static bool TryReadSewerGrate(GuestMemory memory, SewerGrate grate, out bool open)
    {
        open = false;
        if (!memory.Byte(grate.Flags, out byte state) || !memory.Dword(FieldBackgrounds, out uint backgrounds) ||
            backgrounds == 0) return false;

        uint layer = backgrounds + grate.Layer * BackgroundSize;
        if (!memory.Word(layer + 0x178, out ushort script) || script != grate.BackgroundOwner ||
            !memory.Word(layer + 0x160, out ushort drawFlags) || (drawFlags & 0x1000) == 0 ||
            !memory.Word(layer + 0x188, out ushort frame)) return false;
        open = (state & grate.Mask) != 0;
        return frame == (open ? ushort.MaxValue : 0);
    }

    private static (string Label, CueKind Kind) DelingLine(ushort field, ushort entity, ushort story, byte sewerState,
        bool glassAvailable) => (field, entity) switch
    {
        (721, 43) when story is > 376 and < 392 => ("Statue alcove", CueKind.Exit),
        (721, 59) when story is >= 382 and < 384 && glassAvailable => ("Glass case", CueKind.Object),
        (723, 98) when story == 364 => ("Sitting room door", CueKind.Exit),
        (725, 29) when story is >= 382 and < 384 => ("Statue", CueKind.Object),
        (727, 31) when story is >= 384 and < 392 => ("Ladder down to the sewer", CueKind.Object),
        (728, 47) when story is > 366 and < 392 => ("Presidential Residence", CueKind.Exit),
        (735, 40) when story == 390 => ("Gate control switch", CueKind.Object),
        (745, 48) when story == 385 => ("Path to the Presidential Residence", CueKind.Exit),
        (747, 57 or 65) when story is 377 or 385 => ("Climb the crates", CueKind.Object),
        (747, 73 or 81 or 89 or 97) when story is 377 or 385 => ("Climb onto the car", CueKind.Object),
        (748, 37) when story is 377 or 385 => ("Ladder up", CueKind.Object),
        (748, 45) when story is 377 or 385 => ("Ladder down", CueKind.Object),
        (748, 53) when story == 377 => ("Open window", CueKind.Object),
        (748, 53 or 61) when story == 385 => ("Climb up to the roof", CueKind.Object),
        (762, 26) when sewerState is 1 or 10 => ("Sewer passage", CueKind.Exit),
        (762, 35) when sewerState == 10 => ("Gateway basement", CueKind.Exit),
        (762, 35) when sewerState == 1 => ("Sewer passage", CueKind.Exit),
        (762, 44) when story == 388 && sewerState is 1 or 4 => ("Sewer passage", CueKind.Exit),
        (762, 53) when story == 388 && sewerState is 1 or 4 => ("Sewer passage", CueKind.Exit),
        (763, 40) when sewerState is 8 or 13 or 16 or 20 or 24 => ("Sewer passage", CueKind.Exit),
        (763, 48) when sewerState is 8 or 13 or 16 or 24 or 25 => ("Sewer passage", CueKind.Exit),
        (763, 64) when sewerState == 20 => ("Ladder up to the street", CueKind.Object),
        (763, 72) when sewerState == 25 => ("Side passage", CueKind.Exit),
        (764, 68) when sewerState == 0 => ("Ladder up to the basement", CueKind.Object),
        (764, 76) when sewerState is 0 or 9 => ("Waterwheel", CueKind.Object),
        (764, 84) when sewerState is 0 or 9 => ("Sewer passage", CueKind.Exit),
        (764, 92 or 100) when story == 388 && sewerState is 0 or 3 => ("Sewer passage", CueKind.Exit),
        (764, 116) when sewerState == 9 => ("Sewer passage", CueKind.Exit),
        (765, 50 or 58) when story == 388 && sewerState == 2 => ("Sewer passage", CueKind.Exit),
        (765, 58 or 66) when story == 388 && sewerState == 5 => ("Sewer passage", CueKind.Exit),
        (765, 82) when story == 388 && sewerState == 2 => ("Right waterwheel", CueKind.Object),
        (766, 60) when story == 388 && sewerState == 6 => ("Left waterwheel", CueKind.Object),
        (766, 68) when story == 388 && sewerState is 6 or 7 => ("Right waterwheel", CueKind.Object),
        (766, 84 or 92) when story == 388 && sewerState is 6 or 7 => ("Sewer passage", CueKind.Exit),
        _ => (null, CueKind.Exit)
    };

    private bool TryReadScriptedExit(ushort field, uint entries, uint code, ushort entityEntry, out ushort destination)
    {
        destination = 0;
        // The field VM runs entry + 5 when the player crosses an active line.
        uint entry = entries + (entityEntry + 5u) * 2;
        if (entry + 4 > code || !memory.Read(entry, lineScript, 4)) return false;
        int start = Word(lineScript, 0) & 0x7fff;
        int end = Word(lineScript, 2) & 0x7fff;
        int length = end - start;
        if (length is not (5 or 7 or 8 or 19) || !memory.Read(code + (uint)start * 4, lineScript, length * 4) ||
            lineScript[3] != 5 || lineScript[length * 4 - 1] != 6)
            return false;

        if (length != 19) return TryReadLiteralJump(1, length - 2, out destination);

        // Some gateways use a different scene for the same door during a story event.
        // Every path through this form must execute a literal MAPJUMP3.
        if (lineScript[7] != 0x0c || lineScript[11] != 7 ||
            BitConverter.ToUInt32(lineScript, 12) != 0x01000009 ||
            BitConverter.ToUInt32(lineScript, 16) != 0x03000008 ||
            BitConverter.ToUInt32(lineScript, 44) != 0x02000007 ||
            !TryReadLiteralJump(5, 6, out ushort first) || !TryReadLiteralJump(12, 6, out ushort second))
            return false;

        string label = ExitName(field, first);
        if (first != second && (label == null || label != ExitName(field, second))) return false;
        destination = first;
        return true;
    }

    private bool TryReadLiteralJump(int start, int length, out ushort destination)
    {
        destination = 0;
        int jump = length switch { 3 => 0x5c, 5 => 0x29, 6 => 0x2a, _ => 0 };
        uint instruction = BitConverter.ToUInt32(lineScript, (start + length - 1) * 4);
        if (jump == 0 || (instruction != jump && instruction >> 24 != jump)) return false;
        for (int i = start; i < start + length - 1; i++)
            if (lineScript[i * 4 + 3] != 7) return false;
        uint next = BitConverter.ToUInt32(lineScript, start * 4) & 0xffffff;
        if (next < 74 || next >= 1024) return false;
        destination = (ushort)next;
        return true;
    }

    private bool TryJuliaApproach(FieldPoint actor, FieldPoint player, int reach, byte[] locks,
        ISet<int> reachable, out MeshLocation stance)
    {
        // The second pause places her in the other chair. The normal
        // marker tolerance can leave Laguna just outside the talk radius.
        // This floor position was confirmed in-game after she changes seats.
        if (actor.Distance(new FieldPoint(84, 301, 0)) < 8 &&
            currentMesh.TryLocate(new FieldPoint(-4, 212, 0), locks, reachable, out stance, 96) &&
            actor.Distance(stance.Position) < reach) return true;

        // Prefer floor on Laguna's side, then try the rest of the chair.
        double bearing = Math.Atan2(player.Y - actor.Y, player.X - actor.X);
        for (int radius = 24; radius + 12 < reach; radius += 12)
            for (int i = 0; i < 16; i++)
            {
                double angle = bearing + i * Math.PI / 8;
                var p = new FieldPoint(actor.X + radius * Math.Cos(angle), actor.Y + radius * Math.Sin(angle), actor.Z);
                if (currentMesh.TryLocate(p, locks, reachable, out stance, 96) &&
                    actor.Distance(stance.Position) + 12 < reach) return true;
            }
        stance = default;
        return false;
    }

    private bool TryExitApproach(FieldPoint a, FieldPoint b, MeshLocation player, byte[] locks,
        ISet<int> reachable, out MeshLocation approach)
    {
        MeshLocation closest = default;
        double distance = double.PositiveInfinity;
        if (a.PlanarDistance(b) >= 1)
        {
            FindApproach(FieldPoint.ClosestOnLine(a, b, player.Position));
            foreach (double sample in GateSamples) FindApproach(FieldPoint.Between(a, b, sample));
        }
        approach = closest;
        return !double.IsPositiveInfinity(distance);

        void FindApproach(FieldPoint point)
        {
            if (!currentMesh.TryLocate(point, locks, reachable, out MeshLocation option, 96)) return;
            double candidate = player.Position.Distance(option.Position);
            if (candidate >= distance) return;
            closest = option;
            distance = candidate;
        }
    }

    private static string GatewayName(ushort field, ushort destination, int index) => (field, index) switch
    {
        (794, 1) or (795 or 796 or 797, 0) => "Passage by the cells",
        (794, 2) or (795 or 796 or 797, 1) => "Passage around the back",
        (512, 0) => "Lower path by the skeleton",
        (512, 1) => "Upper path over the skeleton",
        (513, 0 or 1) => "Lower path to the basin",
        (513, 2) => "Upper path to the basin",
        (513, 3) or (511, 1) => "Upper path back to the skeleton",
        (465, 0) => "Upper city skyway",
        (465, 4) => "Lower city skyway",
        (412, 0) => "Upper palace district walkway",
        (412, 1) => "Lower palace district walkway",
        (513, 4) or (511, 2) => "Lower path back to the skeleton",
        (569, 1) when destination == 570 => "Grand Hall, right balcony",
        (569, 2) when destination == 570 => "Grand Hall, left balcony",
        (569, 3) when destination == 570 => "Grand Hall, central staircase",
        (570, <= 4) when destination == 569 => "Entrance hall, central staircase",
        (570, 5) when destination == 569 => "Entrance hall, left balcony",
        (570, 6) when destination == 569 => "Entrance hall, right balcony",
        _ => ExitName(field, destination)
    };

    private static string CastleRoomName(ushort destination) => destination switch
    {
        556 => "Upper passageway",
        557 => "Art gallery",
        558 => "Art gallery stairs",
        559 => "Art gallery balcony",
        560 => "Armory",
        561 => "Clock tower bridge",
        562 => "Clock tower entrance",
        563 => "Clock tower bell",
        564 => "Outer clock tower ledge",
        565 or 566 => "Upper clock tower",
        567 => "Clock tower stairs",
        568 => "Floodgate",
        569 => "Castle entrance hall",
        570 => "Grand Hall, upper floor",
        571 or 578 => "Passageway",
        572 => "Prison cell",
        573 => "Master room",
        574 => "Stairway hall toward the lifts",
        575 => "Lift hall",
        576 => "Grand Hall, lower floor",
        577 => "Chandelier walkway",
        582 => "Stairway hall toward the art gallery",
        584 => "Master room passage",
        585 => "Stairway hall toward the floodgate",
        586 => "Terrace",
        587 => "Treasure vault",
        588 => "Storage room",
        589 or 590 or 591 => "Waterway",
        593 => "Chapel",
        594 => "Organ room",
        595 => "Courtyard",
        _ => null
    };

    internal static string ExitName(ushort field, ushort destination) => (field, destination) switch
    {
        (598 or 969, 40) => "Portal to Wilburn Hill, Galbadia",
        (598 or 969, 41) => "Portal to Serengetti Plains, Centra",
        (598 or 969, 42) => "Portal to Grandidi Forest, Esthar",
        (598 or 969, 43) => "Portal to Kashkabald Desert, Esthar",
        (596, 598) => "Chain and portals",
        (597, 599) => "Path along the coast",
        (598 or 969, 596) => "Castle bridge",
        (598 or 969, 599) => "Coastal path",
        (599, 597) => "Beach",
        (599, 598) => "Castle chain",
        (302, 301) => "Passage to level 1",
        (303, 302) => "Passage to level 2",
        (304 or 300, 303) => "Passage to level 3",
        (305, 304) => "Passage to level 4",
        (303, 300) => "Steam room",
        (294, 306) => "Passage to level 6",
        (306, 294) => "Excavation site",
        (294, 295) or (295, 296) or (296, 297) or (297, 298) => "Down through the ruins",
        (298, 299) => "Bottom of the excavation site",
        (295, 294) or (296, 295) or (297, 296) or (298, 297) or (299, 298) => "Back up through the ruins",
        (>= 556 and <= 595, >= 556 and <= 595) => CastleRoomName(destination),
        (_, < 72) => "World map",
        (102, 125) => "Street to the hotel",
        (104, 127) or (105, 128) => "Station approach",
        (106, 102) or (107, 103) or (127, 102) => "Town square",
        (111, 109) => "Hotel lobby",
        (114, 116) => "Zell's room",
        (114, 118) => "Back room",
        (116 or 118, 114) => "Dincht hallway",
        (102, 106) or (103, 107) => "Town gate",
        (102, 112) => "House",
        (102, 114) => "Dincht residence",
        (103, 113) => "Dincht residence, ground floor",
        (103, 115) => "Dincht residence, upper floor",
        (103, 126) => "Street to the hotel",
        (103, 128) => "Station approach",
        (102, 127) => "Train station",
        (108, 110) or (109, 111) => "Guest room",
        (108, 125) => "Uphill street",
        (109, 126) => "Street outside the hotel",
        (110, 108) => "Hotel lobby",
        (112 or 114, 102) or (113 or 115 or 128, 103) => "Town square",
        (115, 117) => "Zell's room",
        (115, 119) => "Back room",
        (117 or 119, 115) => "Dincht hallway",
        (122, 124) => "Harbor docks",
        (124 or 126, 122) => "Harbor approach",
        (125, 108) => "Balamb Hotel",
        (125 or 126, 102 or 103) => "Town square",
        (120 or 122, 125 or 126) => "Uphill street",
        (127, 104) or (128, 105) => "Train platform",
        (498, 508) => "Orphanage",
        (498, 509) => "Beach",
        (505, 502) => "Edea's house",
        (502, 499) => "Backyard",
        (499, 502) => "Inside the house",
        (534, 533) => "Walkway into the palace",
        (502 or 506, 505) => "Outside the house",
        (505, 506) => "Flower field",
        (970 or 971, 972) => "Orphanage room",
        (970 or 972, 971) => "Orphanage courtyard",
        (971 or 972, 970) => "Side room",
        (972, 597) => "Beach",
        (853, 849) => "Aft deck",
        (849, 853) => "Foredeck",
        (849, 851) => "Ship bridge",
        (849, 857) => "Cabin",
        (851 or 857, 849) => "Aft deck",
        (516, 512) => "Path toward the skeletons",
        (512, 516) => "Lake entrance",
        (511, 517) => "Cliffside junction",
        (517, 511) => "Path back to the skeletons",
        (517 or 518, 514) => "Left-hand ledge",
        (517, 520) or (518, 519) => "Right-hand ledge",
        (514 or 520, 517) => "Cliffside junction",
        (514, 518) => "Path across the salt flats",
        (518, 554) => "Top of the ladder",
        (500 or 504, 508) => "Orphanage hallway",
        (508, 498) => "East door",
        (508, 500) => "Side room",
        (508, 504) => "West door",
        (879, 890) => "Court exit",
        (885, 890) => "Festival stage",
        (884, 886) => "Courtyard",
        (884, 891) => "Outside Trabia Garden",
        (886, 884) or (891, 884) => "Front gate",
        (886 or 888 or 890, 885) => "Garage",
        (886, 887) => "Cemetery",
        (885 or 887, 886) => "Courtyard",
        (885 or 889, 888) => "Classroom corridor",
        (888, 889) => "Classroom console",
        (154, 156) or (155, 157) => "Cafeteria tables",
        (156, 154) or (157, 155) => "Cafeteria entrance",
        (155, 224) => "Cafeteria corridor",
        (224 or 225, 174) => "Garden Hall",
        (225, 220) => "Parking lot",
        (251, 249) => "Elevator hallway",
        (159, 160) => "Garden entrance",
        (160, 159) => "Front gate",
        (160, 161) => "Walkway to reception",
        (161, 160) => "Garden entrance",
        (162, 161) => "Walkway to the front gate",
        (165 or 167, 163) => "Reception",
        (165 or 167, 168) => "West hallway",
        (139 or 142, 137) => "Hallway to the elevator",
        (139 or 142, 143) => "Balcony hallway",
        (129, 131) => "Fire Cavern entrance",
        (129, 136) => "Path outside the cavern",
        (136, 129) => "Path to the Garden faculty",
        (131, 129) => "Cavern exit",
        (135, 130) => "Inner chamber",
        (130, 135) => "Return path",
        (>= 131 and <= 135, >= 131 and <= 135) => field < destination ? "Deeper into the cavern" : "Path back to the entrance",
        (161, 162) => "Reception approach",
        (162, 163) => "Reception",
        (163, 165 or 166 or 167) => "Garden Hall",
        (138, 140) or (233, 140) => "Classroom corridor",
        (140, 138) => "Second-floor hallway",
        (140, 144) => "End of the hallway",
        (144, 140) => "Classroom corridor",
        (140, 233) => "Classroom",
        (166, 164) => "Front gate",
        (166, 169) => "Quad corridor",
        (166, 173) => "Elevator",
        (169, 166) => "Garden Hall",
        (169, 185) => "Quad",
        (185, 169) => "Quad corridor",
        (188, 185) => "Quad walkway",
        (165 or 166 or 167, 170 or 171) => "Library corridor",
        (165 or 166 or 167, 172) => "Elevator",
        (191, 192) => "Basement stairs",
        (168 or 170, 174) => "North hallway",
        (174, 168) => "West hallway",
        (194, 195) => "Ladder access",
        (195, 194) => "Pipe landing",
        (196, 197) => "Valve room",
        (197, 196) => "Ladder junction",
        (198, 199) => "Catwalk",
        (199, 198) => "Ladder landing",
        (200 or 204, 199) => "Catwalk",
        (205, 206) => "Lower ladder",
        (206, 205) => "Lever room",
        (207, 208) => "Console room",
        (208, 207) => "Ladder landing",
        (214, 215) => "Left training path",
        (214, 217) => "Right training path",
        (215 or 217, 214) => "Training Center entrance",
        (226, 214) => "Training Center",
        (228 or 231, 174) => "Garden Hall",
        (237, 240) or (243, 241) => "Squall's room",
        (238 or 240, 237) or (241 or 242, 243) => "Dormitory common room",
        (237, 238) => "Bedroom",
        (243, 242) => "Bedroom",
        (263, 264) => "SeeD cabin",
        (675, 682) => "Track hallway",
        (697 or 700, 685) => "Main hall",
        (680, 681 or 682) => "Track hallway",
        (681 or 682, 680) => "Athletic track",
        (697 or 699 or 700, 703) or (696 or 697, 706) => "Classroom",
        (684, 683) or (699, 683) or (700, 684) => "Skating rink",
        (693, 709) => "Stairs to the stands",
        (698 or 701, 707) => "Dormitory",
        (709, 711) => "Stands",
        (691, 676) => "Elevator",
        (268, 269) => "Excavation site",
        (269, 268) => "Entrance path",
        (269, 271) => "Upper path",
        (270, 272) => "Tunnel opening",
        (271, 269) => "Rock pile",
        (272, 270) => "Lower path",
        (272, 355) => "Cave junction",
        (274, 275) or (275, 274) => "Lit tunnel",
        (308, 310) => "Communication Tower",
        (308, 326) => "Mountain path",
        (309, 307) => "Tower entrance",
        (315, 339) => "Beach",
        (322, 328) => "Mountain path",
        (330, 321) => "Mountain bridge",
        (330, 344) => "Downhill street",
        (321, 322) => "Mountain path",
        (322, 321) => "Bridge",
        (323 or 324, 328) => "Upper stairway",
        (323 or 324, 327) => "Path around the cliff",
        (325, 307) => "Communication Tower",
        (325, 327) => "Mountain path",
        (326, 308) => "Communication Tower",
        (326, 327) => "Mountain path",
        (327, 323 or 324) => "Cliff path",
        (328, 322) => "Downhill path",
        (321, 330 or 331 or 333) => "Town square",
        (316, 334) or (317, 334) => "Harbour",
        (316, 338) => "Beach",
        (317, 331) => "Town square",
        (318, 319) => "Guest room",
        (434, 437) => "Road to the city center",
        (437, 434) => "Lunatic Pandora Laboratory",
        (437, 408) => "Lower city walkways",
        (437, 455) => "West walkway",
        (455, 464) => "North walkway",
        (464, 411) => "Palace district walkway",
        (411, 427) => "East walkway",
        (427, 408) => "Upper city skyway",
        (462, 465) => "Walkway into Esthar",
        (465, 462) => "Esthar Airstation",
        (462, 465) or (456, 465) => "Airstation walkway",
        (424, 453) or (438, 456) => "Airstation road",
        (438, 453) => "Shopping mall road",
        (424, 432) => "Shopping mall",
        (432, 424) or (453, 424) => "City center",
        (412, 465) => "Airstation walkway",
        (447, 441) => "Palace approach",
        (441, 447) or (450, 441) => "City walkways",
        (441, 450) => "Presidential Palace",
        (532, 533) or (535 or 973, 533) => "Palace hall",
        (533, 532) => "Palace lift lobby",
        (533, 534) => "Meeting room",
        (535 or 973, 536) or (537, 536) => "Palace corridor",
        (536, 537) => "Office antechamber",
        (408, 425) or (402, 425) => "City center skyway",
        (398, 396) or (399, 397) => "Stairs to the ladder",
        (396, 385) or (397, 386) => "Lower passage",
        (385, 382) or (386, 383) => "Alcove corridor",
        (382, 394) or (383, 395) => "Passage beyond the alcoves",
        (420, 431) or (458, 431) => "Shopping mall",
        (431, 420) => "City center",
        (431, 458) => "Road north of the shopping mall",
        (434, 528) => "Laboratory entrance",
        (524, 530) => "Laboratory lift",
        (530, 524) => "Dr. Odine's laboratory",
        (545, 541) => "Lunar Gate entrance",
        (541, 544) => "Launch preparation room",
        (541, 545) => "Green-lit exit",
        (319, 318) => "Hotel lobby",
        (320, 341) => "Shop street",
        (331, 317) => "Town entrance",
        (331, 318) => "Dollet Hotel",
        (331, 321) => "Mountain bridge",
        (331, 345) => "Downhill street",
        (318 or 345, 331) => "Town square",
        (335, 336) => "Pub upstairs",
        (336, 335) => "Pub downstairs",
        (335 or 336 or 337, 343) => "Pub street",
        (341, 316) => "Harbour gate",
        (341, 320) => "Artist's residence",
        (341 or 345, 343) => "Pub street",
        (343, 341) => "Shop street",
        (343, 335) => "Shining Bomber Pub",
        (343, 336) => "Pub upstairs",
        (343, 337) => "Pub office",
        (343, 345) => "Uphill street",
        (315, 340) => "Street above the stairs",
        (340, 342) => "Uphill street",
        (342, 344) => "Road to Central Square",
        (344, 330) => "Central Square",
        (344, 342) or (342, 340) => "Downhill street",
        (340, 315) => "Beach stairway",
        (339, 315) => "Dollet stairway",
        (354 or 384, 381) => "Hatch room",
        (381, 354) => "Ladder passage",
        (355 or 381, 384) => "Ramp",
        (356 or 384, 355) => "Cave junction",
        (355, 272) => "Lower tunnel",
        (274 or 355 or 387, 356) => "Rocky slope",
        (356, 274) or (357, 275) => "Lit tunnel",
        (356, 387) => "Upper tunnel",
        (273 or 357, 358) => "Cliff path",
        (358, 273) => "Cliff edge",
        (275 or 358 or 390, 357) => "Save point room",
        (357 or 393, 390) => "Boulder passage",
        (387 or 390, 393) => "Upper passage",
        (393, 387) => "Rocky tunnel",
        (139 or 142, 232) or (140, 233) => "Classroom",
        (232, 139) => "Classroom hallway",
        (601 or 602 or 607, 630) => "Fishermans Horizon overlook",
        (602 or 607, 143) => "Second-floor hallway",
        (613, 625) => "Roof walkway",
        (625, 613) => "Fisherman's platform",
        (600 or 619, 610) => "Railway walkway",
        (610, 600) or (612, 610) => "Walkway toward the lift",
        (610 or 626, 612) => "Railway crossing",
        (610 or 632 or 633 or 635, 619) => "Solar array walkway",
        (612 or 615 or 627 or 628 or 631, 626) => "Town stairs",
        (615, 616) => "Guest room",
        (626, 627 or 628) => "Residential district",
        (619, 632) => "Mayor's house approach",
        (619, 633) => "Rehearsal stage",
        (611, 620) => "Solar array walkway",
        (634, 622) => "Walkway beside the solar panels",
        (634, 620) or (620, 611) => "Railway walkway",
        (620 or 622, 634) => "Festival grounds",
        (625, 630) => "Overlook",
        (626, 615) => "Hotel",
        (626, 631) => "Fishing docks",
        (627 or 628, 617) => "Repair shop",
        (628, 629) => "Residential square",
        (632 or 633 or 635, 636) => "Mayor's house",
        (636, 637) => "Stairs up",
        (637, 636) => "Stairs down",
        (933, 934) or (945, 934) => "Dome passage",
        (934, 933) => "Dome entrance",
        (934, 945) => "Dome and elevator",
        (945, 936) => "Elevator",
        (937, 938) => "Hotel",
        (938, 939) => "Hotel room",
        (935 or 937 or 944, 943) => "Village path",
        (938 or 943, 937) => "Village entrance",
        (943, 935) => "Elder's house",
        (942 or 943 or 940, 944) => "Pond path",
        (944, 940) => "Workshop entrance",
        (944, 942) => "Artisan's house",
        (644, 667) => "Village trail",
        (644 or 646 or 654, 669) => "Town square",
        (646, 648) or (654, 657) => "Stairs up",
        (648, 646) or (657, 654) => "Stairs down",
        (665, 667) => "Village trail",
        (667, 644) or (669, 644) => "Crossroads",
        (667, 665) => "Shop street",
        (669, 646) => "Vacant house",
        (669, 654) => "Pub",
        (712, 677) => "Front gate",
        (677, 712) => "Front grounds",
        (677, 679) => "Inner gate",
        (679, 677) => "Outer gate",
        (679, 685) => "Main hall",
        (685, 679) => "Inner gate",
        (685, 686) => "North hallway",
        (686, 685) => "Main hall",
        (686, 690) => "Stairway",
        (690, 686) => "North hallway",
        (690, 691) => "Upper hallway",
        (691, 690) => "Stairway down",
        (691, 702) => "Reception room",
        (702, 691) => "Upper hallway",
        (717, 736) => "Hotel lobby",
        (720, 752) => "Station hall",
        (721, 726) => "Mansion grounds",
        (722 or 724, 721) => "Mansion entry",
        (724 or 726, 722 or 723) => "Mansion sitting room",
        (725, 721) or (727, 725) => "Mansion study",
        (725, 727) => "Secret staircase",
        (726, 721) => "Mansion door",
        (726, 761) => "City street",
        (728, 729) => "Gateway arch",
        (728, 743) => "Presidential Residence",
        (728, 751) or (761, 751) => "Parade route",
        (729, 728) => "Gateway plaza",
        (729, 731) or (730, 732) => "City gate",
        (729 or 730, 734) => "Gatehouse door",
        (731, 729) or (732, 730) => "Gate arch",
        (732 or 759, 757) => "City square",
        (736, 717) => "Hotel bar",
        (736, 737) => "Guest room",
        (737, 736) => "Hotel lobby",
        (741, 736) => "Galbadia Hotel",
        (757, 732) => "City gate",
        (757, 759) => "Main street",
        (742, 743) => "Presidential Residence",
        (743, 728) or (744, 728) => "Gateway plaza",
        (743, 742) => "Shopping street",
        (743 or 751 or 760, 761) => "Mansion street",
        (746, 749) => "Residence roof",
        (746, 767) => "Sorceress's room",
        (767, 746) => "Residence hallway",
        (747, 748) => "Roof access",
        (748, 747) => "Manhole and parked car",
        (748, 749) => "Residence roof",
        (749, 746) => "Residence hallway",
        (749, 748) => "Roof access",
        (750, 760) => "City street",
        (751, 728) => "Gateway plaza",
        (752, 720) => "Train platforms",
        (752, 753) => "Station yard",
        (753, 752) => "Station hall",
        (753, 756) => "City square",
        (756, 753) => "Station yard",
        (759, 741) => "Hotel street",
        (760, 750) => "Car rental",
        (761, 726) => "Mansion gate",
        (761, 743) => "Presidential Residence",
        (761, 760) => "City street",
        (769, 770) => "Control room annex",
        (770, 769) or (781, 769) => "Control room",
        (770, 778) => "Entrance hall shortcut",
        (771, 779) => "Catwalk",
        (772 or 777 or 780, 781) => "Missile Base junction",
        (774, 775) => "Parking lot",
        (775, 774) => "Base gate",
        (775 or 779, 778) => "Entrance hall",
        (778, 775) => "Parking lot",
        (778, 779) => "Catwalk",
        (779, 771) => "Circuit room",
        (779 or 781, 780) => "Connecting corridor",
        (780, 779) => "Catwalk",
        (781, 772) => "Missile storage room",
        (781 or 782, 777) => "Missile launcher room",
        (788 or 789 or 790, 783) => "Room exit",
        (791, 787) => "Chamber exit",
        (792, 783) => "Tomb entrance",
        (793, 807) => "Basement passage",
        (794, 813) => "Upper corridor",
        (808, 809) => "Bridge crossing",
        (811, 812) => "Crane room",
        (812, 805) => "Control room",
        (812, 813) => "Upper corridor",
        (812, 816) => "Roof stairs",
        (813, 794) => "Prison stairs",
        (813, 812) => "Crane room",
        (815, 808) => "Bridge",
        (816, 815) => "Prison roof",
        (823 or 836 or 840, 844) => "Upper cargo bay walkway",
        (825 or 844, 823) => "Air room",
        (836 or 837, 838) => "Side hangar",
        (838 or 842 or 844, 836) => "Cargo bay",
        (836 or 829, 842) => "Lower corridor",
        (829 or 832 or 844, 840) => "Lift corridor",
        (840 or 842, 829) => "Entrance corridor",
        (840, 832) => "Passenger cabin",
        (830 or 831 or 834 or 845, 841) => "Lift corridor",
        (841 or 843, 830) => "Entrance corridor",
        (830 or 837, 843) => "Lower corridor",
        (838 or 843 or 845, 837) => "Cargo bay",
        (841 or 837, 845) => "Upper cargo bay walkway",
        (862, 863) => "Control room walkway",
        (862, 874) => "Passageway from the control room",
        (863, 862) => "Control room",
        (864, 861) => "Arrival airlock",
        (864, 866) => "Locker room airlock",
        (865, 875) => "Passageway from the residential zone",
        (866, 875) => "Passageway from the locker room",
        (867, 868) => "Green door",
        (867, 873) => "Passageway from the medical room",
        (868, 867) => "Medical room",
        (870, 871) => "Pod chamber",
        (871, 870) => "Escape pod corridor",
        (873, 861) => "Arrival airlock",
        (873, 867) => "Medical room",
        (873, 874) => "Passageway toward the stairs",
        (874, 862) => "Control room",
        (874, 873) => "Passageway toward the medical room",
        (874, 875) => "Stairs",
        (875, 865) => "Residential zone",
        (875, 866) => "Locker room",
        (875, 874) => "Passageway down the stairs",
        (817, 819) or (818, 819) or (820, 817) => "Forest path",
        (817, 820) or (821, 820) => "Forest clearing",
        (819, 817) => "Brook",
        (819, 818) => "Forest entrance",
        (820, 821) => "Roadside clearing",
        (892, 893) => "Briefing car",
        (892, 894) => "Second car",
        (893, 892) => "Front car",
        (894, 892) => "Front car",
        (894, 895) => "Third car",
        (895, 894) => "Second car",
        (897, 898) => "Alley stairs",
        (897, 912) => "Pub",
        (898, 897) => "Back alley",
        (898, 926) => "TV station walkway",
        (899, 916) => "Hotel street",
        (900, 901) => "Guest room",
        (900, 916) => "Hotel street",
        (901, 900) => "Hotel lobby",
        (904 or 907, 908) => "Timber Maniacs reception",
        (908, 904) => "Editorial office",
        (908, 907) => "Side room",
        (908, 920) => "Timber Maniacs street",
        (909, 923) => "Railway walkway",
        (910, 911) => "Upstairs",
        (910, 920) => "Timber Maniacs street",
        (911, 910) => "Downstairs",
        (912, 897) => "Back alley",
        (912, 922) => "Pub entrance",
        (916, 899) => "Town gate",
        (916, 900) => "Timber Hotel",
        (916, 917) or (918, 917) => "Railway bridge",
        (917, 916) => "Hotel street",
        (917, 918) => "Station platform",
        (918, 919) => "Pet Shop street",
        (919, 918) => "Station platform",
        (918, 920) or (921, 920) => "Timber Maniacs street",
        (920, 908) => "Timber Maniacs",
        (920, 910) => "Residence",
        (920, 918) => "Station platform",
        (920, 921) or (922 or 923, 921) => "Railway bridge",
        (921, 922) => "Pub stairs",
        (921, 923) => "Railway walkway",
        (922, 912) => "Timber Pub",
        (923, 909) => "Residence",
        (923, 924) => "Train platform",
        (924, 923) => "Railway walkway",
        (926, 927) => "TV station entrance",
        (926, 898) => "Alley stairs",
        (927, 913) => "TV studio",
        (927, 926) => "TV station walkway",
        _ => null
    };

    private static FieldPoint Position(byte[] data, int offset) =>
        new FieldPoint(Short(data, offset), Short(data, offset + 2), Short(data, offset + 4));
    private static short Short(byte[] data, int offset) => BitConverter.ToInt16(data, offset);
    private static ushort Word(byte[] data, int offset) => BitConverter.ToUInt16(data, offset);
}

internal readonly struct FieldCamera
{
    private readonly FieldPoint right, down, depth, translation;
    private readonly double zoom, originX, originY;
    internal bool Valid => Dot(right, right) > 0.000625 && Dot(down, down) > 0.000625 &&
        Dot(depth, depth) > 0.000625 && zoom > 0 && zoom < 16384;

    internal FieldCamera(byte[] data, double originX, double originY)
    {
        right = Axis(data, 0);
        down = Axis(data, 6);
        depth = Axis(data, 12);
        translation = new FieldPoint(BitConverter.ToInt32(data, 20), BitConverter.ToInt32(data, 24),
            BitConverter.ToInt32(data, 28));

        zoom = BitConverter.ToUInt16(data, 36);
        this.originX = originX;
        this.originY = originY;
    }

    internal static bool TryRead(GuestMemory memory, byte[] data, out FieldCamera view, out short scroll)
    {
        view = default;
        scroll = 0;
        if (!memory.Byte(0x01CE4906, out byte cameraIndex) || cameraIndex > 1 ||
            !memory.Dword(0x01CE4C80, out uint active) ||
            !memory.Dword(0x01CF3DAC, out uint cameraSlot) || !memory.Dword(cameraSlot, out uint fieldCameras) ||
            active != fieldCameras + 40u * cameraIndex || !memory.Read(active, data, data.Length) ||
            !memory.Dword(0x01CF3D50, out uint centerX) || !memory.Dword(0x01CF3D54, out uint centerY) ||
            !memory.Word(0x01CE4788u + 28u * cameraIndex, out ushort scrollX) ||
            !memory.Word(0x01CE478Au + 28u * cameraIndex, out ushort scrollY) ||
            !memory.Byte(0x01CE4885, out byte shakeX) || !memory.Byte(0x01CE4893, out byte shakeY))
            return false;

        scroll = (short)scrollX;
        double originX = unchecked((int)centerX) + BitConverter.ToInt16(data, 0x20) - scroll + (sbyte)shakeX;
        double originY = unchecked((int)centerY) + BitConverter.ToInt16(data, 0x22) - (short)scrollY + (sbyte)shakeY;
        view = new FieldCamera(data, originX, originY);
        return view.Valid;
    }


    internal bool Contains(FieldPoint point) => TryProject(point, out double x, out double y) &&
        x is >= 0 and <= 320 && y is >= 0 and <= 224;

    internal bool ContainsBackgroundBox(double left, double top, double right, double bottom) =>
        left + originX >= 0 && right + originX <= 320 && top + originY >= 0 && bottom + originY <= 224;

    internal bool TryProject(FieldPoint point, out double x, out double y)
    {
        double z = Dot(point, depth) + translation.Z;
        x = y = 0;
        if (z <= 1) return false;
        x = (Dot(point, right) + translation.X) * zoom / z + originX;
        y = (Dot(point, down) + translation.Y) * zoom / z + originY;
        return true;
    }

    internal bool TryProjectModelRoot(int x, int y, int z, out double screenX, out double screenY)
    {
        screenX = screenY = 0;
        if (z <= zoom / 2) return false;
        int depth = Math.Min(z, ushort.MaxValue);
        screenX = x * zoom / depth + originX;
        screenY = y * zoom / depth + originY;
        return screenX is >= 0 and <= 320 && screenY is >= 0 and <= 224;
    }

    private static FieldPoint Axis(byte[] data, int offset) =>
        new FieldPoint(BitConverter.ToInt16(data, offset) / 4096.0, BitConverter.ToInt16(data, offset + 2) / 4096.0,
            BitConverter.ToInt16(data, offset + 4) / 4096.0);
    private static double Dot(FieldPoint a, FieldPoint b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
}

