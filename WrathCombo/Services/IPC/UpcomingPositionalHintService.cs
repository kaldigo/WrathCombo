using System;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Ipc;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using WrathCombo.API;
using WrathCombo.API.Enum;
using WrathCombo.Combos;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Engine;
using WrathCombo.Extensions;
using WrathCombo.Native;

namespace WrathCombo.Services.IPC;

/// <summary>Target-bound next-GCD positionals from the completed rotation selection.</summary>
internal static class UpcomingPositionalHintService
{
    private static PositionalHintSnapshot _current;
    private static readonly PositionalSelection selection = new();
    private static ulong selectedTarget, selectedPlayer;
    private static uint selectedJob, selectedGcd;
    private static long selectedAt;
    private static readonly PositionalWindow window = new();

    internal static ICallGateProvider<object> OnUpcomingPositionalHintProvider { get; } =
        Svc.PluginInterface.GetIpcProvider<object>("OnUpcomingPositionalHint");

    internal static void Reset()
    {
        selection.Reset();
        window.Reset();
        selectedTarget = selectedPlayer = 0;
        selectedJob = selectedGcd = 0;
        ClearHint("reset");
    }

    internal static void ConfirmGcd(uint action, uint sequence)
    {
        if (!window.Confirm(action, sequence, Environment.TickCount64)) return;
        selectedGcd = 0;
        ClearHint(_current.ActionId == action ? "consumed" : "superseded", action);
    }

    private static void Trace(string reason, PositionalHintSnapshot snapshot, uint action = 0)
    {
        AccordDiagnostics.DiagnosticLog.Event("Positional.Hint", () => new
        {
            Reason = reason, snapshot.ActionId, snapshot.TargetObjectId, snapshot.Direction,
            snapshot.IsSatisfied, snapshot.CurrentAngle, Action = action, Automatic = SelectionRuntime.Automatic,
            Press = SelectionRuntime.HandlingPress
        });
    }

    private static void ClearHint(string reason, uint action = 0)
    {
        if (_current.Direction == PositionalDirection.None) return;
        Trace(reason, _current, action);
        _current = default;
        OnUpcomingPositionalHintProvider.SendMessage();
    }

    internal static void ObserveSelection(uint input, Preset preset, uint result)
    {
        if (!Player.Available || Options.Job is not (20 or 22 or 30 or 34 or 39 or 41)) return;
        var type = CustomActionHelper.GetTypeByAttribute(PresetStorage.AllPresets[preset].AutoAction);
        if (type is not (CustomActionType.SingleTargetDPS or CustomActionType.AoEDPS)) return;
        bool area = type == CustomActionType.AoEDPS;
        var decision = SelectionRuntime.Preview(input);
        ulong target = decision?.EvaluatedEnemy ?? decision?.Recipient ??
            SelectionRuntime.EvaluationTarget?.GameObjectId ?? CustomComboFunctions.CurrentTarget?.GameObjectId ?? 0;
        long now = Environment.TickCount64;
        bool active = SelectionRuntime.Automatic || SelectionRuntime.HandlingPress;
        long horizon = (long)(Math.Max(CustomComboFunctions.GCDTotal, 2.5f) * 1000) + 500;
        long hold = SelectionRuntime.Automatic ? 500 : horizon;
        if (!selection.Observe(now, Player.Object!.GameObjectId, (uint)Player.Job, target, area, active, hold)) return;
        uint gcd = 0;
        if (result < All.SingleTargetDPS && Data.ActionWatching.ActionSheet.TryGetValue(result, out var row))
        {
            if (row.ActionCategory.RowId is 2 or 3) gcd = result;
            else
            {
                gcd = decision?.PlannedGcd ?? SelectionRuntime.PlannedGcd;
                // An unplanned weave can bridge a short gap but cannot renew the previous GCD.
                if (gcd == 0 && selectedGcd != 0 && row.ActionCategory.RowId == 4 && selectedTarget == target &&
                    now - selectedAt < 500 && ActionRoutes.Allowed(selectedGcd) && RefreshLiveFields()) return;
            }
        }
        selectedTarget = target;
        selectedPlayer = Player.Object.GameObjectId;
        selectedJob = (uint)Player.Job;
        selectedAt = now;
        selectedGcd = 0;
        var direction = PositionalSelection.Direction(Options.Job, gcd);
        if (direction == PositionalDirection.None || !ActionRoutes.Allowed(gcd))
        {
            ClearHint(gcd == 0 ? "no-plan" : direction == PositionalDirection.None ? "non-positional" : "excluded", gcd);
            return;
        }
        if (!window.Select(now, selectedPlayer, selectedJob, target, gcd, horizon))
        {
            ClearHint("prediction-ended", gcd);
            return;
        }
        selectedGcd = gcd;
        Report(direction, selectedGcd, 1);
    }

