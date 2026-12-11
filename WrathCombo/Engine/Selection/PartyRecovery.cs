using System;
using System.Collections.Generic;
using System.Numerics;

namespace WrathCombo.Engine.Selection;

internal readonly record struct PartyRecoveryMember(Vector3 Position, float Radius, float Health, bool Eligible);
internal readonly record struct PartyRecoveryPlan(int Nearby, int Injured, float Health)
{
    // Three in a full party, two in a light party; one injured ally remains ST.
    internal bool PreferArea => Injured >= Math.Max(2, Math.Min(3, (Nearby + 1) / 2));
}

internal static class PartyRecovery
{
    internal static PartyRecoveryPlan Evaluate(Vector3 caster, float radius, IEnumerable<PartyRecoveryMember> party)
    {
        int nearby = 0, injured = 0;
        float health = 0;
        foreach (var member in party)
        {
            if (!member.Eligible || !float.IsFinite(member.Health) || member.Health <= 0 ||
                Vector3.Distance(caster, member.Position) > radius + member.Radius) continue;
            float hp = Math.Clamp(member.Health, 0, 100);
            nearby++; health += hp;
            if (hp < 90) injured++;
        }
        return new(nearby, injured, nearby == 0 ? 100 : health / nearby);
    }
}
