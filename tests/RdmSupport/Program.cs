global using Preset = WrathCombo.Combos.Preset;
using WrathCombo.Combos.PvE;
using WrathCombo.Engine;
using WrathFork.Contract;
using static Fixture;

class Tests {
 static int checks;
 static void Check(bool v,string s){checks++;if(!v)throw new Exception(s);}
 static void Main(){
  foreach(var preset in Enum.GetValues<Preset>()) {
   Reset();uint input=preset is Preset.RDM_AoE_DPS or Preset.RDM_AoE_SimpleMode?All.AoEDPS:All.SingleTargetDPS;
   Check(RDM.TrySelfHealing(input,preset,out var action)&&action==RDM.Vercure,"Every ST/AoE simple/advanced route heals");
   Check(Decision?.Recipient==1 && Decision.Purpose==WrathCombo.Engine.Selection.PreventionPurpose.Recovery,"Recovery must target self, regardless of selected boss or healer");
   Support=false;Check(!RDM.TrySelfHealing(input,preset,out _),"Support off must disable recovery");
   Reset();Health=60;Hit=4;Check(RDM.TrySelfHealing(input,preset,out _),"Predictive healing starts above the static threshold");
   Health=90;Check(!RDM.TrySelfHealing(input,preset,out _),"Healthy player must not spam Vercure");
   Health=60;Hit=null;Projected=30;Check(RDM.TrySelfHealing(input,preset,out _),"Ongoing loss predicts need without a timer");
   Projected=60;Check(!RDM.TrySelfHealing(input,preset,out _),"Stable health needs no predictive heal");
   Reset();Ready=false;Check(!RDM.TrySelfHealing(input,preset,out _),"Native rejection including insufficient MP prevents healing");
   Reset();Learned=false;Check(!RDM.TrySelfHealing(input,preset,out _),"Level-locked Vercure must not be suggested");
   Reset();Moving=true;Check(!RDM.TrySelfHealing(input,preset,out _),"Cannot hard cast while moving");
   Cast=0;Check(RDM.TrySelfHealing(input,preset,out _),"Dualcast or Swiftcast healing works while moving");
   Reset();using(new ActionRouteContext(new(){Excluded=[RDM.Vercure]}))Check(!RDM.TrySelfHealing(input,preset,out _),"Manual exclusion must be preserved");
   Reset();ECommons.GameHelpers.Player.IsDead=true;Check(!RDM.TrySelfHealing(input,preset,out _),"Dead player cannot heal");
   Reset();ECommons.GameHelpers.Player.Job=27;Check(!RDM.TrySelfHealing(input,preset,out _),"Other jobs must remain unchanged");
  }
  Reset();Check(RDM.TryAutomaticSelfHealing()&&Decision?.Recipient==1,"Auto recovery works without an enemy");
  Reset();Routes[All.AoEDPS]=new(){Excluded=[RDM.Vercure]};Check(!RDM.TryAutomaticSelfHealing(),"Either damage route can exclude automatic healing");
  Check(ActionRouteContext.Allowed(RDM.Vercure),"Merged policy cannot leak into manual Vercure");
  Reset();Routes[All.SingleTargetDPS]=new(){Direct=true};Routes[All.AoEDPS]=new(){Direct=true};Check(!RDM.TryAutomaticSelfHealing(),"Both direct routes disable automatic healing");
  Reset();Submitted=false;Check(!RDM.TryAutomaticSelfHealing(),"Rejected automatic submission permits other legal work");
  Reset();RDM.Config.RDM_ST_VerCureThreshold=0;RDM.Config.RDM_AoE_VerCureThreshold=0;Check(!RDM.TryAutomaticSelfHealing(),"Zero thresholds disable recovery");
  Reset();Check(RDM.CanPrepareRaiseDualcast(2400,500),"Stationary Red Mage can generate Dualcast for a downed healer");
  ECommons.GameHelpers.Player.Object.CurrentMp=2800;Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Preparation must reserve enough MP for the subsequent Raise");
  Reset();Moving=true;Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Do not prepare Dualcast while moving");
  Reset();Support=false;Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Support off disables automatic raise preparation");
  Reset();Learned=false;Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Unlearned Vercure cannot prepare a raise");
  Reset();Ready=false;Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Native rejection cannot prepare a raise");
  Reset();using(new ActionRouteContext(new(){Excluded=[RDM.Vercure]}))Check(!RDM.CanPrepareRaiseDualcast(2400,500),"Manual Vercure exclusion also blocks automatic raise preparation");
  Console.WriteLine($"Red Mage support: {checks} production self-healing checks passed.");
 }
}
static class Fixture {
 public static bool? Support=true;public static bool Ready=true,Learned=true,Moving,Submitted=true;
 public static float Health=30,Projected=30,Cast=2;public static float? Hit;public static WrathCombo.Engine.Selection.SelectionDecision? Decision;
 public static Dictionary<uint,ActionRoutePolicy> Routes=new();
 public static void Reset(){Support=true;ECommons.GameHelpers.Player.Object.CurrentMp=10000;Ready=Learned=Submitted=true;Moving=false;Health=Projected=30;Cast=2;Hit=null;Decision=null;Routes.Clear();ECommons.GameHelpers.Player.Job=35;ECommons.GameHelpers.Player.IsDead=false;RDM.Config.RDM_ST_VerCureThreshold=RDM.Config.RDM_AoE_VerCureThreshold=40;}
}
namespace ECommons.GameHelpers {static class Player {public static uint Job=35;public static bool Available=>true;public static bool IsDead;public static Actor Object=new();}class Actor{public ulong GameObjectId=>1;public uint CurrentMp=10000;}}
namespace WrathCombo.Combos {enum Preset {RDM_ST_DPS,RDM_ST_SimpleMode,RDM_AoE_DPS,RDM_AoE_SimpleMode}}
namespace WrathCombo.Combos.PvE {partial class RDM {public const uint Vercure=7514,Scatter=7509,Impact=16526,Jolt=7503,Jolt2=7524,Jolt3=37004;public static class Config{public static int RDM_ST_VerCureThreshold=40,RDM_AoE_VerCureThreshold=40;}}static class All{public const uint SingleTargetDPS=1000016,AoEDPS=1000017;}}
namespace WrathCombo.Native {enum CustomActionType {SingleTargetDPS,AoEDPS}static class CustomActionHelper {public static bool OneButtonRotationChecker(uint i,CustomActionType t,params uint[] a)=>i==(t==CustomActionType.SingleTargetDPS?All.SingleTargetDPS:All.AoEDPS)||a.Contains(i);} }
namespace WrathCombo.CustomComboNS.Functions {static class CustomComboFunctions{public static ECommons.GameHelpers.Actor LocalPlayer=>ECommons.GameHelpers.Player.Object;public static bool ActionLearned(uint a)=>Learned;public static bool ActionReadyForTarget(uint a,ulong t)=>Ready&&t==1;public static bool IsMoving()=>Moving;}}
namespace WrathCombo.Engine.Selection {enum PreventionPurpose{All,Recovery}record SelectionDecision(uint Action,uint PlannedGcd,ulong Recipient,uint Preparation,string Reason,long ObservedAt,long Generation,PreventionPurpose Purpose);}
namespace WrathCombo.Engine {static class RotationBehaviour{public static bool? Support=>Fixture.Support;}static class ActionRoutes{public static bool Allowed(uint a)=>ActionRouteContext.Allowed(a);public static ActionRoutePolicy? For(uint i)=>Routes.GetValueOrDefault(i);}static class NativeExecution{public static float CastTime(uint a)=>Cast;}static class EncounterDamage{public static bool ShouldSelfHeal(uint a,float threshold)=>Selection.SelfHealPlan.Evaluate(Health,threshold,true,0,Cast,2.5f,Hit,Projected).Needed;}static class SelectionRuntime{public static bool Automatic=>true;public static long Generation=>1;public static void CancelCommitment(string s){}public static uint Publish(uint input,Selection.SelectionDecision d){Decision=d;return d.Action;}public static Selection.SelectionDecision? Preview(uint i)=>Decision;public static bool ExecuteAutomatic(Selection.SelectionDecision d)=>Submitted;}}
