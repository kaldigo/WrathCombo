using System;
using System.Numerics;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

// Used by both ST/AoE providers, including the automatic runner. Direct defense
// buttons never enter this path. Unmanaged Wrath retains its original policies.
internal static class TankDefense
{
    internal static bool Managed => RotationBehaviour.Managed && !InPvP() && Options.Job is 19 or 21 or 32 or 37;
    private static DateTime frame;
    private static ulong player;
    private static uint territory;
    private static TankPressure pressure;
    private static bool reprisalTarget;
    private static uint targetedCast;
    private static long diagnosticAt;
    private static DateTime automaticFrame;

    // Run before offensive target acquisition/pulling. A missing damage target
    // must not prevent self-defense, and providers do not repeat this evaluation.
    internal static bool TryAutomatic()
    {
        if (!Managed || !SelectionRuntime.Automatic) return false;
        automaticFrame = Svc.Framework.LastUpdateUTC;
        uint input = All.SingleTargetDPS;
        // This pass precedes the ST/AoE choice. Conservatively honor exclusions
        // from either damage route instead of treating an empty context as consent.
        var st = ActionRoutes.For(All.SingleTargetDPS);
        var aoe = ActionRoutes.For(All.AoEDPS);
        if (st?.Direct == true && aoe?.Direct == true) return false;
        ActionRoutePolicy? policy = st ?? aoe;
        if (st != null && aoe != null)
        {
            policy = new() { Excluded = new(st.Excluded) };
            policy.Excluded.UnionWith(aoe.Excluded);
        }
        using var route = new ActionRouteContext(policy);
        if (!TrySelectCore(ref input, out var decision)) return false;
        if (Options.Job == 37 && GunbreakerSurvival.WaitingForRecovery(decision!)) return true;
        return decision!.Action >= All.Items && Options.Job == 37
            ? GunbreakerSurvival.ExecutePotion(decision) : SelectionRuntime.ExecuteAutomatic(decision);
    }

    private static TankPressure Capture()
    {
        var self = Player.Object!;
        if (frame == Svc.Framework.LastUpdateUTC && player == self.GameObjectId && territory == Svc.ClientState.TerritoryType) return pressure;
        frame = Svc.Framework.LastUpdateUTC; player = self.GameObjectId; territory = Svc.ClientState.TerritoryType;
        int attackers = 0, close = 0;
        reprisalTarget = false; targetedCast = 0;
        float? castImpact = null;
        foreach (var obj in Svc.Objects)
        {
            if (obj is not IBattleChara { IsDead: false, IsTargetable: true } enemy ||
                enemy.GameObjectId == player || !enemy.IsHostile()) continue;
            float distance = Math.Max(0, Vector3.Distance(self.Position, enemy.Position) - self.HitboxRadius - enemy.HitboxRadius);
            if (distance > 30) continue;
            if (distance <= 5 && enemy.CanApplyStatus(RoleActions.Tank.Debuffs.Reprisal) && !enemy.HasStatus(RoleActions.Tank.Debuffs.Reprisal, true))
                reprisalTarget = true;
            // Like RSR's targeted-cast fallback, this does not require a known
            // action ID or marker. The native cast must explicitly name us.
            if (enemy.IsCasting && !enemy.IsCastInterruptible && enemy.CastTargetObjectId == player && enemy.TotalCastTime > 2.5f)
            {
                float remaining = Math.Max(0, enemy.TotalCastTime - enemy.CurrentCastTime);
                if (remaining > 0 && remaining <= 7 && (castImpact is null || remaining < castImpact))
                { castImpact = remaining; targetedCast = enemy.CastActionId; }
            }
            if (enemy.TargetObjectId != player) continue;
            ++attackers;
            if (distance <= 3) ++close;
        }
        var buster = EncounterDamage.Tankbuster(player);
        bool attributed = buster.Recipient == player;
        float? impact = attributed ? buster.Seconds : null;
        if (castImpact is { } observed && (impact is null || observed < impact)) impact = observed;
        pressure = new(attackers, close, Options.Job == 37 ? GunbreakerSurvival.SelfHealth : PlayerHealthPercentageHp(), attributed || castImpact != null, impact);
        if (Environment.TickCount64 >= diagnosticAt)
        {
            diagnosticAt = Environment.TickCount64 + 1000;
            AccordDiagnostics.DiagnosticLog.Event("Tank.Defense.Context", () => new {
                Job = Options.Job, Pressure = pressure, TargetedCast = targetedCast, ReprisalTarget = reprisalTarget, Protection = RotationBehaviour.Protection,
                Support = RotationBehaviour.Support, ShortDefenses = RotationBehaviour.Preferences?.TankShortDefenses ?? true,
                SelfRecovery = RotationBehaviour.Preferences?.TankSelfRecovery ?? true,
                Weave = CanWeave(), Emergency = EncounterDamage.EmergencyAbilityWindow });
        }
        return pressure;
    }

