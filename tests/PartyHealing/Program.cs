using System.Numerics;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using static Fixture;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string message) { checks++; if (!value) throw new Exception(message); }
    private static void Main()
    {
        foreach(uint job in new uint[]{6,24,28,33,40})
        {
            Reset(job);
            // Synthetic reproduction of a raid-wide seven-player injury.
            PartyHealth(67,55,60,66,61,72,70);
            Check(HealerPartyNeeds.Current.PreferArea && HealerPartyNeeds.Current.Injured==7,
                "Seven injured nearby allies require group recovery on every healer job.");
            Check(HealerPartyNeeds.UseArea(false,true), "An ST damage input must allow the group heal.");
            Check(HealerPartyNeeds.Current.Health is >64 and <65, "Use nearby party health for recovery thresholds.");
            Automatic=true;
            Check(HealerPartyNeeds.UseArea(false,false), "Automatic ST healing providers choose AoE for group needs.");
            Automatic=false;
            Check(!HealerPartyNeeds.UseArea(false,false), "An explicit manual ST healing button retains its intent.");
            int reads=HealthReads;
            for(int i=0;i<100;i++) _=HealerPartyNeeds.Current;
            Check(HealthReads==reads, "Repeated selectors reuse the party snapshot within the frame.");
            PartyHealth(100,100,100,100,100,100,100,100);
            Check(!HealerPartyNeeds.UseArea(true,true), "Many enemies cannot cause group recovery for a healthy party.");
            Check(HealerPartyNeeds.UseArea(true,false), "Manual AoE healing intent remains available when healthy.");
            Automatic=true;
            Check(!HealerPartyNeeds.UseArea(true,false), "An automatic AoE provider chooses ST if only ST is needed.");
            PartyHealth(30,100,100,100,100,100,100,100);
            Check(!HealerPartyNeeds.Current.PreferArea, "One critical ally is a single-target save.");
            PartyHealth(100,60,60,60,100,100,100,100);
            Members[1].Actor.Position=Members[2].Actor.Position=Members[3].Actor.Position=new(100,0,0); Frame();
            Check(!HealerPartyNeeds.Current.PreferArea, "Out-of-range allies cannot trigger a useless group heal.");
            Members[1].Actor.Position=Members[2].Actor.Position=Members[3].Actor.Position=new(5,0,0);
            Members[1].Actor.IsDead=true;Members[2].Actor.IsTargetable=false;Members[3].Actor.Blocked=true;Frame();
            Check(!HealerPartyNeeds.Current.PreferArea, "Dead, untargetable and unhealable allies are excluded.");
            PartyHealth(60,60,100,100);
            Check(HealerPartyNeeds.Current.PreferArea, "Two injured allies in a light party justify group recovery.");
            PartyHealth(100,70,70,70,100,100,100,100);
            foreach(var m in Members) if(m.Actor.HP<90)m.Actor.Pending=100;
            Frame();
            Check(!HealerPartyNeeds.Current.PreferArea, "Known pending heals prevent duplicate group recovery.");
            PartyHealth(100,100,100,100);
            Members.Add(new(){Actor=new(){ID=90,HP=20},IsOutOfPartyNPC=true});Frame();
            Check(!HealerPartyNeeds.Current.PreferArea, "Out-of-party NPCs do not distort ordinary party triage.");
            Members[^1].HealingGuest=true;Frame();
            Check(HealerPartyNeeds.Current.Injured>=1, "Healable quest and focus guests count toward recovery.");
            PartyHealth(60,60,60,100); Members[1].Npc=true;Frame();
            Check(HealerPartyNeeds.Current.Injured==3, "Actual Duty Support party members are retained.");
        }
        Reset(24);
        Check(HealerSelection.SupportAsylumForTest, "Auto support enables safe Asylum without requiring preset membership.");
        Support=false;Check(!HealerSelection.SupportAsylumForTest,"Auto support off preserves manual Asylum.");
        Support=true;Ground=false;Check(!HealerSelection.SupportAsylumForTest,"No automatic ground cast without ground-placement permission.");
        Ground=true;Allowed=false;Check(!HealerSelection.SupportAsylumForTest,"Explicit action exclusion wins over Auto support.");
        Allowed=true;Learned=false;Check(!HealerSelection.SupportAsylumForTest,"Level sync below Asylum unlock is respected.");
        Learned=true;Standing=1;Check(!HealerSelection.SupportAsylumForTest,"Avoid placing a field during a moving pull.");
        Standing=5;Weave=false;Check(!HealerSelection.SupportAsylumForTest,"Automatic field placement respects weaving.");
        Reset(28);Check(!HealerSelection.SupportAsylumForTest,"Asylum is White Mage-specific.");
        var plan=PartyRecovery.Evaluate(Vector3.Zero,20,[new(Vector3.Zero,0,float.NaN,true),new(Vector3.Zero,0,0,true)]);
        Check(plan.Nearby==0 && plan.Health==100 && !plan.PreferArea,"Invalid/empty snapshots cannot request healing.");
        Reset(40); PartyHealth(65,60,70,68); Available.Add(WrathCombo.Combos.PvE.SGE.Physis);
        Check(WrathCombo.Combos.PvE.SGE.TestSimple(true,false,out var spell) && spell==WrathCombo.Combos.PvE.SGE.Physis,
            "Simple Sage can use a party healing ability when healing GCDs are disabled.");
        Available.Clear();
        Check(!WrathCombo.Combos.PvE.SGE.TestSimple(true,false,out _), "Simple Sage cannot fall through to a forbidden healing GCD.");
        Protection=false; Available.Add(WrathCombo.Combos.PvE.SGE.Prognosis);
        Check(WrathCombo.Combos.PvE.SGE.TestSimple(true,true,out spell) && spell==WrathCombo.Combos.PvE.SGE.Prognosis,
            "Simple Sage group recovery uses Prognosis when shield preparation is unavailable.");
        Reset(40); PartyHealth(100,40,100,100); Available.Add(WrathCombo.Combos.PvE.SGE.Druochole);
        Check(WrathCombo.Combos.PvE.SGE.TestSimple(false,false,out spell) && spell==WrathCombo.Combos.PvE.SGE.Druochole && LastRecipient==2,
            "Simple Sage targets the actual injured ally for an instant ST heal.");
        Reset(40); PartyHealth(100,100,100,100);Available.Add(WrathCombo.Combos.PvE.SGE.Physis);
        Check(!WrathCombo.Combos.PvE.SGE.TestSimple(true,true,out _), "Simple Sage does not spend recovery on a healthy party.");
        Console.WriteLine($"Party healing: {checks} production party-needs and Asylum checks passed.");
    }
}
internal static class Fixture
{
    internal static uint Job;
    internal static bool Automatic,Ground,Support,Allowed,Learned,Weave,Protection;
    internal static HashSet<uint> Available=new();internal static ulong LastRecipient;
    internal static float Standing;
    internal static int HealthReads;
    internal static DateTime Now=DateTime.UtcNow;
    internal static List<Member> Members=new();
    internal static Actor Self=new(){ID=1};
    internal static void Frame()=>Now=Now.AddMilliseconds(16);
    internal static void Reset(uint job){Job=job;Automatic=false;Ground=Support=Allowed=Learned=Weave=Protection=true;Available.Clear();LastRecipient=0;Standing=5;HealthReads=0;PartyHealth(100);}
    internal static void PartyHealth(params float[] health)
    {
        Self=new(){ID=1,HP=health[0]};Members=health.Select((h,i)=>new Member{Actor=i==0?Self:new(){ID=(ulong)i+1,HP=h,Position=new(5,0,0)}}).ToList();Frame();
    }
}
internal sealed class Member {internal Actor Actor=new();internal Actor BattleChara=>Actor;internal bool IsOutOfPartyNPC,Npc,HealingGuest;}
internal sealed class Actor : Dalamud.Game.ClientState.Objects.Types.IBattleChara
{
    internal ulong ID;
    internal float HP=100,Pending=-1;
    internal bool Blocked;
    public ulong GameObjectId=>ID;
    public Vector3 Position{get;set;}
    public float HitboxRadius=>.5f;
    public ECommons.GameFunctions.CombatRole Role=>ECommons.GameFunctions.CombatRole.DPS;
    public bool IsDead{get;set;}
    public bool IsTargetable{get;set;}=true;
}
namespace Dalamud.Game.ClientState.Objects.Types {internal interface IBattleChara {ulong GameObjectId{get;}Vector3 Position{get;}float HitboxRadius{get;}bool IsDead{get;}bool IsTargetable{get;}ECommons.GameFunctions.CombatRole Role{get;}}}
namespace ECommons.GameFunctions {internal enum CombatRole {Tank,DPS,Healer}}
namespace ECommons.GameHelpers {internal static class Player{internal static bool Available=>true;internal static Actor Object=>Self;internal static uint Job=>Fixture.Job;}}
namespace ECommons.DalamudServices {internal static class Svc {internal static Framework Framework=new();internal static Objects Objects=new();}internal sealed class Objects{internal Actor? SearchById(ulong id)=>Members.Select(m=>m.Actor).FirstOrDefault(a=>a.ID==id);}internal sealed class Framework{internal DateTime LastUpdateUTC=>Now;}}
namespace WrathCombo.Combos.PvE {internal static class WHM{internal const uint AfflatusRapture=16534,Medica1=124,Asylum=3569;}internal static class SCH{internal const uint Succor=186;}internal static class AST{internal const uint Helios=3600;}internal partial class SGE{
 internal const uint Prognosis=24286,Diagnosis=24284,Physis=24288,Kerachole=24298,Holos=24310,Ixochole=24299,Philosophia=37035,Panhaima=24311,Pepsis=24301,Pneuma=24318,Taurochole=24303,Druochole=24296;
 internal static class Buffs{internal const uint EukrasianDiagnosis=2607;}
 internal static bool HasAddersgall=>true;
 internal static bool UsePhysis()=>Ready(Physis);internal static bool UseKerachole(bool b)=>Ready(Kerachole);internal static bool UseHolos()=>Ready(Holos);internal static bool UseIxochole()=>Ready(Ixochole);internal static bool UsePhilosophia()=>Ready(Philosophia);internal static bool UsePanhaima()=>Ready(Panhaima);internal static bool UseAoEPepsis()=>Ready(Pepsis);
 private static bool Ready(uint a)=>Available.Contains(a)&&WrathCombo.Engine.ActionRoutes.Allowed(a);
 private static bool SelectPrognosis(ref uint input,float? deadline=null,long preventionEvent=0,bool simpleMode=false)=>false;
 private static bool SelectDiagnosis(ref uint input,bool simpleMode)=>false;
 private static bool SelectPneuma(ref uint input)=>false;
 private static bool TryHealingRecipient(uint spell,ulong intended,out ulong actual){actual=intended;return true;}
 internal static bool TestSimple(bool area,bool gcds,out uint action)=>TrySimplePartyRecovery(1,area,gcds,out action);
}}
namespace WrathCombo.Extensions {internal static class Status{internal static bool HasStatus(this Actor a,uint s)=>false;}}
namespace WrathCombo.Data
{
    internal static class ActionWatching{internal static Rows ActionSheet=new();}
    internal sealed class Rows{internal bool TryGetValue(uint spell,out Row row){row=new();return true;}}
    internal sealed class Row{internal byte EffectRange=>20;}
    internal static class StatusCache{internal static int[] DoNotHealStatuses=[];internal static bool HasStatusInCacheList(int[] statuses,Dalamud.Game.ClientState.Objects.Types.IBattleChara a)=>((Actor)a).Blocked;}
}
namespace WrathCombo.CustomComboNS.Functions
{
    internal static class CustomComboFunctions
    {
        internal static List<Member> GetPartyMembers()=>Members;
        internal static List<Member> GetHealingMembers()=>Members;
        internal static float GetTargetHPPercent(Dalamud.Game.ClientState.Objects.Types.IBattleChara actor,bool forceUsePending=false){HealthReads++;var a=(Actor)actor;return forceUsePending&&a.Pending>=0?a.Pending:a.HP;}
        internal static uint OriginalHook(uint a)=>a;
        internal static bool ActionLearned(uint a)=>Learned;
        internal static bool ActionReady(uint a)=>Available.Contains(a);
        internal static bool ActionReadyForTarget(uint a,ulong target)=>Available.Contains(a);
        internal static bool HasBattleTarget()=>false;
        internal static bool InActionRange(uint a)=>false;
        internal static TimeSpan TimeStoodStill=>TimeSpan.FromSeconds(Standing);
        internal static bool CanWeave()=>Weave;
        internal static bool InCombat()=>true;
    }
}
namespace WrathCombo.Engine
{
    internal static class SelectionRuntime{internal static bool Automatic=>Fixture.Automatic;
 internal static long Generation=>1;
 internal static TargetDecision SelectAlly(uint a)=>new(Members.Where(m=>!m.Actor.IsDead).MinBy(m=>m.Actor.HP)?.Actor.ID);
 internal static uint Publish(uint i,Decision d){LastRecipient=d.Recipient;return d.Action;}
 internal record TargetDecision(ulong? Recipient);
}
    internal static class Options{internal static uint Job=>Fixture.Job==6?24:Fixture.Job;}
    internal static class RotationBehaviour{internal static bool? Support=>Fixture.Support;internal static bool? Protection=>Fixture.Protection;}
    internal static class ExperimentalSelection{internal static bool GroundTargets=>Ground;}
    internal static class ActionRoutes{internal static bool Allowed(uint a)=>Fixture.Allowed;}
    internal static partial class HealerSelection{private static uint Job=>Options.Job;internal static bool SupportAsylumForTest=>SupportAsylumAllowed;}
}
namespace WrathCombo.Engine.Selection {internal record Decision(uint Action,uint PlannedGcd,ulong Recipient,uint Preparation,string Reason,long ObservedAt,long Generation);}
namespace AccordDiagnostics{internal static class DiagnosticLog{internal static void Event(string k,Func<object> d){}}}
