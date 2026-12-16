using System.Linq;
using WrathCombo.Core;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathFork.Contract;
using WrathCombo.Combos.PvE;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Extensions;
using WrathCombo.Native;
using static WrathCombo.Combos.PvP.DNCPvP.Config;
using static WrathCombo.Window.Functions.UserConfig;

namespace WrathCombo.Combos.PvP;

internal static class DNCPvP
{
    #region IDS
    internal class Role : PvPPhysRanged;
    internal const uint
        FountainCombo = 54,
        Cascade = 29416,
        Fountain = 29417,
        ReverseCascade = 29418,
        Fountainfall = 29419,
        SaberDance = 29420,
        StarfallDance = 29421,
        HoningDance = 29422,
        HoningOvation = 29470,
        FanDance = 29428,
        CuringWaltz = 29429,
        EnAvant = 29430,
        ClosedPosition = 29431,
        Contradance = 29432,
        DanceOfTheDawn = 41472;
    
    internal class Buffs
    {
        internal const ushort
            EnAvant = 2048,
            FanDance = 2052,
            Bladecatcher = 3159,
            FlourishingSaberDance = 3160,
            StarfallDance = 3161,
            HoningDance = 3162,
            Acclaim = 3163,
            HoningOvation = 3164,
            ClosedPosition = 2026,
            SoloStep = 4313;
    }
    #endregion

    #region Config
    public static class Config
    {
        public static UserInt
            DNCPvP_EagleThreshold = new("DNCPvP_EagleThreshold"),
            DNCPvP_WaltzThreshold = new("DNCWaltzThreshold"),
            DNCPvP_EnAvantCharges = new("DNCPvP_EnAvantCharges");
        
        internal static void Draw(Preset preset)
        {
            switch (preset)
            {
                case Preset.DNCPvP_BurstMode_CuringWaltz:
                    DrawSliderInt(0, 90, DNCPvP_WaltzThreshold, "Curing Waltz HP% - caps at 90 to prevent waste.");
                    break;

                case Preset.DNCPvP_BurstMode_Dash:
                    DrawSliderInt(0, 3, DNCPvP_EnAvantCharges, "How many to save for manual");
                    break;

                case Preset.DNCPvP_Eagle:
                    DrawSliderInt(0, 100, DNCPvP_EagleThreshold, "Target HP percent threshold to use Eagle Eye Shot Below.");
                    break;
            }
        }
    }
    #endregion

    internal class DNCPvP_BurstMode : CustomCombo
    {
        protected internal override Preset Preset => Preset.DNCPvP_BurstMode;

