namespace Ff8.Accessibility.Navigation;

internal sealed class ZoneCues
{
    private long nextApproach;
    private FieldPoint? last;

    internal bool Arrive(int from, int to, long now)
    {
        if (from == -1 || to == -1 || from == to) return false;
        // Each side has its own cue. An entrance takes priority over the
        // near-side cooldown, then covers the immediate return doorway.
        nextApproach = now + 3200;
        last = null;
        return true;
    }

    internal void SetLanding(FieldPoint position) => last ??= position;

    internal bool TryApproach(long now, FieldPoint point)
    {
        if (now < nextApproach && last is FieldPoint recent &&
            recent.Distance(point) < GameNavigation.NearRadius) return false;
        last = point;
        nextApproach = now + 3200;
        return true;
    }
}
