using System;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using WrathCombo.Native;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Combos.PvE;

internal partial class RDM
{
    // RDM remains a damage job: only an eligible fallen party healer starts an
    // emergency raise from ST/AoE. Other recipients remain an explicit request.
    internal static bool TrySupportRaise(uint input, Preset preset, out uint action)
    {
        action = input;
        if (!ExperimentalSelection.ActiveRedMage || !Player.Available || Player.IsDead) return false;
        bool damage = preset is Preset.RDM_ST_SimpleMode or Preset.RDM_ST_DPS &&
            CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.SingleTargetDPS, Jolt, Jolt2, Jolt3) ||
            preset is Preset.RDM_AoE_SimpleMode or Preset.RDM_AoE_DPS &&
            CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.AoEDPS, Scatter, Impact);
        if (!damage) return false;
        // Complete a manually requested raise even if automatic support is off.
        if (SelectionRuntime.Commitment is { PlannedGcd: Verraise } prepared)
        {
            if (!PreparedRaiseStillValid(prepared) || !ActionLearned(Verraise) || !ActionRoutes.Allowed(Verraise))
            {
                SelectionRuntime.CancelCommitment("Emergency raise recipient or permission is no longer available");
                return false;
            }
            action = ContinueRaise(input, prepared);
            return true;
        }
        if (RotationBehaviour.Support != true || !ExperimentalSelection.IncludeRaise ||
            !ActionLearned(Verraise) || !ActionRoutes.Allowed(Verraise)) return false;
        foreach (var member in GetPartyMembers())
        {
            if (member.GetRole() != CombatRole.Healer || member.BattleChara is not { } healer ||
                !IncomingRaise.Available(healer)) continue;
            // Resolve eligibility once against this patient, retaining native
            // range checks without falling back to a different raise recipient.
            action = TestingRaise(input, healer.GameObjectId);
            if (action != All.Cease) return true;
        }
        action = input;
        return false;
    }

    internal static uint BindSwiftcast(uint input, uint result, Preset preset)
    {
        if (!ExperimentalSelection.ActiveRedMage || SelectionRuntime.ScriptedOpener || result != Role.Swiftcast ||
            preset is not (Preset.RDM_ST_SimpleMode or Preset.RDM_AoE_SimpleMode or Preset.RDM_ST_DPS or Preset.RDM_AoE_DPS)) return result;
        if (SelectionRuntime.Preview(input) is { } existing && (PreparedCast.Owns(existing) || IncomingRaise.IsRaise(existing.PlannedGcd))) return result;
        if (CurrentTarget is not { } target) return result;
        bool area = preset is Preset.RDM_AoE_SimpleMode or Preset.RDM_AoE_DPS;
        uint next = area ? OriginalHook(Scatter) : UseInstantCastST(OriginalHook(Verthunder));
        return PreparedCast.Prepare(input, next, target.GameObjectId);
    }

    internal static bool TryAutomaticHealerRaise()
    {
        if (!ExperimentalSelection.ActiveRedMage || !SelectionRuntime.Automatic) return false;
        var policy = AutomaticSupportPolicy();
        if (policy.Direct) return false;
        using var route = new ActionRouteContext(policy);
        uint input = All.SingleTargetDPS;
        return TrySupportRaise(input, Preset.RDM_ST_DPS, out _) && SelectionRuntime.Preview(input) is { } decision &&
            SelectionRuntime.ExecuteAutomatic(decision);
    }

    internal static bool PreparedRaiseStillValid(SelectionDecision decision)
    {
        var target = Svc.Objects.SearchById(decision.Recipient);
        return decision.PlannedGcd == Verraise && target is not null && target.IsTargetable &&
            SelectionRuntime.TargetLifeAllowed(Verraise, target) && InActionRange(Verraise, target);
    }

    private static uint ContinueRaise(uint input, SelectionDecision prepared)
    {
        if (!PreparedRaiseStillValid(prepared) || !HasDualcast && !HasSwiftcast ||
            !ActionReadyForTarget(Verraise, prepared.Recipient)) return All.Cease;
        return SelectionRuntime.Publish(input, prepared with { Action = Verraise, Preparation = 0, ObservedAt = Environment.TickCount64 });
    }

    private static unsafe uint TestingRaise(uint input, ulong? explicitRecipient = null)
    {
        if (SelectionRuntime.Commitment is { PlannedGcd: Verraise } prepared) return ContinueRaise(input, prepared);
        var recipient = SelectionRuntime.SelectAlly(Verraise, explicitRecipient).Recipient;
        if (recipient is null || explicitRecipient is { } requested && recipient != requested ||
            !ActionLearned(Verraise) || !ActionRoutes.Allowed(Verraise)) return All.Cease;
        int raiseCost = ActionManager.GetActionCost(ActionType.Action, Verraise, 0, 0, 0, 0);
        if (LocalPlayer.CurrentMp < raiseCost) return All.Cease;
        uint preparation = 0;
        if (!HasDualcast && !HasSwiftcast)
        {
            if (ActionRoutes.Allowed(Role.Swiftcast) && Role.CanSwiftcast()) preparation = Role.Swiftcast;
            else if (IsEnabled(Preset.RDM_Raise_Vercure) && ActionLearned(Vercure) && ActionRoutes.Allowed(Vercure) && !IsMoving() && ActionReadyForTarget(Vercure, Player.Object!.GameObjectId) &&
                LocalPlayer.CurrentMp >= raiseCost + ActionManager.GetActionCost(ActionType.Action, Vercure, 0, 0, 0, 0)) preparation = Vercure;
            else if (!ExperimentalSelection.HardCastRaise || IsMoving()) return All.Cease;
        }
        if (preparation == 0 && !ActionReadyForTarget(Verraise, recipient.Value)) return All.Cease;
        if (SelectionRuntime.Commitment is { } offensive && offensive.PlannedGcd != Verraise)
            SelectionRuntime.CancelCommitment("Emergency resurrection supersedes offensive preparation");
        return SelectionRuntime.Publish(input, new(preparation == 0 ? Verraise : preparation, Verraise, recipient.Value, preparation,
            "Reserve instant-cast resources for the requested resurrection", Environment.TickCount64, SelectionRuntime.Generation));
    }
}
