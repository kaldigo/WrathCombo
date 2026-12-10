using WrathCombo.Combos;
using WrathCombo.Combos.PvE;
using WrathCombo.Engine;
using WrathCombo.Engine.Selection;
using WrathFork.Contract;
using static Fixture;

internal static class Program
{
    private static int checks;
    private static void Check(bool condition, string reason)
    {
        checks++;
        if (!condition) throw new Exception(reason);
    }

    private static void Main()
    {
        foreach (var (input, preset) in new[] {
            (RDM.Jolt, Preset.RDM_ST_DPS), (RDM.Scatter, Preset.RDM_AoE_DPS),
            (All.SingleTargetDPS, Preset.RDM_ST_SimpleMode), (All.AoEDPS, Preset.RDM_AoE_SimpleMode) })
        {
            Reset();
            Check(RDM.TrySupportRaise(input, preset, out var action) && action == RDM.Verraise,
                "Logged case: manual rotation press reserves the instant cast for the fallen healer.");
            Check(Decision?.Recipient == 2 && Decision.PlannedGcd == RDM.Verraise,
                "Selected enemy cannot redirect the emergency raise.");
            Reset(); Dualcast = false; SwiftcastAvailable = true;
            Check(RDM.TrySupportRaise(input, preset, out action) && action == Role.Swiftcast && Decision?.Recipient == 2,
                "Swiftcast preparation preserves the healer recipient.");
            var raisePreview = Decision;
            Check(RDM.BindSwiftcast(input, action, preset) == Role.Swiftcast && Decision == raisePreview,
                "Offensive Swiftcast binding cannot overwrite a raise preview with an enemy spell.");
            Commitment = Decision; Swiftcast = true; SwiftcastAvailable = false;
            Check(RDM.TrySupportRaise(input, preset, out action) && action == RDM.Verraise && Decision?.Recipient == 2,
                "The next press completes the prepared raise.");
            Reset(); Support = false;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Support off cannot initiate an emergency raise.");
            Reset(); IncludeRaise = false;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Resurrection inclusion off preserves the damage button.");
            Reset(); Party[0].Actor.Dead = false;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Living healer never causes routine party healing.");
            Reset(); Party[0].Role = ECommons.GameFunctions.CombatRole.DPS;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Other fallen damage jobs require an explicit raise request.");
            Reset(); Party[0].Actor.Incoming = true;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Another visible incoming raise prevents duplicate preparation.");
            Reset(); Party[0].Actor.InRange = false;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Out of range healer cannot block damage.");
            Reset(); Mp = 2000;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Insufficient MP cannot trap the damage button.");
            Reset(); Learned = false;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Level synced below Verraise retains damage.");
            Reset(); Excluded.Add(RDM.Verraise);
            Check(!RDM.TrySupportRaise(input, preset, out _), "A manual-only Verraise exclusion is respected.");
            Reset(); Dualcast = false; SwiftcastAvailable = true; Excluded.Add(Role.Swiftcast);
            Check(!RDM.TrySupportRaise(input, preset, out _), "Excluded preparation is not forced.");
            Reset(); Dualcast = false; CurePreparation = true;
            Check(RDM.TrySupportRaise(input, preset, out action) && action == RDM.Vercure,
                "An enabled stationary Vercure can prepare emergency Dualcast.");
            Reset(); Dualcast = false; CurePreparation = true; Moving = true;
            Check(!RDM.TrySupportRaise(input, preset, out _), "Moving without an instant raise retains damage.");
            Reset(); Commitment = new(Role.Swiftcast, RDM.Verraise, 2, Role.Swiftcast, "manual", 0, 1); Support = false;
            Check(RDM.TrySupportRaise(input, preset, out action) && action == RDM.Verraise,
                "A manual raise commitment can finish with automatic support off.");
            Party[0].Actor.Incoming = true;
            Check(!RDM.TrySupportRaise(input, preset, out action) && Commitment == null,
                "A newly incoming raise releases the commitment without blocking damage.");
        }
        Reset(); RedirectExplicit = true;
        Check(!RDM.TrySupportRaise(All.SingleTargetDPS, Preset.RDM_ST_DPS, out _),
            "An unavailable explicit healer cannot fall back to a different dead party member.");
        Reset(); Support = false; IncludeRaise = false;
        Check(RDM.ManualRaise(7561) == RDM.Verraise && Decision?.Recipient == 3,
            "Dedicated manual raise stays independent and honors the selected dead ally.");
        Reset(); Support = false; Dualcast = false; SwiftcastAvailable = true;
        Check(RDM.ManualRaise(7561) == Role.Swiftcast && Decision?.Recipient == 3,
            "Manual Swiftcast reserves the explicitly selected patient.");
        Reset(); Commitment = new(Role.Swiftcast, 25855, 9, Role.Swiftcast, "damage", 0, 1); Mp = 1000;
        Check(!RDM.TrySupportRaise(All.SingleTargetDPS, Preset.RDM_ST_DPS, out _) && Commitment?.PlannedGcd == 25855,
            "An impossible raise leaves existing offensive preparation intact.");
        Reset();
        Check(RDM.TryAutomaticHealerRaise() && Executed?.Recipient == 2, "Full auto uses the same healer rescue decision.");
        Reset(); Direct = true;
        Check(!RDM.TryAutomaticHealerRaise(), "Direct-only rotation routes cannot initiate emergency support.");
        Reset(); Excluded.Add(RDM.Verraise);
        Check(!RDM.TryAutomaticHealerRaise(), "Automatic rescue honors route exclusions.");
        Console.WriteLine($"Red Mage emergency raise: {checks} production selection checks passed.");
    }
}

