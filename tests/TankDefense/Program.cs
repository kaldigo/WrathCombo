global using Preset = WrathCombo.Combos.Preset;
using System.Numerics;
using WrathCombo.Engine;
using WrathCombo.Combos.PvE;
using static Fixture;

static class Tests
{
    static int checks;
    static void Check(bool value, string why) { checks++; if (!value) throw new Exception(why); }
    static uint Select() { Tick(); uint input = 1000016; return TankDefense.TrySelect(ref input) ? input : 0; }
    static void Main()
    {
        foreach (uint job in new uint[] {19,21,32,37})
        {
            Reset(job); Enemies(2); uint expected = job switch {19=>25746,21=>25751,32=>7393,_=>25758};
            Check(Select()==expected && Recipient==Self.GameObjectId, $"{job}: healthy two-attacker short defense targets self");
            // The selected boss targets another tank. It is not an attacker and must
            // not prevent defense against the two adds which actually target us.
            BossTargetsOther=true;
            ECommons.DalamudServices.Svc.Objects.Add(new(){GameObjectId=50, TargetObjectId=99, Position=new(1,0,0), IsEnemy=true});
            Check(Select()==expected, $"{job}: mixed boss/add defense");
            Preferences.TankShortDefenses=false;
            Check(Select()!=expected, $"{job}: short permission off");
            Protection=false; Support=false;
            Check(Select()==0, $"{job}: automation permissions off");
            Reset(job); Enemies(0); OtherTankAttackers=5;
            for(int i=0;i<5;i++) ECommons.DalamudServices.Svc.Objects.Add(new(){GameObjectId=(ulong)(60+i),TargetObjectId=99,Position=new(1,0,0),IsEnemy=true});
            Check(Select()==0, $"{job}: off-tank is not attacked");
            Reset(job); Enemies(1);
            Check(Select()==0, $"{job}: one healthy unmarked attacker is not lethal-hit prediction");
            Buster=true; Impact=1;
            Check(Select()==expected, $"{job}: attributed unmarked cast activates defense");
            Buster=false; GlobalBuster=true;
            Check(Select()==0, $"{job}: global buster without self recipient is not guessed");
            Reset(job); Enemies(2); Unavailable.Add(expected);
            Check(Select()!=expected, $"{job}: unavailable action not selected");
            Reset(job); Enemies(2); Excluded.Add(expected);
            Check(Select()!=expected, $"{job}: explicit action exclusion honored");
            Reset(job); Enemies(2); Fighting=false;
            Check(Select()==0, $"{job}: no out of combat defenses");
            Fighting=true; Pvp=true;
            Check(Select()==0, $"{job}: PvP retains separate behavior");
            Pvp=false; Managed=false;
            Check(!TankDefense.Managed && Select()==0, $"{job}: unmanaged Wrath does not use new policy");
        }
        Reset(37); Enemies(2); Recent.Add(25758); Statuses.Add(2683);
        Check(Select()==0, "Do not dump several defenses immediately after Corundum");
        Health=30;Support=false;
        Check(Select()==0, "Low health must not dump more defenses during the recent-use confirmation window");
        Reset(37); Enemies(2); Statuses.Add(1191);
        Check(Select()==0, "Existing major mitigation suppresses unnecessary overlap");
        Buster=true; Impact=1;
        Check(Select()==25758, "Imminent attributed buster can justify short mitigation over Rampart");
        Reset(37); Enemies(2); Preferences.TankShortDefenses=false; Unavailable.Add(16140);
        Check(Select()==36935, "Major mitigation remains available with short defenses off");
        Unavailable.Add(36935); Elapsed[36935]=10;
        Check(Select()==7535, "Reprisal fills the gap rather than immediately following Nebula with Rampart");
        Elapsed[36935]=31;
        Check(Select()==7531, "Rampart follows elapsed major cooldown after coverage ends");
        Reset(37); Enemies(2); Preferences.TankShortDefenses=false; Unavailable.Add(16140); Unlearned.Add(16148);
        Check(Select()==7531, "Synced tank uses Rampart before major cooldown unlock");
        Reset(19); Enemies(1); Oath=100;
        Check(Select()==25746, "Capped Oath is spent while attacked without a buster");
        Enemies(0);
        Check(Select()==0, "Capped Oath does not spend while off-tanking without pressure");
        Reset(21); Enemies(1); Health=65; Protection=false;
        Check(Select()==25751 && Recipient==Self.GameObjectId, "Bloodwhetting self-care works despite selected boss targeting another tank");
        Preferences.TankShortDefenses=false;
        Check(Select()==0, "Short-defense opt-out also excludes Bloodwhetting self-care");
        Health=50;
        Check(Select()==3552, "Equilibrium self-care does not need a defense event");
        Preferences.TankSelfRecovery=false;
        Check(Select()==0, "Self recovery opt-out honored");
        Preferences.TankSelfRecovery=true; Support=false;
        Check(Select()==0, "Auto support controls self recovery");
        Reset(37); Health=75; Protection=false;
        Check(Select()==16151 && Recipient==Self.GameObjectId, "Aurora is bound to self");
        Statuses.Add(1835);
        Check(Select()==0, "Existing Aurora HoT not overwritten");
        Reset(37); Enemies(2); Statuses.Add(1836);
        Check(Select()==0, "Respect deliberate Superbolide recovery window");
        Reset(37); Raidwide=true; Enemies(0);
        ECommons.DalamudServices.Svc.Objects.Add(new(){GameObjectId=90,TargetObjectId=99,Position=new(1,0,0),IsEnemy=true});
        Check(Select()==7535, "Group mitigation still works when another tank holds boss");
        Reset(37); Enemies(1);
        var caster=ECommons.DalamudServices.Svc.Objects[0];caster.IsCasting=true;caster.TotalCastTime=6;caster.CurrentCastTime=3;caster.CastTargetObjectId=1;caster.CastActionId=99999;
        Check(Select()==25758, "Unlisted targeted cast can trigger defense without VFX or BossMod forecast");
        caster.CastTargetObjectId=99;
        Check(Select()==0, "Unlisted cast on another player does not trigger self defense");
        caster.CastTargetObjectId=1;caster.IsCastInterruptible=true;
        Check(Select()==0, "Interruptible casts retain their interrupt path");
        Reset(19); Raidwide=true; Unavailable.Add(7535);
        Check(Select()==3540, "Paladin retains Divine Veil for group damage");
        Reset(21); Raidwide=true; Unavailable.Add(7535);
        Check(Select()==7388, "Warrior retains Shake It Off for group damage");
        Statuses.Add(2678);
        Check(Select()==0, "Shake It Off must not consume active Bloodwhetting");
        Reset(37); Enemies(2); Automatic=true; Tick();
        Check(TankDefense.TryAutomatic() && Recipient==Self.GameObjectId, "Automatic defense executes before an offensive target is required");
        uint repeated=1000016;
        Check(!TankDefense.TrySelect(ref repeated), "Automatic providers do not repeat the shared defense evaluation in the same frame");
        Reset(37); Enemies(2); Automatic=true; Accept=false; Tick();
        Check(!TankDefense.TryAutomatic(), "Rejected defense submission does not consume the entire automatic attempt");
        Reset(37); Enemies(1); Automatic=true;Weave=false;
        var urgentCaster=ECommons.DalamudServices.Svc.Objects[0];urgentCaster.IsCasting=true;urgentCaster.TotalCastTime=6;urgentCaster.CurrentCastTime=5;urgentCaster.CastTargetObjectId=1;
        Tick();
        Check(TankDefense.TryAutomatic(), "Imminent unlisted cast can use a legal emergency ability outside an ordinary weave");
        NativeReady=false;Tick();
        Check(!TankDefense.TryAutomatic(), "Emergency defense never bypasses a native execution lock");
        Reset(37);Enemies(2);Automatic=true;StExcluded.Add(25758);Tick();
        Check(TankDefense.TryAutomatic() && SelectedAction==16140, "Automatic defense honors an exclusion on the ST route");
        Reset(37);Enemies(2);Automatic=true;AoeExcluded.Add(25758);Tick();
        Check(TankDefense.TryAutomatic() && SelectedAction==16140, "Automatic defense honors an exclusion on the AoE route");
        Automatic=false;
        Check(Select()==25758, "Automatic merged exclusions do not leak into a later manual route");
        Reset(37);Enemies(2);Automatic=true;Weave=false;GcdRemaining=0;Tick();
        Check(TankDefense.TryAutomatic(), "Automatic tank can defend before its first GCD without acquiring a damage target");
        NativeReady=false;Tick();
        Check(!TankDefense.TryAutomatic(), "Idle GCD does not bypass a native action lock");
        Console.WriteLine($"Tank defense production policy: {checks} checks passed.");
    }
}

