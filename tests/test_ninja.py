"""Exercise production Ninja selection and routing against simulated game inputs."""
from pathlib import Path
import subprocess
import tempfile
import unittest


class NinjaTests(unittest.TestCase):
    def test_mudra_lifecycle(self):
        root = Path(__file__).resolve().parents[1] / "WrathCombo"
        nin = root / "Combos/PvE/NIN"
        helper = (nin / "NIN_Helper.cs").read_text(encoding="utf-8-sig")
        selection = (nin / "NIN_Selection.cs").read_text().split("namespace WrathCombo.Combos.PvE;")[1]
        routing = (root / "Engine/PveIntentRouting.cs").read_text()
        adaptive = (root / "Engine/Selection/AdaptiveDamage.cs").read_text().split("namespace WrathCombo.Engine.Selection;")[1]
        hook = (root / "Data/ActionWatching.cs").read_text()
        submit = hook[hook.index("            if (trackedPress && dispatchedAction != 0 && (submitted"):hook.index("            Engine.NativeExecution.ObserveResult(accepted);")]

        self.assertIn("NIN.QueuedMudraSent(previousQueue != 0 ? previousQueue : actionManager->QueuedActionId, selectionPress.SentAction)", hook)
        self.assertEqual((nin / "NIN.cs").read_text().count("MudraState.ContinueRotationMudra("), 4)

        def part(start, end):
            return helper[helper.index(start):helper.index(end, helper.index(start))]

        casting = part("        public enum MudraState", "    #region Mudra Standalone Logic")
        code = r"""
using System;
using System.Collections.Generic;
using System.Linq;
using WrathCombo.Engine;

namespace WrathCombo.Engine { static class ExperimentalSelection {internal static bool ActiveNinja=true;}static class SelectionRuntime {internal static long Generation=1;internal static bool Automatic;internal static void Plan(uint input,uint planned){}}static class TestingApi {internal static void Observe(string kind,uint a,uint b,ulong id){}} }
ADAPTIVE
namespace WrathCombo.Engine {
 static class PveIntentRouting {
  static class Options {public const int Job=30;}
  static bool InPvP()=>false;
  static void Context(){}
  internal const uint FullRotation=1000016;
  internal static bool previewArea;
  static bool active=>true;
  static bool area=>previewArea;
  internal static AdaptiveDamage choice=new();
  static (uint Action,bool Area,long At) pending;
  ROUTING
}
SELECTION
internal partial class NIN {
 internal const uint Ten=2259,Chi=2261,Jin=2263,TenCombo=18805,ChiCombo=18806,JinCombo=18807,FumaShuriken=2265,Katon=2266,Raiton=2267,Huton=2269,Doton=2270,Suiton=2271,GokaMekkyaku=16491,HyoshoRanryu=16492;
 internal static HashSet<uint> MudraSigns=[Ten,Chi,Jin,TenCombo,ChiCombo,JinCombo];
 internal const uint Ninjutsu=2260;
 internal static HashSet<uint> NormalJutsus=[FumaShuriken,Raiton,Suiton,Katon,Huton,Doton,HyoshoRanryu,GokaMekkyaku],TCJJutsus=[];
 FLAGS

 internal const uint Rabbit=2272, Hyoton=2268;
 internal static bool TenReady=true, HasKassatsu;
 internal static bool ActionReady(uint a)=>TenReady;
 GATES
 internal static class Buffs {internal const ushort Kassatsu=497,TenChiJin=1186;}
 internal static class LocalPlayer {internal static bool HasStatus(ushort status)=>status==Buffs.Kassatsu?HasKassatsu:tcj;}
 internal static MudraFlags Flags;
 DECODER
 internal class MudraCasting {
  public MudraState CurrentMudra;
  public MudraCasting(){testingMudras.Add(this);}
 CASTING
 static void Dispatch(uint input,uint dispatchedAction,bool submitted=true,bool matchingQueue=false,uint previousQueue=0){
  bool trackedPress=true;
  var selectionPress=new { SentAction=submitted?dispatchedAction:0u };
  var actionManager=new Queue(dispatchedAction);
  var mudra=CaptureMudra(input,dispatchedAction);
  var adaptiveMode=PveIntentRouting.CaptureMode(input);
  SUBMIT
 }
 record Queue(uint QueuedActionId);
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 static bool tcj;
 static bool TrickDisabledAoE;
 enum Preset {NIN_AoE_AdvancedMode_Ninjitsus_Goka,NIN_ST_AdvancedMode_TrickAttack}
 static bool gokaLearned=true,gokaEnabled=true,stTrick=true,STSimpleMode=false,AoESimpleMode=false;
 static bool synced;
 static bool ActionLearned(uint a)=>!synced ? a!=GokaMekkyaku||gokaLearned : a==FumaShuriken;
 static bool IsNotEnabled(Preset p)=>p==Preset.NIN_ST_AdvancedMode_TrickAttack?!stTrick:!gokaEnabled;
 static bool TrickDebuff=true,BuffWindow=false,NIN_AoE_AdvancedMode_Ninjitsus_Katon_Pooling=true,NIN_AoE_AdvancedMode_Ninjitsus_Katon_Uptime=false;
 static float GetCooldownChargeRemainingTime(uint a)=>0;
 static bool InMeleeRange()=>true;
 static int TrickCD=30,KassatsuRemaining=10;
 static uint Select(MudraCasting m,uint input,int mode){
  using var scope=BeginTestingMudra(input);
  uint a=2240;
  if(!m.ContinueCurrentMudra(ref a)){
   _=mode switch{1=>m.CastFumaShuriken(ref a),2=>m.CastKaton(ref a),3=>m.CastRaiton(ref a),4=>m.CastHuton(ref a),5=>m.CastDoton(ref a),6=>m.CastSuiton(ref a),7=>m.CastGokaMekkyaku(ref a),8=>m.CastHyoshoRanryu(ref a),_=>false};
  }
  scope!.Complete(a);return a;
 }
 static uint Recover(MudraCasting m,uint input){
  using var scope=BeginTestingMudra(input);
  var a=input;
  m.ContinueRotationMudra(ref a);
  scope!.Complete(a);
  return a;
 }
 static void Reset(){Flags=0;SelectionRuntime.Generation++;HasKassatsu=false;testingMudras.Clear();}
 public static void Main(){
 uint[] expected=[0,FumaShuriken,Katon,Raiton,Huton,Doton,Suiton,GokaMekkyaku,HyoshoRanryu];
 int passed=0;
 foreach(bool auto in new[]{false,true})foreach(bool swap in new[]{false,true})for(int i=1;i<=8;i++){
  Reset();SelectionRuntime.Automatic=auto;HasKassatsu=i>=7;
  var m=new MudraCasting();var other=new MudraCasting();
  for(int j=0;j<4;j++){
   bool change=swap&&j%2==1;uint input=change?2254u:2240u;
   var a=Select(change?other:m,input,j==0?i:0);
   if(a==expected[i]){passed++;break;}
   if(!MudraSigns.Contains(a)||MudraUsed(a))throw new Exception($"bad sign {a} for {i}");
   Dispatch(auto?a:input,a);ConfirmTestingMudra(a);
   Flags|=(MudraFlags)((MudraToBase(a)==Ten?1:MudraToBase(a)==Chi?2:3)<<(2*j));
  }
 }
 Console.WriteLine($"Normal helper sequences {passed}/32");if(passed!=32)throw new Exception();
 SelectionRuntime.Automatic=false;
 // Original press, queued weaponskill, actual first sign, expected next sign.
 foreach(var (root,queued,sign,next) in new (uint,uint,uint,uint)[]{
  (2254,2254,Chi,TenCombo),(2254,2254,Chi,TenCombo),(2240,2255,Ten,ChiCombo),
  (2240,2242,Ten,ChiCombo),(2254,2254,Chi,TenCombo)}){
   Reset();var m=new MudraCasting();var other=new MudraCasting();
   Dispatch(root,queued,false,true);
   Check(Select(m,root,sign==Ten?3:2)==sign,"queue changed to sign");
   QueuedMudraSent(root,sign);
   Check(m.CurrentMudra==MudraCasting.MudraState.None,"queue send is not a confirmation");
   ConfirmTestingMudra(sign);
   Flags=sign==Ten?MudraFlags.TenFirst:MudraFlags.ChiFirst;
   uint swapped=root==2240?2254u:2240u;
   Check(Recover(other,swapped)==next,"wrong next sign after switching buttons");
   Dispatch(swapped,next);ConfirmTestingMudra(next);
   Flags|=next==TenCombo?MudraFlags.TenSecond:MudraFlags.ChiSecond;
   uint finish=sign==Ten?Raiton:Katon;
   Check(Recover(m,root)==finish && Recover(other,swapped)==finish,"target gap lost release");
 }
 Reset();var lost=new MudraCasting();
 Flags=MudraFlags.ChiFirst;
 Check(Recover(lost,2240)==TenCombo,"missing Katon plan");
 Flags=MudraFlags.TenFirst;
 Check(Recover(lost,2254)==ChiCombo,"missing Raiton plan");
 synced=true;Check(Recover(lost,2240)==FumaShuriken,"level sync permits only Fuma");synced=false;
 Flags|=MudraFlags.ChiSecond;
 Check(Recover(lost,2254)==Raiton,"release a completed sign pair");
 tcj=true;Check(Recover(lost,2240)==2240,"TCJ must stay separate");tcj=false;
 Reset();lost=new();
 Select(lost,2240,6);QueuedMudraSent(2240,Ten);ConfirmTestingMudra(Ten);
 Flags=MudraFlags.TenFirst|MudraFlags.ChiSecond;
 Check(Recover(lost,2254)==JinCombo,"retained Suiton overrides inferred Raiton");
 Reset();lost=new();Select(lost,2240,6);QueuedMudraSent(2240,Chi);ConfirmTestingMudra(Chi);
 Check(lost.CurrentMudra==MudraCasting.MudraState.None,"mismatched preview");
 Reset();lost=new();Select(lost,2240,6);
 mudraPreviews[2240]=mudraPreviews[2240] with {At=Environment.TickCount64-1000};
 QueuedMudraSent(2240,Ten);ConfirmTestingMudra(Ten);
 Check(lost.CurrentMudra==MudraCasting.MudraState.None,"expired queue preview");
 Reset();lost=new();Select(lost,2240,6);QueuedMudraSent(2240,TenCombo);ConfirmTestingMudra(Ten);
 Check(lost.CurrentMudra==MudraCasting.MudraState.CastingSuiton,"base and adjusted sign must match");
 Reset();lost=new();Select(lost,2240,6);QueuedMudraSent(2240,0);ConfirmTestingMudra(Ten);
 Check(lost.CurrentMudra==MudraCasting.MudraState.None,"no send must not commit");
 Reset();var st=new MudraCasting();var aoe=new MudraCasting();
 TenReady=false;
 Check(Select(st,2240,1)==2240,"Ten on cooldown blocks combo");
 Flags=MudraFlags.TenFirst;
 Check(Select(st,2240,1)==FumaShuriken,"last charge must finish");
 Check(Select(aoe,2254,2)!=FumaShuriken && Select(aoe,2254,4)!=FumaShuriken,"early Fuma");
 TenReady=true;
 foreach(bool queued in new[]{false,true}){
  Reset();st=new();aoe=new();
  const uint input=PveIntentRouting.FullRotation;
  PveIntentRouting.choice.Confirm(true);
  PveIntentRouting.previewArea=false;
  var queuedMode=PveIntentRouting.CaptureMode(input);
  Dispatch(input,Select(st,input,6),!queued,queued);
  PveIntentRouting.previewArea=true;
  Dispatch(input,Select(st,input,3),false,queued,Ten);
  ConfirmTestingMudra(2240);
  Flags=MudraFlags.TenFirst;
  Check(Select(aoe,2254,2)==ChiCombo,"status before effect");
  Check(st.CurrentMudra==MudraCasting.MudraState.None,"preview committed");
  ConfirmTestingMudra(TenCombo);
  if(queued) PveIntentRouting.SubmitMode(queuedMode,TenCombo);
  PveIntentRouting.Confirm(TenCombo);
  Check(!PveIntentRouting.choice.Select(true,9,3,true),"rejected retry replaced ST mode");
  Check(Select(aoe,2254,2)==ChiCombo,"lost Ten");
  Dispatch(2254,ChiCombo);ConfirmTestingMudra(ChiCombo);
  Flags|=MudraFlags.ChiSecond;
  Check(Select(st,2240,0)==JinCombo,"lost Suiton plan");
  ConfirmTestingMudra(Suiton);
  Check(Select(st,2240,0)==2240,"completion");
 }
 Reset();st=new();Flags=MudraFlags.TenFirst;
 Dispatch(2240,Select(st,2240,6));ConfirmTestingMudra(ChiCombo);
 Flags|=MudraFlags.ChiSecond;
 Check(Select(st,2240,0)==JinCombo,"recovered Chi missing plan");
 SelectionRuntime.Generation++;
 Check(Select(st,2240,0)==2240,"context reset");
 Reset();st=new();Dispatch(2240,Select(st,2240,6));
 submitted=submitted! with {At=Environment.TickCount64-4000};
 ConfirmTestingMudra(Ten);
 Check(st.CurrentMudra==MudraCasting.MudraState.None,"expired sign");
 HasKassatsu=true;TrickDebuff=false;
 foreach(bool setting in new[]{true,false}){
  stTrick=STSimpleMode=setting;
  TrickDisabledAoE=true;Check(CanUseGokaMekkyaku,"AoE Trick disabled");
  TrickDisabledAoE=false;Check(!CanUseGokaMekkyaku,"AoE Trick enabled");
  gokaEnabled=false;Check(CanUseKaton,"AoE Katon ignores ST simple");
  gokaEnabled=true;Check(!CanUseKaton,"reserve Goka");
  gokaLearned=false;Check(CanUseKaton&&!CanUseGokaMekkyaku,"sync Katon");
  gokaLearned=true;
 }
 }
}
"""
        replacements = {
            "ADAPTIVE": adaptive,
            "ROUTING": routing[routing.index("    internal static bool? CaptureMode"):],
            "SUBMIT": submit.replace("actionManager->", "actionManager.").replace("Engine.PveIntentRouting", "PveIntentRouting"),
            "SELECTION": selection,
            "FLAGS": part("    [Flags]", "    public static uint CurrentNinjutsu"),
            "DECODER": part("    internal static MudraFlags FirstMudra", "    internal static bool Rabbitting"),
            "CASTING": "\n".join(line for line in casting.splitlines() if "#" not in line),
            "GATES": part("    internal static bool CanUseKaton", "    internal static bool CanUseDoton")
                     + part("    internal static bool CanUseGokaMekkyaku", "    #endregion"),
        }
        for key, value in replacements.items():
            code = code.replace(key, value)
        with tempfile.TemporaryDirectory() as folder:
            project = Path(folder) / "Ninja.csproj"
            project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                               '<TargetFramework>net10.0</TargetFramework><Nullable>enable</Nullable>'
                               '</PropertyGroup></Project>')
            (Path(folder) / "Program.cs").write_text(code, encoding="utf-8")
            subprocess.run(["dotnet", "run", "--project", str(project), "-p:UseSharedCompilation=false"], check=True)