internal static class Fixture
{
    internal static bool Active, Support, IncludeRaise, Dualcast, Swiftcast, SwiftcastAvailable, Moving, Learned,
        CurePreparation, HardCast, Ready, Direct, RedirectExplicit;
    internal static uint Mp;
    internal static HashSet<uint> Excluded = new();
    internal static List<Member> Party = new();
    internal static SelectionDecision? Decision, Commitment, Executed;
    internal static void Reset()
    {
        Active = Support = IncludeRaise = Dualcast = Learned = Ready = true;
        Swiftcast = SwiftcastAvailable = Moving = CurePreparation = HardCast = Direct = RedirectExplicit = false;
        Mp = 8000; Excluded.Clear(); Decision = Commitment = Executed = null;
        Party = [new() { Actor = new() { GameObjectId = 2 }, Role = ECommons.GameFunctions.CombatRole.Healer }];
    }
}
internal sealed class Actor
{
    internal ulong GameObjectId = 3;
    internal bool Dead = true, IsTargetable = true, InRange = true, Incoming;
    internal uint CurrentMp => Mp;
}
internal sealed class Member
{
    internal Actor Actor = new();
    internal Actor BattleChara => Actor;
    internal ECommons.GameFunctions.CombatRole Role;
}
namespace ECommons.GameFunctions { internal enum CombatRole { DPS, Healer } }
namespace ECommons.GameHelpers { internal static class Player { internal static bool Available => true; internal static bool IsDead => false; internal static Actor Object = new() { GameObjectId = 1 }; } }
namespace ECommons.DalamudServices { internal static class Svc { internal static Objects Objects = new(); } internal sealed class Objects { internal Actor? SearchById(ulong id) => Party.Select(p => p.Actor).FirstOrDefault(a => a.GameObjectId == id) ?? (id == 3 ? new Actor() : null); } }
namespace FFXIVClientStructs.FFXIV.Client.Game { internal enum ActionType { Action } internal static class ActionManager { internal static int GetActionCost(ActionType t, uint a, int b, int c, int d, int e) => a == RDM.Verraise ? 2400 : 500; } }
namespace WrathCombo.Extensions { internal static class Members { internal static ECommons.GameFunctions.CombatRole GetRole(this Member m) => m.Role; } }
namespace WrathCombo.Combos { internal enum Preset { RDM_ST_DPS, RDM_ST_SimpleMode, RDM_AoE_DPS, RDM_AoE_SimpleMode, RDM_Raise_Vercure } }
namespace WrathCombo.Combos.PvE
{
    internal static class All { internal const uint Cease = 1000015, SingleTargetDPS = 1000016, AoEDPS = 1000017; }
    internal static class Role { internal const uint Swiftcast = 7561; internal static bool CanSwiftcast() => SwiftcastAvailable; }
    internal partial class RDM
    {
        internal static uint OriginalHook(uint a) => a;
        internal static uint UseInstantCastST(uint a) => a;
        internal const uint Verthunder = 7505;
        internal const uint Jolt = 7503, Jolt2 = 7524, Jolt3 = 37004, Scatter = 7509, Impact = 16526, Verraise = 7523, Vercure = 7514;
        internal static bool HasDualcast => Dualcast;
        internal static bool HasSwiftcast => Swiftcast;
        internal static ActionRoutePolicy AutomaticSupportPolicy() => new() { Direct = Fixture.Direct, Excluded = new(Excluded) };
        internal static uint ManualRaise(uint input) => TestingRaise(input);
    }
}
namespace WrathCombo.Native
{
    internal enum CustomActionType { SingleTargetDPS, AoEDPS }
    internal static class CustomActionHelper { internal static bool OneButtonRotationChecker(uint input, CustomActionType t, params uint[] actions) => actions.Contains(input) || input == (t == CustomActionType.SingleTargetDPS ? All.SingleTargetDPS : All.AoEDPS); }
}
namespace WrathCombo.CustomComboNS.Functions
{
    internal static class CustomComboFunctions
    {
        internal static Actor CurrentTarget => new() { GameObjectId = 9 };
        internal static Actor LocalPlayer => ECommons.GameHelpers.Player.Object;
        internal static IEnumerable<Member> GetPartyMembers() => Party;
        internal static bool ActionLearned(uint a) => Learned;
        internal static bool ActionReadyForTarget(uint a, ulong id) => Ready;
        internal static bool InActionRange(uint a, Actor target) => target.InRange;
        internal static bool IsEnabled(Preset p) => CurePreparation;
        internal static bool IsMoving() => Moving;
    }
}
namespace WrathCombo.Engine.Selection { internal sealed record SelectionDecision(uint Action, uint PlannedGcd, ulong Recipient, uint Preparation, string Reason, long ObservedAt, long Generation); }
namespace WrathCombo.Engine
{
    internal static class ExperimentalSelection { internal static bool ActiveRedMage => Active; internal static bool IncludeRaise => Fixture.IncludeRaise; internal static bool HardCastRaise => HardCast; }
    internal static class RotationBehaviour { internal static bool? Support => Fixture.Support; }
    internal static class ActionRoutes { internal static bool Allowed(uint a) => !Excluded.Contains(a); }
    internal static class IncomingRaise { internal static bool IsRaise(uint a) => a == RDM.Verraise; internal static bool Available(Actor a) => a.Dead && a.IsTargetable && !a.Incoming; }
    internal static class PreparedCast { internal static bool Owns(SelectionDecision d) => d.PlannedGcd != RDM.Verraise; internal static uint Prepare(uint input, uint next, ulong recipient) { Decision = new(Role.Swiftcast, next, recipient, Role.Swiftcast, "damage", 0, 1); return Role.Swiftcast; } }
    internal static class SelectionRuntime
    {
        internal static bool Automatic => true;
        internal static bool ScriptedOpener => false;
        internal static long Generation => 1;
        internal static SelectionDecision? Commitment => Fixture.Commitment;
        internal static bool TargetLifeAllowed(uint a, Actor target) => IncomingRaise.Available(target);
        internal static void CancelCommitment(string reason) => Fixture.Commitment = null;
        internal static uint Publish(uint input, SelectionDecision d) { Decision = d; return d.Action; }
        internal static SelectionDecision? Preview(uint input) => Decision;
        internal static bool ExecuteAutomatic(SelectionDecision d) { Executed = d; return true; }
        internal static Target SelectAlly(uint action, ulong? explicitRecipient = null)
        {
            var actor = ECommons.DalamudServices.Svc.Objects.SearchById(RedirectExplicit ? 3 : explicitRecipient ?? 3);
            return new(actor != null && IncomingRaise.Available(actor) && actor.InRange ? actor.GameObjectId : null);
        }
        internal sealed record Target(ulong? Recipient);
    }
}