    internal static bool TrySelect(ref uint input)
        => !(SelectionRuntime.Automatic && automaticFrame == Svc.Framework.LastUpdateUTC) && TrySelectCore(ref input, out _);

    private static bool TrySelectCore(ref uint input, out SelectionDecision? decision)
    {
        decision = null;
        if (!Managed || !Player.Available || Player.IsDead || !InCombat()) return false;
        bool protection = RotationBehaviour.Protection == true;
        bool recovery = RotationBehaviour.Support == true && (RotationBehaviour.Preferences?.TankSelfRecovery ?? true);
        if (!protection && !recovery) return false;
        var p = Capture();
        bool shorts = protection && (RotationBehaviour.Preferences?.TankShortDefenses ?? true);
        bool emergency = p.IncomingBuster && p.Impact <= 1.5f || p.Attackers > 0 && p.Health <= 35;
        var readiness = NativeExecution.Capture();
        // GNB's lethal-save pass may need to clip an ordinary weave window.
        bool gnbEmergency = Options.Job == 37 && GunbreakerSurvival.Emergency;
        bool automaticWindow = SelectionRuntime.Automatic && readiness.CanSubmit(false, 0) && (emergency || gnbEmergency || readiness.GcdRemaining <= 0);
        if (!CanWeave() && !EncounterDamage.EmergencyAbilityWindow && !automaticWindow && !(gnbEmergency && readiness.CanSubmit(false, 0))) return false;
        // Respect invulnerability's recovery window; these remain deliberate buttons.
        if (Has(PLD.Buffs.HallowedGround) || Has(GNB.Buffs.Superbolide) ||
            Has(WAR.Buffs.Holmgang) && p.Health < 30) return false;
        uint job = Options.Job;
        bool recent = RecentDefense();
        bool shortCovered = ShortCovered(job);
        bool longCovered = LongCovered();
        uint action = 0;
        string reason = "";
        ulong recipient = player;

        if (job == 37 && GunbreakerSurvival.TrySelect(p, protection, recovery, shorts, out action, out recipient, out reason))
        {
            decision = new(action, 0, recipient, 0, reason, Environment.TickCount64, SelectionRuntime.Generation);
            input = SelectionRuntime.Publish(input, decision);
            return true;
        }

        // Recovery has its own permission and does not require a buster marker or
        // the offensive target to be the enemy attacking us.
        if (recovery && job == 21 && TankDefensePlan.Recovery(p, 60))
        {
            if (Ready(WAR.Equilibrium)) Pick(WAR.Equilibrium, "Emergency self recovery");
            else if (!Has(WAR.Buffs.ThrillOfBattle) && Ready(WAR.ThrillOfBattle)) Pick(WAR.ThrillOfBattle, "Self recovery and maximum HP");
        }
        if (action == 0 && recovery && job == 37 && TankDefensePlan.Recovery(p, 90) && !Has(GNB.Buffs.Aurora) && Ready(GNB.Aurora))
            Pick(GNB.Aurora, "Self recovery HoT");

        bool shortNeeded = (job == 37 ? GunbreakerSurvival.ShortNeeded(p) : TankDefensePlan.Short(p)) ||
            job == 19 && GetJobGauge<PLDGauge>().OathGauge >= 100 && p.Attackers > 0;
        // Bloodwhetting's recovery is independently usable with Auto support.
        bool bloodHeal = recovery && (RotationBehaviour.Preferences?.TankShortDefenses ?? true) && job == 21 && p.Attackers > 0 && p.CloseAttackers > 0 && p.Health < 70;
        if (action == 0 && (shorts && shortNeeded || bloodHeal) && !shortCovered && !recent && (!longCovered || emergency || bloodHeal))
        {
            uint shortAction = job switch { 19 => PLD.Sheltron, 21 => WAR.RawIntuition, 32 => DRK.BlackestNight, _ => GNB.HeartOfStone };
            if (Ready(shortAction)) Pick(shortAction, "Short defense for current attackers or attributed impact");
        }

        if (action == 0 && protection && TankDefensePlan.Pressure(p))
        {
            if (!recent && (!longCovered && !shortCovered || emergency) && !SecondaryCovered(job))
            {
                uint secondary = Secondary(job);
                if (Ready(secondary)) Pick(secondary, "Secondary defense for current attackers or attributed impact");
                else if (job == 32 && Ready(DRK.DarkMind)) Pick(DRK.DarkMind, "Secondary defense for current attackers or attributed impact");
            }
            uint large = job switch { 19 => PLD.Sentinel, 21 => WAR.Vengeance, 32 => DRK.ShadowWall, _ => GNB.Nebula };
            bool largeCooling = !Ready(large);
            if (action == 0 && TankDefensePlan.Long(longCovered || shortCovered || SecondaryCovered(job), recent, emergency,
                largeCooling, ActionLearned(large) ? GetCooldown(OriginalHook(large)).CooldownElapsed : 30, !Ready(RoleActions.Tank.Rampart), GetCooldown(RoleActions.Tank.Rampart).CooldownElapsed))
            {
                if (!largeCooling) Pick(large, "Staggered major defense");
                else if (Ready(RoleActions.Tank.Rampart)) Pick(RoleActions.Tank.Rampart, "Staggered Rampart");
            }
            if (action == 0 && !recent && !longCovered && !shortCovered && !SecondaryCovered(job) && reprisalTarget && Ready(RoleActions.Tank.Reprisal))
                Pick(RoleActions.Tank.Reprisal, "Reprisal covers current attackers");
            if (action == 0 && p.CloseAttackers >= 5 && !recent && !longCovered && !shortCovered &&
                ArmsLengthAllowed(job) && Ready(RoleActions.Physical.ArmsLength))
                Pick(RoleActions.Physical.ArmsLength, "Configured pack slow");
        }
        // Raidwide mitigation still works when the boss is hitting another tank.
        bool raidwide = GroupDamageIncoming() || ExperimentalSelection.Forecasts && BossForecastProvider.Raidwide is >= 0 and <= 5;
        if (action == 0 && protection && raidwide && !recent)
        {
            if (reprisalTarget && Ready(RoleActions.Tank.Reprisal)) Pick(RoleActions.Tank.Reprisal, "Incoming group damage");
            else if (job == 37 && !Has(GNB.Buffs.HeartOfLight) && Ready(GNB.HeartOfLight)) Pick(GNB.HeartOfLight, "Incoming group damage");
            else if (job == 32 && Ready(DRK.DarkMissionary)) Pick(DRK.DarkMissionary, "Incoming group damage");
        }
        bool shieldNeeded = raidwide || p.Attackers > 0 && p.Health <= 80;
        if (action == 0 && protection && shieldNeeded && !recent)
        {
            if (job == 19 && !Has(727) && Ready(PLD.DivineVeil)) Pick(PLD.DivineVeil, "Party shield and recovery");
            else if (job == 21 && !Has(WAR.Buffs.ShakeItOff) && !Has(WAR.Buffs.ThrillOfBattle) &&
                !Has(WAR.Buffs.Vengeance) && !Has(WAR.Buffs.Damnation) && !Has(WAR.Buffs.BloodwhettingDefenseLong) && Ready(WAR.ShakeItOff))
                Pick(WAR.ShakeItOff, "Party shield and recovery without consuming active defenses");
        }
        if (action == 0) return false;
        AccordDiagnostics.DiagnosticLog.Event("Tank.Defense.Selected", () => new { Action = action, Recipient = recipient, Reason = reason, Pressure = p });
        decision = new(action, 0, recipient, 0, reason, Environment.TickCount64, SelectionRuntime.Generation);
        input = SelectionRuntime.Publish(input, decision);
        return true;

        void Pick(uint root, string why) { action = OriginalHook(root); reason = why; }
    }

