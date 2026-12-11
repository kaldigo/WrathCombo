using System;
using WrathCombo.Combos.PvE;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class HealerSelection
{
    // This permission comes from Auto support. Explicit per-input action exclusions
    // still win; no managed settings/preset file needs rewriting on upgrade.
    private static bool SupportAsylumAllowed => Job == 24 && RotationBehaviour.Support == true &&
        ExperimentalSelection.GroundTargets && TimeStoodStill >= TimeSpan.FromSeconds(3) && ActionLearned(WHM.Asylum) &&
        (CanWeave() || !InCombat()) && ActionRoutes.Allowed(WHM.Asylum);
}
