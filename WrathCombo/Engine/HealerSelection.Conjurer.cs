using WrathCombo.AutoRotation;
using WrathCombo.Combos.PvE;
using WrathCombo.Extensions;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class HealerSelection
{
    // Conjurer has only basic recovery spells. Use the shared recipient and
    // execution safety checks without running the White Mage toolkit.
    private static bool TryConjurerDamageSupport(uint input, Preset preset, out uint action)
    {
        action = input;
        var config = AutoRotationController.cfg;
        if (SelectionRuntime.Automatic || config is not { Enabled: false } ||
            RotationBehaviour.Support != true || !ExperimentalSelection.EffectiveHealing ||
            !ExperimentalSelection.EffectiveHealingGcds || !PartyInCombat() ||
            !IsHealingDamageInput(input, preset))
            return false;

        if (preset.Attributes().AutoAction?.IsAoE == true)
        {
            if (config.HealerSettings.AoEHealTargetCount is not > 0 || !ActionLearned(WHM.Medica1) ||
                !AutoRotationController.HealerTargeting.CanAoEHeal(WHM.Medica1) ||
                Ready(input, WHM.Medica1, Self, "Manual Conjurer party recovery") is not { } groupHeal)
                return false;

            action = groupHeal.Action;
            return true;
        }

        if (!ActionLearned(WHM.Cure)) return false;
        var target = SelectionRuntime.SelectAlly(WHM.Cure, eligible: ally =>
            GetTargetHPPercent(ally, config.HealerSettings.IncludeShields, forceUsePending: true) <=
                config.HealerSettings.SingleTargetHPP && ActionReadyForTarget(WHM.Cure, ally.GameObjectId));
        if (target.Recipient is not { } recipient ||
            Ready(input, WHM.Cure, recipient, "Manual Conjurer single-target recovery") is not { } heal)
            return false;

        action = heal.Action;
        return true;
    }
}
