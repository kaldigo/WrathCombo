using WrathCombo.Combos.PvE;
using WrathCombo.Extensions;
using WrathCombo.Native;

namespace WrathCombo.Engine;

internal static partial class HealerSelection
{
    private static bool IsHealingDamageInput(uint input, Preset preset)
    {
        var attributes = preset.Attributes();
        if (attributes.AutoAction is not { IsHeal: false } damage) return false;
        var type = CustomActionHelper.GetTypeByAttribute(damage);
        return CustomActionHelper.OneButtonRotationChecker(input, type) ||
            !CustomActionHelper.CustomActionEnabled(type) && attributes.ReplaceSkill?.ActionIDs.Contains(input) == true;
    }
}
