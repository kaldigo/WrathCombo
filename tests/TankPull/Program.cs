using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Engine;
using static World;

unsafe class Program
{
    static int checks;
    static void Check(bool value,string reason){checks++;if(!value)throw new Exception(reason);}
    static void Main()
    {
        foreach (var (jobId, result) in new (uint,uint)[] {
            (19,7381),(21,41),(32,3621),(37,16141),(20,62),(34,7483),(39,24376),(41,34614),(23,106),(38,15993)
        })
        {
            Reset(jobId);
            Learned.Add(result);
            Coverage = 4;
            const uint combined = PveIntentRouting.FullRotation;
            long since = Environment.TickCount64;
            using (PveIntentRouting.Enter(combined))
                PveIntentRouting.RecordResult(combined, result);
            long now = Environment.TickCount64;
            Check(PveIntentRouting.ReplayMode(combined,result,since,now)==true,$"Job {jobId} queued AoE");
            Check(PveIntentRouting.ReplayMode(combined,result+1,since,now)==null &&
                  PveIntentRouting.ReplayMode(1000000,result,since,now)==null &&
                  PveIntentRouting.ReplayMode(combined,result,since,now+500)==null,$"Job {jobId} unrelated previews");
            Coverage = 0;
            using (PveIntentRouting.Enter(combined))
                PveIntentRouting.RecordResult(combined, result+1);
            Check(PveIntentRouting.ReplayMode(combined,result+1,since,Environment.TickCount64)==false,$"Job {jobId} queued ST");
        }
        // Beastmaster has no combined AoE root. Its replay cannot inherit
        // Dancer's preceding mode or activate a new AoE route.
        Reset(43);
        Coverage = 4;
        using (PveIntentRouting.Enter(PveIntentRouting.FullRotation))
        {
            Check(!PveIntentRouting.Area, "BST stays single-target");
            PveIntentRouting.RecordResult(PveIntentRouting.FullRotation, 44879);
            Check(PveIntentRouting.ReplayMode(PveIntentRouting.FullRotation,44879,0,Environment.TickCount64)==false, "BST Smash Axe replay");
        }
        Coverage = 0;
        foreach(uint job in new uint[]{19,21,32,37})
        {
            Reset(job);var old=Enemy(10,new(0,0,-20),true,1);Selected=old;Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));
            Check(TankPull.Preview()==Area,"A distant previous target cannot suppress local pack AoE");
            Status=582;Check(TankPull.Press()&&Sent==Area&&Recipient==1,"Transient GCD lock must retain the native AoE request");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));
            Check(TankPull.Press()&&Sent==Area&&Recipient==1,"Targetless Pull can tag a nearby pack");
            Reset(job);var next=Enemy(2,new(0,0,15));
            Check(TankPull.Press()&&Sent==Ranged&&Recipient==next.GameObjectId,"Targetless Pull acquires an untagged enemy ahead");
            Reset(job);Selected=Enemy(10,new(0,0,-20),true,1);next=Enemy(2,new(0,0,15));
            Check(TankPull.Press()&&Recipient==next.GameObjectId,"A chasing target does not pin Pull to the previous pack");
            Reset(job);Selected=Enemy(10,new(0,0,20));Enemy(2,new(0,0,15));
            Check(TankPull.Press()&&Recipient==10,"A deliberately selected untagged target has priority");
            Reset(job);Enemy(2,new(0,0,2),true,1);Enemy(3,new(0,0,4),true,1);next=Enemy(10,new(0,0,15));
            Check(TankPull.Press()&&Sent==Ranged&&Recipient==next.GameObjectId,"Already-tagged nearby mobs do not prevent acquiring the next group");
            Selected=next;Check(TankPull.Press()&&Sent==Ranged&&Recipient==next.GameObjectId,"A selected next pack remains pullable while the previous pack follows");
            Reset(job);var owner=Enemy(90,new(0,0,1));owner.Hostile=false;owner.ClassJob.RowId=19;
            var held=Enemy(2,new(0,0,15),true,90);held.TargetObject=owner;
            Check(!TankPull.Press(),"Acquisition cannot steal another tank's enemy");
            Reset(job);Enemy(2,new(0,0,15)).Boss=true;Check(!TankPull.Press(),"No automatic acquisition of a boss");
            Reset(job);Enemy(2,new(0,0,-15));Check(!TankPull.Press(),"No blind ranged pull behind the player");
            Reset(job);Enemy(2,new(15,0,0));Check(!TankPull.Press(),"The forward acquisition cone excludes unrelated packs to the side");
            Reset(job);Enemy(2,new(0,0,15)).Visible=false;Check(!TankPull.Press(),"Ranged acquisition requires line of sight");
            Reset(job);Selected=Enemy(2,new(0,0,15));Learned.Remove(Ranged);
            Check(TankPull.Press()&&Sent==7533,"Provoke remains a fallback when ranged pull is genuinely unavailable");
            Reset(job);Selected=Enemy(2,new(0,0,15));Status=582;
            Check(TankPull.Press()&&Sent==Ranged,"GCD timing alone must not switch ranged Pull to Provoke");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));Accept=false;Queue=true;
            Check(TankPull.Press()&&Sent==Area&&ActionManager.Instance()->QueuedTargetId.Id==1,"A queued native AoE counts as an accepted press");
            Selected=Enemy(10,new(0,0,15));Check(ActionManager.Instance()->QueuedActionId==Area&&ActionManager.Instance()->QueuedTargetId.Id==1,"Changing selection cannot relabel the native queue");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));Status=582;Accept=false;
            Check(!TankPull.Press()&&Sent==Area,"Outside the queue window, reject the same AoE rather than sending ST");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));Role=false;
            Check(TankPull.Press()&&Sent==Area&&TankPull.GatheringTarget()==null,"Manual Pull is independent of Auto role mechanics");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));
            Check(TankPull.GatheringTarget()==2,"Two local enemies provide a gathering context");
            using(PveIntentRouting.Enter(PveIntentRouting.FullRotation))
                Check(PveIntentRouting.Area&&PveIntentRouting.GatheringRecipient==2,"Combined rotation prefers a local pair despite a three-target damage threshold");
            Check(PveIntentRouting.GatheringRecipient==null,"Gathering context cannot leak outside its rotation scope");
            using(PveIntentRouting.Enter(1000000))Check(PveIntentRouting.GatheringRecipient==null,"Split ST input retains its own intent");
            Moving=false;Check(TankPull.GatheringTarget()==null,"Stationary damage retains normal ST/AoE policy");
            Moving=true;Automatic=true;Check(TankPull.GatheringTarget()==null,"Automation cannot blindly pull an unselected idle pack");
            foreach(var e in Actors){e.InCombat=true;e.TargetObjectId=1;e.TargetObject=Self;}
            Check(TankPull.GatheringTarget()==2,"Automatic gathering can retain a pair already attacking us");
            var blocked=Enemy(4,new(0,0,3),true,90);owner=Enemy(90,new(0,0,20));owner.ClassJob.RowId=1;owner.Hostile=false;blocked.TargetObject=owner;
            Check(TankPull.GatheringTarget()==null,"A Gladiator's nearby enemy also blocks automatic collateral");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));Excluded.Add(Area);
            Check(TankPull.GatheringTarget()==null&&(!TankPull.Press()||Sent!=Area),"Area exclusions remain authoritative");
            Reset(job);Enemy(2,new(0,0,2));Enemy(3,new(0,0,4));Learned.Remove(Area);
            Check(TankPull.GatheringTarget()==null&&(!TankPull.Press()||Sent!=Area),"Locked area actions cannot be selected");
        }
        Console.WriteLine($"Tank Pull: {checks} production pack, queue and gathering checks passed.");
    }
}

