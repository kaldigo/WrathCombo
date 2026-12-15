"""Replay production job branches with controlled action unlocks and gauges."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method

ROOT = Path(__file__).resolve().parents[1] / "WrathCombo"


def read(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")


def job(name, suffix=""):
    return read(f"Combos/PvE/{name}/{name}{suffix}.cs")


def run(code):
    with tempfile.TemporaryDirectory() as folder:
        project = Path(folder) / "Replay.csproj"
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                           '<TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
                           '<Nullable>enable</Nullable></PropertyGroup></Project>')
        (Path(folder) / "Program.cs").write_text(code, encoding="utf-8")
        subprocess.run(["dotnet", "run", "--project", str(project), "-p:UseSharedCompilation=false"],
                       check=True, timeout=120)


class ContinuityTests(unittest.TestCase):
    def test_job_sequences(self):
        sam = method(job("SAM", "_Helper"), "    private static uint DoBasicCombo(")
        sam = sam[sam.index("if (onAoE)"):sam.index("        if (ComboTimer > 0)\n")]
        dnc = job("DNC").split("// AoE Dance of the Dawn", 1)[1]
        dnc = dnc[dnc.index("return OriginalHook(DanceOfTheDawn);")+len("return OriginalHook(DanceOfTheDawn);"):dnc.index("// AoE combos and burst attacks")]
        ast = job("AST").split("internal class AST_AOE_DPS :")[1].split("int divHPThreshold = ")[1].split(";")[0]
        viper = job("VPR", "_Helper")
        code = r"""
