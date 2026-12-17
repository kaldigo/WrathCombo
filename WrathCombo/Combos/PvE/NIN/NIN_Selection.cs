using System;
using System.Collections.Generic;
using System.Linq;
using WrathCombo.Engine;

namespace WrathCombo.Combos.PvE;

internal partial class NIN
{
    private static readonly List<MudraCasting> testingMudras = new();
    internal sealed record MudraProposal(uint Action, MudraCasting.MudraState Intent, long At, long Generation);
    private static readonly Dictionary<uint, MudraProposal> mudraPreviews = new();
    private static MudraProposal? submitted;
    private static MudraProposal? automaticMudra;
    private static long confirmedAt;
    private static long mudraGeneration = -1;

    private static void TestingMudraContext()
    {
        if (mudraGeneration == SelectionRuntime.Generation)
        {
            // Status loss normally clears this. Also expire abandoned sequences
            // if the preset was disabled when the status disappeared.
            if (confirmedAt != 0 && Environment.TickCount64 - confirmedAt >= 6000)
            {
                confirmedAt = 0;
                foreach (var state in testingMudras) state.CurrentMudra = MudraCasting.MudraState.None;
            }
            return;
        }
        confirmedAt = 0;
        mudraGeneration = SelectionRuntime.Generation;
        mudraPreviews.Clear(); automaticMudra = null; submitted = null;
        foreach (var state in testingMudras) state.CurrentMudra = MudraCasting.MudraState.None;
    }

    internal static MudraPreviewScope? BeginTestingMudra(uint input)
    {
        if (!ExperimentalSelection.ActiveNinja) return null;
        TestingMudraContext();
        mudraPreviews.Remove(input);
        return new MudraPreviewScope(input);
    }

    internal sealed class MudraPreviewScope : IDisposable
    {
        private readonly uint input;
        private readonly (MudraCasting Instance, MudraCasting.MudraState Intent)[] previous;
        internal MudraPreviewScope(uint input)
        {
            this.input = input;
            previous = testingMudras.Select(m => (m, m.CurrentMudra)).ToArray();
            // Status can arrive before the action effect. Use that evidence for
            // this preview only. Dispose restores the confirmed state.
            if (submitted is { } sign && Environment.TickCount64 - sign.At is >= 0 and < 3000 &&
                MudraToBase(LastMudra) == MudraToBase(sign.Action))
                foreach (var state in testingMudras) state.CurrentMudra = sign.Intent;
        }
        internal void Complete(uint action)
        {
            if (!MudraSigns.Contains(action)) return;
            var changed = previous.FirstOrDefault(p => p.Instance.CurrentMudra != p.Intent);
            var intent = changed.Instance?.CurrentMudra ?? previous.Select(p => p.Intent)
                .FirstOrDefault(i => i != MudraCasting.MudraState.None);
            if (intent == MudraCasting.MudraState.None) return;
            uint planned = intent switch
            {
                MudraCasting.MudraState.CastingFumaShuriken => FumaShuriken,
                MudraCasting.MudraState.CastingKaton => Katon,
                MudraCasting.MudraState.CastingRaiton => Raiton,
                MudraCasting.MudraState.CastingHuton => Huton,
                MudraCasting.MudraState.CastingDoton => Doton,
                MudraCasting.MudraState.CastingSuiton => Suiton,
                MudraCasting.MudraState.CastingGokaMekkyaku => GokaMekkyaku,
                MudraCasting.MudraState.CastingHyoshoRanryu => HyoshoRanryu,
                _ => 0,
            };
            SelectionRuntime.Plan(input, planned);
            var proposal = new MudraProposal(action, intent, Environment.TickCount64, mudraGeneration);
            mudraPreviews[input] = proposal;
            if (SelectionRuntime.Automatic) automaticMudra = proposal;
        }
        public void Dispose()
        {
            foreach (var state in previous) state.Instance.CurrentMudra = state.Intent;
        }
    }

    internal static MudraProposal? CaptureMudra(uint input, uint action)
    {
        if (!ExperimentalSelection.ActiveNinja || !MudraSigns.Contains(action)) return null;
        TestingMudraContext();
        var proposal = mudraPreviews.GetValueOrDefault(input);
        if (SelectionRuntime.Automatic && automaticMudra?.Action == action &&
            (proposal?.Action != action || proposal.At < automaticMudra.At))
            proposal = automaticMudra;
        return proposal?.Action == action && proposal.Generation == mudraGeneration &&
            Environment.TickCount64 - proposal.At is >= 0 and < 500 ? proposal : null;
    }

    internal static void SubmitMudra(MudraProposal? proposal, uint action)
    {
        if (proposal is null || proposal.Action != action || proposal.Generation != SelectionRuntime.Generation) return;
        submitted = proposal with { At = Environment.TickCount64 };
    }

    // The native queue stores the rotation root, but can resolve it again at
    // dispatch. Only the sign actually sent may bind a new intent. Do not let
    // a later hotbar preview replace a matching queued plan (e.g. Suiton).
    internal static void QueuedMudraSent(uint input, uint sent)
    {
        if (!MudraSigns.Contains(sent) || !ExperimentalSelection.ActiveNinja) return;
        TestingMudraContext();
        if (submitted is { } original && Environment.TickCount64 - original.At is >= 0 and < 3000 &&
            MudraToBase(original.Action) == MudraToBase(sent)) return;

        submitted = null;
        if (mudraPreviews.TryGetValue(input, out var preview) &&
            preview.Generation == mudraGeneration && Environment.TickCount64 - preview.At is >= 0 and < 500 &&
            MudraToBase(preview.Action) == MudraToBase(sent))
        {
            submitted = preview with { Action = sent, At = Environment.TickCount64 };
            TestingApi.Observe("MudraQueue:" + preview.Intent, sent, input, 0);
        }
    }

    internal static void ConfirmTestingMudra(uint action)
    {
        if (!ExperimentalSelection.ActiveNinja) return;
        TestingMudraContext();
        if (submitted is { } sign && Environment.TickCount64 - sign.At is >= 0 and < 3000 &&
            MudraToBase(sign.Action) == MudraToBase(action))
        {
            submitted = null;
            confirmedAt = Environment.TickCount64;
            foreach (var state in testingMudras) state.CurrentMudra = sign.Intent;
            TestingApi.Observe("MudraAccepted:" + sign.Intent, action, 0, 0);
        }
        else if (NormalJutsus.Contains(action) || TCJJutsus.Contains(action) || action == Ninjutsu)
        {
            submitted = null;
            foreach (var state in testingMudras) state.CurrentMudra = MudraCasting.MudraState.None;
        }
    }
}
