using System;
using ECommons.GameHelpers;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Combos.PvE;

internal partial class SGE
{
    // Simple-mode support uses the existing toolkit checks, with party-need routing
    // and the same recipient/preparation ownership as advanced selection.
    private static bool TrySimplePartyRecovery(uint input, bool area, bool gcds, out uint action)
    {
        action = input;
        ulong recipient = Player.Object!.GameObjectId;
        if (!area)
        {
            if (SelectionRuntime.SelectAlly(Diagnosis).Recipient is not { } ally) return false;
            recipient = ally;
        }
        var target = Svc.Objects.SearchById(recipient);
        if (target is null) return false;
        float hp = area ? HealerPartyNeeds.Current.Health : GetTargetHPPercent(target, forceUsePending: true);
        if (hp >= 80) return false;
        if (CanWeave())
        {
            uint spell = 0;
            if (area)
            {
                if (UsePhysis()) spell = OriginalHook(Physis);
                else if (RotationBehaviour.Protection != false && UseKerachole(true)) spell = Kerachole;
                else if (RotationBehaviour.Protection != false && UseHolos()) spell = Holos;
                else if (UseIxochole()) spell = Ixochole;
                else if (UsePhilosophia()) spell = Philosophia;
                else if (RotationBehaviour.Protection != false && UsePanhaima()) spell = Panhaima;
                else if (UseAoEPepsis()) spell = Pepsis;
            }
            else
            {
                bool tank = target is Dalamud.Game.ClientState.Objects.Types.IBattleChara actor && actor.Role == CombatRole.Tank;
                if (tank && ActionReady(Taurochole) && HasAddersgall) spell = Taurochole;
                else if (ActionReady(Druochole) && HasAddersgall) spell = Druochole;
                else if (ActionReady(Pepsis) && target.HasStatus(Buffs.EukrasianDiagnosis)) spell = Pepsis;
            }
            if (spell != 0 && ActionRoutes.Allowed(spell) && TryHealingRecipient(spell, recipient, out var actual) && ActionReadyForTarget(spell, actual))
            {
                action = SelectionRuntime.Publish(input, new(spell, 0, actual, 0,
                    area ? "Simple party recovery from nearby ally needs" : "Simple single-target recovery from ally needs",
                    Environment.TickCount64, SelectionRuntime.Generation));
                return true;
            }
        }
        if (!gcds) return false;
        if (area && HasBattleTarget() && InActionRange(Pneuma) && ActionReady(Pneuma) && SelectPneuma(ref action)) return true;
        if (RotationBehaviour.Protection != false && (area ? SelectPrognosis(ref action, simpleMode: true) : SelectDiagnosis(ref action, true))) return true;
        uint heal = area ? OriginalHook(Prognosis) : Diagnosis;
        if (!ActionRoutes.Allowed(heal) || !ActionReadyForTarget(heal, recipient)) return false;
        action = SelectionRuntime.Publish(input, new(heal, heal, recipient, 0, "Simple recovery fallback on validated recipient",
            Environment.TickCount64, SelectionRuntime.Generation));
        return true;
    }
}
