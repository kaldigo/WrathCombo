using System;
using ECommons.GameHelpers;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathCombo.Native;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;
using static WrathCombo.Combos.PvE.RDM.Config;

namespace WrathCombo.Combos.PvE;

internal partial class RDM
{
    internal static bool CanPrepareRaiseDualcast(int raiseCost, int cureCost) => RotationBehaviour.Support == true &&
        !IsMoving() && ActionLearned(Vercure) && ActionRoutes.Allowed(Vercure) &&
        LocalPlayer.CurrentMp >= (long)raiseCost + cureCost && ActionReadyForTarget(Vercure, Player.Object!.GameObjectId);

    internal static bool TrySelfHealing(uint input, Preset preset, out uint action)
    {
        action = input;
        if ((uint)Player.Job != 35 || RotationBehaviour.Support != true || !Player.Available || Player.IsDead) return false;
        bool area = preset is Preset.RDM_AoE_DPS or Preset.RDM_AoE_SimpleMode;
        if (!(area
                ? CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.AoEDPS, Scatter, Impact)
                : preset is Preset.RDM_ST_DPS or Preset.RDM_ST_SimpleMode &&
                  CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.SingleTargetDPS, Jolt, Jolt2, Jolt3))) return false;
        uint heal = Variant.IsInVariantDungeon && IsEnabled(Preset.Variant_Magic) && IsEnabled(Preset.Variant_Magic_Cure) &&
            Variant.Config.Variant_Magic_Cure > 0 && Variant.Cure != 0 && ActionRoutes.Allowed(Variant.Cure) && ActionReadyForTarget(Variant.Cure, Player.Object!.GameObjectId)
                ? Variant.Cure : Vercure;
        float threshold = heal == Vercure ? (area ? RDM_AoE_VerCureThreshold : RDM_ST_VerCureThreshold) : Variant.Config.Variant_Magic_Cure;
        // Vercure breaks melee; a preventive top-up can wait for the finisher.
        // Variant Cure preserves the native combo, while genuinely low HP still wins.
        if (heal == Vercure && !CanStartManafication && PlayerHealthPercentageHp() > threshold) return false;
        if (heal == Vercure && !ActionLearned(heal) || !ActionRoutes.Allowed(heal) ||
            !ActionReadyForTarget(heal, Player.Object!.GameObjectId) ||
            IsMoving() && NativeExecution.CastTime(heal) > 0 ||
            !EncounterDamage.ShouldSelfHeal(heal, threshold, coordinatedRdm: true)) return false;
        SelectionRuntime.CancelCommitment("Predictive self healing takes priority over prepared damage or resurrection");
        action = SelectionRuntime.Publish(input, new(heal, heal, Player.Object.GameObjectId, 0,
            heal == Vercure ? "Coordinated Red Mage Vercure" : "Preferred Variant Cure recovery", Environment.TickCount64, SelectionRuntime.Generation,
            Purpose: PreventionPurpose.Recovery));
        return true;
    }

    internal static bool TryAutomaticSelfHealing()
    {
        if ((uint)Player.Job != 35 || RotationBehaviour.Support != true || !SelectionRuntime.Automatic) return false;
        var policy = AutomaticSupportPolicy();
        if (policy.Direct) return false;
        using var route = new ActionRouteContext(policy);
        // Before route selection, conservatively use the lower configured threshold.
        uint input = All.SingleTargetDPS;
        var preset = RDM_AoE_VerCureThreshold < RDM_ST_VerCureThreshold ? Preset.RDM_AoE_DPS : Preset.RDM_ST_DPS;
        if (preset == Preset.RDM_AoE_DPS) input = All.AoEDPS;
        return TrySelfHealing(input, preset, out _) && SelectionRuntime.Preview(input) is { } decision &&
            SelectionRuntime.ExecuteAutomatic(decision);
    }

    internal static ActionRoutePolicy AutomaticSupportPolicy()
    {
        var st = ActionRoutes.For(All.SingleTargetDPS);
        var aoe = ActionRoutes.For(All.AoEDPS);
        var policy = new ActionRoutePolicy { Direct = st?.Direct == true && aoe?.Direct == true };
        if (st != null) policy.Excluded.UnionWith(st.Excluded);
        if (aoe != null) policy.Excluded.UnionWith(aoe.Excluded);
        return policy;
    }
}
