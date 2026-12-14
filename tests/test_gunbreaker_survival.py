"""Execute the production GNB selector, forecast and survival plan at controlled boundaries."""
from pathlib import Path
import subprocess
import tempfile
import unittest
from test_party_recovery_routing import method


class GunbreakerSurvivalTests(unittest.TestCase):
    def test_forecasts_alternatives_and_ally_recipient(self):
        root = Path(__file__).resolve().parents[1]
        source = (root/'WrathCombo/Engine/GunbreakerSurvival.cs').read_text(encoding='utf-8-sig')
        methods = '\n'.join(method(source, signature) for signature in [
            '    internal static bool TrySelect(', '    private static SurvivalRisk Risk(',
            '    private static float Reduction(', '    internal static void ScriptedHealth('])
        methods += source[source.index('    private static uint EffectiveHealth('):source.index('    private static float Reduction(')]
        methods += source[source.index('    private static bool Ready('):source.index('    private static SurvivalOption Potion(')]
        plan = (root/'WrathCombo/Engine/Selection/GunbreakerSurvivalPlan.cs').read_text().split('namespace WrathCombo.Engine.Selection;')[1]
        trend = (root/'WrathCombo/Engine/Selection/HealthTrend.cs').read_text().split('namespace WrathCombo.Engine.Selection;')[1]
        models = '\n'.join((root/('WrathCombo/Engine/Selection/'+name+'.cs')).read_text().split('namespace WrathCombo.Engine.Selection;')[1] for name in ['ConfirmedHealth','CastDamageAttribution'])
        harness = r'''
using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using static Fixture;
using static Functions;
using IBattleChara = Actor;
record struct TankPressure(int Attackers,int CloseAttackers,float Health,bool IncomingBuster,float? Impact);
PLAN
TREND
MODELS
class Actor {public ulong GameObjectId;public uint CurrentHp=100,MaxHp=100;public bool IsCasting,IsCastInterruptible;public float TotalCastTime,CurrentCastTime;public ulong CastTargetObjectId,TargetObjectId;public uint CastActionId;public Vector3 Position;public float HitboxRadius;public HashSet<ushort> Status=[];public bool HasStatus(ushort s)=>Status.Contains(s);public bool CanApplyStatus(ushort s)=>true;public bool IsInParty()=>true;public uint RawShieldValue()=>0;}
static class Player {public static Actor Object=>Self;}
static class Variant {public static uint Cure=>CureAction;}
static class GNB {public const uint HeartOfStone=16161,HeartOfCorundum=25758,Superbolide=16152,Nebula=16148,Camouflage=16140,Aurora=16151,HeartOfLight=16160,KeenEdge=16137,BrutalShell=16139;public static class Buffs {public const ushort HeartOfStone=1840,HeartOfCorundum=2683,Nebula=1834,GreatNebula=3838,Camouflage=1832,Aurora=1835,ClarityOfCorundum=2684,HeartOfLight=1839;}}
static class RoleActions {public static class Tank {public const uint Rampart=7531,Reprisal=7535,Interject=7538;public static class Debuffs {public const ushort Reprisal=1193;}}}
namespace Combos {enum Preset {Variant_Tank_Cure}}
namespace Data.BattleData {static class BattleData {public static bool IsRaidwide(uint a)=>Fixture.RaidwideActions.Contains(a);}}
namespace Data {static class ActionWatching {public static Dictionary<uint,Row> ActionSheet=[];}class Row {public Ref AttackType=new();}class Ref {public uint RowId;}}
static class ExperimentalSelection {public static bool AutoRoleMechanics;}
static class Svc {public static Table Objects=new();}class Table {public Actor? SearchById(ulong id)=>Service.party.Concat(Service.enemies).FirstOrDefault(p=>p.GameObjectId==id);}
static class EncounterDamage {public static (ulong Recipient,float? Seconds)Tankbuster(ulong id)=>(0,null);}
static class BossForecastProvider {public static float? Raidwide=>null;}
static class EncounterForecast {public static float? Earliest(float? a,float? b)=>a is null?b:b is null?a:Math.Min(a.Value,b.Value);}
static class ActionRoutes {public static bool Allowed(uint action)=>!Excluded.Contains(action);}
static class Items {public static uint UseItem(uint id)=>2000000+id;}
static class AccordDiagnostics {public static class DiagnosticLog {public static void Event(string kind,Func<object> data){_ = data();}}}
static class NativeExecution {public static State Capture()=>new();public static float CastTime(uint action)=>Cast;public static bool BaseAvailable(uint action,ulong recipient)=>!Unavailable.Contains(action);}
class State {public float GcdTotal=>2.5f;public float AnimationLock=>Fixture.Lock;public float CastRemaining=>0;public float GcdRemaining=>Gcd;}
static class Functions {public static uint ComboAction=>Combo;public static float ComboTimer=>ComboTime;public static Actor? CurrentTarget=>EnemyTarget;public static bool IsEnabled(Combos.Preset p)=>CureEnabled;public static bool InActionRange(uint a,Actor actor)=>!BlockedTargets.Contains(actor.GameObjectId);public static bool ActionLearned(uint a)=>!Unlearned.Contains(a);public static uint OriginalHook(uint a)=>a==16161?25758:a==16148?36935:a;public static bool ActionReadyForTarget(uint a,ulong id,bool recast,bool cast)=>!Unavailable.Contains(a)&&!BlockedTargets.Contains(id);}
static class Service {
 internal static readonly ConfirmedHealth confirmedHealth=new();
 internal static readonly CastDamageAttribution attribution=new();
 internal static bool Active=>true;
 internal static DateTime frame;
 static void Context(){}
 internal static Actor[] party=[], enemies=[];
 internal static Dictionary<ulong,SurvivalRisk> risks=[];
 internal static Dictionary<ulong,HealthTrend> trends=[];
 internal static Dictionary<(ulong Caster,uint Action,ulong Target),(float Damage,long At,int SharedBy)> hits=[];
 internal static Dictionary<(ulong Caster,uint Action),(ulong Center,float Radius,int Count,long At)> stacks=[];
 internal static Dictionary<uint,float> heals=[];
 internal static long diagnosticAt;
 internal static uint lastAction;
 internal static ulong lastRecipient;
 internal static bool bolideUsed;
 static void Capture(){}
 static bool IsUnsynced()=>Unsynced;
 static bool Reserve=>Unsynced&&party.Any(p=>p.GameObjectId!=Self.GameObjectId);
 static SurvivalOption Potion()=>Pot;
 PRODUCTION
 internal static SurvivalRisk Predict(Actor actor)=>Risk(actor);
}
static class Fixture {
 public static Actor Self=new(){GameObjectId=1},Ally=new(){GameObjectId=2};public static Actor? EnemyTarget;
 public static HashSet<uint> Unavailable=[],Unlearned=[],Excluded=[],RaidwideActions=[];public static HashSet<ulong> BlockedTargets=[];
 public static bool Unsynced,CureEnabled=true;public static uint CureAction,Combo;public static float ComboTime,Cast,Gcd,Lock;
 public static SurvivalOption Pot;
 public static void Reset(float hp=30,float loss=40,float seconds=2){Self=new(){GameObjectId=1,CurrentHp=(uint)hp};Ally=new(){GameObjectId=2};EnemyTarget=null;Unavailable.Clear();Unlearned.Clear();Excluded.Clear();BlockedTargets.Clear();RaidwideActions.Clear();Unsynced=false;CureEnabled=true;CureAction=Combo=0;ComboTime=Cast=Gcd=Lock=0;Pot=default;Service.party=[Self,Ally];Service.enemies=[];Service.risks=new(){[1]=new(hp,0,loss,seconds),[2]=new(100,0,0,3)};Service.confirmedHealth.Reset();Service.attribution.Reset();Service.hits.Clear();Service.stacks.Clear();Service.trends.Clear();Service.heals.Clear();Service.bolideUsed=false;Service.diagnosticAt=long.MaxValue;}
 public static uint Select(out ulong recipient,bool protection=true,bool recovery=true,bool shorts=true){Service.TrySelect(new(2,2,Self.CurrentHp,false,null),protection,recovery,shorts,out var action,out recipient,out _);return action;}
 public static void NoMits(){Unavailable.UnionWith(new uint[]{25758,36935,7531,16140,7535});}
}
class Tests {
 static int checks;static void Check(bool value,string reason){checks++;if(!value)throw new Exception(reason);}
 static void Main(){
  var healthy=new TankPressure(2,2,100,false,null);
  Check(!GunbreakerSurvivalPlan.Corundum(healthy,false,new(100,0,0,3)),"Hold Corundum on a healthy two-mob pack");
  Check(GunbreakerSurvivalPlan.Corundum(new(2,2,60,false,null),false,new(60,0,15,3)),"Sustained pressure warrants short defense");
  Check(!GunbreakerSurvivalPlan.Corundum(new(2,2,30,false,null),true,new(30,0,10,3)),"Unsynced ally reserve blocks routine self use");
  Check(GunbreakerSurvivalPlan.Corundum(healthy,true,new(20,0,25,2)),"A lethal self forecast overrides the ally reserve");
  Check(GunbreakerSurvivalPlan.Corundum(new(2,2,30,false,null),false,new(30,0,10,3)),"Lone survivor can use short defense");
  Reset();Check(Select(out var recipient)==25758&&recipient==1,"Corundum before Superbolide for a sufficient self save");
  Unsynced=true;Check(Select(out recipient)==25758&&recipient==1,"Reserved Corundum may save self with living allies");
  Reset(10,100);NoMits();Check(Select(out recipient)==16152&&recipient==1,"Superbolide is the last resort in ordinary content");
  Service.bolideUsed=true;Check(Select(out _)==0,"Confirmed Superbolide is not repeated within the fight");
  Service.bolideUsed=false;Check(Select(out _,protection:false)==0,"Auto mitigation off leaves Superbolide manual");
  Excluded.Add(16152);Check(Select(out _)==0,"Superbolide route exclusion honored");
  Reset(30,32);NoMits();Unavailable.Remove(7535);Check(Select(out _)==16152,"Reprisal without an affected enemy is not credited as a survival option");
  Service.enemies=[new(){GameObjectId=50,TargetObjectId=1,Position=new(2,0,0)}];Check(Select(out _)==7535,"Reprisal may save us when the actual attacker is in range");
  Service.enemies[0].Position=new(20,0,0);Check(Select(out _)==16152,"Out-of-range Reprisal never postpones Superbolide");
  Reset(30,80);NoMits();Unavailable.Remove(36935);Check(Select(out _)==36935,"Great Nebula maximum-HP increase is included in a sufficient save");
  Reset(10,100);NoMits();Service.trends[1]=new();Service.enemies=[new(){GameObjectId=50,IsCasting=true,IsCastInterruptible=true,CastTargetObjectId=1,Position=new(20,0,0)}];ExperimentalSelection.AutoRoleMechanics=true;
  Check(Select(out recipient)==7538&&recipient==50,"A valid interrupt avoids invuln and retains the hostile recipient");
  ExperimentalSelection.AutoRoleMechanics=false;Check(Select(out _)==16152,"Interrupt opt-out is honored");
  Reset(30,32);NoMits();Service.trends[1]=new();Service.enemies=[new(){GameObjectId=50,IsCasting=true,CastActionId=777,Position=new(20,0,0)}];Data.ActionWatching.ActionSheet[777]=new(){AttackType=new(){RowId=5}};
  Check(Select(out _)==16160,"Known magical cast can be survived with Heart of Light rather than invuln");
  Reset(10,100);NoMits();Unlearned.Add(16152);Check(Select(out _)==0,"Locked Superbolide is not selected");
  Reset(30,40);NoMits();Pot=new(1004551,0,20,.7f,true);Check(Select(out recipient)==2004551&&recipient==1,"A sufficient HQ potion avoids Superbolide");
  Check(Select(out _,recovery:false)==16152,"Auto support controls consumable recovery");
  Pot=new(4551,0,1,.7f,true);Check(Select(out _)==16152,"An insufficient potion does not postpone the invuln");
  Reset(30,40,.9f);NoMits();CureAction=29729;Service.heals[29729]=50;Gcd=2.5f;Check(Select(out _)==16152,"A GCD heal that lands too late cannot block Superbolide");
  Gcd=0;Check(Select(out _)==29729,"A sufficient direct heal avoids Superbolide");
  CureEnabled=false;Check(Select(out _)==16152,"Variant Cure opt-out is respected");
  Reset(30,40,2);NoMits();CureAction=29729;Check(Select(out _)==29729,"An unmeasured direct heal is attempted only with a fallback window");
  Service.risks[1]=new(30,0,40,1);Check(Select(out _)==16152,"Unmeasured heal is not trusted without time for fallback");
  Reset(100,0);Unsynced=true;Service.risks[2]=new(10,0,20,2);Check(Select(out recipient)==25758&&recipient==2,"Unsynced ally emergency retains the ally recipient");
  BlockedTargets.Add(2);Check(Select(out _)==0,"Out-of-range or invalid ally cannot consume the reserve");
  BlockedTargets.Clear();Ally.Status.Add(2683);Check(Select(out _)==0,"Do not overwrite ally Corundum");
  Ally.Status.Clear();Unsynced=false;Check(Select(out _)==0,"No automatic ally reserve use in synced content");
  var pair=new[]{new SurvivalOption(1,.2f,0,.7f),new SurvivalOption(2,0,15,.7f)};
  Check(GunbreakerSurvivalPlan.Save(new(30,0,50,2),pair)?.Action==1,"A viable mitigation plus potion combination avoids invuln");
  Check(GunbreakerSurvivalPlan.Save(new(30,0,50,1),pair)==null,"An impossible double weave does not delay invuln");
  var triple=new[]{new SurvivalOption(1,.15f,0,.7f),new SurvivalOption(2,.15f,0,.7f),new SurvivalOption(3,0,10,.7f)};
  Check(GunbreakerSurvivalPlan.Save(new(30,0,55,3),triple)!=null,"Consider three-action saves when time permits");
  var doubleGcd=new[]{new SurvivalOption(1,0,15,.7f,Recast:2.5f),new SurvivalOption(2,0,15,.7f,Recast:2.5f)};
  Check(GunbreakerSurvivalPlan.Save(new(30,0,50,2),doubleGcd)==null,"Two GCD heals cannot be treated as a double weave");
  Check(GunbreakerSurvivalPlan.Save(new(30,0,50,3.5f),doubleGcd)!=null,"Two GCD recovery actions are considered when both fit");
  var itemPair=new[]{new SurvivalOption(1,0,10,1.1f,true,Lock:1.1f),new SurvivalOption(2,.2f,0,.7f)};
  Check(GunbreakerSurvivalPlan.Save(new(30,0,45,1.5f),itemPair)==null,"Potion lock cannot be modeled as a short ability double weave");
  Reset(100,0);Service.risks.Clear();Service.trends[1]=new();
  var enemy=new Actor(){GameObjectId=50,IsCasting=true,CastTargetObjectId=1,CastActionId=123,TotalCastTime=4,CurrentCastTime=2};Service.enemies=[enemy];
  Check(!Service.Predict(Self).Lethal,"An unknown targeted cast is not assigned fabricated damage");
  Service.risks.Clear();Service.hits[(50,123,1)]=(120,Environment.TickCount64,0);Check(Service.Predict(Self).Lethal,"Observed repeat cast predicts lethal damage");
  Service.risks.Clear();Self.Status.Add(1191);Check(!Service.Predict(Self).Lethal,"Current Rampart reduces predicted repeat damage");
  Self.Status.Clear();enemy.CastTargetObjectId=2;Service.stacks[(50,123)]=(2,6,2,Environment.TickCount64);Service.hits[(50,123,1)]=(60,Environment.TickCount64,4);Service.risks.Clear();
  Check(Service.Predict(Self).Lethal,"Stack participants are protected even when another player has the marker; fewer sharing increases estimated damage");
  Service.stacks[(50,123)]=(2,6,4,Environment.TickCount64);Service.risks.Clear();Check(!Service.Predict(Self).Lethal,"A larger current stack reduces the observed shared-damage estimate");
  Self.Position=new(20,0,0);Service.risks.Clear();Check(!Service.Predict(Self).Lethal,"A player outside the stack radius is not assigned its damage");
  Reset(30,0);Service.risks.Clear();Service.trends[1]=new();long now=Environment.TickCount64;Service.trends[1].Observe(90,now-1000);Service.trends[1].Observe(30,now);Check(Service.Predict(Self).Lethal,"Observed sustained HP loss can predict an emergency without BossMod");
  Reset(100,0);now=Environment.TickCount64;Unsynced=true;Ally.CurrentHp=40;
  Service.attribution.Frame([new(10,1000,0,now-26000,now-20000,Vector3.Zero)],now-22000);
  Service.attribution.Frame([],now-19950);Service.attribution.Observe(20,9020,true,Vector3.Zero,2000,2,60,0,now-19400);
  Check(Service.attribution.Predict(10,1000,2,now).Count==0,"One temporal helper association is not trusted");
  Service.attribution.Frame([new(10,1000,0,now-16000,now-10000,Vector3.Zero)],now-12000);
  Service.attribution.Frame([],now-9950);Service.attribution.Observe(20,9020,true,Vector3.Zero,2000,2,60,0,now-9400);
  Service.enemies=[new(){GameObjectId=10,CastActionId=1000,IsCasting=true,TotalCastTime=6,CurrentCastTime=4}];
  Service.risks.Remove(2);Service.trends[2]=new();Service.trends[2].Observe(40,now);
  Check(Select(out recipient)==25758&&recipient==2&&Ally.CurrentHp==40,"Learned helper damage selects Corundum two seconds before impact without waiting for an HP drop");
  Service.enemies[0].CastTargetObjectId=1;Service.risks.Remove(2);Check(Select(out _)==0,"A different explicit party target cannot inherit the old victim association");
  Reset(100,0);now=Environment.TickCount64;Service.confirmedHealth.Read(1,100,100,now-100);Service.trends[1]=new();Service.trends[1].Observe(100,now-100);
  Service.ScriptedHealth(99,0,1,1);Service.risks.Clear();Check(!Service.Predict(Self).Lethal&&Select(out _)==0,"HP-to-one effect does not invent an ongoing lethal rate or waste Superbolide");
  Service.enemies=[new(){GameObjectId=50,CastActionId=123,CastTargetObjectId=1,IsCasting=true,TotalCastTime=6,CurrentCastTime=4}];Service.hits[(50,123,1)]=(5,now,0);Service.risks.Clear();
  Check(Service.Predict(Self).Lethal,"A real incoming hit after HP-to-one remains eligible for protection");
  Console.WriteLine($"Gunbreaker survival: {checks} production prediction, priority and recipient checks passed.");
 }
}
'''.replace('PRODUCTION', methods).replace('PLAN', plan).replace('TREND', trend).replace('MODELS', models)
        with tempfile.TemporaryDirectory() as directory:
            p = Path(directory)
            (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
            (p/'Program.cs').write_text(harness)
            subprocess.run(['dotnet','run','--project',str(p/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
