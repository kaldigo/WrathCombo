using WrathCombo.Extensions;
using WrathCombo.Native;

namespace WrathCombo.Engine;

internal static class RotationInput
{
    internal static bool Matches(uint input, Preset preset, bool healing)
    {
        var attributes = preset.Attributes();
        if (attributes.AutoAction is not { } action || action.IsHeal != healing) return false;
        var type = CustomActionHelper.GetTypeByAttribute(action);
        if (PveIntentRouting.Matches(input, type) is { } routed) return routed;
        return CustomActionHelper.OneButtonRotationChecker(input, type) ||
            !CustomActionHelper.CustomActionEnabled(type) && attributes.ReplaceSkill?.ActionIDs.Contains(input) == true;
    }
}