static unsafe class World
{
    internal static uint Job,Area,Ranged,Basic,Sent,Status;
    internal static ulong Recipient;
    internal static bool Moving,Automatic,Role,Accept,Queue;
    internal static IBattleChara? Selected;
    internal static List<IBattleChara> Actors=new();
    internal static HashSet<uint> Learned=new(),Excluded=new();
    internal static IBattleChara Self=new(){GameObjectId=1,Hostile=false};
    internal static DateTime Frame=DateTime.UtcNow;
    internal static int Coverage;
    internal static void Reset(uint job)
    {
        Job=job;(Area,Ranged,Basic)=job switch{19=>(7381u,24u,9u),21=>(41u,46u,31u),32=>(3621u,3624u,3617u),_=>(16141u,16143u,16137u)};
        Moving=Role=Accept=true;Automatic=Queue=false;Status=Sent=0;Recipient=0;Selected=null;Actors.Clear();Excluded.Clear();Learned=new(){Area,Ranged,Basic,7533};
        Frame=Frame.AddSeconds(1);*ActionManager.Instance()=default;
    }
    internal static IBattleChara Enemy(ulong id,Vector3 pos,bool combat=false,ulong target=0){var e=new IBattleChara{GameObjectId=id,Position=pos,InCombat=combat,TargetObjectId=target};Actors.Add(e);Frame=Frame.AddMilliseconds(1);return e;}
}
namespace Dalamud.Game.ClientState.Objects.Types
{
    internal unsafe struct ActorState {internal bool InCombat,IsAllianceMember;}
    internal sealed unsafe class IBattleChara
    {
        private ActorState* state=(ActorState*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(ActorState));
        internal ulong GameObjectId,TargetObjectId;internal uint BaseId;internal ClassJob ClassJob=new();
        internal IBattleChara? TargetObject;internal Vector3 Position;internal float Rotation;
        internal bool IsDead,IsInvincible,IsCasting,InCombat,Alliance,Party,Boss,Hostile=true,IsTargetable=true,Visible=true;
        internal bool IsHostile()=>Hostile;internal bool IsInParty()=>Party;internal bool IsBoss()=>Boss;
        internal ActorState* Struct(){state->InCombat=InCombat;state->IsAllianceMember=Alliance;return state;}
    }
    internal sealed class ClassJob {internal uint RowId;}
}
namespace ECommons.GameHelpers {static class Player {internal static bool Available=>true;internal static bool IsDead=>false;internal static uint Job=>World.Job;internal static int Level=>100;internal static IBattleChara Object=>Self;}}
namespace ECommons.GameFunctions {internal enum CombatRole{Tank}}
namespace ECommons.DalamudServices
{
    static class Svc {internal static Objects Objects=new();internal static Targets Targets=new();internal static Framework Framework=new();internal static Client ClientState=new();}
    class Objects {internal List<IBattleChara> GetBattleCharas()=>Actors;}
    class Targets {internal IBattleChara? Target=>Selected;}
    class Framework {internal DateTime LastUpdateUTC=>Frame;}
    class Client {internal uint TerritoryType=>1;}
}
namespace WrathCombo.Services {static class Service{internal static Config Configuration=new();}class Config{internal Dictionary<uint,bool> IgnoredNPCs=new();internal Rotation RotationConfig=new();}class Rotation{internal Dps DPSSettings=new();}class Dps{internal int? DPSAoETargets=>3;}}
namespace WrathCombo.CustomComboNS {static class SimpleTarget {internal static IBattleChara? SoftTarget=>null;}}
namespace WrathCombo.CustomComboNS.Functions
{
    static class CustomComboFunctions
    {
        internal static bool InPvP()=>false;internal static bool IsMoving()=>Moving;
        internal static bool ActionLearned(uint a)=>Learned.Contains(a);internal static bool IsEnabled(WrathCombo.Core.Preset p)=>true;
        internal static float GetTargetDistance(IBattleChara e)=>Vector3.Distance(e.Position,Self.Position);
        internal static bool InActionRange(uint a,IBattleChara e)=>GetTargetDistance(e)<=(a==Basic?3:30);
        internal static bool ActionReadyForTarget(uint a,ulong t,bool r,bool c)=>Learned.Contains(a)&&!Excluded.Contains(a);
        internal static bool IsInLineOfSight(IBattleChara e)=>e.Visible;
        internal static uint OriginalHook(uint a)=>a;internal static IBattleChara? CurrentTarget=>Selected;
        internal static int NumberOfEnemiesInRange(uint a,IBattleChara? t,bool b)=>0;
    }
}
namespace WrathCombo.Engine
{
    static class Options {internal static uint Job=>World.Job;}
    static class ExperimentalSelection {internal static bool AutoRoleMechanics=>Role;internal static bool ActiveTargets=>true;}
    static class ActionRoutes {internal static bool Allowed(uint a)=>!Excluded.Contains(a);}
    static unsafe class NativeExecution {internal static bool BaseAvailable(uint a,ulong id)=>Learned.Contains(a)&&!Excluded.Contains(a);internal static bool Accepted(bool sent,uint a,ulong t)=>sent||ActionManager.Instance()->ActionQueued&&ActionManager.Instance()->QueuedActionId==a&&ActionManager.Instance()->QueuedTargetId.Id==t;}
    static class AutomationOwnership {internal static bool Busy=>false;internal static IDisposable QueuedExternalScope()=>new Scope();class Scope:IDisposable{public void Dispose(){}}}
    static class SelectionRuntime {internal static bool Automatic=>World.Automatic;internal static bool HandlingPress=>false;internal static int? DamageCoverage(uint a)=>World.Coverage;}
}
namespace WrathCombo.Data {static class ActionWatching{internal static Rows ActionSheet=new();}class Rows{internal bool TryGetValue(uint a,out Row row){row=new();return true;}}class Row{internal float EffectRange=>5;}}
namespace FFXIVClientStructs.FFXIV.Client.Game
{
    enum ActionType {Action}
    struct TargetId {internal ulong Id;}
    unsafe struct ActionManager
    {
        private static ActionManager* instance=(ActionManager*)System.Runtime.InteropServices.NativeMemory.AllocZeroed((nuint)sizeof(ActionManager));
        internal bool ActionQueued;internal uint QueuedActionId;internal TargetId QueuedTargetId;
        internal static ActionManager* Instance()=>instance;
        internal uint GetActionStatus(ActionType t,uint a,ulong target)=>Status;
        internal bool UseAction(ActionType t,uint a,ulong target){Sent=a;Recipient=target;ActionQueued=Queue;QueuedActionId=Queue?a:0;QueuedTargetId.Id=Queue?target:0;return Accept;}
    }
}
namespace WrathCombo.Extensions {internal class Placeholder{}}
namespace AccordDiagnostics {static class DiagnosticLog{internal static bool Active=>false;internal static void Event(string k,Func<object>d){}}}
namespace WrathCombo.Core {internal enum Preset{Area}static class ActionReplacer{internal static Provider[] FilteredCombos=[new()];}class Provider{internal Preset Preset=>Preset.Area;}static class Extension{internal static Metadata Attributes(this Preset p)=>new();}class Metadata{internal AutoAction AutoAction=new();}class AutoAction{internal bool IsAoE=>true;internal bool IsHeal=>false;}}
namespace WrathCombo.Native {internal enum CustomActionType{SingleTargetDPS,AoEDPS}}
namespace WrathCombo.Combos.PvE
{
    static class All{internal const uint SingleTargetDPS=1000000,AoEDPS=1000001,Cease=1000015;}
    static class PLD{internal const uint TotalEclipse=7381,ShieldLob=24,FastBlade=9;}
    static class WAR{internal const uint Overpower=41,Tomahawk=46,HeavySwing=31;}
    static class DRK{internal const uint Unleash=3621,Unmend=3624,HardSlash=3617;}
    static class GNB{internal const uint DemonSlice=16141,LightningShot=16143,KeenEdge=16137;}
    static class RoleActions{internal static class Tank{internal const uint Provoke=7533;}}
    static class WHM{internal const uint Holy=139;}static class SCH{internal const uint ArtOfWar=16539;}static class AST{internal const uint Gravity=3615;}static class SGE{internal const uint Dyskrasia=24297;}
    static class MNK{internal const uint ArmOfTheDestroyer=62;}static class DRG{internal const uint DoomSpike=86;}static class NIN{internal const uint DeathBlossom=2254;internal static bool InMudra=>false;internal static readonly uint[] MudraSigns=[];internal static uint MudraToBase(uint action)=>0;}
    static class SAM{internal const uint Fuga=7483;}static class RPR{internal const uint SpinningScythe=24376;}static class VPR{internal const uint SteelMaw=34614;}
    static class BRD{internal const uint QuickNock=106;}static class MCH{internal const uint SpreadShot=2870;}static class DNC{internal const uint Windmill=15993;}
    static class BLM{internal const uint Fire2=147;}static class SMN{internal const uint Outburst=16511;}static class RDM{internal const uint Scatter=7509;}static class PCT{internal const uint FireIIinRed=34656;}
}
