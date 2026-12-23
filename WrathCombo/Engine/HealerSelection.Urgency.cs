using System;
using ECommons.GameHelpers;
using ECommons.DalamudServices;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.GameFunctions;
using WrathCombo.Combos.PvE;
using WrathCombo.Data;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class HealerSelection
{
    private static readonly EmergencyTriage emergencyParty = new();
    private static long lastSample, sampleGeneration;

    internal static void ObservePartyHealth()
    {
        long now = Environment.TickCount64;
        if (now - lastSample < 200) return;
        lastSample = now;
        if (Job is not (24 or 28 or 33 or 40) || !ExperimentalSelection.ActiveHealer ||
            !ExperimentalSelection.Forecasts || !SelectionRuntime.AllySelectionAvailable || !InCombat())
        {
            emergencyParty.Reset();
            return;
        }
        if (sampleGeneration != SelectionRuntime.Generation)
        {
            emergencyParty.Reset();
            sampleGeneration = SelectionRuntime.Generation;
        }
        foreach (var member in GetPartyMembers())
            if (SelectionRuntime.CurrentFriendlyActor(member.BattleChara) is { } actor)
                Observe(actor);
        if (Player.Object is { } self) Observe(self);

        void Observe(IBattleChara actor) => emergencyParty.Observe(actor.GameObjectId,
            actor.IsDead || actor.MaxHp == 0 ? 0 : actor.CurrentHp * 100f / actor.MaxHp, now);
    }

    internal static TargetDecision EmergencyPatient(uint spell, bool rotation)
    {
        // A manual heal uses the player's normal override chain, even with Auto Support.
        if (!rotation && !SelectionRuntime.Automatic) return SelectionRuntime.SelectAlly(spell);
        return SelectionRuntime.SelectAlly(spell,
            eligible: static actor => !StatusCache.HasStatusInCacheList(StatusCache.DoNotHealStatuses, actor),
            triage: ChooseEmergency);
    }

    private static float EmergencyHorizon()
    {
        if (ExperimentalSelection.Forecasts && InCombat() && sampleGeneration == SelectionRuntime.Generation)
        {
            var native = NativeExecution.Capture();
            return EmergencyTriage.Horizon(native.GcdTotal, native.GcdRemaining, native.CastRemaining, native.AnimationLock);
        }
        return 0;
    }

    private static bool ProjectedLethal(ulong id, float health) =>
        emergencyParty.Project(id, health, EmergencyHorizon(), Environment.TickCount64) <= 0;

    private static TargetDecision ChooseEmergency(TargetSelectionInput input, TargetDecision selected)
    {
        return emergencyParty.Choose(input, selected, Environment.TickCount64, EmergencyHorizon(),
            static id => EncounterDamage.Tankbuster(id).Seconds is >= 0 and <= 4);
    }

    [System.ThreadStatic] private static int emergencyDepth;
    internal static bool EmergencyAbilityWindow => emergencyDepth > 0 && NativeExecution.Capture().CanSubmit(false, 0);
    private readonly struct EmergencyScope : System.IDisposable
    {
        public EmergencyScope() => emergencyDepth++;
        public void Dispose() => emergencyDepth--;
    }
    // Urgency is evaluated before a retained preparation, ordinary cleanse or
    // prevention. This does not change the user's thresholds or enable a route.
    internal static SelectionDecision? UrgentRecovery(uint input, bool gcds = true, bool rotation = false)
    {
        if (!ExperimentalSelection.ActiveHealer || RotationBehaviour.Support == false) return null;
        using var emergency = new EmergencyScope();
        if (ExperimentalSelection.ActiveSage) return SGE.UrgentRecovery(input, gcds, rotation);
        var selected = EmergencyPatient(BasicHeal, rotation);
        if (selected.Recipient is not { } recipient || Svc.Objects.SearchById(recipient) is not { } target ||
            target.IsDead() || !UrgentHealth(selected.EmergencyHealth ?? GetTargetHPPercent(target, forceUsePending: true), recipient)) return null;
        if (Job == 33 && target.HasStatus(AST.Buffs.Macrocosmos, true) && LocalPlayer.HasStatus(AST.Buffs.Macrocosmos) &&
            OriginalHook(AST.Macrocosmos) == AST.MicroCosmos &&
            Ready(input, AST.MicroCosmos, Self, "Release accumulated Macrocosmos recovery for a critical ally") is { } macro) return macro;
        bool simple = Job switch
        {
            24 => IsEnabled(Preset.WHM_SimpleSTHeals),
            28 => IsEnabled(Preset.SCH_Simple_ST_Heal),
            33 => IsEnabled(Preset.AST_Simple_ST_Heals),
            _ => false,
        };
        if (simple && target is IBattleChara actor)
            foreach (var candidate in SimpleCandidates(false, actor, selected.EmergencyHealth))
                if (candidate.Followup == 0 && ImmediateRecovery(candidate.Action) &&
                    (gcds || !IsGcd(candidate.Action)) &&
                    Ready(input, candidate.Action, candidate.Recipient, "Urgent simple-mode recovery") is { } ready) return ready;
        return RecoveryFor(input, recipient, false, gcds, true, urgent: true, projected: selected.EmergencyHealth);
    }

    internal static bool UrgentHealth(float health, ulong recipient)
    {
        var buster = EncounterDamage.Tankbuster(recipient);
        return health <= 35 || health < 80 && buster.Recipient == recipient && buster.Seconds is >= 0 and <= 4;
    }

    private static bool ImmediateRecovery(uint action) => action is
        WHM.Benediction or WHM.Tetragrammaton or WHM.AfflatusSolace or WHM.Cure or WHM.Cure2 or
        SCH.Lustrate or SCH.Excogitation or SCH.Physick or SCH.Adloquium or
        AST.EssentialDignity or AST.CelestialIntersection or AST.Benefic or AST.Benefic2;
}
