"""Exercise shared PvE immunities with Wrath's automatic recipient selector."""
from pathlib import Path
import subprocess
import tempfile
import unittest


class DamageImmunityTests(unittest.TestCase):
    def test_resistance(self):
        root = Path(__file__).resolve().parents[1] / "WrathCombo"
        folder = root / "Data/BattleData"
        data = (folder / "BattleData_3.0_HW.cs").read_text()
        check = data.split("case 508:", 1)[1].split("break;", 1)[0]
        shared = (folder / "BattleData.cs").read_text()
        method = shared[shared.index("public static Invincible IsInvincible"):].split("#endregion", 1)[0]
        program = """
using WrathCombo.Engine.Selection;
using WrathCombo.Data.BattleData;
using System.Numerics;
namespace ECommons.ExcelServices {}
namespace ECommons.GameHelpers {}
record IBattleChara(bool Hostile) { public bool IsHostile() => Hostile; }
static class Svc { public static class ClientState { public static bool IsPvP; } }
enum Invincible { True, False }
record Job(int Id) {
    public bool IsHealer() => Id is 24 or 28 or 33 or 40;
    public bool IsPhysicalRangedDps() => Id == 23;
    public bool IsMagicalRangedDps() => Id == 25;
}
static class Player { public static Job Job; }
namespace WrathCombo.Data.BattleData {
internal static partial class BattleData {
    static Func<IBattleChara,uint,HashSet<uint>,Invincible> _invincibleCheck;
    METHOD
    static void Main() {
        CHECK
        bool Immune(uint npc, uint status) => IsInvincible(new(true),npc,[status]) == Invincible.True;
        foreach (int id in new[]{24,28,33,40,25,23,19}) {
            Player.Job = new(id);
            foreach (uint npc in new uint[]{5103,5105,2663,2694,2802,2803,9999}) {
                foreach (uint status in new uint[]{477,942,3621,1649,2337,478,584,941,0,152,5316,4849}) {
                    bool expected = id switch {
                        23 => status is 478 or 584 or 941,
                        19 => false,
                        _ => status is 477 or 942 or 3621 or 1649 or 2337
                    };
                    if (Immune(npc,status) != expected ||
                        IsInvincible(new(false),npc,[status]) == Invincible.True)
                        throw new Exception($"job {id}, npc {npc}, status {status}");
                }
            }
            if (!Immune(5139,152)) throw new Exception("encounter rule lost");
            Svc.ClientState.IsPvP = true;
            if (Immune(9999,942) || Immune(9999,941)) throw new Exception("PvP");
            Svc.ClientState.IsPvP = false;
            TargetDecision Pick(uint status, bool engaged) => TargetSelection.Select(
                Vector3.Zero, 0, new(25,0), new(true,false,false,false,true),
                [new(1,Vector3.UnitX,1,!Immune(5105,status),false,1),
                 new(2,Vector3.UnitX*5,1,!Immune(5103,941),false,1,engaged)], [], []);
            if (id is 23 or 19) continue;
            if (Pick(942,true).Recipient != 2 || Pick(942,false).Recipient != null ||
                Pick(0,true).Recipient != 1) throw new Exception("automatic selection");
        }
    }
}
}
""".replace("CHECK", check).replace("METHOD", method)
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            (path / "Program.cs").write_text(program)
            (path / "DamageImmunity.cs").write_bytes((folder / "BattleData.DamageImmunity.cs").read_bytes())
            (path / "TargetSelection.cs").write_bytes((root / "Engine/Selection/TargetSelection.cs").read_bytes())
            (path / "Test.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>')
            result = subprocess.run(["dotnet", "run", "--project", str(path)], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