    private static bool Ready(uint root)
    {
        if (root == 0 || !ActionLearned(root)) return false;
        uint action = OriginalHook(root);
        return ActionRoutes.Allowed(action) && ActionReadyForTarget(action, Player.Object!.GameObjectId, true, true);
    }
    private static bool Has(ushort status) => Player.Object!.HasStatus(status);
    private static uint Secondary(uint job) => job switch { 19 => PLD.Bulwark, 21 => 0, 32 => DRK.Oblation, _ => GNB.Camouflage };
    private static bool ArmsLengthAllowed(uint job) => IsEnabled(job switch {
        19 => Preset.PLD_Mitigation_NonBoss_ArmsLength, 21 => Preset.WAR_Mitigation_NonBoss_ArmsLength,
        32 => Preset.DRK_Mitigation_NonBoss_ArmsLength, _ => Preset.GNB_Mit_Advanced_NonBoss_ArmsLength });
    private static bool SecondaryCovered(uint job) => job switch { 19 => Has(PLD.Buffs.Bulwark), 32 => Has(DRK.Buffs.Oblation) || Has(DRK.Buffs.DarkMind), 37 => Has(GNB.Buffs.Camouflage), _ => false };
    private static bool ShortCovered(uint job) => job switch {
        19 => Has(PLD.Buffs.Sheltron) || Has(PLD.Buffs.HolySheltron),
        21 => Has(WAR.Buffs.RawIntuition) || Has(WAR.Buffs.BloodwhettingDefenseLong),
        32 => Has(DRK.Buffs.BlackestNightShield),
        _ => Has(GNB.Buffs.HeartOfStone) || Has(GNB.Buffs.HeartOfCorundum) };
    private static bool LongCovered() => Has(1191) || Has(RoleActions.Physical.Buffs.ArmsLength) || Has(PLD.Buffs.Sentinel) || Has(PLD.Buffs.Guardian) ||
        Has(WAR.Buffs.Vengeance) || Has(WAR.Buffs.Damnation) || Has(DRK.Buffs.ShadowWall) || Has(DRK.Buffs.ShadowedVigil) ||
        Has(GNB.Buffs.Nebula) || Has(GNB.Buffs.GreatNebula);
    private static bool RecentDefense() => JustUsed(RoleActions.Tank.Rampart, 2) || JustUsed(OriginalHook(PLD.Sentinel), 2) ||
        JustUsed(OriginalHook(WAR.Vengeance), 2) || JustUsed(OriginalHook(DRK.ShadowWall), 2) || JustUsed(OriginalHook(GNB.Nebula), 2) ||
        JustUsed(OriginalHook(PLD.Sheltron), 2) || JustUsed(OriginalHook(WAR.RawIntuition), 2) || JustUsed(DRK.BlackestNight, 2) ||
        JustUsed(OriginalHook(GNB.HeartOfStone), 2) || JustUsed(PLD.Bulwark, 2) || JustUsed(DRK.Oblation, 2) || JustUsed(DRK.DarkMind, 2) || JustUsed(GNB.Camouflage, 2) ||
        JustUsed(RoleActions.Tank.Reprisal, 2) || JustUsed(RoleActions.Physical.ArmsLength, 2) || JustUsed(PLD.DivineVeil, 2) || JustUsed(WAR.ShakeItOff, 2);
}
