"""Replay production resurrection ordering with game targeting and action calls stubbed."""
import pathlib
import subprocess
import tempfile
import unittest


class RaisePriorityTests(unittest.TestCase):
    def test_four_healer_priority(self):
        root = pathlib.Path(__file__).resolve().parents[1] / 'WrathCombo'
        common = (root / 'Engine/HealerSelection.cs').read_text()
        runner = (root / 'AutoRotation/AutoRotationController.cs').read_text()
        self.assertLess(common.index('RaisePriority(input'), common.index('if (mayHeal && UrgentRecovery'))
        self.assertLess(common.index('RaisePriority(input'), common.index('Explicit cleanse inclusion'))
        self.assertLess(runner.index('HealerSelection.RunRaisePriority'), runner.index('HealerSelection.Prevention('))
        self.assertLess(runner.index('HealerSelection.RunRaisePriority'), runner.index('CleanseParty();'))
        source = (root / 'Engine/HealerSelection.RaisePriority.cs').read_text()
        priority = source[source.index('    internal static bool RaiseEmergency'):]
        mapping = next(line for line in common.splitlines() if 'private static uint RaiseSpell =>' in line)
        harness = """
using System;
using System.Linq;
record SelectionDecision(uint Action, uint PlannedGcd, ulong Recipient);
enum CombatRole { Tank, Healer }
class IBattleChara {
 public bool IsDead, HasCleansableDoom;
 public CombatRole Role;
 public ulong GameObjectId;
 public float hp=100;
 public bool IsInParty()=>true;
}
record Member(IBattleChara BattleChara);
class Replay {
 static uint Job;
 static class WHM { public const uint Raise=125; }
 static class SCH { public const uint Resurrection=173; }
 static class AST { public const uint Ascend=3603; }
 static class SGE { public const uint Egeiro=24287; }
 static class Role { public const uint Esuna=7568, Swiftcast=7561; public static class Buffs { public const uint Swiftcast=167; } }
 static class All { public const uint Cease=1000004; }
 static class BossForecastProvider { public static float? Raidwide; }
 static class EncounterForecast { public static float? Earliest(float? a,float? b)=>a??b; }
 record Hit(float? Seconds);
 static Hit ObservedRaidwide()=>new(null);
 static class EncounterDamage { public static Hit Tankbuster(ulong id)=>new(null); }
 static class ExperimentalSelection { public static bool ActiveHealer=true, IncludeRaise=true; }
 static class RotationBehaviour { public static bool? Support=true; }
 static class ActionRoutes { public static int For(uint x)=>0; }
 class ActionRouteContext(int x): IDisposable {public void Dispose(){}}
 class EmergencyScope: IDisposable {public void Dispose(){}}
 static IBattleChara tank = new(){IsDead=true, Role=CombatRole.Tank, GameObjectId=1};
 static IBattleChara healer = new(){Role=CombatRole.Healer, GameObjectId=2};
 static Member[] GetPartyMembers()=>[new(tank),new(healer)];
 static float GetTargetHPPercent(IBattleChara a,bool forceUsePending)=>a.hp;
 static bool eligible=true, swift=true;
 static ulong Self=>2;
 static class LocalPlayer { public static bool HasStatus(uint x)=>false; }
 static bool ActionReadyForTarget(uint x,ulong id)=>swift;
 static bool CommitmentStillNeeded(SelectionDecision d)=>eligible;
 record Target(ulong? Recipient);
 static class SelectionRuntime {
  public static SelectionDecision? Commitment, sent;
  public static void BeginPreview(uint x)=>sent=null;
  public static void ExecuteAutomatic(SelectionDecision d)=>sent=d;
  public static Target SelectAlly(uint action,Func<IBattleChara,bool> eligible)=>
    new(GetPartyMembers().Select(m=>m.BattleChara).FirstOrDefault(a=>eligible(a) &&
       (action==Role.Esuna ? !a.IsDead : Replay.eligible && a.IsDead))?.GameObjectId);
 }
 static SelectionDecision Ready(uint i,uint a,ulong id,string reason)=>new(a,a,id);
 static bool lethal;
 static bool ProjectedLethal(ulong id,float hp)=>lethal;
 static SelectionDecision UrgentRecovery(uint i,bool gcds,bool rotation=false)=>new(99,99,2);
 static SelectionDecision Continuation(uint i)=>new(RaiseSpell,RaiseSpell,1);
 static SelectionDecision RaiseOnRecipient(uint i,ulong id)=>new(swift?7561u:RaiseSpell,RaiseSpell,id);
 static void Check(bool value){if(!value)throw new Exception("Job "+Job+" check "+count);count++;}
 static int count;
 static void Main(){
  foreach(var (job,spell) in new (uint,uint)[]{(24,125),(28,173),(33,3603),(40,24287)}){
   Job=job;
   Check(RunRaisePriority(false,false,true,true) && SelectionRuntime.sent==new SelectionDecision(7561,spell,1));
   SelectionRuntime.Commitment=SelectionRuntime.sent;
   healer.hp=30;
   Check(RaisePriority(5,false,true,true,true)==new SelectionDecision(spell,spell,1));
   Check(RunRaisePriority(false,false,true,true) && SelectionRuntime.sent?.Action==spell);
   lethal=true;
   Check(RaisePriority(5,false,true,true,true)?.Action==99);
   lethal=false;
   healer.hp=4;
   Check(RaisePriority(5,false,true,true,true)?.Action==99);
   healer.hp=30;
   BossForecastProvider.Raidwide=1;
   Check(RaisePriority(5,false,true,true,true)?.Action==99);
   BossForecastProvider.Raidwide=null;
   healer.HasCleansableDoom=true;
   Check(RaisePriority(5,false,true,true,true)?.Action==7568);
   Check(RaisePriority(5,false,false,true,true)?.Action==spell);
   healer.HasCleansableDoom=false;
   eligible=false;
   Check(!RunRaisePriority(false,false,true,true));
   SelectionRuntime.Commitment=null;
   Check(!RunRaisePriority(false,false,true,true));
   eligible=true;
   swift=false;
   Check(!RunRaisePriority(false,false,true,true));
   healer.hp=100;
   Check(!RunRaisePriority(true,true,true,true));
   swift=true;
   tank.IsDead=false;
   Check(!RunRaisePriority(false,false,true,true));
   tank.IsDead=true;
   ExperimentalSelection.IncludeRaise=false;
   Check(!RunRaisePriority(false,false,true,true));
   ExperimentalSelection.IncludeRaise=true;
   RotationBehaviour.Support=false;
   Check(!RunRaisePriority(true,false,true,true));
   RotationBehaviour.Support=true;
  }
 }
"""
        with tempfile.TemporaryDirectory() as folder:
            path = pathlib.Path(folder)
            (path / 'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup></Project>')
            (path / 'Program.cs').write_text(harness + mapping + '\n' + priority)
            result = subprocess.run(['dotnet','run','--project',str(path)], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stdout+result.stderr)
