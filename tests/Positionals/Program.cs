using WrathCombo.Combos;
using WrathCombo.API;
using WrathCombo.API.Enum;
using WrathCombo.Services.IPC;
using static Fixture;

internal static class Program
{
    private static int checks;
    private static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new Exception(message);
    }
    private static uint[]? Wire() => UpcomingPositionalHintService.GetWireSnapshot();
    private static void Observe(uint action, bool area = false) => UpcomingPositionalHintService.ObserveSelection(1, area ? Preset.Area : Preset.Single, action);
    private static void Main()
    {
        foreach (var (job, rear, flank) in new (uint, uint[], uint[])[] {
            (2,[66],[56]), (4,[88],[]), (29,[2255],[]), (20,[66],[56,36947]), (22,[88,25772,3556],[3554]), (30,[2255],[3563]),
            (34,[7481],[7482]), (39,[24383,36971],[24382,36970]), (41,[34612,34613,34622],[34610,34611,34621]) })
        {
            foreach (var (actions, direction) in new[] { (rear,PositionalDirection.Rear), (flank,PositionalDirection.Flank) })
                foreach (uint action in actions)
                {
                    Reset(); Job = job; Observe(action);
                    var wire = Wire();
                    Check(wire is { Length: 7 } && PositionalHintSnapshot.TryFromWire(wire, out var hint) &&
                        hint.Direction == direction && hint.ActionId == action && hint.GcdsUntil == 1 && hint.TargetObjectId == 2,
                        "Resolved positional must retain the seven-field consumer contract, upgraded action and recipient.");
                    Check(UpcomingPositionalHintService.GetMovementPositional(2) == direction,
                        "Movement and overlay must share the same positional.");
                    Observe(24373);
                    Check(Wire() == null, "A non-positional GCD must clear the previous positional.");
                }
        }
        Reset(); Observe(24383); int events = Events;
        for (int i=0;i<20;i++) { Observe(24383); Wire(); UpcomingPositionalHintService.Tick(); }
        Check(Events == events, "Polling and identical selections must not emit redundant change events.");
        var first = Wire()!; Thread.Sleep(60); var second = Wire()!;
        Check(second[4] < first[4], "Reading the gate must not renew prediction lifetime.");
        Thread.Sleep(470);
        Check(Wire() == null, "A prediction expires when no resolver refresh occurs, even with polling.");
        Reset(); Observe(24383); Target = new Actor { GameObjectId = 3 };
        Check(Wire() == null, "A target change cannot relabel the old prediction.");
        Observe(24382); Check(Wire()?[3] == 3 && Wire()?[0] == 2, "The new target requires a newly resolved prediction.");
        Reset(); Observe(24383); Job = 34;
        Check(Wire() == null, "Job changes invalidate cached hints immediately.");
        Reset(); Job=2; Observe(66); Job=20; Check(Wire()==null,"Class-to-job changes invalidate hints even within the same rotation family.");
        Reset(); Observe(24383); SelfId = 7;
        Check(Wire() == null, "Character changes invalidate cached hints.");
        Reset(); Observe(24383); Dead = true;
        Check(Wire() == null, "Player death invalidates hints.");
        Reset(); Observe(24383); Pvp = true;
        Check(Wire() == null, "PvE positional hints must not leak into PvP.");
        Reset(); Observe(24383); Target!.IsDead = true;
        Check(Wire() == null, "Dead enemies cannot keep hints alive.");
        Reset(); Observe(24383); Target = null;
        Check(Wire() == null, "Target loss clears the hint rather than using a cached enemy.");
        Reset(); Observe(24383); NeedsPositionals = false;
        Check(Wire() == null, "Omnidirectional enemies do not need positional movement.");
        Reset(); Observe(24383); TrueNorth = true;
        Check(Wire() == null && UpcomingPositionalHintService.GetMovementPositional(2) == PositionalDirection.None,
            "True North clears both consumers.");
        Check(AccordDiagnostics.DiagnosticLog.Messages.Any(x=>x.Contains("true-north")), "Record why a positional is suppressed.");
        Reset(); Observe(24383); Angle = 2;
        Check(Wire()?[6] == 1, "Live facing updates satisfaction without changing action or target.");
        Reset(); Observe(24383); Observe(24384, area:true);
        Check(Wire()?[1] == 24383, "Refreshing the AoE icon cannot overwrite the manual ST hint.");
        Automatic = true; Observe(24384, area:true); Automatic = false; Observe(24383);
        Check(Wire() == null, "Automatic AoE supersedes the passive ST icon.");
        Reset(); Pressing = true; Observe(24384,area:true); Pressing=false; Observe(24383);
        Check(Wire() == null, "A manual AoE press is not overwritten by the idle ST button.");
        Pressing=true; Observe(24383); Pressing=false;
        Check(Wire()?[1] == 24383, "An explicit ST press immediately takes over again.");
        Reset(); Planned = 36970; Observe(10);
        Check(Wire()?[1] == 36970, "An oGCD uses its selected planned GCD, not the oGCD's own action ID.");
        Reset(); Planned=24383; Excluded.Add(24383); Observe(10);
        Check(Wire() == null, "Excluded planned actions cannot publish positionals.");
        Reset(); Planned=24383; Observe(1000015);
        Check(Wire() == null, "Wait/rejected action must not advertise an earlier plan.");
        Reset(); Observe(24383); BoundTarget=3; Observe(24382);
        Check(Wire() == null, "A resolved recipient different from the visible target cannot be retagged onto it.");
        Reset(); Observe(24383); UpcomingPositionalHintService.Report(PositionalDirection.Flank,24382,3);
        Check(Wire()?[1] == 24383, "An upstream speculative report cannot replace the actual selected GCD.");
        Reset(); Observe(24383); Observe(10);
        Check(Wire()?[1] == 24383, "A brief unplanned weave preserves the positional.");
        UpcomingPositionalHintService.ConfirmGcd(24383, 42);
        Check(Wire() == null && UpcomingPositionalHintService.GetMovementPositional(2) == PositionalDirection.None,
            "Confirmation consumes both the movement and display hint.");
        Observe(24383);
        Check(Wire() == null, "A stale immediate preview cannot restore a consumed action.");
        Observe(24382);
        UpcomingPositionalHintService.ConfirmGcd(24383,42);
        Check(Wire()?[1] == 24382, "A new follow-up survives duplicate confirmation.");
        UpcomingPositionalHintService.ConfirmGcd(24373,43);
        Check(Wire() == null, "A different GCD supersedes the plan.");
        Check(AccordDiagnostics.DiagnosticLog.Messages.Any(x=>x.Contains("consumed")) &&
            AccordDiagnostics.DiagnosticLog.Messages.Any(x=>x.Contains("superseded")), "Log both confirmation paths.");
        var window = new PositionalWindow();
        for (int t=0;t<3000;t+=100)
            Check(window.Select(t,1,39,2,24383,3000),"Keep the prediction within one turn.");
        Check(window.Remaining(2960)==40 && !window.Select(3000,1,39,2,24383,3000) &&
            !window.Select(3100,1,39,2,24383,3000),"Continuous icon refreshes cannot move the deadline.");
        window.Confirm(24373,19,3100);
        Check(window.Select(3110,1,39,2,24383,3000),"GCD progression permits a new plan.");
        Reset(); Observe(24383); Thread.Sleep(300); Observe(10); Thread.Sleep(230);
        Check(Wire() is null, "An unplanned weave cannot renew the stale positional.");
        Reset(); Observe(24383); Observe(10); TrueNorth=true;
        Check(Wire() is null, "Weave continuity respects True North.");
        var state=new PositionalSelection();
        Check(state.Observe(100,1,39,2,true,true,3000), "Track active AoE.");
        Check(!state.Observe(101,1,39,2,false,false,0), "Ignore a competing passive ST refresh.");
        Check(state.Observe(102,1,34,2,false,false,0), "Job change releases the previous mode reservation.");
        Check(!state.Fresh(602,1,34,2), "Freshness has a deterministic 500ms upper bound.");
        Check(PositionalSelection.Direction(22,36952)==PositionalDirection.None &&
            PositionalSelection.Direction(39,24395)==PositionalDirection.None, "Drakesbane and Enshroud attacks have no positionals.");
        Console.WriteLine($"Positionals: {checks} production feed and selection checks passed.");
    }
}

