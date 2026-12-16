using WrathCombo.Engine;
using WrathFork.Contract;
using Dalamud.Game.ClientState.Objects.Types;
using WrathCombo.Core;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using static WrathCombo.Window.Functions.UserConfig;
using static WrathCombo.Combos.PvP.SGEPvP.Config;
using WrathCombo.Extensions;
using WrathCombo.Native;

namespace WrathCombo.Combos.PvP;

internal static class SGEPvP
{
    #region IDS
    internal class Role : PvPHealer;
    internal const uint
        Dosis = 29256,
        Phlegma = 29259,
        Pneuma = 29260,
        Eukrasia = 29258,
        Icarus = 29261,
        Toxikon = 29262,
        Kardia = 29264,
        EukrasianDosis = 29257,
        Toxicon2 = 29263,
        Psyche = 41658;

    internal class Debuffs
    {
        internal const ushort
            EukrasianDosis = 3108,
            Toxicon = 3113,
            Lype = 3120;
    }

    internal class Buffs
    {
        internal const ushort
            Kardia = 2871,
            Kardion = 2872,
            Eukrasia = 3107,
            Addersting = 3115,
            Haima = 3110,
            Haimatinon = 3111,
            Mesotes = 3119;
    }
    #endregion

    #region Config
    public static class Config
    {
        public static UserBool
            SGEPvP_BurstMode_KardiaReminder_Retarget = new("SGEPvP_BurstMode_KardiaReminder_Retarget");
        public static UserInt
            SGEPvP_KardiaThreshold = new("SGEPvP_KardiaThreshold"),
            SGEPvP_DiabrosisThreshold = new("SGEPvP_DiabrosisThreshold");

        internal static void Draw(Preset preset)
        {
            switch (preset)
            {
                case Preset.SGEPvP_Diabrosis:
                    DrawSliderInt(0, 100, SGEPvP_DiabrosisThreshold, "Target HP% to use Diabrosis");
                    break;
                
                case Preset.SGEPvP_BurstMode_KardiaReminder:
                    DrawAdditionalBoolChoice(SGEPvP_BurstMode_KardiaReminder_Retarget, "Mobile Kardia Option", "Retarget Kardia according to your heal stack. \nThis will move Kardia around via weaves. Will use Heal stack.(In Wrath Settings)");
                    if (SGEPvP_BurstMode_KardiaReminder_Retarget)
                    {
                        DrawSliderInt(0, 100, SGEPvP_KardiaThreshold, "Minimum HP% to move Kardia. Set to 100% to disable this check. ");
                    }
                    break;
            }
        }
    }
    #endregion       

    internal class SGEPvP_BurstMode : CustomCombo
    {
        protected internal override Preset Preset => Preset.SGEPvP_BurstMode;

        protected override uint Invoke(uint actionID)
        {
            if (!CustomActionHelper.OneButtonRotationChecker(actionID, CustomActionType.SingleTargetDPS, Dosis))
                return actionID;

            if (PvPIntentRouting.Explicit(CombatRequest.Mechanic))
            {
                if (LocalPlayer.HasStatus(Buffs.Eukrasia))
                    return HasBattleTarget() && !PvPCommon.TargetImmuneToDamage() && OriginalHook(Dosis) == EukrasianDosis
                        ? EukrasianDosis : PvE.All.Cease;
                return ActionReady(Eukrasia) ? Eukrasia : PvE.All.Cease;
            }

            if (IsEnabled(Preset.SGEPvP_BurstMode_KardiaReminder) && !LocalPlayer.HasStatus(Buffs.Kardia, true))
            {
                if (PvpMatch.Active && PvPIntentRouting.Active && PvpAllySelection.Active)
                {
                    var ally=PvpAllySelection.Resolve(Kardia);
                    if (ally!=null && ActionReadyForTarget(Kardia,ally.GameObjectId))
                        return PvpAllySelection.Publish(actionID,Kardia,ally,"Kardia on eligible ally");
                }
                else
                {
                    if (!Options.Enabled(Feature.PvPSgeKardiaRecipient)) return Kardia;
                    var recipient = SimpleTarget.Stack.AllyToHealPVP;
                    if (recipient != null && !recipient.IsDead && recipient.CanUseOn(Kardia))
                        return Kardia.Retarget(actionID, recipient);
                }
            }

            if(PvPIntentRouting.Active && IsEnabled(Preset.SGEPvP_BurstMode_Pneuma) && ActionReady(Pneuma))return Pneuma;
            if (!PvPCommon.TargetImmuneToDamage())
            {
                if (IsEnabled(Preset.SGEPvP_Diabrosis) && PvPHealer.CanDiabrosis() && HasTarget() &&
                    GetTargetHPPercent() <= SGEPvP_DiabrosisThreshold)
                    return PvPHealer.Diabrosis;

                // Psyche after Phlegma
                if (IsEnabled(Preset.SGEPvP_BurstMode_Psyche) && ComboTimer > 0 && ComboAction is Phlegma)
                    return Psyche;

                if (IsEnabled(Preset.SGEPvP_BurstMode_Pneuma) && !GetCooldown(Pneuma).IsCooldown)
                    return Pneuma;

                if (IsEnabled(Preset.SGEPvP_BurstMode_Phlegma) && InMeleeRange() && !LocalPlayer.HasStatus(Buffs.Eukrasia) && GetCooldown(Phlegma).RemainingCharges > 0)
                    return Phlegma;

                if (IsEnabled(Preset.SGEPvP_BurstMode_Toxikon2) && LocalPlayer.HasStatus(Buffs.Addersting) && !LocalPlayer.HasStatus(Buffs.Eukrasia))
                    return Toxicon2;

                if (IsEnabled(Preset.SGEPvP_BurstMode_Eukrasia) && !CurrentTarget.HasStatus(Debuffs.EukrasianDosis, true) && GetCooldown(Eukrasia).RemainingCharges > 0 && !LocalPlayer.HasStatus(Buffs.Eukrasia))
                    return Eukrasia;

                if (LocalPlayer.HasStatus(Buffs.Eukrasia))
                    return OriginalHook(Dosis);

                if (IsEnabled(Preset.SGEPvP_BurstMode_Toxikon) && !CurrentTarget.HasStatus(Debuffs.Toxicon) && GetCooldown(Toxikon).RemainingCharges > 0)
                    return OriginalHook(Toxikon);
            }
            if (!PvPIntentRouting.Active && IsEnabled(Preset.SGEPvP_BurstMode_KardiaReminder))
            {
                IGameObject? healTarget = SimpleTarget.Stack.AllyToHealPVP;
                
                if (SGEPvP_BurstMode_KardiaReminder_Retarget && CanWeave() && GetTargetHPPercent(healTarget) <= SGEPvP_KardiaThreshold)
                    return Kardia.Retarget(Dosis, healTarget);
            }
            return Dosis;
        }
    }
    internal class SGEPvP_RetargetKardia : CustomCombo
    {
        protected internal override Preset Preset => Preset.SGEPvP_RetargetKardia;

        protected override uint Invoke(uint actionID)
        {
            return actionID is not Kardia 
                ? actionID 
                : Kardia.Retarget(SimpleTarget.Stack.AllyToHealPVP);
        }
    }
}
