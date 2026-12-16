using System;
using System.Numerics;

namespace WrathCombo.Engine.Selection;

internal sealed class MatchExecution
{
    private bool completed;
    private (uint Action, ulong Target, uint Status) failure;
    private long retryAt;
    private int failures;

    internal void Complete() => completed=true;
    internal void Reset() { completed=false; ClearRetry(); }
    internal void ClearRetry() { failure=default; retryAt=0; failures=0; }
    internal bool CanRun(bool display) => !completed && !display;

    // Retry only the same unsuccessful action/recipient/status more slowly.
    // A changed status, emergency action or manual input must remain responsive.
    internal bool Ready(uint action, ulong target, uint status, long now) =>
        failure != (action,target,status) || now>=retryAt;

    internal void Result(uint action, ulong target, uint status, long now, bool accepted)
    {
        if (accepted) { ClearRetry(); return; }
        failures=failure==(action,target,status) ? Math.Min(3,failures+1) : 1;
        failure=(action,target,status);
        retryAt=now+(failures switch { 1=>350, 2=>750, _=>1500 });
    }
}

internal static class PvpActionPolicy
{
    internal static bool Destination(Vector3 from, Vector3 enemy, float facing, bool backward, out Vector3 to)
    {
        var delta=enemy-from;
        delta.Y=0;
        to=from;
        if (delta.LengthSquared()<.01f || !float.IsFinite(facing)) return false;
        var direction=backward ? -Vector3.Normalize(delta) : new Vector3(MathF.Sin(facing),0,MathF.Cos(facing));
        to=from+direction*(backward ? 15 : 10);
        float after=Vector3.Distance(to,enemy);
        // A lateral dash is useful too. Keep the empowered attack in reach.
        return float.IsFinite(after) && after<=(backward ? 25 : 15);
    }

    internal static bool Landing(MatchMode mode, int before, int after, int enemies, bool pressured) =>
        enemies==0 || after<=0 || after<=before && (after<before || !pressured) ||
        !pressured && after <= (mode==MatchMode.Frontline ? 1 : 2);

    internal static bool SpendDash(uint charges,int reserve,bool primed,bool building,bool burst) =>
        !primed && charges>Math.Max(0,reserve) && (charges>1 || building || burst);

    internal static uint Earned(bool dawn,bool saber,bool fountainfall,bool reverse) =>
        dawn ? 41472u : saber ? 29420u : fountainfall ? 29419u : reverse ? 29418u : 0u;
}