        protected override uint Invoke(uint actionID)
        {
            if (!CustomActionHelper.OneButtonRotationChecker(actionID, CustomActionType.SingleTargetDPS, Cascade, ReverseCascade, Fountain, Fountainfall))
                return actionID;

            #region Variables
            bool starfallDanceReady = !GetCooldown(StarfallDance).IsCooldown;
            bool starfallDance = LocalPlayer.HasStatus(Buffs.StarfallDance);
            bool curingWaltzReady = !GetCooldown(CuringWaltz).IsCooldown;
            bool honingDanceReady = !GetCooldown(HoningDance).IsCooldown;
            var acclaimStacks = LocalPlayer.Status(Buffs.Acclaim).Stacks;
            bool canWeave = CanWeave();
            var HP = PlayerHealthPercentageHp();
            bool enemyGuarded = CurrentTarget.HasStatus(PvPCommon.Buffs.Guard, true);
            #endregion

            if(PvPIntentRouting.Active && LocalPlayer.HasStatus(Buffs.Acclaim))
                return acclaimStacks < 4 ? All.Cease :
                    PvPIntentRouting.BoundRelease(actionID, HoningDance, OriginalHook(HoningDance));

            bool managed=PvpMatch.Active && PvPIntentRouting.DamageInput;
            if (managed && LocalPlayer.HasStatus(Buffs.HoningDance)) return All.Cease;

            // Honing Dance Option
            if (IsEnabled(Preset.DNCPvP_BurstMode_Partner) && ActionReady(ClosedPosition) && !LocalPlayer.HasStatus(Buffs.ClosedPosition) & GetPartyMembers().Count > 1)
            {
                if (!Options.Enabled(Feature.PvPDncPartnerRecipient)) return ClosedPosition;
                // Validate the PvP action against the same ally used for execution.
                var partner = GetPartyMembers().Select(member => member.GameObject)
                    .Where(p => p != null && p.IsNotThePlayer() && !p.IsDead && p.IsTargetable && p.CanUseOn(ClosedPosition))
                    .OrderByDescending(p => p == CurrentTarget).FirstOrDefault();
                if (partner != null) return ClosedPosition.Retarget(actionID, partner);
            }

            if (managed)
            {
                if (canWeave && IsEnabled(Preset.DNCPvP_BurstMode_CuringWaltz) && curingWaltzReady &&
                    (HP<=DNCPvP_WaltzThreshold || GetPartyMembers().Any(p=>p.GameObject is {} ally &&
                     !ally.IsDead && GetTargetHPPercent(ally)<=DNCPvP_WaltzThreshold && GetTargetDistance(ally)<=3)))
                    return OriginalHook(CuringWaltz);

                bool primed=LocalPlayer.HasStatus(Buffs.FlourishingSaberDance);
                bool empowered=LocalPlayer.HasStatus(Buffs.EnAvant);
                if (HasTarget() && !enemyGuarded)
                {
                    if (canWeave && Options.Enabled(Feature.PvPDncFanInitiation) && ActionReady(FanDance) &&
                        InActionRange(FanDance)) return OriginalHook(FanDance);

                    uint earned=PvpActionPolicy.Earned(
                        primed && LocalPlayer.HasStatus(Buffs.SoloStep) && ActionReady(DanceOfTheDawn),
                        primed && ActionReady(SaberDance),
                        empowered && ActionReady(Fountainfall), empowered && ActionReady(ReverseCascade));
                    if (earned!=0 && InActionRange(earned)) return earned;

                    if (canWeave && IsEnabled(Preset.DNCPvP_BurstMode_Dash) && ActionReady(EnAvant) &&
                        PvpMatch.DancerDash(GetRemainingCharges(EnAvant),DNCPvP_EnAvantCharges,
                            primed || empowered, LocalPlayer.HasStatus(Buffs.Bladecatcher)))
                        return EnAvant;
                }
            }

            if (IsEnabled(Preset.DNCPvP_Eagle) && PvPPhysRanged.CanEagleEyeShot() && (PvPCommon.TargetImmuneToDamage() || GetTargetHPPercent() <= DNCPvP_EagleThreshold))
                return PvPPhysRanged.EagleEyeShot;

            if (IsEnabled(Preset.DNCPvP_BurstMode_HoningDance) && honingDanceReady && HasTarget() && GetTargetDistance() <= 5 && !enemyGuarded)
            {
                if (LocalPlayer.HasStatus(Buffs.Acclaim) && acclaimStacks < 4)
                    return All.Cease;

                if (Options.Enabled(Feature.PvPDncHoningInitiation) || LocalPlayer.HasStatus(Buffs.Acclaim))
                    return HoningDance;
            }

            if (!managed && canWeave)
            {
                // Curing Waltz Option
                if (IsEnabled(Preset.DNCPvP_BurstMode_CuringWaltz) && curingWaltzReady && (HP <= DNCPvP_WaltzThreshold ||
                    PvPIntentRouting.Active && GetPartyMembers().Any(p=>p.GameObject is {} ally && !ally.IsDead &&
                        GetTargetHPPercent(ally)<=DNCPvP_WaltzThreshold && GetTargetDistance(ally)<=3)))
                    return OriginalHook(CuringWaltz);

                // Fan Dance weave
                if (Options.Enabled(Feature.PvPDncFanInitiation) && IsOffCooldown(FanDance) && InActionRange(FanDance) && !enemyGuarded) // 2y below max to avoid waste
                    return OriginalHook(FanDance);

                if (IsEnabled(Preset.DNCPvP_BurstMode_Dash) && !LocalPlayer.HasStatus(Buffs.EnAvant) && GetRemainingCharges(EnAvant) > DNCPvP_EnAvantCharges)
                    return EnAvant;
            }

            // Starfall Dance
            if (Options.Enabled(Feature.PvPDncStarfallInitiation) && !starfallDance && starfallDanceReady && InActionRange(StarfallDance) && !enemyGuarded) // 5y below max to avoid waste
                return OriginalHook(StarfallDance);

            if (ActionReady(DanceOfTheDawn))
                return DanceOfTheDawn;

            if (ActionReady(SaberDance))
                return SaberDance;

            if (ActionReady(Fountainfall))
                return Fountainfall;

            if (ActionReady(ReverseCascade))
                return ReverseCascade;

            if (ActionReady(Fountain))
                return Fountain;

            return Cascade;
        }
    }
}
