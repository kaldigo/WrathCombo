"""Replay Wrath's PvP state and selectors without a game client."""
import re
import unittest
from test_party_recovery_routing import method
from test_pve_continuity import read, run


def source(path):
    return read("Engine/" + path + ".cs").split("namespace ", 1)[1].split(";", 1)[1]


class PvpContinuityTests(unittest.TestCase):
    def test_effects_and_requests(self):
        run(source("PvPRequestState") + source("PvPAreaChoice") +
            source("Selection/AcceptedRelease") + source("Selection/PvpEligibility") + r"""
class Replay {
 static void Check(bool ok, string why) { if(!ok) throw new Exception(why); }
 static void Main() {
  const CombatRequest offense=CombatRequest.Offense, defense=CombatRequest.Defense, mechanic=CombatRequest.Mechanic;
  var state=new PvPRequestState();
  state.Context(30,1,true,10);
  state.Submit(defense,29507,1000,7,true,false,null);
  state.Submit(mechanic,29507,1100,8,false,false,null);
  state.Confirm(29507,1150,8);
  Check(!state.Active(mechanic,1151) && !state.Active(defense,1151),"wrong source");
  state.Confirm(29507,1200,7);
  Check(state.Active(defense,1201) && !state.Active(mechanic,1201),"rejected mechanic stole defensive mudra");
  state.Interrupt(77);
  state.Confirm(29508,1400);
  Check(!state.Active(defense,1401),"Meisui completes defensive request");
  state.Submit(null,29507,1500,0,false,true,true);
  Check(state.Confirm(29507,1550,3)==null,"unsent queue accepted");
  state.QueueSent(29507,5,1600);
  state.Submit(mechanic,29507,1700,0,false,true,false);
  state.Submit(null,100,1750,0,false,true,null);
  Check(state.Confirm(29507,1800,5)==true,"sent reservation lost on replacement");
  Check(state.Confirm(29507,1850,6)==null,"superseded queue survived");
  state.Context(37,1,true,10);
  state.Submit(offense,29123,2000,11,true,false,null);
  state.Submit(defense,41443,2100,12,false,false,null);
  state.Confirm(29123,2200,11);
  Check(state.Active(offense,2201),"GNB rejected defense cancelled burst");
  state.Confirm(29102,2400);
  Check(!state.Active(offense,2401),"Gnashing started twice");
  state.Submit(offense,29123,2500,0,true,false,null);
  state.Interrupt(29123);state.Confirm(29123,2600);
  Check(!state.Active(offense,2601),"cancelled cast");
  state.Submit(offense,29123,2700,0,true,false,null);
  state.Confirm(29123,5800);
  Check(!state.Active(offense,5801),"delayed effect");
  state.Submit(offense,29123,6000,23,true,false,null);
  state.Context(37,1,true,11);state.Confirm(29123,6100,23);
  Check(!state.Active(offense,6100),"territory changed");
  state.Context(31,1,true);
  state.Observe(mechanic,29414,6200);state.Confirm(29414,6300);
  Check(state.Active(mechanic,6400),"Analysis");
  state.Confirm(29405,6500);Check(!state.Active(mechanic,6501),"Drill completes Analysis");
  state.Observe(mechanic,29414,6600);state.Confirm(29414,6650);
  state.Context(31,1,false);Check(!state.Active(mechanic,6700),"death");
  state.Context(30,1,true);
  state.Submit(defense,29507,7000,15,true,false,null);
  state.Submit(mechanic,29507,7050,16,true,false,null);
  state.Confirm(29507,7100,16);
  Check(state.Active(mechanic,7101)&&!state.Active(defense,7101),"two sources same action");
  state.Confirm(29507,11000,16);
  Check(!state.Active(mechanic,13100),"duplicate extended expiry");
  var area=new PvPAreaChoice();
  bool pressed=area.Preview(true,false,4,100);
  Check(!area.Preview(true,false,1,110),"icon should change before confirmation");
  area.Confirm(pressed,120);
  Check(area.Preview(true,false,1,150),"status propagation");
  area.Tick(true,200);
  Check(area.Preview(true,true,1,230),"preview changed confirmed area");
  Check(!area.Preview(false,true,5,240),"split choice overridden");
  area.Tick(false,300);
  Check(!area.Preview(true,false,1,310),"buff ended");
  area.Confirm(false,400);
  Check(!area.Preview(true,true,5,500),"confirmed single changed");
  area.Tick(false,1500);
  Check(area.Preview(true,false,5,1510),"missing buff held choice");
  foreach(uint id in new uint[]{29409,29549,29422}){
   var release=new AcceptedRelease();
   Check(!release.Valid(id,100,1,true,true),"unowned release");
   release.Confirm(id,42,100,1);
   Check(release.Valid(id,400,1,true,true)&&release.Recipient==42,"retained recipient");
   Check(!release.Valid(id,500,1,false,true)&&release.Recipient==0,"invalid recipient");
   release.Confirm(id,42,600,1);
   Check(!release.Valid(id,1800,1,true,false),"lost effect");
  }
  Check(!PvpEligibility.CanDamage(false,false,2,false,0),"Guard");
  Check(PvpEligibility.CanDamage(false,false,2,true,0),"Guard bypass");
  Check(!PvpEligibility.CanDamage(true,false,0,true,0),"invulnerability");
  Check(!PvpEligibility.CanDamage(false,true,0,true,0),"hardened scales");
 }
}
""")

    def test_all_job_selectors(self):
        policy = source("PvPIntentPolicy")
        routing = source("PvPIntentRouting")
        enums = "".join("enum " + name + "{" + ",".join(sorted(set(
            re.findall(name + r"\.(\w+)", policy)))) + "}\n" for name in ("Preset", "Feature"))
        body = routing[routing.index("    internal static uint Filter"):routing.index("    internal static bool? CaptureArea")]
        run(enums + source("PvPRequestState") + policy + r"""
static class Replay {
 static class Options { internal static uint Job; }
 static class All { internal const uint Cease=1000009; }
 static class LocalPlayer { internal const ulong GameObjectId=1; }
 static uint Retarget(this uint id,uint input,ulong target)=>id;
 static bool Active=true;
 static uint evaluating;
 static uint OriginalHook(uint root)=>root==39209?49999u:root;
 static bool ActionReadyForTarget(uint id,ulong target)=>true;
 static CombatRequest? Kind(uint input)=>input<1000010?null:(CombatRequest)(input-1000010);
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
""" + body.replace("evaluating,LocalPlayer)", "evaluating,LocalPlayer.GameObjectId)") + r"""
 static void Main(){
  Check(PvPIntentPolicy.Jobs.Count==21,"missing job");
  foreach(var (job,families) in PvPIntentPolicy.Jobs){
   Options.Job=job;
   Check(families.Length==4,"intent missing");
   foreach(var family in families){
    evaluating=1000010+(uint)family.Kind;
    foreach(uint id in family.Initiators)Check(Filter(id)==id,$"{job} lost {id}");
    Check(Filter(All.Cease)==All.Cease,"intentional hold lost");
    Check(Filter(99999) is not (29054 or 29056 or 29711),"invented common emergency");
   }
   evaluating=1000010;
   Check(Filter(99999)==All.Cease,"unrelated action triggered fallback");
   evaluating=1000000;Check(Filter(99999)==99999,"normal damage intercepted");
  }
  (uint job,uint action)[] earned=[
    (19,29071),(21,41433),(32,29095),(37,29108),(24,41499),(28,29234),(33,29248),
    (40,41658),(20,29478),(22,41450),(30,29506),(34,41455),(39,29554),(41,39181),
    (23,29394),(31,29405),(38,29470),(25,41480),(27,29668),(35,41491),(42,49999)];
  foreach(var (job,action) in earned){
   Options.Job=job;evaluating=job switch{32=>1000011,30 or 23 or 31 or 38 or 42=>1000013,_=>1000010};
   Check(Filter(action)==action,$"{job} lost earned action {action}");
  }
  Options.Job=33;evaluating=1000010;Check(Filter(29253)==29253,"Macrocosmos");
  Options.Job=42;evaluating=1000013;Check(Filter(39782)==39782,"portrait");
  Options.Job=34;evaluating=1000010;
  Check(Filter(29523)==All.Cease,"unprimed Zantetsuken or Soten");
  Options.Job=37;evaluating=1000011;Check(Filter(29098)==41443,"manual Corundum");
  Check(!PvPIntentPolicy.Continues(41469,Preset.MCHPvP_BurstMode_MarksmanSpite,null),"delegated LB");
  Check(PvPIntentPolicy.Continues(41469,Preset.MCHPvP_BurstMode_Wildfire,null),"Wildfire follow-up");
  Check(PvPIntentPolicy.Continues(29123,null,Feature.PvPGnbGnashingInitiation),"GNB burst");
  Check(!PvPIntentPolicy.Continues(29123,Preset.GNBPvP_RoughDivide,null),"delegated repeat dash");
  Check(PvPIntentPolicy.Continues(29244,Preset.ASTPvP_Burst_Macrocosmos,null),"AST burst");
 }
}
""")

    def test_provider_and_dispatch_order(self):
        provider = read("CustomCombo/CustomCombo.cs")
        self.assertLess(provider.index("PvPIntentRouting.Active && resultingActionID == actionID"),
                        provider.index("PvPIntentRouting.Filter("))
        self.assertNotIn("PvPIntentRouting.Filter(", read("Core/ActionReplacer.cs"))
        hook = read("Data/ActionWatching.cs")
        self.assertIn("PvPIntentRouting.Confirm(actionId, header->SourceSequence)", hook)
        self.assertIn("PvPIntentRouting.QueueSent(selectionPress.SentAction", hook)
        self.assertNotIn("PvPIntentRouting.Observe(", read("Engine/IntentRouting.cs"))
        self.assertLess(hook.index("bool newQueue = matchingQueue"), hook.index("PvPIntentRouting.Submit("))
        release = method(read("Engine/PvPIntentRouting.cs"), "internal static uint ReleaseAction(")
        self.assertIn("return BoundRelease(", release)
        self.assertNotIn("return result", release)

    def test_ninja_and_combo_recovery(self):
        nin = read("Combos/PvP/NINPVP.cs")
        helpers = "\n".join(method(nin, sig) for sig in (
            "private static bool UsableMudra(", "private static uint Protection(",
            "private static uint ChooseMudra("))
        combo = ""
        for job, start, last in [("WAR","HeavySwing","HeavySwing"),
                                 ("VPR","SteelFangs","OriginalHook(SteelFangs)"),
                                 ("RPR","Slice","Slice")]:
            text = read("Combos/PvP/" + job + "PVP.cs")
            pos = text.index("if (ComboTimer > 0 && ComboAction")
            end = text.index("return " + last + ";", pos)
            combo += "static uint " + job + "(float ComboTimer, uint ComboAction) {\n"
            combo += text[pos:end] + "return " + last + ";}\n"
        run(r"""
using CustomComboFunctions = Replay;
using Engine = Replay;
class Replay {
 static class PvpMatch {public static bool Safe=true;public static bool AllowEngage()=>Safe;}
 const uint ThreeMudra=29507,Meisui=29508,Huton=29512,HyoshoRanryu=29506,ForkedRaiju=29510,
  Doton=29514,GokaMekkyaku=29504,HeavySwing=1,Maim=2,StormsPath=3,SteelFangs=4,HuntersSting=5,
  BarbarousBite=6,PiercingFangs=7,SwiftskinsSting=8,RavenousBite=9,Slice=10,WaxingSlice=11,InfernalSlice=12;
 static class Debuffs { public const ushort SealedHuton=1,SealedMeisui=2,SealedDoton=3,
  SealedGokaMekkyaku=4,SealedHyoshoRanryu=5,SealedForkedRaiju=6; }
 enum CombatRequest {Defense}
 static class PvPIntentRouting {public static bool Active=true,manual;
  public static bool Requested(CombatRequest k)=>manual;}
 static class PvpTargetEligibility {public static bool CanDamage(uint id,Actor t)=>!immune;}
 class Actor {public ulong GameObjectId=42;public bool HasStatus(ushort id)=>seals.Contains(id);}
 static Actor LocalPlayer=new();
 static Actor? CurrentTarget=new();
 static bool immune;
 static HashSet<ushort> seals=[];
 static HashSet<uint> locked=[];
 static bool ActionReady(uint id)=>!locked.Contains(id);
 static bool InActionRange(uint id,Actor t)=>true;
 static bool ActionReadyForTarget(uint id,ulong t)=>t==42&&ActionReady(id);
 static uint OriginalHook(uint id)=>id;
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
""" + helpers + combo + r"""
 static void Main(){
  uint Next(bool area=false,bool shield=false,bool bunshin=true,bool near=true)=>
    ChooseMudra(area,shield,bunshin,near,true,[true,true,true],[1,2,3]);
  Check(Next()==HyoshoRanryu && Next(true)==Doton,"offense diverted to Huton");
  Check(Next(true,near:false)==GokaMekkyaku,"ranged area");
  Check(Next(shield:true)==Huton,"defense allowed");
  seals.Add(5);Check(Next()==ForkedRaiju && Next(bunshin:false)==0,"sealed or missing Bunshin");
  locked.Add(ForkedRaiju);Check(Next()==0,"unavailable movement fallback");
  seals.Clear();immune=true;Check(Next()==0,"immune");immune=false;
  Check(ChooseMudra(false,false,true,true,true,[false],[])==0,"disabled or short profile");
  Check(ChooseMudra(false,false,true,true,true,[true,true,true],[3,2,1])==HyoshoRanryu,"locked priority");
  locked.Clear();Check(ChooseMudra(false,false,true,true,true,[true,true,true],[3,2,1])==ForkedRaiju,"custom priority");
  PvpMatch.Safe=false;
  Check(ChooseMudra(false,false,true,true,true,[true,true,true],[3,2,1])==HyoshoRanryu,"unsafe gap closer falls through");
  PvpMatch.Safe=true;
  Check(Protection(false,true,false)==0,"auto protection off");
  PvPIntentRouting.manual=true;
  Check(Protection(false,false,false)==ThreeMudra,"manual defense");
  Check(Protection(true,true,false)==Meisui,"Meisui save");
  seals.Add(2);Check(Protection(true,true,false)==Huton,"sealed heal");
  seals.Add(1);Check(Protection(false,true,false)==0,"do not start sealed defense");
  Check(WAR(2,1)==2 && WAR(0,1)==1,"Warrior expiry");
  Check(VPR(2,8)==9 && VPR(0,8)==4,"Viper expiry");
  Check(RPR(2,11)==12 && RPR(0,11)==10,"Reaper expiry");
 }
}
""")

    def test_queued_recipient_and_replay(self):
        replay = method(read("Engine/PvPIntentRouting.cs"), "internal static bool Replay(")
        run(r"""
class ReplayTests {
 static class All { public const uint SingleTargetDPS=1000000,AoEDPS=1000001; }
 const uint FullRotation=1000015,Offense=1000010,Defense=1000011,Support=1000012,Mechanic=1000013,Release=1000014;
 internal static class SelectionRuntime { internal class PressScope { public uint ReplayInput,ReplayAction; } }
 static class Combos {public static class PvP {public static class SAMPvP {
  public static class Debuffs {public const int Kuzushi=3202;} }}}
 static class LocalPlayer {public const ulong GameObjectId=1;}
 static class Svc {public static class Objects { public static Actor SearchById(ulong id)=>actor; }}
 static class PvpTargetEligibility {public static bool CanDamage(uint id,Actor a)=>!immune;}
 class Actor {
   public bool IsDead()=>dead;
   public bool IsHostile()=>hostile;
   public bool IsTargetable=true;
   public ulong GameObjectId=42;
   public bool HasStatus(int id)=>marked;
 }
 static Actor actor=new();
 static (uint Input,uint Action,ulong Target,long At) queue;
 static bool immune,dead,marked,hostile=true,inRange=true,ready=true;
 static void CheckContext(){}
 static uint release;
 static uint ReleaseAction(uint input)=>release;
 static bool ActionReadyForTarget(uint id,ulong target)=>ready;
 static bool InActionRange(uint id,Actor a)=>inRange;
 static void Expect(bool ok,string why){if(!ok)throw new Exception(why);}
""" + replay + r"""
 static void Main(){
   var press=new SelectionRuntime.PressScope();
   queue=(Offense,29108,42,Environment.TickCount64);
   Expect(Replay(123,99,press)&&press.ReplayAction==0,"unrelated native input");
   Expect(!Replay(Offense,99,press),"switched target");
   dead=true;Expect(!Replay(Offense,42,press),"dead enemy");dead=false;
   actor.IsTargetable=false;Expect(!Replay(Offense,42,press),"untargetable");actor.IsTargetable=true;
   immune=true;Expect(!Replay(Offense,42,press),"immune");
   hostile=false;Expect(Replay(Offense,42,press),"friendly target treated as hostile");
   inRange=false;Expect(!Replay(Offense,42,press),"ally left range");
   inRange=true;hostile=true;immune=false;
   ready=false;Expect(!Replay(Offense,42,press),"no longer usable");ready=true;
   Expect(Replay(Offense,42,press)&&press.ReplayAction==29108&&press.ReplayInput==Offense,"lost queued Continuation");
   queue=(Offense,29537,42,Environment.TickCount64);
   Expect(!Replay(Offense,42,press),"Kuzushi expired");marked=true;
   Expect(Replay(29537,42,press),"native replay lost mark");
   queue=(Release,29470,42,Environment.TickCount64);
   Expect(!Replay(Release,42,press),"unowned release");release=29470;
   Expect(Replay(Release,42,press),"owned release");
 }
}
""")

    def test_release_binding(self):
        routing = read("Engine/PvPIntentRouting.cs")
        body = method(routing, "internal static uint ReleaseAction(") + method(
            routing, "internal static uint BoundRelease(")
        run(source("Selection/AcceptedRelease") + r"""
class Replay {
 const uint Release=1000014,Offense=1000010,Mechanic=1000013;
 static bool Enabled=true;
 static class Options { public static uint Job; }
 static class ExperimentalSelection { public static bool PvpScheduling; }
 static class All { public const uint Cease=1000009; }
 static class Player { public static bool Available=true, IsDead=false; }
 static class ActionRoutes { public static bool Allowed(uint id)=>true; }
 static class Combos { public static class PvP {
   public static class MCHPvP {public static class Debuffs {public const int Wildfire=1;}}
   public static class RPRPvP {public static class Debuffs {public const int DeathWarrant=2;}}
   public static class DNCPvP {public static class Buffs {public const int Acclaim=3,HoningDance=4,HoningOvation=5;}}
 }}
 static class PvpTargetEligibility {public static bool CanDamage(uint id,Actor target)=>!immune;}
 static class Lumina {public static class Excel {public static class Sheets {public class Action{}}}}
 class Sheet {
   public (bool CanTargetSelf,bool CanTargetHostile) GetRow(uint id)=>(Options.Job==38,Options.Job!=38);
 }
 class Actor(ulong id) {
   public ulong GameObjectId=id;
   public bool IsDead()=>false;
   public bool IsTargetable=true;
   public bool HasStatus(int buff)=>true;
 }
 static Actor LocalPlayer=new(1),old=new(42),current=new(99);
 static class Svc {
  public static class Objects {
   public static Actor? SearchById(ulong id)=>id==1?LocalPlayer:id==42?old:id==99?current:null;
  }
  public static class Data {public static Sheet GetExcelSheet<T>()=>new();}
 }
 record Decision(uint Action,uint Planned,ulong Recipient,uint Prep,string Reason,long At,long Generation);
 static class SelectionRuntime {
  public static long Generation=3;
  public static void BeginPreview(uint id)=>delivery=0;
  public static uint Publish(uint input,Decision d){delivery=d.Recipient;return d.Action;}
 }
 static AcceptedRelease acceptedRelease=new();
 static ulong delivery;
 static bool immune,range=true,transformed=true;
 static bool InActionRange(uint id,Actor target)=>range;
 static uint OriginalHook(uint id)=>transformed?49999u:id;
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);}
""" + body + r"""
 static void Main(){
  foreach((uint job,uint root) in new (uint,uint)[]{(31,29409),(39,29549),(38,29422)}){
   Options.Job=job;
   ulong target=job==38?1u:42u;
   uint combined=job==38?Mechanic:Offense;
   foreach(bool scheduling in new[]{false,true}){
    ExperimentalSelection.PvpScheduling=scheduling;
    acceptedRelease.Reset();
    Check(ReleaseAction(Release)==All.Cease,"unowned transformation");
    acceptedRelease.Confirm(root,target,Environment.TickCount64,3);
    Check(ReleaseAction(Release)==49999&&delivery==target,"release followed current target");
    if(scheduling)Check(ReleaseAction(combined)==49999&&delivery==target,"combined recipient");
    if(job!=38){
     immune=true;Check(ReleaseAction(Release)==All.Cease,"immune target");immune=false;
     range=false;Check(ReleaseAction(Release)==All.Cease,"range");range=true;
     Check(ReleaseAction(Release)==49999&&delivery==42,"lost target after returning");
     old.IsTargetable=false;Check(ReleaseAction(Release)==All.Cease,"retargeted missing recipient");old.IsTargetable=true;
    }
    transformed=false;Check(ReleaseAction(Release)==All.Cease,"release started a new action");transformed=true;
   }
  }
 }
}
""")
