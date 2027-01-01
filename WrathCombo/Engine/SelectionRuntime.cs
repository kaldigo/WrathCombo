using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Core;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using WrathCombo.Services;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static class SelectionRuntime
{
    [ThreadStatic] private static bool automatic;
    [ThreadStatic] private static bool refreshOnPress;
    internal static bool Automatic => automatic;
    internal static bool ScriptedOpener => WrathOpener.CurrentOpener?.CurrentState == Combos.PvE.Enums.OpenerState.InOpener;
    [ThreadStatic] private static EnemyEvaluation? enemyEvaluation;
    private sealed class EnemyEvaluation(EnemyEvaluation? previous) : IDisposable
    {
        internal bool Initialized;
        internal ulong? Recipient;
        internal EnemyActor[]? Actors;
        public void Dispose() => enemyEvaluation = previous;
    }
    internal static IDisposable? EnterEnemyEvaluation(uint input)
    {
        if ((!ExperimentalSelection.ActiveTargets && PveIntentRouting.GatheringRecipient == null) || !automatic && input < 1000000) return null;
        var scope = new EnemyEvaluation(enemyEvaluation);
        enemyEvaluation = scope;
        return scope;
    }
    internal static bool HasEvaluationTarget => enemyEvaluation?.Initialized == true;
    internal static int? DamageCoverage(uint root)
    {
        if (!ExperimentalSelection.ActiveTargets || !Player.Available) return null;
        root = OriginalHook(root);
        if (!Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(root, out var row) ||
            row.CastType is not (1 or 2 or 3 or 4 or 10)) return null;
        return SelectEnemy(root, validateDamage: false).Affected.Length;
    }
    internal static IBattleChara? EvaluationTarget => enemyEvaluation?.Recipient is { } id ? Svc.Objects.SearchById(id) as IBattleChara : null;
    internal static IBattleChara? ResolveAutomaticEnemy(uint root, IBattleChara? legacy)
    {
        return TryResolveAutomaticEnemy(root, out var target) ? target : legacy;
    }
    internal static bool TryResolveAutomaticEnemy(uint root, out IBattleChara? target)
    {
        target = null;
        if (!ExperimentalSelection.ActiveTargets || !Player.Available) return false;
        root = OriginalHook(root);
        if (!Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(root, out var row) ||
            row.CastType is not (1 or 2 or 3 or 4 or 10) || !row.CanTargetHostile && !(row.CanTargetSelf && row.CastType == 2)) return false;
        var decision = SelectEnemy(root, validateDamage: false);
        target = decision.Recipient is { } id ? Svc.Objects.SearchById(id) as IBattleChara : null;
        return true; // An authoritative empty decision must not fall back to an unsafe target.
    }
    internal static void ObserveDamageControl(uint root)
    {
        if (enemyEvaluation is not { Initialized: false } scope || root == 0) return;
        root = OriginalHook(root);
        if (!Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(root, out var row) ||
            row.CastType is not (1 or 2 or 3 or 4 or 10) || !row.CanTargetHostile && !(row.CanTargetSelf && row.CastType == 2)) return;
        // Root geometry chooses the rotation's context once. A later action may fail its
        // own validation, but must not move a DoT/proc decision to an unchecked enemy.
        scope.Recipient = PvpMatch.Ranking
            ? SelectEnemy(PvpMatch.RetryAction ?? root, validateDamage: PvpMatch.RetryAction.HasValue).Recipient
            : PveIntentRouting.GatheringRecipient ?? SelectEnemy(root, validateDamage: false).Recipient;
        scope.Initialized = true;
    }
    private sealed class Scope : IDisposable
    {
        private readonly bool previous = automatic;
        internal Scope() => automatic = true;
        public void Dispose() => automatic = previous;
    }
    internal static IDisposable AutomaticScope() => new Scope();
    [ThreadStatic] private static int pressDepth;
    internal static bool IdleDamageDisplayAllowed =>
        !Automatic && !HandlingPress && !InPvP() && !InCombat() && !CountdownActive &&
        Player.Object is { IsDead: false, IsCasting: false } && SimpleTarget.HardTarget?.IsHostile() != true &&
        !(Service.Configuration.PenaltyPause > 0 && PlayerHasActionPenalty(false)) && Commitment == null &&
        !(Player.Job == ECommons.ExcelServices.Job.DNC && Combos.PvE.DNC.DanceInProgress) &&
        !(Player.Job == ECommons.ExcelServices.Job.NIN && Combos.PvE.NIN.InMudra);

    internal static bool HandlingPress => pressDepth != 0;
    [ThreadStatic] private static PressScope? currentPress;
    internal static void ObserveSend(uint action, ushort source)
    {
        if (currentPress is { } press) { press.SentAction = action; press.Source = source; }
    }
    internal sealed class PressScope : IDisposable
    {
        private readonly PressScope? parent = currentPress;
        internal uint SentAction, ReplayInput, ReplayAction;
        internal PreparationSequence.Reservation? QueuePlan;
        internal ushort Source;
        private readonly bool previous;
        internal PressScope(bool refresh)
        {
            currentPress = this;
            previous = refreshOnPress;
            refreshOnPress = refresh;
            pressDepth++;
        }
        public void Dispose()
        {
            currentPress = parent;
            refreshOnPress = previous;
            pressDepth--;
        }
    }
    internal static PressScope BeginPress(bool queued, uint input = 0) => new PressScope(!queued && (PvPIntentRouting.Enabled || ExperimentalSelection.ActiveHealer || ExperimentalSelection.ActivePreparedAction || ExperimentalSelection.ActiveNinja || ExperimentalSelection.ActiveDrg || ExperimentalSelection.ActiveTargets || input == PveIntentRouting.FullRotation));
    internal static uint QueuedReplacement(uint input) =>
        currentPress is { ReplayAction: not 0 } press && input == press.ReplayInput ? press.ReplayAction : 0;
    internal static bool ConsumePressRefresh() { bool refresh = refreshOnPress; refreshOnPress = false; return refresh; }
    private static readonly Dictionary<uint, SelectionDecision> previews = new();
    private static readonly PreparationSequence sequence = new();
    private static SelectionDecision? automaticDecision;
    private static uint automaticInput;
    private static uint plannedGcd;
    internal static uint PlannedGcd => plannedGcd;
    internal static void Plan(uint input, uint action)
    {
        plannedGcd = Data.ActionWatching.ActionSheet.TryGetValue(action, out var row) && row.ActionCategory.RowId is 2 or 3 ? action : 0;
        AccordDiagnostics.DiagnosticLog.Event("Decision.GcdPlan", () => new { Input = input, Action = plannedGcd, Enemy = EvaluationTarget?.GameObjectId });
    }
    internal static readonly PreventionBudget Prevention = new();
    internal static readonly PendingHealth PendingHealth = new();
    internal static uint ExpectedHealth(IBattleChara target) => PendingHealth.Project(target.CurrentHp, target.MaxHp, target.GameObjectId, Environment.TickCount64);
    private static long generation;
    private static string context = "";
    private static bool wasInCombat;
    private static long encounterGeneration;
    internal static long Generation { get { UpdateContext(); return generation; } }
    private static void UpdateContext()
    {
        string value = $"{Player.Object?.GameObjectId}:{Player.Job}:{Player.Level}:{Svc.ClientState.TerritoryType}:{Player.IsDead}:{Svc.ClientState.IsPvP}";
        bool inCombat = InCombat();
        bool leftCombat = wasInCombat && !inCombat;
        wasInCombat = inCombat;
        if (value == context && !leftCombat) return;
        context = value; generation++; previews.Clear(); sequence.Reset(); Prevention.Reset(); PendingHealth.Reset(); automaticDecision = null; plannedGcd = 0;
    }
    internal static void Reset() { plannedGcd = 0; generation++; previews.Clear(); sequence.Reset(); automaticDecision = null; Prevention.Reset(); PendingHealth.Reset(); }
    internal static SelectionDecision? Commitment => sequence.Current(Environment.TickCount64, Generation);
    internal static SelectionDecision? Preview(uint input) => previews.GetValueOrDefault(input);
    internal static void Tick()
    {
        if (!ExperimentalSelection.ActiveHealer && !ExperimentalSelection.ActivePreparedAction && !ExperimentalSelection.ActiveDrg && !ExperimentalSelection.ActiveTargets) return;
        UpdateContext();
        HealerSelection.ObservePartyHealth();
        sequence.ExpireQueue(Environment.TickCount64, Generation);
        PendingHealth.Tick(Environment.TickCount64);
        if (encounterGeneration != BossForecastProvider.Generation)
        {
            encounterGeneration = BossForecastProvider.Generation;
            if (Commitment?.PreventionEvent > 0 || sequence.HasPendingPrevention) sequence.Reset();
            Prevention.Reset();
        }
        using var openerRoute = new WrathFork.Contract.ActionRouteContext(ActionRoutes.For(Combos.PvE.All.SingleTargetDPS));
        if (ExperimentalSelection.ActiveDrg && IsEnabled(Preset.DRG_ST_Opener)) Combos.PvE.DRG.Opener().ObserveForTesting();
        if (ExperimentalSelection.ActiveSage && IsEnabled(Preset.SGE_ST_Adv_DPS_Opener)) Combos.PvE.SGE.Opener().ObserveForTesting();
        if (ExperimentalSelection.ActiveHealer)
        {
            var forecast = ExperimentalSelection.Forecasts ? BossForecastProvider.Current : null;
            float? raidwide = forecast?.Remaining(forecast.Raidwide, Environment.TickCount64, BossForecastProvider.Generation);
            var cast = ObservedRaidwide();
            raidwide = EncounterForecast.Earliest(raidwide, cast.Seconds);
            bool marked = CheckForSharedDamageEffect(out _, out _, 6f);
            Prevention.Observe("raidwide", marked || raidwide is >= 0 and <= 15,
                Environment.TickCount64, generation, 0, raidwide, cast.Seconds == raidwide ? cast.SourceKey : "", recoveryGraceMs: 2000);
            Prevention.ObserveMany("tankbuster", EncounterDamage.Busters(), Environment.TickCount64, generation, recoveryGraceMs: 2000);
        }
        if (Commitment is { } pending && Environment.TickCount64 - pending.ObservedAt >= 1200 &&
            !IncomingRaise.IsRaise(pending.PlannedGcd) && !NativeExecution.BaseAvailable(pending.PlannedGcd, pending.Recipient))
            CancelCommitment("Prepared action is no longer usable independently of recast/casting");
        if (Commitment is { } accepted && (!(PreparedCast.Owns(accepted) ? PreparedCast.StillValid(accepted) : ExperimentalSelection.ActiveDrg ? Combos.PvE.DRG.PreparedWeaponskillStillValid(accepted) : ExperimentalSelection.ActivePvpMachinist ? Combos.PvP.MCHPvP.PreparedToolStillValid(accepted) : ExperimentalSelection.ActiveBlueMage ? Combos.PvE.BLU.PreparedSpellStillValid(accepted) : ExperimentalSelection.ActiveMachinist ? Combos.PvE.MCH.PreparedToolStillValid(accepted) : ExperimentalSelection.ActiveSummoner ? Combos.PvE.SMN.PreparedSpellStillValid(accepted) : ExperimentalSelection.ActiveRedMage ? Combos.PvE.RDM.PreparedRaiseStillValid(accepted) : HealerSelection.CommitmentStillNeeded(accepted)) ||
            accepted.PreventionEvent != 0 && !Prevention.Contains(accepted.PreventionEvent)))
        {
            TestingApi.Observe("PreparationCanceled:recipient-or-coverage", accepted.Preparation, accepted.PlannedGcd, accepted.Recipient);
            sequence.CancelAccepted();
        }
    }
    internal static void BeginPreview(uint input) { UpdateContext(); plannedGcd = 0; previews.Remove(input); if (automatic) automaticDecision = null; }
    internal static void Interrupt(uint action, bool releaseOnly = false)
    {
        NativeExecution.Invalidate();
        NativeExecution.Interrupted(releaseOnly);
        // A native release inside the slidecast window is not proof of failure.
        // Keep the effect confirmation long enough for a successful slidecast;
        // it does not hold readiness or prevent another selection.
        if (!releaseOnly)
        {
            sequence.Interrupt(action);
            if (Svc.ClientState.IsPvP) PvPIntentRouting.Interrupt(action);
        }
        // A real preparation buff can still be used after a cancelled follow-up.
        // Do not discard it or change the saved runner preference; re-evaluate now.
        previews.Clear(); automaticDecision = null;
        AccordDiagnostics.DiagnosticLog.Event(releaseOnly ? "Execution.CastReleased" : "Execution.Interrupted", () => new { Action = action, Readiness = NativeExecution.Capture(fresh: true), Commitment });
    }
    internal static void CancelCommitment(string reason)
    {
        if (Commitment is not { } old) return;
        sequence.CancelAccepted();
        AccordDiagnostics.DiagnosticLog.Event("Preparation.Canceled", () => new { old.Action, old.PlannedGcd, old.Recipient, Reason = reason });
    }
    internal static IBattleChara? AutomaticRecipient(uint action) => automaticDecision is { } decision &&
        decision.Action == action && decision.Generation == Generation && Environment.TickCount64 - decision.ObservedAt is >= 0 and < 500
        ? decision.Preparation != 0 ? Player.Object : Svc.Objects.SearchById(decision.Recipient) as IBattleChara : null;
    internal static ulong PressedRaisePatient(uint action, SelectionDecision? attempt) =>
        attempt is { } decision && decision.Action == action && IncomingRaise.IsRaise(decision.PlannedGcd)
            ? decision.Recipient : 0;
    internal static bool MaySwitchVisibleTarget(IGameObject target, bool legacy)
    {
        if (target.IsHostile()) return !ExperimentalSelection.ActiveTargets && legacy; // Managed enemies follow accepted actions.
        if (ExperimentalSelection.ActiveTargets && target.GameObjectId == Player.Object?.GameObjectId)
            return ExperimentalSelection.SwitchAllyTarget;
        return ExperimentalSelection.ActiveHealer || PvpAllySelection.Active ? ExperimentalSelection.SwitchAllyTarget : legacy;
    }
    internal static void FollowAcceptedEnemy(uint action, ulong recipient)
    {
        if (!automatic || !ExperimentalSelection.ActiveTargets || Player.Object is not { } player) return;
        var selected = Svc.Targets.Target;
        bool vacant = selected == null || selected.GameObjectId == player.GameObjectId;
        if (!((vacant || PvpMatch.Owns(selected?.GameObjectId)) ? ExperimentalSelection.AcquireVisibleEnemy : ExperimentalSelection.SwitchEnemyTarget)) return;

        // A point-blank attack is delivered to self but has a separately evaluated enemy.
        if (recipient == player.GameObjectId && automaticDecision is { EvaluatedEnemy: { } enemy } decision &&
            decision.Action == action && decision.Recipient == recipient && decision.Generation == Generation &&
            Environment.TickCount64 - decision.ObservedAt is >= 0 and < 500)
            recipient = enemy;
        else if (!Data.ActionWatching.ActionSheet.TryGetValue(action, out var row) || !row.CanTargetHostile) return;
        if (selected?.GameObjectId == recipient ||
            Svc.Objects.SearchById(recipient) is not IBattleChara { IsDead: false, IsTargetable: true } target ||
            !target.IsHostile()) return;
        Svc.Targets.Target = target;
        PvpMatch.Followed(recipient);
        AccordDiagnostics.DiagnosticLog.Event("Runner.VisibleEnemy", () => new { Action = action, Previous = selected?.GameObjectId, Enemy = recipient });
    }

    internal static uint Publish(uint input, SelectionDecision decision)
    {
        AccordDiagnostics.DiagnosticLog.Event("Decision.Publish", () => new { Input = input, Decision = decision });
        previews[input] = decision;
        if (automatic) { automaticDecision = decision; automaticInput = input; }
        TestingApi.Observe("PlannedGcd:" + decision.Reason, decision.Action, decision.PlannedGcd, decision.Recipient);
        var recipient = Svc.Objects.SearchById(decision.Action == decision.Preparation ? Player.Object!.GameObjectId : decision.Recipient);
        return decision.Action.Retarget(input, recipient);
    }
    // Keep the chosen proposal through the native adjusted-action hook. Re-running
    // an arbitrary native-action combo here can discard its recipient or preparation.
    internal static unsafe bool ExecuteAutomatic(SelectionDecision decision)
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.Execution);
        if (!automatic || automaticDecision != decision || decision.Generation != Generation) return false;
        if (RotationInterop.ManualLimitBreak.Waiting()) return AccordDiagnostics.DiagnosticLog.Reject("Manual item or limit break owns execution");
        if (decision.ExecuteAfter > Environment.TickCount64)
        {
            AccordDiagnostics.DiagnosticLog.Event("Execution.Wait", () => new { Reason = "Scheduled landing", decision.Action, decision.Recipient, decision.ExecuteAfter, Now = Environment.TickCount64 });
            return false;
        }
        uint input = automaticInput;
        using var route = ActionRoutes.For(input) is { } policy ? new WrathFork.Contract.ActionRouteContext(policy) : null;
        uint action = HealingGroundSelection.Select(input, decision.Action);
        if (action != decision.Action || action >= Combos.PvE.All.SingleTargetDPS) return false;
        var current = automaticDecision!;
        ulong recipient = current.Preparation != 0 ? Player.Object!.GameObjectId : current.Recipient;
        if (!ActionReadyForTarget(action, recipient)) return false;
        var readiness = NativeExecution.Capture(fresh: true);
        if (!NativeExecution.CanSubmit(action))
        {
            AccordDiagnostics.DiagnosticLog.Event("Execution.Wait", () => new { Reason = "Native readiness", Action = action, State = readiness });
            return false;
        }
        using var checkedAction = new RotationBehaviour.ExecuteChecked(action);
        bool accepted = IncomingRaise.IsRaise(current.PlannedGcd) || IncomingRaise.IsRaise(action)
            ? IncomingRaise.Submit(action, current.Recipient, recipient)
            : ActionManager.Instance()->UseAction(ActionType.Action, action, recipient);
        NativeExecution.Invalidate();
        var after = NativeExecution.Capture(fresh: true);
        bool submitted = NativeExecution.Accepted(accepted, action, recipient);
        AccordDiagnostics.DiagnosticLog.Event("Execution.Submission", () => new { Action = action, Recipient = recipient, Accepted = accepted, Submitted = submitted, Before = readiness, After = after });
        return submitted;
    }

    internal static unsafe bool Press(uint input, uint result, out ulong? boundRecipient, out System.Numerics.Vector3? boundGround, out SelectionDecision? attempt, SelectionDecision? retained = null)
    {
        AccordDiagnostics.DiagnosticLog.Event("Decision.Press", () => new { Input = input, Result = result, Automatic = automatic, Preview = previews.GetValueOrDefault(input), AutomaticDecision = automaticDecision });
        attempt = null;
        boundRecipient = null;
        boundGround = null;
        if (!PvPIntentRouting.Enabled && !ExperimentalSelection.ActiveHealer && !ExperimentalSelection.ActivePreparedAction && !ExperimentalSelection.ActiveDrg && !ExperimentalSelection.ActiveTargets) return true;
        UpdateContext();
        // Checked automatic dispatch owns this proposal; a cached native-button
        // preview must not override its freshly selected recipient.
        var decision = retained ?? (automatic && RotationBehaviour.CheckedAction == result && automaticDecision?.Action == result
            ? automaticDecision
            : previews.GetValueOrDefault(input) ?? (automatic && automaticDecision?.Action == result ? automaticDecision : null));
        if (decision is null || decision.Action != result) { return true; }
        if (!decision.ManualDamage && decision.EvaluatedEnemy is { } evaluated && SelectEnemy(result, fixedRecipient: evaluated, execution: true).Recipient != evaluated)
        { return AccordDiagnostics.DiagnosticLog.Reject("Decision press validation failed"); }
        if (decision.GroundPosition is { } position)
        {
            if (decision.Generation != Generation || Environment.TickCount64 - decision.ObservedAt >= 500 ||
                !ActionRoutes.Allowed(result) || !HealingGroundSelection.StillValid(result, position)) return AccordDiagnostics.DiagnosticLog.Reject("Decision press validation failed");
            attempt = decision;
            boundRecipient = decision.Recipient;
            boundGround = position;
            return true;
        }
        var recipient = Svc.Objects.SearchById(decision.Recipient);
        if (decision.EncounterHeal && (recipient is not IBattleChara patient ||
            !OccultEventTargets.PatientStillEligible(result, patient)))
        { return AccordDiagnostics.DiagnosticLog.Reject("Encounter heal recipient or party priority changed"); }
        uint validateAction = decision.Preparation != 0 ? decision.PlannedGcd : decision.Action;
        if (decision.Generation != Generation || Environment.TickCount64 - decision.ObservedAt >= 500 || recipient is null ||
            !recipient.IsTargetable || !TargetLifeAllowed(validateAction, recipient) || !ActionRoutes.Allowed(validateAction) || !ActionRoutes.Allowed(decision.Action) ||
            Svc.ClientState.IsPvP && recipient.IsHostile() && !PvpTargetEligibility.CanDamage(validateAction, recipient) ||
            !ActionManager.CanUseActionOnTarget(validateAction, recipient.Struct()) || !decision.ManualDamage && !InActionRange(validateAction, recipient))
        { return AccordDiagnostics.DiagnosticLog.Reject("Decision press validation failed"); }
        attempt = decision;
        boundRecipient = decision.Preparation != 0 ? Player.Object!.GameObjectId : decision.Recipient;
        return true;
    }
    internal static bool ReplayQueue(PressScope press, uint slot, uint action, ref ulong? recipient,
        ref System.Numerics.Vector3? ground, ref ulong patient)
    {
        if (sequence.Queued is not { } queued) return true;
        var generation = Generation;
        long now = Environment.TickCount64;
        var replay = sequence.Replay(slot, action, now, generation, Preview(queued.Input),
            PveIntentRouting.ReplayMode(queued.Input, action, queued.At, now));
        press.QueuePlan = replay;
        // PvP independently validates its recipient and replay in PvPIntentRouting.
        if (replay?.Decision is not { } plan || InPvP()) return true;
        // Keep further lookups within this one native call on the validated
        // replacement. The next retry still resolves against live state.
        press.ReplayInput = slot;
        press.ReplayAction = action;
        ulong intended = PressedRaisePatient(action, plan);
        ulong original = PressedRaisePatient(queued.Action, queued.Decision);
        if (intended != 0 && (patient != 0 && intended != patient || original != 0 && intended != original))
            return AccordDiagnostics.DiagnosticLog.Reject("Queued raise patient changed");
        if (intended != 0) patient = intended;
        else if (original != 0 && queued.Action != action) patient = 0;
        // Reservation age was checked above. Revalidate live range, targeting,
        // permissions and life state without replacing the original decision.
        return Press(queued.Input, action, out recipient, out ground, out _, plan with { ObservedAt = now });
    }

    internal static void QueueSent(PressScope press)
    {
        if (press.SentAction == 0 || sequence.Queued == null) return;
        bool matched = sequence.QueueSent(press.QueuePlan, press.SentAction, press.Source, Environment.TickCount64, Generation);
        if (matched) PveIntentRouting.SubmitMode(press.QueuePlan!.Area, press.SentAction);
        AccordDiagnostics.DiagnosticLog.Event("Decision.QueueSent", () => new {
            press.SentAction, press.Source, matched, press.QueuePlan });
    }

    internal static void Submit(SelectionDecision? attempt, uint action, PressScope press, bool submitted,
        bool newlyQueued, uint input, uint slot, bool? area)
    {
        if (press.SentAction != 0 && press.SentAction != action) attempt = null;
        if (attempt == null && !newlyQueued) return;
        sequence.Submit(attempt, action, Environment.TickCount64, Generation, press.Source,
            submitted || press.SentAction == action, newlyQueued, input, slot, area);
    }

    internal static void Confirm(uint action, bool consumesPreparation, IReadOnlyCollection<ulong>? recipients, ushort source)
    {
        NativeExecution.Completed(action);
        AccordDiagnostics.DiagnosticLog.Event("Execution.Completed", () => new { Action = action, Recipients = recipients });
        if (!ExperimentalSelection.ActiveHealer && !ExperimentalSelection.ActivePreparedAction && !ExperimentalSelection.ActiveDrg) return;
        var confirmed = sequence.Confirm(action, Environment.TickCount64, Generation, consumesPreparation,
            source: source, self: Player.Object?.GameObjectId ?? 0, recipients: recipients);
        AccordDiagnostics.DiagnosticLog.Event("Decision.Confirm", () => new { Action = action, SourceSequence = source, consumesPreparation, Recipients = recipients, Pending = confirmed, Commitment });
        if (confirmed is { } pending)
        {
            if (pending.Preparation == action && pending.Purpose == PreventionPurpose.Enhancement)
                Prevention.Confirm(pending.PreventionEvent, PreventionPurpose.Enhancement);
            if (pending.Preparation == 0 && pending.CompletionAction == 0) Prevention.Confirm(pending.PreventionEvent, pending.Purpose);
        }
    }
    internal static unsafe uint RetargetEnemy(uint input, uint action, bool damageRotation)
    {
        if (automatic && HealerSelection.ReservesDamageGcd && Preview(input)?.Purpose != PreventionPurpose.Recovery && Data.ActionWatching.ActionSheet.TryGetValue(action, out var reserved) &&
            reserved.CanTargetHostile && reserved.ActionCategory.RowId is 2 or 3) return Combos.PvE.All.Cease;
        // A provider which published an action/recipient decision owns that pair.
        // Press-time validation may reject it, but the fallback pass cannot move it.
        if (Preview(input) is { } retained && retained.Action == action) return action;
        if (Svc.ClientState.IsPvP && !automatic && input < 1000000) return action;
        if (action >= 1000000 || !Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().TryGetRow(action, out var row))
            return action;
        // Healing spells share self/circle/attack-type metadata with damage spells.
        // Only reviewed damage spells and weaponskills enter the hostile coverage pass.
        bool selfDamage = HasEvaluationTarget && row.CanTargetSelf && row.CastType == 2 &&
            (row.ActionCategory.RowId == 3 || action is Combos.PvE.WHM.Holy or Combos.PvE.WHM.Holy3 or
                Combos.PvE.SCH.ArtOfWar or Combos.PvE.SCH.ArtOfWarII or Combos.PvE.SGE.Dyskrasia or
                Combos.PvE.SGE.Dyskrasia2 or Combos.PvE.SGE.EukrasianDyskrasia or Combos.PvE.DRK.Unleash or
                Combos.PvE.DRK.StalwartSoul or Combos.PvE.PLD.HolyCircle);
        if (!row.CanTargetHostile && !selfDamage) return action;
        if (row.CastType is not (1 or 2 or 3 or 4 or 10)) return action;
        var result = HasEvaluationTarget && EvaluationTarget is null ? TargetDecision.None("No evaluation target") :
            SelectEnemy(action, fixedRecipient: HasEvaluationTarget ? enemyEvaluation!.Recipient : null);
        if (result.Recipient is not { } recipient)
        {
            if (HasEvaluationTarget && PvpMatch.Ranking) PvpMatch.Reject(action,enemyEvaluation!.Recipient);
            // The provider has already selected a real action. A failed coverage or
            // target estimate need not veto a manual attempt on its native recipient.
            bool centered = row.CanTargetSelf && ActionManager.GetActionRange(action) <= 0;
            if (!automatic && PveIntentRouting.IsDamageButton(input) && !InPvP() && ActionLearned(action))
            {
                var target = centered ? Player.Object : ManualEnemyForAction(action);
                if (target is { IsDead: false, IsTargetable: true } && (centered || row.CanTargetHostile && target.IsHostile()) &&
                    ActionManager.CanUseActionOnTarget(action, target.GameObject()))
                    return Publish(input, new(action, action, target.GameObjectId, 0, "Manual damage on native recipient",
                        Environment.TickCount64, Generation, ManualDamage: true));
            }
            // Split layouts can use native roots (e.g. Heavy Shot and Quick Nock).
            // Keep the provider's learned action as the idle icon while the executable result stays Cease.
            if (!automatic && !InPvP() && !InCombat() && !CountdownActive &&
                (damageRotation || PveIntentRouting.IsDamageButton(input)) && ActionLearned(action) &&
                SimpleTarget.HardTarget?.IsHostile() != true)
                Service.ActionReplacer.RememberIdleIcon(input, action);
            return Combos.PvE.All.Cease;
        }
        ulong? evaluatedEnemy = null;
        if (row.CanTargetSelf && ActionManager.GetActionRange(action) <= 0)
        { evaluatedEnemy = recipient; recipient = Player.Object!.GameObjectId; }
        return Publish(input, new(action, plannedGcd != 0 ? plannedGcd : row.ActionCategory.RowId is 2 or 3 ? action : 0, recipient, 0, result.Reason, Environment.TickCount64, Generation,
            EvaluatedEnemy: evaluatedEnemy, ManualDamage: !automatic && !InPvP() && PveIntentRouting.IsDamageButton(input)));
    }
    private sealed record EnemyActor(IBattleChara Actor, ulong Id, System.Numerics.Vector3 Position, float Radius, float Health, bool Engaged);
    private static DateTime enemyFrame;
    private static EnemyActor[] frameEnemies = [];
    private static EnemyActor[] EnemyActors(bool fresh)
    {
        if (enemyEvaluation?.Actors is { } captured) return captured;
        var frame = Svc.Framework.LastUpdateUTC;
        if (!fresh && frame == enemyFrame)
        {
            if (enemyEvaluation is { } cachedScope) cachedScope.Actors = frameEnemies;
            return frameEnemies;
        }
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.EnemySnapshot);
        WrathPartyMember[]? party = null;
        var actors = Svc.Objects.GetBattleCharas().Where(a => a.IsHostile() && !a.IsDead && a.IsTargetable)
            .Select(a => new EnemyActor(a, a.GameObjectId, a.Position, a.HitboxRadius, GetTargetHPPercent(a) / 100f,
                Svc.ClientState.IsPvP || AutoRotation.AutoRotationController.DPSTargeting.FightingParty(a, party ??= GetPartyMembers().ToArray()))).ToArray();
        enemyFrame = frame;
        if (enemyEvaluation is { } scope) scope.Actors = actors;
        return frameEnemies = actors;
    }

    private static unsafe TargetDecision SelectEnemy(uint action, bool validateDamage = true, ulong? fixedRecipient = null, bool execution = false)
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.TargetSelection);
        var row = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRow(action);
        float nativeRange = ActionManager.GetActionRange(action);
        bool centered = row.CanTargetSelf && nativeRange <= 0;
        float range = validateDamage ? centered ? row.EffectRange : nativeRange : Math.Max(30, (int)row.EffectRange);
        var caster = Player.Position;
        float casterRadius = Player.Object!.HitboxRadius;
        bool? selfEligible = null;
        var selected = SimpleTarget.HardTarget as IBattleChara;
        if (selected is not null && !selected.IsHostile()) selected = null;
        var overrides = EnemyOverrides(selected);
        var enemies = EnemyActors(execution || HandlingPress);
        bool redirectImmune = false;
        ImmutableArray<TargetActor> actors;
        using (AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.ActionEligibility))
        {
            actors = enemies.Select(enemy =>
            {
                var a = enemy.Actor;
                bool inRange = System.Numerics.Vector3.Distance(caster, enemy.Position) <= range + casterRadius + enemy.Radius;
                bool checkSelected = !fixedRecipient.HasValue && selected?.GameObjectId == enemy.Id && !Svc.ClientState.IsPvP;
                bool immune = (inRange || checkSelected) && a.IsInvincible;
                if (checkSelected && immune) redirectImmune = true;
                // Out-of-range actors still belong to the affected set for collateral
                // safety; only their direct eligibility/native query is pruned.
                return new TargetActor(enemy.Id, enemy.Position, enemy.Radius,
                    inRange && !immune && !Service.Configuration.IgnoredNPCs.ContainsKey(a.BaseId) &&
                    (!validateDamage || !Svc.ClientState.IsPvP || PvpTargetEligibility.CanDamage(action, a)) &&
                    (centered ? (selfEligible ??= ActionManager.CanUseActionOnTarget(action, Player.GameObject)) :
                        ActionManager.CanUseActionOnTarget(action, a.GameObject()) && (!validateDamage || InActionRange(action, a))),
                    false, enemy.Health, Svc.ClientState.IsPvP || enemy.Engaged || !automatic && overrides.Any(o => o.Id == enemy.Id));
            }).ToImmutableArray();
        }
        var shape = row.CastType switch { 2 => EffectShape.Circle, 3 => EffectShape.Cone, 4 => EffectShape.Line, 10 => EffectShape.Donut, _ => EffectShape.Single };
        // An immune hard target is still the player's selection. Skip only that
        // actor for damage, including duplicate focus/mouseover references.
        // Never move a recipient already bound to a proc, DoT or queued action.
        if (redirectImmune)
            overrides = overrides.RemoveAll(o => o.Id == selected!.GameObjectId);
        bool acquire = redirectImmune || ExperimentalSelection.AutomaticEnemies || ExperimentalSelection.AcquireEnemy && selected is null;
        ImmutableArray<TargetOverride> requested = fixedRecipient is { } fixedId
            ? [new(TargetSource.Explicit, fixedId)] : overrides;
        var snapshot = new TargetSelectionInput(caster, casterRadius,
            new(range,
                row.EffectRange, shape, centered, HalfAngle: MathF.PI / 3, Width: row.XAxisModifier > 0 ? row.XAxisModifier : 4, InnerRadius: shape == EffectShape.Donut ? row.XAxisModifier > 0 ? row.XAxisModifier : 8 : 0),
            new(acquire, ExperimentalSelection.Fallback, shape != EffectShape.Single, false, true, AllowManualSplash: !automatic && !redirectImmune && !Svc.ClientState.IsPvP), actors, actors,
            requested);
        var result = PvpMatch.Ranking && !fixedRecipient.HasValue
            ? PvpMatch.Choose(snapshot, selected?.GameObjectId, action)
            : TargetSelection.Select(snapshot);
        TestingApi.RecordDecision("Target", snapshot, result);
        return result;
    }
    private static ImmutableArray<TargetOverride> EnemyOverrides(IBattleChara? selected)
    {
        var overrides = ImmutableArray.CreateBuilder<TargetOverride>();
        if (!automatic || ExperimentalSelection.OverridesInAutomation)
        {
            if (ExperimentalSelection.EnemyMouseover && SimpleTarget.ModelMouseOverTarget is IBattleChara hover && hover.IsHostile())
                overrides.Add(new(TargetSource.WorldMouseover, hover.GameObjectId));
            if (ExperimentalSelection.EnemyFocus && SimpleTarget.FocusTarget is IBattleChara focus && focus.IsHostile())
                overrides.Add(new(TargetSource.Focus, focus.GameObjectId));
        }
        if (selected != null && selected.IsHostile() && (!automatic || !ExperimentalSelection.AutomaticEnemies))
            overrides.Add(new(TargetSource.Selected, selected.GameObjectId));
        return TargetOrder.Apply(overrides, ExperimentalSelection.EnemyOverrideOrder).ToImmutableArray();
    }

    private static unsafe IBattleChara? ManualEnemyForAction(uint action)
    {
        // Keep the recipient used to evaluate procs and DoTs, even if its range estimate failed.
        if (enemyEvaluation?.Recipient is { } fixedId) return Svc.Objects.SearchById(fixedId) as IBattleChara;
        foreach (var candidate in EnemyOverrides(SimpleTarget.HardTarget as IBattleChara))
        {
            if (Svc.Objects.SearchById(candidate.Id) is IBattleChara { IsDead: false, IsTargetable: true } actor &&
                ActionManager.CanUseActionOnTarget(action, actor.GameObject())) return actor;
            if (!ExperimentalSelection.Fallback) break;
        }
        return null;
    }

    internal static bool TargetLifeAllowed(uint action, IGameObject target) => IncomingRaise.IsRaise(action)
        ? IncomingRaise.Available(target) : !target.IsDead();

    internal static bool AllySelectionAvailable =>
        Player.Available && Svc.ClientState.IsLoggedIn &&
        !Svc.Condition[ConditionFlag.BetweenAreas] && !Svc.Condition[ConditionFlag.BetweenAreas51] &&
        GenericHelpers.IsScreenReady() && Player.Object is { } self && self.IsValid() && self.Address != 0 &&
        self.GameObjectId is not (0 or 0xE0000000) &&
        self.ObjectIndex < Svc.Objects.Length && Svc.Objects[self.ObjectIndex] is IBattleChara current &&
        current.IsValid() && current.Address == self.Address && current.GameObjectId == self.GameObjectId;

    internal static IBattleChara? CurrentFriendlyActor(IGameObject? candidate, bool verifiedHealingGuest = false)
    {
        if (!AllySelectionAvailable || candidate is null || !candidate.IsValid() || candidate.Address == 0 ||
            candidate.ObjectIndex >= Svc.Objects.Length || candidate.GameObjectId is 0 or 0xE0000000 ||
            Svc.Objects[candidate.ObjectIndex] is not IBattleChara actor || !actor.IsValid() ||
            actor.Address != candidate.Address || actor.GameObjectId != candidate.GameObjectId)
            return null;

        // Nameplate colour calls can dereference unavailable native state during
        // duty transitions. Known PvE players need no native faction query; NPCs
        // and PvP players use the existing action-target relationship check.
        return actor.GameObjectId == Player.Object!.GameObjectId || actor is IPlayerCharacter && !InPvP() ||
            // Healing guests already passed the job's friendly heal check this frame.
            // Their eligibility must not depend on also accepting Esuna.
            verifiedHealingGuest || TargetIsFriendly(actor) ? actor : null;
    }

    internal static unsafe TargetDecision SelectAlly(uint action, ulong? explicitRecipient = null, Func<IBattleChara, bool>? eligible = null,
        Func<TargetSelectionInput, TargetDecision, TargetDecision>? triage = null)
    {
        if (!AllySelectionAvailable || CurrentFriendlyActor(Player.Object) is not { } self)
            return TargetDecision.None("Ally selection unavailable during player or area transition");
        var party = (IncomingRaise.IsRaise(action) ? GetPartyMembers() : GetHealingMembers())
            .Select(m => CurrentFriendlyActor(m.BattleChara, m.HealingGuest))
            .Where(a => a is not null).Cast<IBattleChara>().ToArray();
        var overrides = new List<(TargetSource Source, IBattleChara? Actor)>();
        if (explicitRecipient is { } id)
            overrides.Add((TargetSource.Explicit, CurrentFriendlyActor(Svc.Objects.SearchById(id))));
        else
        {
            if ((!automatic || ExperimentalSelection.OverridesInAutomation) && ExperimentalSelection.PartyMouseover) overrides.Add((TargetSource.PartyMouseover, CurrentFriendlyActor(SimpleTarget.UIMouseOverTarget)));
            if ((!automatic || ExperimentalSelection.OverridesInAutomation) && ExperimentalSelection.WorldMouseover) overrides.Add((TargetSource.WorldMouseover, CurrentFriendlyActor(SimpleTarget.ModelMouseOverTarget)));
            var selectedAlly = CurrentFriendlyActor(SimpleTarget.SoftTarget) ?? CurrentFriendlyActor(SimpleTarget.HardTarget);
            overrides.Add((TargetSource.Selected, selectedAlly));
            if (ExperimentalSelection.Focus) overrides.Add((TargetSource.Focus, CurrentFriendlyActor(SimpleTarget.FocusTarget)));
        }
        var actors = party.Concat(overrides.Where(o => o.Actor is not null).Select(o => o.Actor!)).Append(self)
            .DistinctBy(a => a.GameObjectId).ToArray();
        var snapshot = actors.Select(a => new TargetActor(a.GameObjectId, a.Position, a.HitboxRadius,
            TargetLifeAllowed(action, a) && a.IsTargetable && (eligible?.Invoke(a) ?? true) && ActionManager.CanUseActionOnTarget(action, a.GameObject()) && InActionRange(action, a),
            party.Any(p => p.GameObjectId == a.GameObjectId), GetTargetHPPercent(a) / 100f)).ToImmutableArray();
        var requested = explicitRecipient is { } requestedId ? ImmutableArray.Create(new TargetOverride(TargetSource.Explicit, requestedId))
            : overrides.Where(o => o.Actor is not null).Select(o => new TargetOverride(o.Source, o.Actor!.GameObjectId)).ToImmutableArray();
        var input = new TargetSelectionInput(self.Position, self.HitboxRadius, new(ActionManager.GetActionRange(action), 0),
            new(ExperimentalSelection.AutomaticAllies, ExperimentalSelection.Fallback, false, true, false), snapshot, snapshot,
            TargetOrder.Apply(requested, ExperimentalSelection.AllyOverrideOrder).ToImmutableArray());
        var result = TargetSelection.Select(input);
        if (triage != null) result = triage(input, result);
        if (result.Recipient == null && result.Source == TargetSource.Automatic && explicitRecipient == null &&
            ExperimentalSelection.AutomaticAllies && IncomingRaise.IsRaise(action) && SimpleTarget.Stack.NearbyRaiseTarget(action) is { } nearby &&
            (eligible?.Invoke(nearby) ?? true))
            result = new(nearby.GameObjectId, [nearby.GameObjectId], TargetSource.Automatic, "Eligible nearby player to raise");
        TestingApi.RecordDecision("Target", input, result);
        return result;
    }
}
