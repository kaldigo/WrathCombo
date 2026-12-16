using System;
using ECommons.DalamudServices;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.GameFunctions;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Combos.PvE;

internal partial class BST
{
    private static readonly LimitedSequence testingFinisher = new();
    private static long testingGeneration = -1;
    private static uint testingExpected;
    private static ulong testingRecipient;
    private static long testingProgressAt;
    private static bool testingWasReady, retryCancelled;
    private static void TickTestingFinisher()
    {
        using var route = new WrathFork.Contract.ActionRouteContext(ActionRoutes.For(All.SingleTargetDPS));
        ulong capability = CurrentPetIsBMPet ? (ulong)(CurrentPet?.DataId ?? 0) : 0;
        if (testingGeneration != SelectionRuntime.Generation)
        { testingGeneration = SelectionRuntime.Generation; testingFinisher.Reset(); testingWasReady = retryCancelled = false; testingRecipient = 0; }
        bool eligible = capability != 0 && ActionLearned(CounterClockwiseInstinctualAction) &&
            ActionRoutes.Allowed(Trick) && ActionRoutes.Allowed(CounterClockwiseInstinctualAction) &&
            ActionRoutes.Allowed(Rally) && ActionRoutes.Allowed(RallyingCheer);
        bool running = testingFinisher.Current != 0;
        if (testingRecipient != 0 && Svc.Objects.SearchById(testingRecipient) is not IBattleChara { IsDead: false, IsTargetable: true })
            testingFinisher.Reset();
        testingFinisher.Validate(capability, eligible, Environment.TickCount64);
        if (running && testingFinisher.Current == 0)
        {
            retryCancelled = true;
            testingProgressAt = Environment.TickCount64;
        }
        bool ready = eligible && JobGauge.MasterInstinct >= 2 && JobGauge.PetInstinct >= 1 &&
            ActionReady(Rally) && ActionReady(RallyingCheer) && JobGauge.PlayerTP >= 100 && JobGauge.BeastTP >= 100;
        // A cancelled chain can remain resource-ready. Re-arm after a short
        // pause, but require the first action to be usable before restarting.
        if (ready && testingFinisher.CanBegin(testingWasReady, retryCancelled, Environment.TickCount64 - testingProgressAt) &&
            (!retryCancelled || ActionReady(OriginalHook(Trick))))
        {
            retryCancelled = false;
            testingRecipient = 0;
            testingProgressAt = Environment.TickCount64;
            testingFinisher.Begin([Trick, CounterClockwiseInstinctualAction, Rally, RallyingCheer, Trick], capability, Environment.TickCount64);
        }
        testingWasReady = ready;
        FinisherActions.Clear();
        if (testingFinisher.Current != 0) FinisherActions.Add(testingFinisher.Current);
        FinisherReady = testingFinisher.Current != 0;
        testingExpected = FinisherReady ? OriginalHook(testingFinisher.Current) : 0;
        if (testingExpected != 0 && Environment.TickCount64 - testingProgressAt > 1200 && !ActionReady(testingExpected))
        {
            TestingApi.Observe("BST.SequenceCanceled:capability-or-resource", testingExpected, 0, testingRecipient);
            retryCancelled = true;
            testingProgressAt = Environment.TickCount64;
            testingFinisher.Reset(); FinisherReady = false; FinisherActions.Clear();
        }
    }
    internal static void ConfirmTestingFinisher(uint action, ulong recipient)
    {
        if (!ExperimentalSelection.ActiveBeastmaster || testingGeneration != SelectionRuntime.Generation) return;
        if (testingRecipient == 0 && testingFinisher.Current != 0 &&
            (action == testingFinisher.Current || action == testingExpected) &&
            Svc.Objects.SearchById(recipient) is { } target && target.IsHostile()) testingRecipient = recipient;
        if (testingFinisher.Current != 0 && action != testingFinisher.Current && action != testingExpected &&
            Data.ActionWatching.ActionSheet.TryGetValue(action, out var row) && row.ActionCategory.RowId is 2 or 3)
        {
            testingProgressAt = Environment.TickCount64;
            retryCancelled = true;
            testingFinisher.Reset(); // An actual manual weaponskill supersedes the retained pet sequence.
            return;
        }
        if (action == testingFinisher.Current || action == testingExpected) testingProgressAt = Environment.TickCount64;
        testingFinisher.Confirm(action, testingExpected, Environment.TickCount64);
    }
}
