"""Run production WHM/SCH/AST and SGE dispatch against controlled native boundaries."""
from pathlib import Path
import subprocess
import tempfile
import unittest


def method(source, signature):
    start = source.index(signature)
    body = source.index('{', start)
    depth = 1
    end = body + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]


class PartyRecoveryRoutingTests(unittest.TestCase):
    def test_production_dispatch_is_independent_of_damage_area(self):
        root = Path(__file__).resolve().parents[1]
        common = (root/'WrathCombo/Engine/HealerSelection.cs').read_text(encoding='utf-8-sig')
        sage = (root/'WrathCombo/Combos/PvE/SGE/SGE_Selection.cs').read_text(encoding='utf-8-sig')
        common_method = method(common, '    internal static unsafe SelectionDecision? Recovery(')
        sage_method = method(sage, '    internal static bool TryTestingSelection(')
        classifier = method((root/'WrathCombo/Engine/RotationInput.cs').read_text(), '    internal static bool Matches(')
        # The existing emergency dispatch must remain ahead of either recovery selector.
        self.assertLess(common.index('UrgentRecovery(input,'), common.index('if (Recovery(input,'))
        self.assertLess(sage_method.index('UrgentRecovery(input,'), sage_method.index('HealerPartyNeeds.UseArea'))
        harness = r'''
using static Fixture;
using static Helpers;
class Fixture {
 public static uint RawJob=24; public static uint Job=>RawJob==6?24:RawJob; public const ulong Self=1;
 public static bool Automatic,PartyArea,Emergency,CustomEnabled,Support=true,Gcds=true,GroupAvailable=true,AllyAvailable=true;
 public static bool? UsedArea;public static bool UsedGcds;
 public static void Reset(){Automatic=PartyArea=Emergency=CustomEnabled=false;Support=Gcds=GroupAvailable=AllyAvailable=true;UsedArea=null;}
}
record SelectionDecision(uint Action,uint PlannedGcd=0,ulong Recipient=0,uint Preparation=0,string Reason="",long ObservedAt=0,long Generation=0);
record TargetDecision(ulong? Recipient,TargetSource Source=TargetSource.Automatic);
enum TargetSource { Automatic }
class Actor {public ulong GameObjectId=>1;public bool HasCleansableDebuff=>false;public bool HasStatus(uint id)=>false;}
static class Helpers {
 public static Actor LocalPlayer=new();
 public static bool CanWeave()=>false;
 public static bool HasBattleTarget()=>true;
 public static bool InActionRange(uint a)=>true;
 public static bool ActionReady(uint a)=>true;
 public static bool ActionReadyForTarget(uint a,ulong t)=>true;
 public static bool IsEnabled(Preset p)=>false;
 public static float GetPartyAvgHPPercent()=>65;
 public static float GetTargetHPPercent(Actor? a,bool shields=false)=>65;
 public static uint OriginalHook(uint a)=>a;
}
static class Player {public static Actor Object=new();}
static class Svc {public static Objects Objects=new();}
class Objects {public Actor? SearchById(ulong id)=>new();}
static class ExperimentalSelection {public static bool ActiveSage=>true;public static bool EffectiveHealing=>true;public static bool EffectiveHealingGcds=>Gcds;}
static class RotationBehaviour {public static bool? Support=>Fixture.Support;public static bool? Protection=>true;}
static class HealerPartyNeeds {public static bool UseArea(bool requested,bool damage)=>Automatic||damage?PartyArea:requested;public static Plan Current=>new();public record Plan(float Health=65);}
static class SelectionRuntime {
 public static bool Automatic=>Fixture.Automatic;public static long Generation=>1;
 public static TargetDecision SelectAlly(uint a)=>new(AllyAvailable?10ul:null);
 public static uint Publish(uint i,SelectionDecision d)=>d.Action;
}
static class ActionRoutes {public static bool Allowed(uint a)=>true;}
enum CustomActionType {SingleTargetHeals,AoEHeals,SingleTargetDPS,AoEDPS}
static class PveIntentRouting {public static bool? Matches(uint id,CustomActionType t)=>null;}
static class CustomActionHelper {public static bool OneButtonRotationChecker(uint a,CustomActionType t,params uint[] ids)=>a==1||a==1000016;public static bool CustomActionEnabled(CustomActionType type)=>CustomEnabled;public static CustomActionType GetTypeByAttribute(AutoAction a)=>CustomActionType.SingleTargetDPS;}
record AutoAction(bool IsHeal);
record ReplaceSkill(List<uint> ActionIDs);
record Attributes(AutoAction AutoAction,ReplaceSkill ReplaceSkill);
static class PresetAttributes {public static Attributes Attributes(this Preset p)=>new(new(p==Preset.GenericHeal),new([119]));}
enum Preset {GenericDamage,GenericHeal,SGE_ST_Advanced_Heal,SGE_AoE_Advanced_Heal,SGE_ST_Advanced_DPS,SGE_AoE_Advanced_DPS,
 SGE_ST_Simple_DPS,SGE_AoE_Simple_DPS,SGE_ST_Simple_Heal,SGE_AoE_Simple_Heal,SGE_AoE_Adv_Heal_Zoe,SGE_ST_Adv_Heal_Esuna}
static class All {public const uint Cease=1000015;}
static class AST {public const uint Macrocosmos=1,MicroCosmos=2;public static class Buffs{public const uint Macrocosmos=3;}}
class HealerSelection {
 public static uint BasicHeal=>1;
 static SelectionDecision? Ready(uint i,uint a,ulong r,string why)=>new(a,Recipient:r);
 static SelectionDecision? RecoveryFor(uint i,ulong r,bool area,bool gcds,bool explicitlyRequested){
  UsedArea=area;UsedGcds=gcds;return area&&!GroupAvailable?null:new(area?100u:200u,Recipient:r);
 }
COMMON
CLASSIFIER
 public static bool DamageInput(uint i,Preset p)=>Matches(i,p,false);
}
class SGE {
 public const uint Diagnosis=24284,Prognosis=24286,Dosis=1,Dosis2=2,Dosis3=3,Dyskrasia=4,Dyskrasia2=5,Pneuma=24318;
 public static class Buffs {public const uint Zoe=9;}
 public static class Role {public const uint Esuna=7568;}
 public static class Config {
  public static List<int> SGE_AoE_Heals_Priority=new(),SGE_ST_Heals_Priority=new();
  public static bool SGE_ST_Adv_Heal_IncludeShields=false;public static int SGE_ST_Adv_Heal_Esuna=40;
 }
 static SelectionDecision? UrgentRecovery(uint i,bool gcds,bool rotation=false)=>Emergency&&Support?new(999):null;
 static bool ExperimentalContinuation(ref uint a)=>false;
 static SelectionDecision? AutomaticPrevention(bool a,bool b,uint input,bool gcds)=>null;
 static bool TryTestingUtility(ref uint a,bool area)=>false;
 static bool TryAoEHealOption(int i,out uint a,out int t){a=0;t=0;return false;}
 static bool TrySTHealOption(int i,Actor? t,out uint a,out int hp){a=0;hp=0;return false;}
 static bool TryHealingRecipient(uint a,ulong t,out ulong actual){actual=t;return true;}
 static bool SelectPneuma(ref uint a)=>false;
 static bool SelectPrognosis(ref uint a,float? deadline=null){UsedArea=true;a=100;return GroupAvailable;}
 static bool SelectDiagnosis(ref uint a,bool simple){UsedArea=false;a=200;return true;}
 static bool TrySimplePartyRecovery(uint i,bool area,bool gcds,out uint a){UsedArea=area;UsedGcds=gcds;a=area?100u:200u;return gcds;}
 static float? ForecastRaidwide()=>null;
SAGE
}
class Tests {
 static int checks;
 static void Check(bool x,string reason){checks++;if(!x)throw new Exception(reason);}
 static void Main(){
  Reset();Check(HealerSelection.DamageInput(119,Preset.GenericDamage),"Native split rotation root permits opted-in healing");
  Check(!HealerSelection.DamageInput(140,Preset.GenericDamage),"Unrelated native actions are not rotation inputs");
  Check(!HealerSelection.DamageInput(119,Preset.GenericHeal),"Manual healing controls retain their own intent");
  CustomEnabled=true;Check(!HealerSelection.DamageInput(119,Preset.GenericDamage),"A native action stays direct when custom replacement is enabled");
  Check(HealerSelection.DamageInput(1000016,Preset.GenericDamage),"Custom combined controls remain recognized");
  foreach(uint job in new uint[]{6,24,28,33}) {
   Reset();RawJob=job;PartyArea=true;
   Check(HealerSelection.Recovery(1,false,true,false)?.Action==100&&UsedArea==true,"ST damage must allow group recovery");
   Reset();Check(HealerSelection.Recovery(1,true,true,false)?.Action==200&&UsedArea==false,"AoE damage must allow ST recovery");
   Reset();PartyArea=true;Check(HealerSelection.Recovery(1,false,true,true)?.Action==200,"Explicit manual ST intent is preserved");
   Reset();Check(HealerSelection.Recovery(1,true,true,true)?.Action==100,"Explicit manual AoE intent is preserved");
   Reset();Automatic=PartyArea=true;Check(HealerSelection.Recovery(1,false,true,true)?.Action==100,"Automatic heal providers choose party need");
   Reset();PartyArea=true;GroupAvailable=false;Check(HealerSelection.Recovery(1,false,true,false)?.Action==200,"Unavailable group heal falls back to ST");
   Reset();Automatic=PartyArea=true;GroupAvailable=false;Check(HealerSelection.Recovery(1,false,true,true)?.Action==200,"Automatic heal provider can also fall back to ST");
   Reset();PartyArea=true;AllyAvailable=false;Check(HealerSelection.Recovery(1,false,true,false)?.Recipient==1,"Group recovery does not require a valid single-target override");
   Reset();PartyArea=true;HealerSelection.Recovery(1,false,false,false);Check(!UsedGcds,"GCD-healing permission reaches the selected group provider");
  }
  foreach(var p in new[]{Preset.SGE_ST_Advanced_DPS,Preset.SGE_AoE_Advanced_DPS,Preset.SGE_ST_Simple_DPS,Preset.SGE_AoE_Simple_DPS}) {
   Reset();PartyArea=true;Check(SGE.TryTestingSelection(1,p,out var a)&&a==100&&UsedArea==true,"Every Sage DPS mode supports group healing regardless of enemy count");
   Reset();Check(SGE.TryTestingSelection(1,p,out a)&&a==200&&UsedArea==false,"Every Sage DPS mode supports ST recovery");
   Reset();Emergency=PartyArea=true;Check(SGE.TryTestingSelection(1,p,out a)&&a==999&&UsedArea==null,"Urgent save precedes group routing");
   Reset();Support=false;PartyArea=true;Check(!SGE.TryTestingSelection(1,p,out _),"Support off preserves Sage damage input");
   Reset();Gcds=false;PartyArea=true;Check(!SGE.TryTestingSelection(1,p,out _),"GCD-healing off cannot force a Sage healing GCD");
  }
  foreach(var p in new[]{Preset.SGE_ST_Advanced_Heal,Preset.SGE_AoE_Advanced_Heal,Preset.SGE_ST_Simple_Heal,Preset.SGE_AoE_Simple_Heal}) {
   Reset();Automatic=PartyArea=true;Check(SGE.TryTestingSelection(1,p,out var a)&&a==100,"Automatic Sage heal providers use group needs");
  }
  Console.WriteLine($"Native dispatch routing: {checks} production recovery checks passed.");
 }
}
'''.replace('COMMON', common_method).replace('SAGE', sage_method).replace('CLASSIFIER', classifier)
        with tempfile.TemporaryDirectory() as directory:
            p = Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'], check=True, timeout=120)
