using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathCombo.Native;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Combos.PvE;

internal partial class RDM
{
    internal static uint MeleeComboAction => RdmMeleeSequence.Normalize(ComboAction);
    internal static bool CanStartManafication => RdmMeleeSequence.Next(ComboAction, ComboTimer > 0, Gauge.ManaStacks) == 0;

    internal static bool TryContinueMeleeGcd(uint input, out uint action)
    {
        action = input;
        if (!RotationBehaviour.Managed && !ExperimentalSelection.ActiveRedMage) return false;
        uint next = RdmMeleeSequence.Next(ComboAction, ComboTimer > 0, Gauge.ManaStacks);
        if (next == Verholy) next = UseHolyFlare(Verholy);
        if (next == 0 || !ActionLearned(next) || !ActionRoutes.Allowed(next)) return false;
        action = OriginalHook(next);
        return true;
    }

    internal static void ProtectMeleeSequence(uint input, Preset preset)
    {
        if (!ExperimentalSelection.ActiveRedMage || SelectionRuntime.ScriptedOpener ||
            SelectionRuntime.Commitment is not { } pending || IncomingRaise.IsRaise(pending.PlannedGcd)) return;
        bool damage = preset is Preset.RDM_ST_SimpleMode or Preset.RDM_ST_DPS &&
            CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.SingleTargetDPS, Jolt, Jolt2, Jolt3) ||
            preset is Preset.RDM_AoE_SimpleMode or Preset.RDM_AoE_DPS &&
            CustomActionHelper.OneButtonRotationChecker(input, CustomActionType.AoEDPS, Scatter, Impact);
        if (damage && RdmMeleeSequence.Next(ComboAction, ComboTimer > 0, Gauge.ManaStacks) != 0)
            SelectionRuntime.CancelCommitment("Active melee sequence supersedes old offensive cast preparation");
    }
}