class Replay {
 static void Check(bool condition,string reason){if(!condition)throw new Exception(reason);}
 static int ComboTimer=5,SenCount=0;
 static uint ComboAction=Fuga;
 const uint Fuga=1,Fuko=2,Oka=3,Mangetsu=4,HuntersDen=5,SwiftskinsDen=6,SaberDance=7,StarfallDance=8,Tillana=9,TechnicalStep=10,
    Vicepit=11,Vicewinder=12,HuntersCoil=13,SwiftskinsCoil=14,SplitShot=15,HeatedSplitShot=16,SlugShot=17,HeatedSlugShot=18,
    CleanShot=19,SpreadShot=20,Reassemble=21,Twinfang=22,Twinblood=23,TwinfangThresh=24,TwinbloodThresh=25;
 static bool HasKa=false,HasGetsu=false,enabled=true,ready=true,UsedHuntersDen,UsedSwiftskinsDen,UsedVicepit,
    UsedVicewinder,UsedHuntersCoil,UsedSwiftskinsCoil,VPR_VicewinderBuffPrio=false,inRange=true,boss;
 static int VPR_AoE_VicepitComboRangeCheck=0,level=35;
 static bool ActionLearned(uint id)=>id switch{Oka=>level>=45,Mangetsu=>level>=35,_=>true};
 static uint OriginalHook(uint id)=>id;
 static bool InActionRange(uint id)=>inRange;
 static bool InMeleeRange()=>inRange;
 static bool IsEnabled(Preset p)=>enabled;
 static bool ActionReady(uint id)=>ready;
 static bool UseReassemble(bool area,int choice,int pool,int hp)=>false;
 static bool TryGetFirstVicewinderCoil(bool priority,out uint coil){coil=HuntersCoil;return true;}
 static int DNC_ST_Adv_SaberThreshold=50,DNC_AoE_Adv_SaberThreshold=90;
 static class Gauge {public static int Esprit=60;}
 static class Buffs {public const int Fuka=1,Fugetsu=2,TechnicalFinish=3,FlourishingStarfall=4,FlourishingFinish=5,
   Reawakened=6,FellhuntersVenom=7,FellskinsVenom=8,HuntersVenom=9,SwiftskinsVenom=10;}
 static class LocalPlayer {public static int buff;public static bool HasStatus(int id)=>id==buff;public static StatusData Status(int id)=>new();}
 class StatusData {public float RemainingTimeOrZero()=>0;}
 enum Preset {DNC_AoE_Adv_SaberDance,DNC_AoE_Adv_Tillana,VPR_AoE_SimpleMode,VPR_ST_SimpleMode,VPR_AoE_VicepitWeaves,
    VPR_ST_VicewinderWeaves,VPR_AoE_VicepitCombo,VPR_ST_VicewinderCombo,VPR_ST_UncoiledFury,VPR_ST_RangedUptime}
 static uint Sam(bool onAoE=true,bool useOka=true){ SAM_BODY return 0;}
 static uint Dnc(){ DNC_BODY return 0;}
 static bool InBossEncounter()=>boss;
 static int AST_ST_DPS_DivinationOption=50,AST_ST_DPS_DivinationSubOption=1,AST_AOE_DivinationOption=10,AST_AOE_DivinationSubOption=0;
 static int Ast()=>AST_BODY;
 JOB_METHODS
 static void Main(){
  level=34;Check(Sam()==Fuga,"before Mangetsu");
  foreach(int sync in new[]{35,44}){level=sync;Check(Sam()==Mangetsu,"no Fuka, Oka locked");}
  level=45;Check(Sam()==Oka&&Sam(useOka:false)==Mangetsu,"Oka unlock and opt out");
  Check(Dnc()==0,"AoE must ignore ST threshold");
  LocalPlayer.buff=Buffs.TechnicalFinish;Check(Dnc()==SaberDance,"enabled burst");
  enabled=false;Check(Dnc()==0,"disabled during burst");
  enabled=true;ready=false;Check(Dnc()==0,"unready during burst");
  ready=true;LocalPlayer.buff=0;Gauge.Esprit=90;Check(Dnc()==SaberDance,"AoE threshold");
  Check(Ast()==10,"AoE Divination threshold");boss=true;Check(Ast()==0,"AoE boss exemption");
  AST_AOE_DivinationSubOption=1;Check(Ast()==10,"AoE boss cutoff");
  foreach(bool area in new[]{false,true})foreach(bool simple in new[]{false,true}){
   uint x=0;
   bool Next(uint expected,bool weave=false)=>ContinueTwinblade(ref x,area,simple,weave)&&x==expected;
   UsedVicepit=true;Check(Next(SwiftskinsDen),"Vicepit");UsedVicepit=false;
   UsedHuntersDen=true;Check(Next(SwiftskinsDen),"Hunter first");UsedHuntersDen=false;
   UsedSwiftskinsDen=true;Check(Next(HuntersDen),"Swiftskin first");UsedSwiftskinsDen=false;
   UsedVicewinder=true;Check(Next(HuntersCoil),"Vicewinder");UsedVicewinder=false;
   UsedHuntersCoil=true;Check(Next(SwiftskinsCoil),"Hunter coil first");UsedHuntersCoil=false;
   UsedSwiftskinsCoil=true;Check(Next(HuntersCoil),"Swiftskin coil first");UsedSwiftskinsCoil=false;
   LocalPlayer.buff=Buffs.FellhuntersVenom;Check(Next(Twinfang,true),"Den weave");
   LocalPlayer.buff=Buffs.SwiftskinsVenom;Check(Next(Twinblood,true),"Coil weave");
   LocalPlayer.buff=0;Check(!ContinueTwinblade(ref x,area,simple,false),"no stale continuation");
  }
  uint a=0;UsedVicepit=true;enabled=false;Check(!ContinueTwinblade(ref a,false,false,false),"disabled cross-mode continuation");
  enabled=true;inRange=false;Check(!ContinueTwinblade(ref a,false,false,false),"out of range");
  foreach(uint previous in new[]{SplitShot,HeatedSplitShot,SlugShot,HeatedSlugShot}){
   ComboAction=previous;Check(ContinueBasicCombo()==(previous<=HeatedSplitShot?SlugShot:CleanShot),"heated rank");
  }
  ComboTimer=0;Check(ContinueBasicCombo()==SplitShot,"expired MCH combo");
 }
}
"""
        methods = [method(job("VPR"), "    private static bool ContinueTwinblade("),
                   method(job("MCH", "_Helper"), "    private static uint ContinueBasicCombo(")]
        for name in ["UseVicepitCombo", "UseVicewinderCombo", "TryGetNextVicewinderCoil", "UseViceTwinWeaves"]:
            methods.append(method(viper, f"    private static bool {name}("))
        run(code.replace("SAM_BODY", sam).replace("DNC_BODY", dnc).replace("AST_BODY", ast)
            .replace("JOB_METHODS", "\n".join(methods)))

    def test_rotation_inputs_and_sync(self):
        provider = read("CustomCombo/CustomCombo.cs")
        bindings = provider[provider.index("        if (damageInput)\n        {", provider.index('Observe("Provider.Result:')):provider.index("        resultingActionID = Engine.ExecutionSafety.Review")]
        routing = read("Engine/PveIntentRouting.cs")
        matches = routing[routing.index("    internal static bool? Matches"):routing.index("    internal static bool? CaptureMode")]
        check = method(read("Native/CustomActionManager.cs"), "    public static bool OneButtonRotationChecker(")
        guard = method(read("Engine/RotationInput.cs"), "    internal static bool Matches(")
        sync = method(read("Core/ActionReplacer.cs"), "    private bool UseSyncedSingle(")
        code = r"""
