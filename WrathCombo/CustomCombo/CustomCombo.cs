using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using System.Collections.Generic;
using WrathCombo.Attributes;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Services.ActionRequestIPC;
using ECommonsJob = ECommons.ExcelServices.Job;

namespace WrathCombo.CustomComboNS;

/// <summary> Base class for each combo. </summary>
internal abstract partial class CustomCombo : CustomComboFunctions
{
    /// <summary> Initializes a new instance of the <see cref="CustomCombo"/> class. </summary>
    protected CustomCombo()
    {
        JobInfoAttribute? presetInfo = PresetStorage.AllPresets[Preset].JobInfo;
        Job = presetInfo.Job;
    }

    /// <summary> Gets the preset associated with this combo. </summary>
    protected internal abstract Preset Preset { get; }

    /// <summary> Gets the job associated with this combo. </summary>
    protected ECommonsJob Job { get; }

    /// <summary>
    ///     This is a list of presets and their actions that are exceptions to
    ///     the rule that if "an action is unchanged, don't modify the hotbar".
    ///     <br />
    ///     These presets are those that replace actions that are changed by FF,
    ///     but that we want to have complete control over.<br />
    /// </summary>
    /// <value>
    ///     <b>Key</b>: The preset that is an exception to the rule.<br />
    ///     <b>Value</b>: The action ID that is allowed to be returned unchanged.<br />
    /// </value>
    /// <remarks>
    ///     If not excepted, these presets would be treated as not having
    ///     returned anything, and as such wouldn't be allowed to touch the
    ///     hotbar, meaning that whatever behavior they were trying to do will
    ///     not actually happen, and FF would change the action on us.<br />
    ///     Without the action also being checked, the preset would block all
    ///     other presets.
    /// </remarks>
    private readonly Dictionary<Preset, uint>
        _presetsAllowedToReturnUnchanged = new()
        {
            { Preset.DNC_DesirablePartner, DNC.ClosedPosition },
        };