static class Fixture
{
    public static uint Job; public static bool Managed=true, Fighting=true, Pvp, Protection=true, Support=true, Buster, GlobalBuster, Raidwide, BossTargetsOther;
    public static int OtherTankAttackers; public static float? Impact; public static float Health=100; public static byte Oath;
    public static ulong Recipient; public static HashSet<uint> Unavailable=[], Unlearned=[], Excluded=[], Recent=[];
    public static bool ArmsEnabled,Automatic,Accept=true,Weave=true,NativeReady=true;
    public static uint SelectedAction;
    public static float GcdRemaining=2.5f;
    public static HashSet<uint> StExcluded=[],AoeExcluded=[];
    public static HashSet<ushort> Statuses=[]; public static Dictionary<uint,float> Elapsed=[];
    public static Prefs Preferences=new();
    public static Dalamud.Game.ClientState.Objects.Types.IBattleChara Self=new(){GameObjectId=1};
    public static void Tick()=>ECommons.DalamudServices.Svc.Framework.LastUpdateUTC=ECommons.DalamudServices.Svc.Framework.LastUpdateUTC.AddTicks(1);
    public static void Enemies(int count) {
        ECommons.DalamudServices.Svc.Objects.Clear();
        for(int i=0;i<count;i++)ECommons.DalamudServices.Svc.Objects.Add(new(){GameObjectId=(ulong)(10+i),TargetObjectId=1,Position=new(1,0,0),IsEnemy=true});
    }
    public static void Reset(uint job) {
        Job=job; Managed=Fighting=Protection=Support=true;Pvp=Buster=GlobalBuster=Raidwide=BossTargetsOther=false;
        OtherTankAttackers=0;Impact=null;Health=100;Oath=0;Recipient=0;ArmsEnabled=Automatic=false;Accept=Weave=NativeReady=true;GcdRemaining=2.5f;
        Unavailable.Clear();Unlearned.Clear();Excluded.Clear();Recent.Clear();Statuses.Clear();Elapsed.Clear();StExcluded.Clear();AoeExcluded.Clear();SelectedAction=0;Preferences=new();Enemies(0);Tick();
    }
    public static uint Adjust(uint a)=>a switch {3542=>25746,3551=>25751,16161=>25758,17=>36920,44=>36923,3636=>36927,16148=>36935,_=>a};
}
class Prefs {public bool? TankShortDefenses=true,TankSelfRecovery=true;}
namespace Dalamud.Game.ClientState.Objects.Types { class IBattleChara {public bool IsDead,IsTargetable=true,IsEnemy,IsCasting,IsCastInterruptible;public ulong GameObjectId,TargetObjectId,CastTargetObjectId;public uint CastActionId;public float TotalCastTime,CurrentCastTime;public Vector3 Position;public float HitboxRadius;} }
namespace Dalamud.Game.ClientState.JobGauge.Types { class PLDGauge { public byte OathGauge=>Fixture.Oath;} }
namespace ECommons.DalamudServices {static class Svc {public static List<Dalamud.Game.ClientState.Objects.Types.IBattleChara> Objects=[];public static Fwk Framework=new();public static Client ClientState=new();} class Fwk{public DateTime LastUpdateUTC=DateTime.UtcNow;}class Client{public uint TerritoryType=1;} }
namespace ECommons.GameHelpers {static class Player {public static Dalamud.Game.ClientState.Objects.Types.IBattleChara Object=>Fixture.Self;public static bool Available=true,IsDead;} }
namespace ECommons.GameFunctions {static class Extensions {public static bool IsHostile(this Dalamud.Game.ClientState.Objects.Types.IBattleChara a)=>a.IsEnemy;} }
namespace WrathCombo.Extensions {static class Extensions {public static bool HasStatus(this Dalamud.Game.ClientState.Objects.Types.IBattleChara a,ushort s,bool any=false)=>a.GameObjectId==1 && Fixture.Statuses.Contains(s);public static bool CanApplyStatus(this Dalamud.Game.ClientState.Objects.Types.IBattleChara a,ushort s)=>true;} }
namespace WrathCombo.Core {static class Targeting {public static uint Retarget(this uint a,uint input,Dalamud.Game.ClientState.Objects.Types.IBattleChara recipient){Fixture.Recipient=recipient.GameObjectId;return a;}} }
namespace WrathCombo.CustomComboNS.Functions {static class CustomComboFunctions {
    public static bool InPvP()=>Fixture.Pvp; public static bool InCombat()=>Fixture.Fighting; public static bool CanWeave()=>Fixture.Weave;
    public static float PlayerHealthPercentageHp()=>Fixture.Health;public static bool GroupDamageIncoming()=>Fixture.Raidwide;
    public static bool ActionLearned(uint a)=>!Fixture.Unlearned.Contains(a);
    public static uint OriginalHook(uint a)=>Fixture.Adjust(a);
    public static bool ActionReadyForTarget(uint a,ulong target,bool recast,bool cast)=>!Fixture.Unavailable.Contains(a);
    public static bool JustUsed(uint a,float age)=>Fixture.Recent.Contains(a);
    public static bool IsEnabled(Preset p)=>Fixture.ArmsEnabled;
    public static T GetJobGauge<T>()where T:new()=>new();
    public static Cooldown GetCooldown(uint a)=>new(){CooldownElapsed=Fixture.Elapsed.GetValueOrDefault(a)};
}class Cooldown {public float CooldownElapsed;} }
namespace WrathCombo.Engine {
    // The shared tank suite isolates job-specific forecasting; the separate GNB
    // replay executes the production Gunbreaker policy and recipient routing.
    static class GunbreakerSurvival {
        public static float SelfHealth=>Fixture.Health;
        public static bool Emergency=>false;
        public static bool ShortNeeded(WrathCombo.Engine.Selection.TankPressure p)=>WrathCombo.Engine.Selection.TankDefensePlan.Short(p);
        public static bool TrySelect(WrathCombo.Engine.Selection.TankPressure p,bool protection,bool recovery,bool shorts,out uint action,out ulong recipient,out string reason){action=0;recipient=1;reason="";return false;}
        public static bool ExecutePotion(WrathCombo.Engine.Selection.SelectionDecision d)=>false;
        public static bool WaitingForRecovery(WrathCombo.Engine.Selection.SelectionDecision d)=>false;
    }
    static class RotationBehaviour {public static bool Managed=>Fixture.Managed;public static bool? Protection=>Fixture.Protection;public static bool? Support=>Fixture.Support;public static Prefs Preferences=>Fixture.Preferences;}
    static class Options {public static uint Job=>Fixture.Job;}
    static class EncounterDamage {public static bool EmergencyAbilityWindow=>Fixture.Health<=25 || Fixture.Buster&&Fixture.Impact<=1.5f;public static (ulong Recipient,float? Seconds)Tankbuster(ulong id)=>(Fixture.Buster?id:Fixture.GlobalBuster?99ul:0ul,Fixture.Impact);}
    static class ExperimentalSelection {public static bool Forecasts=true;}
    static class BossForecastProvider {public static float? Raidwide=>null;}
    static class ActionRoutes {public static bool Allowed(uint a)=>WrathFork.Contract.ActionRouteContext.Allowed(a)&&!Fixture.Excluded.Contains(a);public static WrathFork.Contract.ActionRoutePolicy For(uint input)=>new(){Excluded=input==1000000?Fixture.StExcluded:Fixture.AoeExcluded};}
    static class NativeExecution {public static ReadyState Capture()=>new();}class ReadyState {public float GcdRemaining=>Fixture.GcdRemaining;public bool CanSubmit(bool gcd,float cast)=>Fixture.NativeReady;}
    static class SelectionRuntime {public static long Generation=>1;public static bool Automatic=>Fixture.Automatic;public static bool ExecuteAutomatic(WrathCombo.Engine.Selection.SelectionDecision decision)=>Fixture.Accept;public static uint Publish(uint input,WrathCombo.Engine.Selection.SelectionDecision decision){Fixture.SelectedAction=decision.Action;Fixture.Recipient=decision.Recipient;return decision.Action;}}
}
namespace WrathCombo.Engine.Selection {record SelectionDecision(uint Action,uint PlannedGcd,ulong Recipient,uint Preparation,string Reason,long ObservedAt,long Generation);}
namespace AccordDiagnostics {static class DiagnosticLog {public static void Event(string kind,Func<object> data) {}} }
namespace WrathCombo.Combos {enum Preset {PLD_Mitigation_NonBoss_ArmsLength,WAR_Mitigation_NonBoss_ArmsLength,DRK_Mitigation_NonBoss_ArmsLength,GNB_Mit_Advanced_NonBoss_ArmsLength}}
namespace WrathCombo.Combos.PvE {
    static class All {public const uint SingleTargetDPS=1000000,AoEDPS=1000001,Items=2000000;}
    static class RoleActions {public static class Physical {public const uint ArmsLength=7548;public static class Buffs {public const ushort ArmsLength=1209;}}public static class Tank {public const uint Rampart=7531,Reprisal=7535;public static class Debuffs {public const ushort Reprisal=1193;}}}
    static class PLD {public const uint Sheltron=3542,Sentinel=17,Bulwark=22,DivineVeil=3540;public static class Buffs {public const ushort HallowedGround=82,Bulwark=77,Sheltron=1856,HolySheltron=2674,Sentinel=74,Guardian=3829;}}
    static class WAR {public const uint RawIntuition=3551,Vengeance=44,Equilibrium=3552,ThrillOfBattle=40,ShakeItOff=7388;public static class Buffs {public const ushort Holmgang=409,ThrillOfBattle=87,RawIntuition=735,BloodwhettingDefenseLong=2678,Vengeance=89,Damnation=3832,ShakeItOff=1457;}}
    static class DRK {public const uint BlackestNight=7393,Oblation=25754,ShadowWall=3636,DarkMissionary=16471,DarkMind=3634;public static class Buffs {public const ushort Oblation=2682,BlackestNightShield=1178,ShadowWall=747,ShadowedVigil=3835,DarkMind=746;}}
    static class GNB {public const uint Aurora=16151,HeartOfStone=16161,Nebula=16148,Camouflage=16140,HeartOfLight=16160;public static class Buffs {public const ushort Aurora=1835,Superbolide=1836,Camouflage=1832,HeartOfStone=1840,HeartOfCorundum=2683,Nebula=1834,GreatNebula=3838,HeartOfLight=1839;}}
}
