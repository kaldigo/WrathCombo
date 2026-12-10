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

    internal static ICallGateProvider<object> OnUpcomingPositionalHintProvider { get; } =
        Svc.PluginInterface.GetIpcProvider<object>("OnUpcomingPositionalHint");

    internal static void Reset()
    {
        selection.Reset();
        selectedTarget = selectedPlayer = 0;
        selectedJob = selectedGcd = 0;
        ClearHint();
    }

    private static void ClearHint()
    {
        if (_current.Direction == PositionalDirection.None) return;
        _current = default;
        OnUpcomingPositionalHintProvider.SendMessage();
    }

    internal static void ObserveSelection(uint input, Preset preset, uint result)
    {
        if (!Player.Available || Player.Job is not (ECommons.ExcelServices.Job.MNK or ECommons.ExcelServices.Job.DRG or
            ECommons.ExcelServices.Job.NIN or ECommons.ExcelServices.Job.SAM or ECommons.ExcelServices.Job.RPR or ECommons.ExcelServices.Job.VPR)) return;
        var type = CustomActionHelper.GetTypeByAttribute(PresetStorage.AllPresets[preset].AutoAction);
        if (type is not (CustomActionType.SingleTargetDPS or CustomActionType.AoEDPS)) return;
        bool area = type == CustomActionType.AoEDPS;
        var decision = SelectionRuntime.Preview(input);
        ulong target = decision?.EvaluatedEnemy ?? decision?.Recipient ??
            SelectionRuntime.EvaluationTarget?.GameObjectId ?? CustomComboFunctions.CurrentTarget?.GameObjectId ?? 0;
        long now = Environment.TickCount64;
        bool active = SelectionRuntime.Automatic || SelectionRuntime.HandlingPress;
        long hold = SelectionRuntime.Automatic ? 500 : (long)(Math.Max(CustomComboFunctions.GCDTotal, 2.5f) * 1000) + 500;
        if (!selection.Observe(now, Player.Object!.GameObjectId, (uint)Player.Job, target, area, active, hold)) return;
        selectedTarget = target;
        selectedPlayer = Player.Object.GameObjectId;
        selectedJob = (uint)Player.Job;
        selectedAt = now;
        selectedGcd = 0;
        if (result < All.SingleTargetDPS && Data.ActionWatching.ActionSheet.TryGetValue(result, out var row))
            selectedGcd = row.ActionCategory.RowId is 2 or 3 ? result : decision?.PlannedGcd ?? SelectionRuntime.PlannedGcd;
        if (!ActionRoutes.Allowed(selectedGcd)) selectedGcd = 0;
        var direction = PositionalSelection.Direction(selectedJob, selectedGcd);
        if (direction == PositionalDirection.None) { ClearHint(); return; }
        Report(direction, selectedGcd, 1);
    }

    internal static void Tick() => RefreshLiveFields();

    internal static uint[]? GetWireSnapshot()
    {
        if (!RefreshLiveFields()) return null;
        // Consumers polling the gate do not renew the underlying prediction.
        return (_current with { ExpiresInMs = Math.Max(0, 500 - (int)(Environment.TickCount64 - selectedAt)) }).ToWire();
    }

    internal static PositionalDirection GetMovementPositional(ulong targetId) =>
        targetId == selectedTarget && RefreshLiveFields() ? _current.Direction : PositionalDirection.None;

    // Kept for upstream job helpers. A speculative report cannot replace a resolved
    // selection, change its recipient, or introduce an unsupported lookahead.
    internal static void Report(PositionalDirection direction, uint actionId, int gcdsUntil)
    {
        if (gcdsUntil != 1 || actionId != selectedGcd || direction != PositionalSelection.Direction(selectedJob, selectedGcd)) return;
        if (!TryGetTarget(out var target)) { ClearHint(); return; }
        var angle = (byte)CustomComboFunctions.AngleToTarget(target!);
        var next = new PositionalHintSnapshot
        {
            Direction = direction, ActionId = actionId, GcdsUntil = 1,
            TargetObjectId = (uint)selectedTarget, ExpiresInMs = 500,
            CurrentAngle = angle, IsSatisfied = angle == RequiredAngle(direction),
        };
        bool changed = next.Direction != _current.Direction || next.ActionId != _current.ActionId ||
            next.TargetObjectId != _current.TargetObjectId || next.CurrentAngle != _current.CurrentAngle || next.IsSatisfied != _current.IsSatisfied;
        _current = next;
        if (changed) OnUpcomingPositionalHintProvider.SendMessage();
    }

    private static bool TryGetTarget(out IBattleChara? target)
    {
        target = CustomComboFunctions.CurrentTarget;
        return Player.Available && !Player.IsDead && !CustomComboFunctions.InPvP() && Player.Object?.GameObjectId == selectedPlayer &&
            target is { IsDead: false, IsTargetable: true } && target.GameObjectId == selectedTarget &&
            (uint)Player.Job == selectedJob && selection.Fresh(Environment.TickCount64, selectedPlayer, selectedJob, selectedTarget) &&
            CustomComboFunctions.TargetNeedsPositionals(target) && Player.Object?.HasStatus(RoleActions.Melee.Buffs.TrueNorth) != true;
    }

    private static bool RefreshLiveFields()
    {
        if (_current.Direction == PositionalDirection.None) return false;
        if (!TryGetTarget(out var target)) { ClearHint(); return false; }
        var angle = (byte)CustomComboFunctions.AngleToTarget(target!);
        bool satisfied = angle == RequiredAngle(_current.Direction);
        if (_current.CurrentAngle != angle || _current.IsSatisfied != satisfied)
        {
            _current = _current with { CurrentAngle = angle, IsSatisfied = satisfied };
            OnUpcomingPositionalHintProvider.SendMessage();
        }
        return true;
    }

    private static byte RequiredAngle(PositionalDirection direction) => direction == PositionalDirection.Rear
        ? (byte)CustomComboFunctions.AttackAngle.Rear : (byte)CustomComboFunctions.AttackAngle.Flank;
}
