using System.Linq;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.GameFunctions;
using WrathCombo.Combos.PvE;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class HealerSelection
{
    // A prepared raise owns the next spell. Ordinary low HP alone is not a
    // reason to spend Swiftcast elsewhere. Use HP after known pending heals.
    internal static bool RaiseEmergency(float hp, float? raidwide, float? buster) =>
        hp <= 15 || hp <= 35 && raidwide is >= 0 and <= 3 ||
        hp < 80 && buster is >= 0 and <= 3;

    private static bool ImmediateDanger(IBattleChara ally)
    {
        float hp = GetTargetHPPercent(ally, forceUsePending: true);
        return ProjectedLethal(ally.GameObjectId, hp) || hp < 80 && RaiseEmergency(hp,
            hp <= 35 ? EncounterForecast.Earliest(BossForecastProvider.Raidwide, ObservedRaidwide().Seconds) : null,
            EncounterDamage.Tankbuster(ally.GameObjectId).Seconds);
    }

    internal static bool RunRaisePriority(bool autoRez, bool swiftOnly, bool cleanse, bool healing)
    {
        if (!ExperimentalSelection.ActiveHealer || RotationBehaviour.Support == false ||
            !(ExperimentalSelection.IncludeRaise || autoRez) ||
            SelectionRuntime.Commitment == null && !GetPartyMembers().Any(m =>
                m.BattleChara is { IsDead: true, Role: CombatRole.Tank })) return false;
        using var route = new ActionRouteContext(ActionRoutes.For(RaiseSpell));
        SelectionRuntime.BeginPreview(RaiseSpell);
        var decision = RaisePriority(RaiseSpell, true, cleanse, healing, true, autoRez && swiftOnly);
        if (decision == null) return false;
        // Re-evaluate on the next tick during animation lock or the server's
        // preparation/status gap. Never cancel a queued manual action.
        if (decision.Action != All.Cease) SelectionRuntime.ExecuteAutomatic(decision);
        return true;
    }

    private static SelectionDecision? RaisePriority(uint input, bool startTank, bool cleanse, bool healing, bool gcds, bool swiftOnly = false)
    {
        var pending = SelectionRuntime.Commitment;
        if (pending != null && (pending.PlannedGcd != RaiseSpell || !CommitmentStillNeeded(pending))) return null;
        var party = GetPartyMembers();
        if (pending == null && (!startTank ||
            !party.Any(m => m.BattleChara is { IsDead: true, Role: CombatRole.Tank }))) return null;

        // Never let an ordinary dispel take the place of an actual Doom.
        if (cleanse && party.Any(m => m.BattleChara is { IsDead: false, HasCleansableDoom: true }) &&
            SelectionRuntime.SelectAlly(Role.Esuna, eligible: a => a.HasCleansableDoom).Recipient is { } doomed &&
            Ready(input, Role.Esuna, doomed, "Lethal cleanse before resurrection") is { } esuna)
            return esuna;

        if (healing && party.Any(m => m.BattleChara is { IsDead: false } a && ImmediateDanger(a)) &&
            UrgentRecovery(input, gcds, rotation: startTank) is { } save) return save;
        if (pending != null) return Continuation(input);

        if (SelectionRuntime.SelectAlly(RaiseSpell, eligible: a => a.Role == CombatRole.Tank && a.IsInParty())
            .Recipient is not { } tank) return null;

        // Do not initiate a long hard cast over active injuries. Allow Swiftcast
        // even at an idle GCD, when there is no ordinary weave window.
        if (!LocalPlayer.HasStatus(Role.Buffs.Swiftcast) && !ActionReadyForTarget(Role.Swiftcast, Self) &&
            (swiftOnly || party.Any(m => m.BattleChara is { IsDead: false } a && GetTargetHPPercent(a, forceUsePending: true) < 50)))
            return null;
        using var emergency = new EmergencyScope();
        return RaiseOnRecipient(input, tank);
    }
}
