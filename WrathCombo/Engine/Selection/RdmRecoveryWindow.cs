using System;

namespace WrathCombo.Engine.Selection;

internal sealed class RdmRecoveryWindow
{
    internal static bool Pending(uint cast, bool queued, uint queuedAction, float recoveryAge) =>
        IsRecovery(cast) || queued && IsRecovery(queuedAction) || recoveryAge is >= 0 and < .8f;
    private static bool IsRecovery(uint action) => action is 7514 or 29729 or 33862 or 46939;
    private long lastRecovery = long.MinValue, coveredHit = long.MinValue;
    internal void Reset() { lastRecovery = coveredHit = long.MinValue; }
    internal bool AllowForecast(float? hit, float recoveryAge, long now)
    {
        if (hit is { } value && (!float.IsFinite(value) || value < 0)) return false;
        if (recoveryAge is >= 0 and < 2 && float.IsFinite(recoveryAge))
        {
            long recovered = now - (long)(recoveryAge * 1000);
            if (lastRecovery == long.MinValue || recovered > lastRecovery + 100)
            {
                lastRecovery = recovered;
                if (hit is >= 0 && float.IsFinite(hit.Value)) coveredHit = now + (long)(hit.Value * 1000);
            }
        }
        return hit is null || coveredHit == long.MinValue || Math.Abs(now + (long)(hit.Value * 1000) - coveredHit) > 750;
    }
}
