using System;

namespace Ff8.Accessibility.Navigation;

// Retain identity, never a stale destination. Only a currently reachable,
// enabled actor can supply a route or an interaction prompt.
internal sealed class ActorFollow
{
    private readonly int field, stage, id, script, model;
    private long? missing;
    internal bool Paused => missing.HasValue;

    internal ActorFollow(FieldSnapshot frame, FieldTarget t)
    {
        field = frame.Id;
        stage = frame.StoryProgress;
        id = t.Id;
        script = t.Script;
        model = t.ActorModel;
    }

    // These three roaming scripts use HIDE / WAIT 1800 / SHOW between runs.
    // Other actors called "Running boy" do not have a card interaction.
    internal static bool CardRunner(int room, int entry, int model) =>
        (room, entry, model) is (165, 97, 18) or (167, 60, 11) or (174, 63, 11);

    internal bool Matches(FieldSnapshot frame, FieldTarget t) =>
        field == frame.Id && id == t.Id && script == t.Script &&
        model == t.ActorModel && t.Kind == CueKind.Person;

    internal bool CanPause(FieldSnapshot frame, long now)
    {
        if (field != frame.Id || stage != frame.StoryProgress || frame.Targets.Exists(t => t.Id == id))
            return false;
        missing ??= now;
        // Short tolerance for a frame between walkmesh triangles. Only wait
        // a full patrol interval if the original runner is still in its slot.
        return now - missing.Value < (frame.HiddenRunner == id && CardRunner(field, script, model) ? 130000 : 400);
    }

    internal void Resume() => missing = null;
}
