"""The real provider evaluation must use the scoped gathering recipient."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method


class TankGatheringContextTests(unittest.TestCase):
    def test_production_evaluation_recipient(self):
        root=Path(__file__).resolve().parents[1]
        source=(root/'WrathCombo/Engine/SelectionRuntime.cs').read_text(encoding='utf-8-sig')
        production=method(source,'    internal static void ObserveDamageControl(')
        entry=method(source,'    internal static IDisposable? EnterEnemyEvaluation(')
        fixture=r'''
record Decision(ulong? Recipient);
static class ExperimentalSelection {public static bool ActiveTargets;}
class Row {public int CastType=2;public bool CanTargetHostile=true,CanTargetSelf=true;}
class Sheet {public bool TryGetRow(uint a,out Row row){row=new();return a!=404;}}
class Data {public Sheet GetExcelSheet<T>()=>new();}
static class Svc {public static Data Data=new();}
static class PvpMatch {public static bool Ranking=>false; public static uint? RetryAction=>null;}
static class PveIntentRouting {public static ulong? GatheringRecipient;}
class Tests {
 static EnemyEvaluation? enemyEvaluation;
 static bool automatic;
 class EnemyEvaluation : IDisposable {public bool Initialized;public ulong? Recipient;private EnemyEvaluation? previous;public EnemyEvaluation(EnemyEvaluation? prior=null){previous=prior;}public void Dispose()=>enemyEvaluation=previous;}
 static uint OriginalHook(uint a)=>a;
 static Decision SelectEnemy(uint a,bool validateDamage)=>new(99);
 METHOD
 ENTRY
 static void Check(bool x,string why){if(!x)throw new Exception(why);}
 static void Main(){
  PveIntentRouting.GatheringRecipient=2;
  using(var context=EnterEnemyEvaluation(1000016))Check(context!=null,"Gathering has a local evaluation context even with general enemy targeting disabled");
  Check(enemyEvaluation==null,"Context cleanup restores the previous evaluation");
  PveIntentRouting.GatheringRecipient=null;Check(EnterEnemyEvaluation(1000016)==null,"Other inputs still honor disabled enemy targeting");
  PveIntentRouting.GatheringRecipient=2;Check(EnterEnemyEvaluation(119)==null,"Native unrelated manual actions do not enter gathering context");
  enemyEvaluation=new();PveIntentRouting.GatheringRecipient=2;ObserveDamageControl(7381);
  Check(enemyEvaluation.Initialized&&enemyEvaluation.Recipient==2,"Use local gathering enemy instead of the distant selected target");
  PveIntentRouting.GatheringRecipient=3;ObserveDamageControl(7381);
  Check(enemyEvaluation.Recipient==2,"Retain the original evaluation recipient through this provider");
  enemyEvaluation=new();PveIntentRouting.GatheringRecipient=null;ObserveDamageControl(7381);
  Check(enemyEvaluation.Recipient==99,"Ordinary rotation selection keeps its existing recipient logic");
  enemyEvaluation=new();PveIntentRouting.GatheringRecipient=2;ObserveDamageControl(404);
  Check(!enemyEvaluation.Initialized,"Unsupported native action metadata cannot establish a context");
 }
}
namespace Lumina.Excel.Sheets {class Action{}}
'''.replace('METHOD',production).replace('ENTRY',entry)
        with tempfile.TemporaryDirectory() as directory:
            p=Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
            (p/'Program.cs').write_text(fixture)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
