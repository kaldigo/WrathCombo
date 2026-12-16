using System;
using System.Collections.Generic;
using System.Linq;

namespace WrathCombo.Engine.Selection;

internal readonly record struct SurvivalRisk(float Health, float Shield, float Loss, float Seconds)
{
    internal bool Lethal => float.IsFinite(Loss) && Loss > 0 && Health + Shield <= Loss;
}
internal readonly record struct SurvivalOption(uint Action, float Reduction, float Heal, float Landing, bool Item = false, ulong Recipient = 0,
    float Recast = 0, float Lock = .7f);
internal static class GunbreakerSurvivalPlan
{
    // Hold the short cooldown through routine healthy pack damage. In an
    // unrestricted party it is an ally reserve, with an explicit self-save exception.
    internal static bool Corundum(TankPressure pressure, bool reserved, SurvivalRisk risk) =>
        risk.Lethal || !reserved && (pressure.IncomingBuster && pressure.Impact is >= 0 and <= 3.5f ||
            pressure.Attackers > 0 && (pressure.Health <= 40 || pressure.Health <= 65 && risk.Loss >= 10));

    internal static SurvivalOption? Save(SurvivalRisk risk, IReadOnlyList<SurvivalOption> options)
    {
        if (!risk.Lethal) return null;
        var usable = options.Where(o => o.Landing <= risk.Seconds && o.Landing >= 0).ToArray();
        // Prefer a single sufficient action, then a combination that fits before
        // impact. A merely-ready potion/HoT must not postpone the only viable invuln.
        foreach (var option in usable)
            if (Survives(risk, [option])) return option;
        for (int count = 2; count <= usable.Length; count++)
            for (int mask = 1; mask < 1 << usable.Length; mask++)
            {
                if (System.Numerics.BitOperations.PopCount((uint)mask) != count) continue;
                var sequence = usable.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
                int gcds = sequence.Count(o => o.Recast > 0);
                float locks = sequence.Sum(o => o.Lock) - sequence.Max(o => o.Lock);
                float extraGcd = gcds > 1 ? (gcds - 1) * Math.Max(0, sequence.Max(o => o.Recast) - .7f) : 0;
                if (sequence.Max(o => o.Landing) + locks + extraGcd <= risk.Seconds && Survives(risk, sequence)) return sequence[0];
            }
        return null;
    }
    private static bool Survives(SurvivalRisk risk, IReadOnlyList<SurvivalOption> options)
    {
        float multiplier = 1, heal = 0;
        foreach (var option in options) { multiplier *= 1 - Math.Clamp(option.Reduction, 0, 1); heal += option.Heal; }
        return risk.Loss * multiplier < Math.Min(100, risk.Health + heal) + risk.Shield;
    }
}
