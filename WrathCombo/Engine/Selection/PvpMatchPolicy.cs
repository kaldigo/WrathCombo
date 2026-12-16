using System;

namespace WrathCombo.Engine.Selection;

internal enum MatchMode { None, Frontline, Conflict }
internal enum Rescue { None, HoldGuard, Purify, Guard, Recover }
internal readonly record struct Threat(int Hp, int Max, int Mp, int Lost, int Focus, int Casting, int Allies, int Enemies,
    bool Guarded, bool HardControl, bool Snared, bool Mitigated, bool Immune);
internal readonly record struct MatchTarget(float Distance, float Health, uint Mp, int Focus, int Exposure, int Hits,
    bool Marked, bool Stop, bool Retained, bool ThreateningParty, bool GuardSpent, bool Contested, bool Player);

internal static class PvpMatchPolicy
{
    internal const int Cost = 2000, Heal = 16000;
    internal static MatchMode Mode(uint territory) => territory switch
    {
        376 or 431 or 554 or 888 or 1273 or 1313 => MatchMode.Frontline,
        1032 or 1033 or 1034 or 1058 or 1059 or 1060 or 1116 or 1117 or 1138 or 1139 or 1293 or 1294 or 1357 or 1358 => MatchMode.Conflict,
        _ => MatchMode.None
    };

    internal static bool Objective(MatchMode mode,uint nameId) => mode switch
    {
        MatchMode.Conflict => nameId==11350,
        MatchMode.Frontline => nameId is >=4822 and <=4837 or >=4840 and <=4845,
        _ => false
    };

    internal static bool CanRetry(ulong? id,ulong excluded,bool deliberate,bool fallback,bool automatic) =>
        id.HasValue && excluded==0 && (automatic || !deliberate || fallback);

    internal static float AllyHealth(float hp,int attackers) =>
        hp <= .25f ? hp-.25f : hp-Math.Min(3,attackers)*.07f;

    internal static int Threshold(string key,int configured,bool pressure)
    {
        // Zero is a valid value for charge counts, distances and option indexes.
        if (configured>0) return configured;
        return key switch
        {
            "EmergencyHealThreshold" or "ASTPvP_Burst_HealThreshold" or "WHMPvP_Burst_HealsThreshold" or
                "SCHPvP_AdloThreshold" or "SGEPvP_KardiaThreshold" => 72,
            "EmergencyGuardThreshold" => pressure ? 50 : 30,
            "PurifyMPThreshold" => Cost,
            "NINPvP_Meisui_ST" or "NINPvP_Meisui_AoE" or "DNCWaltzThreshold" or "RPRPvPArcaneCircleOption" or
                "GNBPvP_CorundumThreshold" or "SMNPvP_RadiantAegisThreshold" or "SAMPvP_Chiten_PlayerHP" or
                "RDMPvP_Forte_PlayerHP" or "PCTPvP_TemperaHP" or "BLMPvP_ElementalWeave_PlayerHP" or
                "WARPvP_RampartThreshold" or "PLDPvP_RampartThreshold" or "DRKPvP_RampartThreshold" or
                "GNBPvP_RampartThreshold" => pressure ? 75 : 55,
            "BRDPvP_HarmonicArrowCharges" => 1,
            "DRGPvP_LOTD_Duration" => 2,
            "ShadowbringerThreshold" => 55,
            "GNBPvP_BlastingZoneThreshold" or "DRGPvP_CS_HP_Threshold" => 50,
            _ when key.EndsWith("PvP_SmiteThreshold",StringComparison.Ordinal) => 32,
            _ when key.EndsWith("PvP_EagleThreshold",StringComparison.Ordinal) => 38,
            _ when key.EndsWith("PvP_DiabrosisThreshold",StringComparison.Ordinal) ||
                key.EndsWith("PvP_PhantomDartThreshold",StringComparison.Ordinal) => 68,
            _ => configured
        };
    }

    internal static bool Pressure(MatchMode mode, Threat t) =>
        t.Focus >= (mode == MatchMode.Frontline ? 2 : 3) || t.Casting >= 2 ||
        t.Lost >= t.Max * .23 || t.Focus > 0 && t.Enemies > t.Allies + 3;

    internal static Rescue Decide(MatchMode mode, Threat t, bool cleanse, bool guard, bool recover)
    {
        if (mode == MatchMode.None || t.Hp <= 0 || t.Max <= 0) return Rescue.None;
        if (t.Guarded) return Rescue.HoldGuard;
        if (t.Immune) return Rescue.None;
        bool pressure = Pressure(mode,t);
        bool exposed = pressure || t.Focus > 0 || t.Lost > 0;
        if (cleanse && t.Mp >= Cost && (t.HardControl || t.Snared && pressure && t.Hp < .8*t.Max))
            return Rescue.Purify;
        if (t.HardControl) return Rescue.None;
        double estimate = Math.Max(t.Lost * .8, t.Max * Math.Min(.65, t.Focus * .085 + t.Casting * .12));
        if (t.Mitigated) estimate *= .7;
        bool fatal = t.Hp <= estimate + t.Max*.08;
        bool urgent = fatal || t.Hp <= t.Max * (mode == MatchMode.Frontline ? .4 : .32);
        bool canHeal = recover && t.Mp >= Cost;
        if (guard && exposed && (fatal || pressure && t.Hp <= t.Max * (mode == MatchMode.Frontline ? .64 : .52)
            || urgent && (!canHeal || t.Focus >= 2))) return Rescue.Guard;
        if (canHeal && (urgent || (t.Max - t.Hp >= Heal && (exposed || t.Hp <= t.Max*.6)) ||
            pressure && t.Max - t.Hp >= Heal*.75) && (t.Mp >= 2*Cost || pressure || urgent || t.Hp < .5*t.Max))
            return Rescue.Recover;
        return Rescue.None;
    }

    internal static double Score(MatchMode mode, MatchTarget t)
    {
        bool large = mode == MatchMode.Frontline;
        if (t.Stop) return -10000;
        return (t.Player ? 0 : -75) + (t.Marked ? 75 : 0) + Math.Min(t.Focus,4)*(large ? 12 : 19)
            + (1-t.Health)*40 + (t.Mp < Cost ? 12 : 0) + (t.GuardSpent ? 9 : 0)
            + (t.ThreateningParty ? 10 : 0) + (t.Contested ? 13 : 0)
            + (t.Retained ? (large ? 11 : 19) : 0) + Math.Min(t.Hits,8)*(large ? 12 : 5)
            - t.Distance*(large ? 1.1 : .65) - Math.Max(0,t.Exposure)*(large ? 6 : 3);
    }

    internal static bool Commit(MatchMode mode, float distance, int exposure, Threat t, bool deliberate) =>
        deliberate || distance <= 3 || !Pressure(mode,t) && t.Hp > t.Max*.45 &&
        exposure <= (mode == MatchMode.Frontline ? 0 : 1) && distance <= (mode == MatchMode.Frontline ? 8 : 15);

    internal static bool Burst(MatchMode mode, float hp, int focus, bool marked, int hits, bool guarded) =>
        !guarded && (marked || hp <= .65f || focus >= 1 || hits >= (mode == MatchMode.Frontline ? 3 : 2));
}
