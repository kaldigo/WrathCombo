namespace WrathCombo.Engine;

// Holds one existing rotation policy during an active mudra sequence.
internal sealed class PvPAreaChoice
{
    internal static uint RouteInput(uint input, bool area) => input == 1000015 ? area ? 1000001u : 1000000u : input;
    private bool area;
    private bool confirmed, seen;
    private long acceptedAt;
    internal void Confirm(bool mode, long now)
    {
        area = mode;
        confirmed = true;
        seen = false;
        acceptedAt = now;
    }
    internal bool Preview(bool automatic, bool mudraActive, int eligibleEnemies, long now)
    {
        if (!automatic) return false;
        if (confirmed && now >= acceptedAt && now - acceptedAt < 10000 &&
            (mudraActive || !seen && now - acceptedAt < 1000)) return area;
        return eligibleEnemies >= 2;
    }
    internal void Tick(bool mudraActive, long now)
    {
        if (!confirmed) return;
        if (mudraActive) seen = true;
        if (now < acceptedAt || now - acceptedAt >= 10000 || !mudraActive && (seen || now - acceptedAt >= 1000))
            Reset();
    }
    internal bool Select(bool automatic, bool mudraActive, int eligibleEnemies)
    {
        if (!automatic) { Reset(); return false; }
        if (!mudraActive) area = eligibleEnemies >= 2;
        return area;
    }
    internal void Reset() => area = confirmed = seen = false;
}
