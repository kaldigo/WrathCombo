"""Run production class mapping and feature gates against native boundaries."""
from pathlib import Path
import subprocess
import tempfile
import unittest

from test_party_recovery_routing import method


class BaseClassInheritanceTests(unittest.TestCase):
    def test_production_class_families_and_healing(self):
        root = Path(__file__).resolve().parents[1]
        source = root / 'WrathCombo'
        options = (source / 'Engine/Options.cs').read_text(encoding='utf-8-sig')
        gates = (source / 'Engine/ExperimentalSelection.cs').read_text(encoding='utf-8-sig')
        # Compile the actual runtime feature declarations and Observed method;
        # omit JSON persistence, which is exercised by the normal settings suite.
        gates = gates[gates.index('internal static class ExperimentalSelection'):gates.index('    internal static JObject Read()')] + '}\n'
        healer = (source / 'Engine/HealerSelection.cs').read_text(encoding='utf-8-sig')
        self.assertIn('private static uint Job => Options.Job;', healer)
        self.assertNotIn('TryConjurerDamageSupport', healer)
        self.assertIn('string value = $"{Player.Object?.GameObjectId}:{Player.Job}:',
                      (source / 'Engine/SelectionRuntime.cs').read_text(encoding='utf-8-sig'))
        basic = next(line for line in healer.splitlines() if 'private static uint BasicHeal =>' in line)
        ready = method(healer, '    private static SelectionDecision? Ready(')
        pull = (source / 'Engine/TankPull.cs').read_text(encoding='utf-8-sig')
        tank_start = pull.index('    internal static bool IsTank')
        tank_members = pull[tank_start:pull.index('    };', tank_start) + 6]
        raise_check = (source / 'AutoRotation/AutoRotationController.cs').read_text(encoding='utf-8-sig')
        raise_check = raise_check[raise_check.index('    private static bool CanUseResurrection('):raise_check.index('    private static bool RunOutOfCombatRaise(')]
        fixture = r'''
using System.Reflection;
using ECommons.GameHelpers;
using ECommons.DalamudServices;
using WrathCombo.Engine;
using WrathFork.Contract;

static class Tests {
 static int count;
 static void Check(bool value,string reason){count++;if(!value)throw new Exception(reason);}
 static void Flag(string name,bool value)=>typeof(ExperimentalSelection).GetProperty(name,BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,value);
 static bool Active(string name)=>(bool)typeof(ExperimentalSelection).GetProperty(name,BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
 static void Main(){
  var families=new (uint Class,uint Job,string Flag,string Gate)[]{
   (1,19,"Paladin","ActivePaladin"),(2,20,"Monk","ActiveMonk"),(3,21,"Warrior","ActiveWarrior"),
   (4,22,"Drg","ActiveDrg"),(5,23,"Bard","ActiveBard"),(6,24,"WhiteMage","ActiveHealer"),
   (7,25,"BlackMage","ActiveBlackMage"),(26,27,"Summoner","ActiveSummoner"),(29,30,"Ninja","ActiveNinja")};
  foreach(var family in families){
   foreach(uint id in new[]{family.Class,family.Job}){
    Player.Job=(Job)id; Svc.ClientState.IsPvP=false;
    foreach(var f in families)Flag(f.Flag,false);
    RotationBehaviour.Preferences=null;
    Check(Options.Job==family.Job,"Class selects its existing job configuration");
    Check(!Active(family.Gate),"Disabled feature does not activate on a class or job");
    Flag(family.Flag,true);Check(Active(family.Gate),"Class inherits the enabled job selector");
    foreach(var other in families.Where(f=>f.Gate!=family.Gate))Check(!Active(other.Gate),"No cross-job selector leakage");
    ExperimentalSelection.LegacyDamage=true;Check(!Active(family.Gate),"Emergency legacy fallback remains available");ExperimentalSelection.LegacyDamage=false;
    Svc.ClientState.IsPvP=true;Check(!Active(family.Gate),"PvE class activation cannot leak into PvP");Svc.ClientState.IsPvP=false;
    WrathCombo.Services.Service.Configuration.ForkFeatures[family.Job]=new(){[Feature.Test]=false};
    Check(!Options.Enabled(Feature.Test),"Class reads the inherited feature policy");
    WrathCombo.Services.Service.Configuration.ForkFeatures[family.Job][Feature.Test]=true;
    Check(Options.Enabled(Feature.Test),"Inherited feature policy can be enabled");
   }
  }
  foreach(uint id in Enumerable.Range(0,46).Select(i=>(uint)i).Except(families.Select(f=>f.Class))){Player.Job=(Job)id;Check(Options.Job==id,"Non-class job identity is preserved");}
  Player.Job=(Job)6; Flag("WhiteMage",false);
  RotationBehaviour.Preferences=new(){IncludeHealing=true};
  Check(ExperimentalSelection.ActiveHealer,"Managed Conjurer healing uses the White Mage path without a global experimental flag");
  Check(ExperimentalSelection.EffectiveHealing,"Managed healing permission reaches Conjurer");
  RotationBehaviour.Preferences.HealingGcds=false;Check(!ExperimentalSelection.EffectiveHealingGcds,"GCD permission is retained");
  RotationBehaviour.Preferences.IncludeHealing=false;Check(!ExperimentalSelection.ActiveHealer,"Managed healing off does not opt Conjurer in");
  Native.Learned.Clear();Native.Learned.Add(WHM.Cure);Native.Learned.Add(WHM.Medica1);
  Check(HealerSelection.BasicForTest==WHM.Cure,"Conjurer falls back to learned Cure when Cure II is locked");
  Native.Learned.Add(WHM.Cure2);Check(HealerSelection.BasicForTest==WHM.Cure2,"Conjurer uses Cure II once it is actually learned");
  Check(HealerSelection.TestReady(WHM.Cure,42)?.Recipient==42,"Shared healer execution retains the actual ally");
  Check(HealerSelection.TestReady(WHM.Asylum,42)==null,"Unavailable job-only abilities cannot be suggested for Conjurer");
  Native.Excluded.Add(WHM.Cure);Check(HealerSelection.TestReady(WHM.Cure,42)==null,"Manual action exclusions remain authoritative");Native.Excluded.Clear();
  Native.Safe=false;Check(HealerSelection.TestReady(WHM.Cure,42)==null,"Predictive cast safety remains authoritative");Native.Safe=true;
  foreach(uint job in new uint[]{1,3,19,21}){Player.Job=(Job)job;Check(TankPull.IsTank,"Base tanks reach Pull");Check(TankPull.Selected==(Options.Job==19?PLD.TotalEclipse:WAR.Overpower),"Base tank Pull uses its own job actions");}
  Player.Job=(Job)6;Check(!TankPull.IsTank,"Healers cannot enter tank pulling");
  Player.Job=(Job)26;Check(RaisePolicy.CanRaise(false),"Arcanist inherits enabled Summoner automatic raise");
  RaisePolicy.Allow=false;Check(!RaisePolicy.CanRaise(false),"Arcanist automatic raise still requires permission");
  Console.WriteLine($"Base classes: {count} production inheritance and permission checks passed.");
 }
}
enum Job { SMN=27,RDM=35 }
static class Native {internal static HashSet<uint> Learned=new(),Excluded=new();internal static bool Safe=true;}
static class WHM {internal const uint Cure=120,Cure2=135,Medica1=124,Asylum=3569;}
static class SCH {internal const uint Physick=190;}
static class AST {internal const uint Benefic=3594,Benefic2=3610;}
static class PLD {internal const uint TotalEclipse=7381,ShieldLob=24,FastBlade=9;}
static class WAR {internal const uint Overpower=41,Tomahawk=46,HeavySwing=31;}
static class DRK {internal const uint Unleash=3621,Unmend=3624,HardSlash=3617;}
static class GNB {internal const uint DemonSlice=16141,LightningShot=16143,KeenEdge=16137;}
static class OccultCrescent {internal static bool CanPhantomRaise()=>false;}
static class Variant {internal static bool CanRaise()=>false;}
static class RaisePolicy {
 internal static bool Allow=true;
 static Settings cfg=new();class Settings{internal HealSettings HealerSettings=new();}class HealSettings{internal bool AutoRezDPSJobs=>Allow;}
 RAISE
 internal static bool CanRaise(bool healer)=>CanUseResurrection(healer);
}
namespace ECommons.GameHelpers {static class Player {internal static Job Job;internal static bool Available=true;}}
namespace ECommons.DalamudServices {static class Svc {internal static State ClientState=new();}class State{internal bool IsPvP;}}
namespace WrathFork.Contract {enum Feature {Test}static class FeatureDefaults{internal static bool Enabled(Feature f)=>true;}}
namespace WrathCombo.Services {static class Service {internal static Config Configuration=new();}class Config{internal Dictionary<uint,Dictionary<Feature,bool>> ForkFeatures=new();}}
namespace WrathCombo.Engine {
 GATES
 static class PvPIntentRouting {internal static bool Active=>false;internal static bool? FeatureOverride(Feature f)=>null;}
 static class TargetOrder {internal static string[] AllySources=[],EnemySources=[];}
 class Preferences {internal bool? IncludeHealing,HealingGcds;}
 static class RotationBehaviour {internal static Preferences? Preferences;}
 enum PreventionPurpose {All}
 record SelectionDecision(uint Action,uint PlannedGcd,ulong Recipient,uint Preparation,string Reason,long ObservedAt,long Generation,long PreventionEvent=0,PreventionPurpose Purpose=PreventionPurpose.All);
 static class ExecutionSafety {internal static bool HealingCastFits(float t)=>Native.Safe;}
 static class NativeExecution {internal static float CastTime(uint a)=>1.5f;}
 static class ActionRoutes {internal static bool Allowed(uint a)=>!Native.Excluded.Contains(a);}
 static class HealingGroundSelection {internal static bool Supported(uint a)=>false;internal static uint Select(uint i,uint a)=>a;}
 static class All {internal const uint Cease=1000015;}
 static class SelectionRuntime {
  internal static Prevention Prevention=new();internal static long Generation=>1;
  internal static SelectionDecision? Preview(uint i)=>null;
  internal static void Publish(uint i,SelectionDecision d){}
 }
 class Prevention {internal bool Fulfilled(long id,PreventionPurpose p)=>false;}
 static class TankPull {
  TANK
  internal static uint Selected=>Actions.Area;
 }
 static class HealerSelection {
  private static uint Job=>Options.Job;
  BASIC
  static bool ActionLearned(uint a)=>Native.Learned.Contains(a);
  static bool ActionReady(uint a)=>ActionLearned(a);
  static bool ActionReadyForTarget(uint a,ulong r)=>ActionLearned(a);
  static bool RecipientFor(uint a,ulong r,out ulong actual){actual=r;return r!=0;}
  static bool IsGcd(uint a)=>true;
  static PreventionPurpose EventPurpose(uint a,long id)=>PreventionPurpose.All;
  READY
  internal static uint BasicForTest=>BasicHeal;
  internal static SelectionDecision? TestReady(uint a,ulong r)=>Ready(1,a,r,"test");
 }
}
namespace AccordDiagnostics {static class DiagnosticLog {internal static bool Active=>false;internal static void Feature(string f,bool a,uint j,bool p){}}}
'''.replace('GATES', gates).replace('TANK', tank_members).replace('BASIC', basic).replace('READY', ready).replace('RAISE', raise_check)
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            (path/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup></Project>')
            (path/'Options.cs').write_text(options)
            (path/'Program.cs').write_text(fixture)
            subprocess.run(['dotnet','run','--project',str(path/'Replay.csproj'),'-p:UseSharedCompilation=false'],check=True,timeout=120)