    internal static void Tick() => RefreshLiveFields();

    internal static uint[]? GetWireSnapshot()
    {
        if (!RefreshLiveFields()) return null;
        // Consumers polling the gate do not renew the underlying prediction.
        long now = Environment.TickCount64;
        int remaining = Math.Min(window.Remaining(now), 500 - (int)(now - selectedAt));
        return remaining > 0 ? (_current with { ExpiresInMs = remaining }).ToWire() : null;
    }

    internal static PositionalDirection GetMovementPositional(ulong targetId) =>
        targetId == selectedTarget && RefreshLiveFields() ? _current.Direction : PositionalDirection.None;

    // Kept for upstream job helpers. A speculative report cannot replace a resolved
    // selection, change its recipient, or introduce an unsupported lookahead.
    internal static void Report(PositionalDirection direction, uint actionId, int gcdsUntil)
    {
        if (gcdsUntil != 1 || actionId != selectedGcd || direction != PositionalSelection.Direction(Options.Job, selectedGcd)) return;
        if (!TryGetTarget(out var target, out var reason)) { ClearHint(reason); return; }
        var angle = (byte)CustomComboFunctions.AngleToTarget(target!);
        var next = new PositionalHintSnapshot
        {
            Direction = direction, ActionId = actionId, GcdsUntil = 1,
            TargetObjectId = (uint)selectedTarget, ExpiresInMs = 500,
            CurrentAngle = angle, IsSatisfied = angle == RequiredAngle(direction),
        };
        bool changed = next.Direction != _current.Direction || next.ActionId != _current.ActionId ||
            next.TargetObjectId != _current.TargetObjectId || next.CurrentAngle != _current.CurrentAngle || next.IsSatisfied != _current.IsSatisfied;
        if (changed) Trace(_current.Direction == PositionalDirection.None ? "selected" :
            next.ActionId != _current.ActionId || next.TargetObjectId != _current.TargetObjectId ? "replaced" : "facing", next);
        _current = next;
        if (changed) OnUpcomingPositionalHintProvider.SendMessage();
    }

    private static bool TryGetTarget(out IBattleChara? target, out string reason)
    {
        target = CustomComboFunctions.CurrentTarget;
        reason = !Player.Available || Player.IsDead || Player.Object?.GameObjectId != selectedPlayer ? "player" :
            CustomComboFunctions.InPvP() ? "pvp" :
            (uint)Player.Job != selectedJob ? "job" :
            target is not { IsDead: false, IsTargetable: true } ? "target-lost" :
            target.GameObjectId != selectedTarget ? "target-changed" :
            !selection.Fresh(Environment.TickCount64, selectedPlayer, selectedJob, selectedTarget) ? "expired" :
            !CustomComboFunctions.TargetNeedsPositionals(target) ? "omnidirectional" :
            Player.Object?.HasStatus(RoleActions.Melee.Buffs.TrueNorth) == true ? "true-north" : "";
        return reason.Length == 0;
    }

    private static bool RefreshLiveFields()
    {
        if (_current.Direction == PositionalDirection.None) return false;
        long now = Environment.TickCount64;
        if (now - selectedAt >= 500 || window.Remaining(now) == 0) { ClearHint("expired"); return false; }
        if (!TryGetTarget(out var target, out var reason)) { ClearHint(reason); return false; }
        var angle = (byte)CustomComboFunctions.AngleToTarget(target!);
        bool satisfied = angle == RequiredAngle(_current.Direction);
        if (_current.CurrentAngle != angle || _current.IsSatisfied != satisfied)
        {
            _current = _current with { CurrentAngle = angle, IsSatisfied = satisfied };
            Trace("facing", _current);
            OnUpcomingPositionalHintProvider.SendMessage();
        }
        return true;
    }

    private static byte RequiredAngle(PositionalDirection direction) => direction == PositionalDirection.Rear
        ? (byte)CustomComboFunctions.AttackAngle.Rear : (byte)CustomComboFunctions.AttackAngle.Flank;
}
