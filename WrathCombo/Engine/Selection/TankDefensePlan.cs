namespace WrathCombo.Engine.Selection;

// Offensive target and boss classification deliberately are not inputs.
internal readonly record struct TankPressure(int Attackers, int CloseAttackers, float Health, bool IncomingBuster, float? Impact);
internal static class TankDefensePlan
{
    internal static bool Pressure(TankPressure p) => p.CloseAttackers >= 2 ||
        p.IncomingBuster && (p.Impact is null || p.Impact <= 7) || p.Attackers > 0 && p.Health <= 80;
    internal static bool Short(TankPressure p) => p.CloseAttackers >= 2 ||
        p.IncomingBuster && (p.Impact is null || p.Impact <= 3.5f) || p.Attackers > 0 && p.Health <= 80;
    internal static bool Recovery(TankPressure p, float threshold) => p.Health < threshold;
    internal static bool Long(bool covered, bool recent, bool emergency, bool largeCooling, float largeElapsed, bool rampartCooling, float rampartElapsed)
        => !recent && (emergency || !covered && (largeCooling ? largeElapsed >= 30 : !rampartCooling || rampartElapsed >= 60));
}