internal static class Fixture
{
    internal static uint Job=39, Planned;
    internal static ulong SelfId=1;
    internal static ulong? BoundTarget;
    internal static Actor? Target = new() { GameObjectId=2 };
    internal static bool Dead, Pvp, TrueNorth, Automatic, Pressing, NeedsPositionals=true;
    internal static byte Angle=1;
    internal static int Events;
    internal static HashSet<uint> Excluded=new();
    internal static void Reset()
    {
        UpcomingPositionalHintService.Reset(); Job=39; Planned=0; SelfId=1; Target=new(){GameObjectId=2}; BoundTarget=null;
        Dead=Pvp=TrueNorth=Automatic=Pressing=false; NeedsPositionals=true; Angle=1; Events=0; Excluded.Clear();
    }
}
internal sealed class Actor : Dalamud.Game.ClientState.Objects.Types.IBattleChara
{
    public ulong GameObjectId {get;set;}
    public bool IsDead {get;set;}
    public bool IsTargetable {get;set;}=true;
}
namespace Dalamud.Game.ClientState.Objects.Types { internal interface IBattleChara { ulong GameObjectId {get;} bool IsDead {get;} bool IsTargetable {get;} } }
namespace Dalamud.Plugin.Ipc { internal interface ICallGateProvider<T> {void SendMessage();} }
namespace ECommons.DalamudServices
{
    internal static class Svc {internal static Plugin PluginInterface=new();}
    internal sealed class Plugin {internal Dalamud.Plugin.Ipc.ICallGateProvider<T> GetIpcProvider<T>(string name)=>new Gate<T>();}
    internal sealed class Gate<T> : Dalamud.Plugin.Ipc.ICallGateProvider<T> { public void SendMessage()=>Events++; }
}
namespace ECommons.ExcelServices { internal enum Job { MNK=20, DRG=22, NIN=30, SAM=34, RPR=39, VPR=41 } }
namespace ECommons.GameHelpers { internal static class Player {internal static bool Available=>true;internal static bool IsDead=>Dead;internal static ECommons.ExcelServices.Job Job=>(ECommons.ExcelServices.Job)Fixture.Job;internal static Actor Object=>new(){GameObjectId=SelfId};} }
namespace WrathCombo.Extensions { internal static class Status {internal static bool HasStatus(this Actor a,uint status)=>TrueNorth;} }
namespace WrathCombo.Combos { internal enum Preset { Single, Area } }
namespace WrathCombo.Combos.PvE { internal static class All {internal const uint SingleTargetDPS=1000016;} }
namespace WrathCombo.Core {internal static class PresetStorage {internal static Dictionary<WrathCombo.Combos.Preset,Attributes> AllPresets=new(){[WrathCombo.Combos.Preset.Single]=new(false),[WrathCombo.Combos.Preset.Area]=new(true)};}internal record Attributes(bool AutoAction);}
namespace WrathCombo.Native {internal enum CustomActionType {SingleTargetDPS,AoEDPS}internal static class CustomActionHelper {internal static CustomActionType GetTypeByAttribute(bool area)=>area?CustomActionType.AoEDPS:CustomActionType.SingleTargetDPS;} }
namespace WrathCombo.CustomComboNS.Functions
{
    internal static class CustomComboFunctions
    {
        internal enum AttackAngle { Front, Flank, Rear, Unknown }
        internal static Actor? CurrentTarget=>Target;
        internal static float GCDTotal=>2.5f;
        internal static bool InPvP()=>Pvp;
        internal static bool TargetNeedsPositionals(Dalamud.Game.ClientState.Objects.Types.IBattleChara a)=>NeedsPositionals;
        internal static byte AngleToTarget(Dalamud.Game.ClientState.Objects.Types.IBattleChara a)=>Angle;
    }
}
namespace WrathCombo.Engine
{
    internal static class SelectionRuntime
    {
        internal static bool Automatic=>Fixture.Automatic;
        internal static bool HandlingPress=>Pressing;
        internal static Actor? EvaluationTarget=>Target;
        internal static uint PlannedGcd=>Planned;
        internal static Decision? Preview(uint input)=>BoundTarget is {} id?new(id):null;
        internal sealed record Decision(ulong Recipient) {internal ulong? EvaluatedEnemy=>null;internal uint PlannedGcd=>Planned;}
    }
    internal static class Options {internal static uint Job=>Fixture.Job switch {2=>20,4=>22,29=>30,var id=>id};}
    internal static class ActionRoutes {internal static bool Allowed(uint a)=>!Excluded.Contains(a);}
}
namespace WrathCombo.Data
{
    internal static class ActionWatching {internal static Rows ActionSheet=new();}
    internal sealed class Rows {internal bool TryGetValue(uint id,out Row row) {row=new(){ActionCategory=new(){RowId=id==10?4u:3u}};return id>0;}}
    internal sealed class Row {internal Category ActionCategory=new();}
    internal sealed class Category {internal uint RowId;}
}
internal static class RoleActions {internal static class Melee {internal static class Buffs {internal const uint TrueNorth=1250;}}}

namespace AccordDiagnostics
{
    internal static class DiagnosticLog
    {
        internal static List<string> Messages = new();
        internal static void Event(string name, Func<object?> data) => Messages.Add(name + data());
    }
}