    /// <summary> Performs various checks then attempts to invoke the combo. </summary>
    /// <param name="actionID"> Starting action ID. </param>
    /// <param name="newActionID"> Replacement action ID. </param>
    /// <param name="targetOverride"> Optional target override. </param>
    /// <returns> True if the action has changed, otherwise false. </returns>
    public unsafe bool TryInvoke(uint actionID, out uint newActionID, IGameObject? targetOverride = null)
    {
        using var diagnosticScope = AccordDiagnostics.DiagnosticLog.Begin("Provider.Evaluate", () => new { Input = actionID, Provider = Preset.ToString() });
        newActionID = 0;

        if (!IsEnabled(Preset))
            return false;

        if (Player.Object is null) return false; //Safeguard. LocalPlayer shouldn't be null at this point anyways.
        if (Player.IsDead) return false; //Don't do combos while dead

        Job classJobID = Player.Job.GetUpgradedJob();

        if (classJobID is Job.MIN or Job.BTN or Job.FSH)
            classJobID = Job.MIN;

        if (Job != Job.ADV && Job != classJobID)
            return false;

        // Auto-rotation invokes combos directly rather than through the icon
        // hook. Establish the same route policy for both entry points.
        var routePolicy = Engine.ActionRoutes.For(actionID);
        if (routePolicy?.Direct == true) return false;
        using var route = routePolicy is null ? null : new WrathFork.Contract.ActionRouteContext(routePolicy);


        if (Engine.EmergencyRotation.Resolving)
        {
            var type = global::WrathCombo.Native.CustomActionHelper.GetTypeByAttribute(PresetStorage.AllPresets[Preset].AutoAction);
            var expected = actionID == All.SingleTargetDPS ? global::WrathCombo.Native.CustomActionType.SingleTargetDPS : global::WrathCombo.Native.CustomActionType.AoEDPS;
            if (type != expected) return false;
            newActionID = Engine.ActionRoutes.Filter(Invoke(actionID));
            return newActionID != 0 && newActionID != actionID;
        }

        if (ActionRequestIPCProvider.TryGetRequestedAction(out var id))
        {
            newActionID = Engine.ActionRoutes.Filter(id);
            return true;
        }

        if (!Svc.ClientState.IsPvP || Engine.PvPIntentRouting.Enabled || Engine.ExperimentalSelection.ActiveHealer || Engine.ExperimentalSelection.ActivePreparedAction || Engine.ExperimentalSelection.ActiveDrg || Engine.ExperimentalSelection.ActiveTargets) Engine.SelectionRuntime.BeginPreview(actionID);
        using var healerScope = Engine.HealerSelection.Enter(Preset);
        using var enemyScope = Engine.SelectionRuntime.EnterEnemyEvaluation(actionID);
        using var mudraScope = NIN.BeginTestingMudra(actionID);
        if (Engine.ExperimentalSelection.ActiveMachinist) MCH.BeginTestingSelection();
        // Providers are enumerated for every input, including unrelated native
        // actions. Only the matching rotation may spend its reserved action.
        bool damageInput = !Svc.ClientState.IsPvP && Engine.RotationInput.Matches(actionID, Preset, healing: false);
        RDM.ProtectMeleeSequence(actionID, Preset);
        uint resultingActionID = Engine.ActionRoutes.Filter(RDM.TrySupportRaise(actionID, Preset, out var selection) || RDM.TrySelfHealing(actionID, Preset, out selection) || damageInput && (Engine.PreparedCast.Continue(actionID, Preset, out selection) || SMN.TryContinuePreparation(actionID, Preset, out selection)) || Engine.HealerSelection.TrySelect(actionID, Preset, out selection) || SGE.TryTestingSelection(actionID, Preset, out selection) || RDM.TryTestingSelection(actionID, Preset, out selection) || DNC.TryTestingDance(actionID, Preset, out selection) ? selection : Invoke(actionID));
        Engine.TestingApi.Observe("Provider.Result:" + Preset, actionID, resultingActionID);
        if (damageInput)
        {
            resultingActionID = PCT.BindSwiftcast(actionID, resultingActionID, Preset);
            resultingActionID = RDM.BindSwiftcast(actionID, resultingActionID, Preset);
            resultingActionID = BLM.ReviewTestingCast(actionID, resultingActionID, Preset);
            resultingActionID = BLM.BindInstant(actionID, resultingActionID, Preset);
        }
        resultingActionID = Engine.ExecutionSafety.Review(actionID, resultingActionID, Preset);
        if (damageInput)
        {
            resultingActionID = MCH.ReviewTestingPreparation(actionID, resultingActionID);
            resultingActionID = DRG.ReviewPreparation(actionID, resultingActionID, Preset);
        }
        resultingActionID = BLU.ReviewCapabilities(actionID, resultingActionID, Preset);
        if (damageInput) resultingActionID = BLU.ReviewTestingPreparation(actionID, resultingActionID);
        // An unrelated provider returning its input has declined the button.
        if (Engine.PvPIntentRouting.Active && resultingActionID == actionID) return false;
        resultingActionID = Engine.ActionRoutes.Filter(Engine.PvPIntentRouting.Filter(resultingActionID));
        mudraScope?.Complete(resultingActionID);
        if (resultingActionID != actionID) resultingActionID = Engine.HealingGroundSelection.Select(actionID, resultingActionID);
        if ((Engine.ExperimentalSelection.ActiveDrg || Engine.ExperimentalSelection.ActiveTargets) && resultingActionID != actionID)
            resultingActionID = Engine.SelectionRuntime.RetargetEnemy(actionID, resultingActionID, PresetStorage.AllPresets[Preset].AutoAction is { IsHeal: false });

        if (damageInput)
            global::WrathCombo.Services.IPC.UpcomingPositionalHintService.ObserveSelection(actionID, Preset, resultingActionID);

        var presetException = _presetsAllowedToReturnUnchanged
            .TryGetValue(Preset, out var actionException);
        var hasException = presetException && resultingActionID == actionException;
        if (resultingActionID == 0 ||
            (actionID == resultingActionID && !hasException))
            return false;

        newActionID = resultingActionID;

        return true;
    }

    /// <summary> Invokes the combo. </summary>
    /// <param name="actionID"> Starting action ID. </param>
    /// <returns>The replacement action ID. </returns>
    protected abstract uint Invoke(uint actionID);
}
