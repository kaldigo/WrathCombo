using System;
using System.Linq;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using WrathCombo.Combos.PvE;
using WrathCombo.Extensions;
using WrathCombo.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static partial class TankPull
{
    internal const uint Button = 1_000_019;
    private static long manualUntil, gatheringUntil, nextDiagnostic;
    private static ulong approaching;
    internal static bool IsTank => Options.Job is 19 or 21 or 32 or 37;
    private static (uint Area, uint Ranged, uint Basic) Actions => Options.Job switch
    {
        19 => (PLD.TotalEclipse, PLD.ShieldLob, PLD.FastBlade),
        21 => (WAR.Overpower, WAR.Tomahawk, WAR.HeavySwing),
        32 => (DRK.Unleash, DRK.Unmend, DRK.HardSlash),
        37 => (GNB.DemonSlice, GNB.LightningShot, GNB.KeenEdge),
        _ => default,
    };
    private static bool InArea(IBattleChara enemy) =>
        AreaRange() > 0 && GetTargetDistance(enemy) <= AreaRange();
    private static float AreaRange() =>
        Data.ActionWatching.ActionSheet.TryGetValue(Actions.Area, out var row) ? row.EffectRange : 0;
    private static unsafe bool Usable(uint action, IBattleChara target) =>
        action != 0 && ActionLearned(action) && InActionRange(action, target) &&
        ActionReadyForTarget(action, target.GameObjectId, true, true) &&
        ActionManager.Instance()->GetActionStatus(ActionType.Action, action, target.GameObjectId) == 0;
    private static unsafe bool Protected(IBattleChara enemy) => enemy.IsBoss() ||
        enemy.TargetObject is IBattleChara { IsDead: false } owner && owner.GameObjectId != Player.Object!.GameObjectId &&
        (uint)owner.ClassJob.RowId is 1 or 3 or 19 or 21 or 32 or 37;
    private static unsafe bool ThreatensGroup(IBattleChara enemy)
    {
        if (!enemy.Struct()->InCombat || enemy.IsCasting || Protected(enemy)) return false;
        var victim = enemy.TargetObject as IBattleChara;
        return victim != null && !victim.IsHostile() &&
            (victim.GameObjectId == Player.Object!.GameObjectId || victim.IsInParty() || victim.Struct()->IsAllianceMember);
    }

    // Returns true while an action was submitted or a short approach window owns the GCD.
    internal static unsafe bool Tick()
    {
        long now = Environment.TickCount64;
        if (now < manualUntil) return true;
        if (!ExperimentalSelection.AutoRoleMechanics || !IsTank || InPvP() || !Player.Available || Player.IsDead)
        { approaching = 0; return false; }
        var selected = Svc.Targets.Target as IBattleChara;
        var enemies = Svc.Objects.GetBattleCharas().Where(e => e.IsHostile() && !e.IsDead && e.IsTargetable &&
            !e.IsInvincible && !Service.Configuration.IgnoredNPCs.ContainsKey(e.BaseId)).ToArray();
        // Keep collecting the selected pack after its first member enters combat.
        // Bosses and enemies held by another tank remain excluded.
        bool Eligible(IBattleChara e) => !Protected(e) && (ThreatensGroup(e) ||
            !e.Struct()->InCombat && selected is { IsDead: false, IsTargetable: true } &&
            selected.IsHostile() && !Protected(selected) &&
            (!selected.Struct()->InCombat || ThreatensGroup(selected)) &&
            System.Numerics.Vector3.Distance(e.Position, selected.Position) <= AreaRange());
        if (AccordDiagnostics.DiagnosticLog.Active && now >= nextDiagnostic)
        {
            nextDiagnostic = now + 1000;
            AccordDiagnostics.DiagnosticLog.Event("Tank.Pull.Candidates", () => new {
                Selected = selected?.GameObjectId, Moving = IsMoving(),
                Enemies = enemies.Where(e => GetTargetDistance(e) <= 30).Select(e => new {
                    Id = e.GameObjectId, e.BaseId, Target = e.TargetObjectId,
                    Distance = GetTargetDistance(e), e.IsCasting, BossOrOtherTank = Protected(e),
                    ThreatensGroup = ThreatensGroup(e), Eligible = Eligible(e), InArea = InArea(e)
                }).ToArray()
            });
        }
        var candidates = enemies.Where(Eligible).ToArray();
        var nearby = candidates.Where(InArea).ToArray();
        if (nearby.Length >= 2 && (IsMoving() || nearby.Any(e => e.TargetObjectId != Player.Object!.GameObjectId)) && !enemies.Any(e => InArea(e) && !Eligible(e)))
        {
            approaching = 0;
            return Submit(Actions.Area, Player.Object!.GameObjectId, "Two-enemy pickup");
        }
        var loose = candidates.Where(e => e.TargetObjectId != Player.Object!.GameObjectId)
            .OrderBy(e => e.GameObjectId == selected?.GameObjectId ? 0 : 1).ThenBy(e => GetTargetDistance(e)).FirstOrDefault();
        if (loose == null) { approaching = 0; return false; }
        // Wait at most 400 ms when running into a grouped pair, then resume tagging.
        bool grouping = IsMoving() && candidates.Count(e => GetTargetDistance(e) <= AreaRange() + 3 &&
            System.Numerics.Vector3.Distance(e.Position, loose.Position) <= AreaRange()) >= 2;
        if (grouping && approaching != loose.GameObjectId)
        { approaching = loose.GameObjectId; gatheringUntil = now + 400; }
        if (grouping && now < gatheringUntil) return true;
        uint action = Usable(Actions.Ranged, loose) ? Actions.Ranged : 0;
        // Provoke only rescues a non-tank victim, after excluding bosses.
        if (action == 0 && ThreatensGroup(loose) && Usable(RoleActions.Tank.Provoke, loose))
            action = RoleActions.Tank.Provoke;
        return action != 0 && Submit(action, loose.GameObjectId, "Loose add pickup");
    }
    private static unsafe bool Submit(uint action, ulong target, string reason)
    {
        if (!ActionLearned(action) || AutomationOwnership.Busy || !ActionReadyForTarget(action, target, true, true) ||
            ActionManager.Instance()->GetActionStatus(ActionType.Action, action, target) != 0) return false;
        using var native = AutomationOwnership.QueuedExternalScope();
        bool accepted = ActionManager.Instance()->UseAction(ActionType.Action, action, target);
        AccordDiagnostics.DiagnosticLog.Event("Tank.Pull.Automatic", () => new { action, target, reason, accepted });
        return accepted;
    }
}
