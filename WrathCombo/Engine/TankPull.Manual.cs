using System;
using System.Linq;
using System.Numerics;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Combos.PvE;
using WrathCombo.CustomComboNS;
using WrathCombo.Extensions;
using WrathCombo.Services;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class TankPull
{
    private static DateTime packFrame;
    private static ulong packPlayer;
    private static uint packJob, packTerritory;
    private static IBattleChara[] pack = [];
    private sealed record ManualChoice(uint Action, ulong Recipient, ulong? Enemy, string Reason);

    private static IBattleChara[] Pack(bool fresh = false)
    {
        if (!fresh && packFrame == Svc.Framework.LastUpdateUTC && packPlayer == Player.Object!.GameObjectId &&
            packJob == (uint)Player.Job && packTerritory == Svc.ClientState.TerritoryType) return pack;
        packFrame = Svc.Framework.LastUpdateUTC; packPlayer = Player.Object!.GameObjectId;
        packJob = (uint)Player.Job; packTerritory = Svc.ClientState.TerritoryType;
        return pack = Svc.Objects.GetBattleCharas().Where(ValidEnemy).Where(e => GetTargetDistance(e) <= 30).ToArray();
    }

    private static bool ValidEnemy(IBattleChara enemy) => !enemy.IsDead && enemy.IsTargetable && enemy.IsHostile() &&
        !enemy.IsInvincible && !Service.Configuration.IgnoredNPCs.ContainsKey(enemy.BaseId);

    private static IBattleChara? SelectedEnemy() =>
        (SimpleTarget.SoftTarget ?? Svc.Targets.Target) is IBattleChara enemy && ValidEnemy(enemy) ? enemy : null;

    private static unsafe bool LocalCandidate(IBattleChara enemy, bool automatic, IBattleChara? selected) =>
        InArea(enemy) && (!Protected(enemy) || !automatic && enemy.GameObjectId == selected?.GameObjectId) &&
        (!automatic || ThreatensGroup(enemy) || !enemy.Struct()->InCombat && selected != null &&
            !Protected(selected) && (!selected.Struct()->InCombat || ThreatensGroup(selected)) &&
            Vector3.Distance(enemy.Position, selected.Position) <= AreaRange());

    private static bool SafeArea(IBattleChara[] enemies, bool automatic, IBattleChara? selected) =>
        !enemies.Any(e => InArea(e) && !LocalCandidate(e, automatic, selected));

    // The recipient supplies a local evaluation context to the ordinary AoE
    // provider. It does not replace the job's damage or mitigation priorities.
    internal static ulong? GatheringTarget()
    {
        if (!ExperimentalSelection.AutoRoleMechanics || !IsTank ||
            !Player.Available || Player.IsDead || InPvP() || !IsMoving() || !ActionLearned(Actions.Area) ||
            !ActionRoutes.Allowed(Actions.Area) || !NativeExecution.BaseAvailable(Actions.Area, Player.Object!.GameObjectId)) return null;
        var enemies = Pack(SelectionRuntime.HandlingPress);
        var selected = SelectedEnemy();
        if (!SafeArea(enemies, SelectionRuntime.Automatic, selected)) return null;
        var nearby = enemies.Where(e => LocalCandidate(e, SelectionRuntime.Automatic, selected)).ToArray();
        if (nearby.Length < 2) return null;
        ulong recipient = nearby.OrderBy(e => GetTargetDistance(e)).First().GameObjectId;
        AccordDiagnostics.DiagnosticLog.Event("Tank.Pull.Gathering", () => new { Job = Options.Job,
            Selected = selected?.GameObjectId, Recipient = recipient, Automatic = SelectionRuntime.Automatic,
            Nearby = nearby.Select(e => e.GameObjectId).ToArray() });
        return recipient;
    }

    private static bool Ahead(IBattleChara enemy)
    {
        var offset = enemy.Position - Player.Object!.Position;
        float distance = MathF.Sqrt(offset.X * offset.X + offset.Z * offset.Z);
        return Vector3.Dot(new(MathF.Sin(Player.Object.Rotation), 0, MathF.Cos(Player.Object.Rotation)), offset) >= distance * .5f;
    }

    private static bool BaseUsable(uint action, IBattleChara target) => action != 0 && ActionLearned(action) &&
        ActionRoutes.Allowed(action) && InActionRange(action, target) && NativeExecution.BaseAvailable(action, target.GameObjectId);

    private static uint ChooseAction(bool area, IBattleChara? enemy)
    {
        // A transient GCD/cast lock must not turn a requested AoE into a ranged
        // attack or Provoke. Native UseAction owns normal queue-window timing.
        if (area && BaseUsable(Actions.Area, Player.Object!)) return Actions.Area;
        if (enemy == null) return 0;
        if (BaseUsable(Actions.Ranged, enemy)) return Actions.Ranged;
        if (Usable(RoleActions.Tank.Provoke, enemy)) return RoleActions.Tank.Provoke;
        return BaseUsable(Actions.Basic, enemy) ? Actions.Basic : 0;
    }

    private static unsafe ManualChoice? ResolveManual(bool fresh)
    {
        if (!Player.Available || Player.IsDead || !IsTank || InPvP()) return null;
        var enemies = Pack(fresh);
        var selected = SelectedEnemy();
        var nearby = enemies.Where(e => LocalCandidate(e, false, selected)).ToArray();
        // An already-tagged enemy chasing a moving tank must not pin Pull to
        // the previous pack. An untagged deliberate selection takes priority.
        var enemy = selected;
        if (enemy == null || IsMoving() && enemy.TargetObjectId == Player.Object!.GameObjectId)
            enemy = enemies.Where(e => !Protected(e) && e.TargetObjectId != Player.Object!.GameObjectId && Ahead(e) &&
                    (!e.Struct()->InCombat || ThreatensGroup(e)) && IsInLineOfSight(e) &&
                    (BaseUsable(Actions.Ranged, e) || BaseUsable(Actions.Basic, e) || Usable(RoleActions.Tank.Provoke, e)))
                .OrderBy(e => GetTargetDistance(e)).ThenBy(e => e.GameObjectId).FirstOrDefault() ?? selected;
        // Once the current pack is tagged, allow a ranged tag on the next pack
        // instead of endlessly reapplying AoE to enemies already chasing us.
        bool area = SafeArea(enemies, false, selected) &&
            (selected != null && InArea(selected) || nearby.Length >= 2 &&
                (nearby.Any(e => e.TargetObjectId != Player.Object!.GameObjectId) || enemy == null ||
                 InArea(enemy) || enemy.TargetObjectId == Player.Object!.GameObjectId));
        uint action = ChooseAction(area, enemy);
        return action == 0 ? null : new(action, action == Actions.Area ? Player.Object!.GameObjectId : enemy!.GameObjectId,
            enemy?.GameObjectId, action == Actions.Area ? "Local pack AoE" : enemy == selected ? "Selected enemy" : "Untagged enemy ahead");
    }

    internal static uint Preview() => ResolveManual(false)?.Action ??
        (Player.Available && IsTank && !InPvP() ? ActionLearned(Actions.Ranged) ? Actions.Ranged : Actions.Basic : All.Cease);

    internal static unsafe bool Press()
    {
        if (ResolveManual(true) is not { } choice)
        {
            AccordDiagnostics.DiagnosticLog.Event("Tank.Pull.ManualDecision", () => new { Action = 0, Reason = "No eligible pull action or recipient" });
            return false;
        }
        using var scope = AutomationOwnership.QueuedExternalScope();
        bool sent = ActionManager.Instance()->UseAction(ActionType.Action, choice.Action, choice.Recipient);
        bool accepted = NativeExecution.Accepted(sent, choice.Action, choice.Recipient);
        if (accepted) manualUntil = Environment.TickCount64 + 600;
        AccordDiagnostics.DiagnosticLog.Event("Tank.Pull.Manual", () => new { choice.Action, Target = choice.Recipient,
            choice.Enemy, choice.Reason, Selected = SelectedEnemy()?.GameObjectId, sent, accepted,
            Queued = ActionManager.Instance()->ActionQueued, QueueAction = ActionManager.Instance()->QueuedActionId,
            QueueTarget = ActionManager.Instance()->QueuedTargetId.Id });
        return accepted;
    }
}