using Engine = Replay;
using RDM = Replay;
using BLM = Replay;
using PCT = Replay;
using CustomActionHelper = Replay;
using CustomComboFunctions = Replay;
using PveIntentRouting = Replay;
enum Job { PLD, BLU }
enum CustomActionType {SingleTargetDPS,AoEDPS,SingleTargetHeals,AoEHeals}
record Provider(bool IsHeal, bool IsAoE);
record Roots(List<uint> ActionIDs);
record Preset(Provider AutoAction,Roots ReplaceSkill,bool Enabled=true) {
 public Preset Attributes()=>this;
}
record CustomCombo(Preset Preset);
class Replay {
 static class Player { public static Job Job; }
 static class All { public const uint AoEDPS=1000004; }
 static class Svc { public static class ClientState {public static bool IsPvP;} }
 static class EmergencyRotation {public static bool Resolving;}
 static class SelectionRuntime { public static bool Automatic; public static void ObserveDamageControl(uint input){} }
 static class PvPIntentRouting { public static bool? Matches(uint input, CustomActionType type)=>null; }
 static bool custom,active,area,combat,enemy;
 const uint FullRotation=1000016;
 static uint syncedInput;
 static bool InCombat()=>combat;
 static bool HasBattleTarget()=>enemy;
 static bool IsEnabled(Preset p)=>p.Enabled;
 static HashSet<uint> learned=[10];
 static bool ActionLearned(uint id)=>learned.Contains(id);
 static bool CustomActionEnabled(CustomActionType type)=>custom;
 static CustomActionType GetTypeByAttribute(Provider action)=>(CustomActionType)((action.IsHeal?2:0)+(action.IsAoE?1:0));
 static uint GetActionId(CustomActionType type)=>type==CustomActionType.AoEDPS?All.AoEDPS:1000000u+(uint)type;
 HashSet<uint> areaInputs=[20,21];
 List<CustomCombo> damageProviders=[];
 PRODUCTION
 // Model binders that would all claim the spell if called.
 static uint BindInstant(uint input,uint result,Preset p)=>result+1;
 static uint BindSwiftcast(uint input,uint result,Preset p)=>result+1;
 static uint ReviewTestingCast(uint input,uint result,Preset p)=>result+1;
 static uint Bind(uint actionID,Preset Preset){
  bool damageInput=Matches(actionID,Preset,false);
  uint resultingActionID=99;
  BINDINGS
  return resultingActionID;
 }
 static void Check(bool value,string scenario){if(!value)throw new Exception(scenario);}
 static void Main(){
  var st=new Preset(new(false,false),new([10,11]));
  var aoe=new Preset(new(false,true),new([20,21]));
  var heal=new Preset(new(true,false),new([30]));
  var r=new Replay();r.damageProviders=[new(st),new(aoe)];
  Check(Bind(99,st)==99 && Bind(10,st)!=99,"manual Swiftcast stays independent of damage preparation");
  Check(!Matches(99,st,false)&&!Matches(99,heal,true),"unrelated manual control");
  Check(Matches(10,st,false)&&Matches(11,st,false)&&!Matches(20,st,false),"native and upgraded button");
  Check(Matches(30,heal,true)&&!Matches(30,heal,false),"healing and damage are independent");
  Check(!r.UseSyncedSingle(20),"idle without a target");
  enemy=true;
  Check(r.UseSyncedSingle(20)&&r.UseSyncedSingle(21)&&!r.UseSyncedSingle(99),"manual targeted sync");
  syncedInput=20;
  Check(Matches(20,st,false)&&!Matches(20,aoe,false),"locked native AoE maps to ST");
  syncedInput=0;
  learned.Add(20);Check(!r.UseSyncedSingle(21),"base rank available");
  learned.Remove(20);learned.Add(21);Check(!r.UseSyncedSingle(20),"upgraded rank available");
  learned.Remove(21);enemy=false;combat=true;custom=true;
  Check(!Matches(10,st,false)&&Matches(1000000,st,false),"custom root replaces native recognition");
  Check(!r.UseSyncedSingle(20)&&r.UseSyncedSingle(All.AoEDPS),"only custom input routes");
  syncedInput=All.AoEDPS;
  Check(Matches(All.AoEDPS,st,false)&&!Matches(All.AoEDPS,aoe,false),"custom synced route");
  syncedInput=0;active=true;area=true;
  Check(Matches(FullRotation,aoe,false)&&!Matches(FullRotation,st,false),"combined area");
  area=false;Check(Matches(FullRotation,st,false),"combined single");
  active=false;
  SelectionRuntime.Automatic=true;Check(!r.UseSyncedSingle(All.AoEDPS),"runner uses its own learned check");
  SelectionRuntime.Automatic=false;Svc.ClientState.IsPvP=true;Check(!r.UseSyncedSingle(All.AoEDPS),"PvP");
  Svc.ClientState.IsPvP=false;Player.Job=Job.BLU;Check(!r.UseSyncedSingle(All.AoEDPS),"spellbook");
  Player.Job=Job.PLD;learned.Clear();Check(!r.UseSyncedSingle(All.AoEDPS),"no learned single");
  learned.Add(10);r.damageProviders=[new(st),new(aoe with {Enabled=false})];
  Check(!r.UseSyncedSingle(All.AoEDPS),"disabled area provider");
 }
}
"""
        run(code.replace("BINDINGS",bindings).replace("PRODUCTION", "\n".join([matches, check.replace("Engine.PveIntentRouting.", "PveIntentRouting."), guard, sync.replace("Native.", "")])))
