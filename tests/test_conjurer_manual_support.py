"""Exercise the Conjurer path with simulated engine boundaries."""
from pathlib import Path
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]


class ConjurerSupportTest(unittest.TestCase):
    def test_actual_selector(self):
        src = (ROOT / "WrathCombo/Engine/HealerSelection.Conjurer.cs").read_text(encoding="utf-8-sig")
        method = src[src.index("    private static bool TryConjurerDamageSupport"):src.rindex("}")]
        common = (ROOT / "WrathCombo/Engine/HealerSelection.cs").read_text(encoding="utf-8-sig")
        self.assertIn("if (Job == 6) return TryConjurerDamageSupport(input, preset, out action);", common)
        fixture = """
using System;
enum Preset { ST, AoE, Other }
record AutoAction(bool IsAoE);
record Attributes(AutoAction? AutoAction);
record Actor(ulong GameObjectId, int HP);
record Target(ulong? Recipient);
record Decision(uint Action);
static class Ext {
    public static Attributes Attributes(this Preset p) => new Attributes(new AutoAction(p == Preset.AoE));
}
static class WHM { public const uint Cure = 1, Medica1 = 2; }
class HealSettings { public int? AoEHealTargetCount = 2; public bool IncludeShields; public int SingleTargetHPP = 70; }
class Settings { public bool Enabled; public HealSettings HealerSettings = new(); }
static class AutoRotationController {
    public static Settings? cfg = new();
    public static class HealerTargeting {
        public static bool GroupNeedsHealing;
        public static bool CanAoEHeal(uint action) => action == WHM.Medica1 && GroupNeedsHealing;
    }
}
static class RotationBehaviour { public static bool? Support = true; }
static class ExperimentalSelection { public static bool EffectiveHealing = true, EffectiveHealingGcds = true; }
static class SelectionRuntime {
    public static bool Automatic;
    public static Actor Ally = new(77, 100);
    public static Target SelectAlly(uint spell, Func<Actor, bool> eligible) =>
        new(spell == WHM.Cure && eligible(Ally) ? Ally.GameObjectId : null);
}
static class Probe {
    const ulong Self = 99;
    static bool Combat = true, Learned = true, Legal = true;
    static ulong Recipient;
    static bool PartyInCombat() => Combat;
    static bool ActionLearned(uint _) => Learned;
    static bool ActionReadyForTarget(uint spell, ulong t) => t == 77;
    static int GetTargetHPPercent(Actor a, bool shields, bool forceUsePending) => a.HP;
    static bool IsHealingDamageInput(uint input, Preset p) => p is Preset.ST or Preset.AoE;
    static Decision? Ready(uint input, uint action, ulong recipient, string reason) {
        Recipient = recipient; return Legal ? new(action) : null;
    }
    METHOD
    static void Check(bool ok) { if (!ok) throw new Exception("Conjurer manual support regression"); }
    static void Main() {
        Check(!TryConjurerDamageSupport(10, Preset.ST, out var action) && action == 10);
        SelectionRuntime.Ally = new(77, 60);
        Check(TryConjurerDamageSupport(10, Preset.ST, out action) && action == WHM.Cure && Recipient == 77);
        Check(!TryConjurerDamageSupport(11, Preset.AoE, out action) && action == 11);
        AutoRotationController.HealerTargeting.GroupNeedsHealing = true;
        Check(TryConjurerDamageSupport(11, Preset.AoE, out action) && action == WHM.Medica1 && Recipient == Self);
        Check(!TryConjurerDamageSupport(12, Preset.Other, out _));
        Legal = false; Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); Legal = true;
        Learned = false; Check(!TryConjurerDamageSupport(11, Preset.AoE, out _)); Learned = true;
        AutoRotationController.cfg!.HealerSettings.AoEHealTargetCount = 0;
        Check(!TryConjurerDamageSupport(11, Preset.AoE, out _));
        AutoRotationController.cfg.Enabled = true;
        Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); AutoRotationController.cfg.Enabled = false;
        SelectionRuntime.Automatic = true;
        Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); SelectionRuntime.Automatic = false;
        ExperimentalSelection.EffectiveHealingGcds = false;
        Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); ExperimentalSelection.EffectiveHealingGcds = true;
        ExperimentalSelection.EffectiveHealing = false;
        Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); ExperimentalSelection.EffectiveHealing = true;
        RotationBehaviour.Support = false;
        Check(!TryConjurerDamageSupport(10, Preset.ST, out _)); RotationBehaviour.Support = true;
        Combat = false; Check(!TryConjurerDamageSupport(10, Preset.ST, out _));
    }
}
"""
        with tempfile.TemporaryDirectory() as tmp:
            p = Path(tmp)
            (p / "Check.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                '<TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable>'
                '</PropertyGroup></Project>', encoding="utf-8")
            (p / "Program.cs").write_text(fixture.replace("METHOD", method), encoding="utf-8")
            result = subprocess.run(["dotnet", "run", "--project", str(p / "Check.csproj")],
                                    capture_output=True, text=True, timeout=120)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
