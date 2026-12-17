"""Exercise the live healing roster with a simulated quest battle and changing focus."""
from pathlib import Path
import tempfile
import subprocess
import unittest


class HealingGuestTests(unittest.TestCase):
    def test_healing_members(self):
        root = Path(__file__).resolve().parents[1] / "WrathCombo"
        code = (root / "CustomCombo/Functions/HealingMembers.cs").read_text()
        body = code[code.index("internal abstract partial class CustomComboFunctions"):]
        harness = """
using System;
using System.Collections.Generic;
using System.Linq;
enum ConditionFlag { BoundByDuty, BoundByDuty56 }
enum TerritoryIntendedUseEnum { Other, Quest_Battle=9, Quest_Battle_2=29 }
enum NativeNpc { Normal, Buddy }
enum BattleNpcSubKind { Normal, Pet }
class IBattleNpc(ulong id) {
 public ulong GameObjectId=id;
 public bool IsTargetable=true, IsDead, Friendly=true;
 public uint MaxHp=5000, CurrentHp=395;
 public BattleNpcSubKind BattleNpcKind;
 public NativeNpc BattleNpcSubKind;
 public IBattleNpc GameObject()=>this;
 public IBattleNpc Struct()=>this;
}
class WrathPartyMember {
 public ulong GameObjectId;
 public uint CurrentHP;
 public bool IsOutOfPartyNPC, HealingGuest;
}
class Objects:List<IBattleNpc> {
 public IBattleNpc? SearchById(ulong id)=>this.FirstOrDefault(a=>a.GameObjectId==id);
}
class State {
 public uint TerritoryType=473;
 public bool IsPvP;
 public DateTime LastUpdateUTC=DateTime.UtcNow;
 public object? FocusTarget;
}
static class Svc {
 public static State ClientState=new(), Framework=new(), Targets=new();
 public static Dictionary<ConditionFlag,bool> Condition=new(){{ConditionFlag.BoundByDuty,true},{ConditionFlag.BoundByDuty56,false}};
 public static Objects Objects=new();
}
static class ExcelTerritoryHelper {
 public static TerritoryIntendedUseEnum GetTerritoryIntendedUse(uint zone)=>zone switch {
  473=>TerritoryIntendedUseEnum.Quest_Battle, 55=>TerritoryIntendedUseEnum.Quest_Battle_2, _=>TerritoryIntendedUseEnum.Other};
}
static class ActionManager {
 public static uint last;
 public static bool CanUseActionOnTarget(uint heal, IBattleNpc npc){last=heal;return npc.Friendly;}
}
static class WHM {public const uint Cure=120;}
static class SCH {public const uint Physick=190;}
static class AST {public const uint Benefic=3594;}
static class SGE {public const uint Diagnosis=24284;}
static class Options {public static uint Job;}
static class SelectionRuntime {public static bool AllySelectionAvailable=true;}
static class Player {public static bool Available=true;public static IBattleNpc Object=new(1);}
static class RotationBehaviour {public static bool? Support=true;}
internal abstract partial class CustomComboFunctions {
 static List<WrathPartyMember> real=[new(){GameObjectId=1}];
 static List<WrathPartyMember> GetPartyMembers()=>real;
 static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
 static void Main(){
  var q=new IBattleNpc(1073855866);
  var guide=new IBattleNpc(1073855865);
  var enemy=new IBattleNpc(3){Friendly=false};
  var pet=new IBattleNpc(4){BattleNpcKind=BattleNpcSubKind.Pet};
  var buddy=new IBattleNpc(5){BattleNpcSubKind=NativeNpc.Buddy};
  Svc.Objects.AddRange([q,guide,enemy,pet,buddy,new(6){IsDead=true},new(7){IsTargetable=false},new(8){MaxHp=0},new(1)]);
  foreach(var (job,spell) in new (uint,uint)[]{(24,120),(28,190),(33,3594),(40,24284)}){
   Options.Job=job;
   var members=GetHealingMembers();
   Check(members.Select(m=>m.GameObjectId).SequenceEqual(new ulong[]{1,q.GameObjectId,guide.GameObjectId}),"quest allies");
   Check(members[1].HealingGuest && members[1].CurrentHP==395 && ActionManager.last==spell,"healability");
   Check(real.Count==1 && members==GetHealingMembers(),"isolated cached roster");
  }
  Svc.ClientState.TerritoryType=1;
  Check(GetHealingMembers()==real,"no overworld expansion");
  Svc.Targets.FocusTarget=q;
  Check(GetHealingMembers().Count==2,"focused outside duty");
  Svc.Targets.FocusTarget=guide;
  Check(GetHealingMembers().Last().GameObjectId==guide.GameObjectId,"focus moved immediately");
  Svc.Targets.FocusTarget=null;
  Check(GetHealingMembers()==real,"focus cleared");
  foreach(var target in new object[]{enemy,pet,buddy,new object()}){
   Svc.Targets.FocusTarget=target;Check(GetHealingMembers()==real,"ignored focus");
  }
  Svc.Targets.FocusTarget=q;
  SelectionRuntime.AllySelectionAvailable=false;Check(GetHealingMembers()==real,"area transition");
  SelectionRuntime.AllySelectionAvailable=true;
  RotationBehaviour.Support=false;Check(GetHealingMembers()==real,"support disabled");
  RotationBehaviour.Support=true;
  Svc.ClientState.IsPvP=true;Check(GetHealingMembers()==real,"PvP");
  Svc.ClientState.IsPvP=false;
  Options.Job=19;Check(GetHealingMembers()==real,"non-healer");
  Options.Job=33;Svc.ClientState.TerritoryType=55;
  Check(GetHealingMembers().Count==3,"focus not double counted");
  q.IsDead=true;Svc.Framework.LastUpdateUTC=DateTime.UtcNow.AddSeconds(1);
  Check(GetHealingMembers().Count==2,"dead guest removed before next scan");
  Svc.Condition[ConditionFlag.BoundByDuty]=false;
  Check(GetHealingMembers()==real,"duty ended");
 }
}
"""
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp)
            (path / "Replay.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
                '<TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>'
                '<AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>')
            (path / "Program.cs").write_text(harness + body.replace("Struct()->","Struct()."))
            result = subprocess.run(["dotnet","run","--project",str(path)],capture_output=True,text=True)
            self.assertEqual(result.returncode,0,result.stdout+result.stderr)
