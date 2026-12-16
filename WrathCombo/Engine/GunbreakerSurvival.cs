using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina.Excel.Sheets;
using WrathCombo.Combos.PvE;
using WrathCombo.Combos.PvE.ALL;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;
using BattleNpcSubKindCS = FFXIVClientStructs.FFXIV.Client.Game.Object.BattleNpcSubKind;

namespace WrathCombo.Engine;

// Gunbreaker only. Timing is supplied by casts/BossMod; damage amounts are
// bounded observations, never an invented potency for an unknown boss action.
internal static unsafe class GunbreakerSurvival
{
    internal static bool Active => TankDefense.Managed && Options.Job == 37 && Player.Available && !Player.IsDead && InCombat();
    private static readonly Dictionary<(ulong Caster, uint Action, ulong Target), (float Damage, long At, int SharedBy)> hits = new();
    private static readonly Dictionary<(ulong Caster, uint Action), (ulong Center, float Radius, int Count, long At)> stacks = new();
    private static readonly Dictionary<ulong, HealthTrend> trends = new();
    private static readonly Dictionary<uint, float> heals = new();
    private static readonly ConfirmedHealth confirmedHealth = new();
    private static readonly CastDamageAttribution attribution = new();
    private static (ulong Player, uint Territory, uint MaxHp, bool Combat, int Level) context;
    private static DateTime frame;
    private static IBattleChara[] party = [], enemies = [];
    private static readonly Dictionary<ulong, SurvivalRisk> risks = new();
    private static Item[]? potions;
    private static long nextPotions, diagnosticAt;
    private static SurvivalOption potion;
    private static bool bolideUsed;
    private static uint lastAction;
    private static ulong lastRecipient;

    internal static void Tick()
    {
        if (Options.Job != 37 || !Player.Available) return;
        Context();
        if (Active) Capture();
        // Prepare the small, cached item list before an emergency needs it.
        potions ??= Items.AllPots.Where(i => i.ItemSearchCategory.RowId == 43 && i.FilterGroup == 8 && i.ItemAction.IsValid).ToArray();
    }
    internal static void ObserveAction(uint caster, uint action)
    {
        if (!Active || caster != Player.Object!.EntityId || action != GNB.Superbolide) return;
        Context(); bolideUsed = true;
    }

    private static void Context()
    {
        var key = (Player.Object?.GameObjectId ?? 0, Svc.ClientState.TerritoryType, Player.Object?.MaxHp ?? 0, InCombat(), (int)Player.Level);
        if (key == context) return;
        if (key.Item1 != context.Player || key.Item2 != context.Territory || key.Item4 != context.Combat) bolideUsed = false;
        if (key.Item1 != context.Player || key.Item2 != context.Territory || key.Item4 != context.Combat || key.Item5 != context.Level)
        { hits.Clear(); stacks.Clear(); attribution.Reset(); }
        // Great Nebula changes maximum HP, not the identity of the encounter.
        // Rebase HP observations but retain the already validated cast mappings.
        context = key; frame = default; trends.Clear(); heals.Clear(); risks.Clear(); nextPotions = 0;
        confirmedHealth.Reset();
    }
    internal static void Observe(uint caster, uint action, ulong target, float amount, bool healing, int hitPlayers, uint sequence, int effect)
    {
        if (!Active || amount <= 0) return;
        Context();
        if (Svc.Objects.SearchById(target) is not IBattleChara victim || victim.MaxHp == 0 ||
            !(target == Player.Object!.GameObjectId || victim.IsInParty())) return;
        long now = Environment.TickCount64;
        if (!confirmedHealth.Observe(sequence, effect, target, healing ? (long)amount : -(long)amount,
                victim.CurrentHp, victim.MaxHp, now)) return;
        frame = default; risks.Clear();
        if (!trends.TryGetValue(target, out var trend)) trends[target] = trend = new();
        uint effective = confirmedHealth.Read(target, victim.CurrentHp, victim.MaxHp, now);
        trend.Observe(100f * effective / victim.MaxHp, now, force: true);
        AccordDiagnostics.DiagnosticLog.Event("Tank.Gunbreaker.HealthEffect", () => new { Sequence = sequence, Effect = effect,
            Recipient = target, Native = victim.CurrentHp, Effective = effective, Delta = healing ? amount : -amount });
        if (healing)
        {
            if (caster == Player.Object!.EntityId && target == Player.Object.GameObjectId)
                heals[action] = amount / Player.Object.MaxHp * 100;
            return;
        }
        if (Svc.Objects.SearchById(caster) is not IBattleChara enemy) return;
        bool helper = enemy is IBattleNpc npc && !enemy.IsTargetable &&
            npc.Struct()->BattleNpcSubKind is BattleNpcSubKindCS.Combatant or BattleNpcSubKindCS.BNpcPart;
        // Helpers need not have a hostile nameplate. NPC kind plus repeated,
        // unique cast correlation validates them; player pets never enter here.
        if (!helper && !enemy.IsHostile()) return;
        if (hits.Count >= 128) hits.Remove(hits.MinBy(h => h.Value.At).Key);
        // Normalize known reduction at observation and apply current reduction
        // at prediction, so an expired Rampart does not understate a repeat hit.
        int shared = stacks.TryGetValue((caster, action), out var stack) && Environment.TickCount64 - stack.At < 10000 ? Math.Max(1, hitPlayers) : 0;
        hits[(caster, action, target)] = (amount / Reduction(victim), Environment.TickCount64, shared);
        var linked = attribution.Observe(caster, enemy.DataId, helper, enemy.Position, action,
            target, amount / Reduction(victim), shared, now);
        AccordDiagnostics.DiagnosticLog.Event("Tank.Gunbreaker.Attribution", () => new { Warning = linked, EffectCaster = caster,
            EffectType = enemy.DataId, EffectAction = action, Recipient = target, Helper = helper,
            attribution.LastReason, attribution.CandidateCount,
            Learned = linked is { } warning ? attribution.Predict(warning.Caster, warning.Action, target, now) : [] });
    }
    internal static void AcknowledgeHealth(uint sequence, ulong target, uint health)
    {
        if (!Active || Svc.Objects.SearchById(target) is not IBattleChara victim || victim.MaxHp == 0) return;
        Context();
        confirmedHealth.Acknowledge(sequence, target, health, victim.CurrentHp, victim.MaxHp, Environment.TickCount64);
        frame = default; risks.Clear();
    }
    internal static void ScriptedHealth(uint sequence, int effect, ulong target, uint health)
    {
        if (!Active || Svc.Objects.SearchById(target) is not IBattleChara victim || victim.MaxHp == 0 ||
            !(target == Player.Object!.GameObjectId || victim.IsInParty())) return;
        Context(); long now = Environment.TickCount64;
        if (!confirmedHealth.Set(sequence, effect, target, health, victim.CurrentHp, victim.MaxHp, now)) return;
        if (!trends.TryGetValue(target, out var trend)) trends[target] = trend = new();
        trend.Reset(); trend.Observe(100f * Math.Min(health, victim.MaxHp) / victim.MaxHp, now, force: true);
        frame = default; risks.Clear();
        AccordDiagnostics.DiagnosticLog.Event("Tank.Gunbreaker.ScriptedHealth", () => new { Sequence = sequence, Recipient = target,
            Native = victim.CurrentHp, Effective = health, Reason = "Set-HP effect is not ongoing damage" });
    }
    internal static float SelfHealth { get { Context(); return EffectiveHealth(Player.Object!) * 100f / Player.Object!.MaxHp; } }
    private static void Capture()
    {
        Context();
        if (frame == Svc.Framework.LastUpdateUTC) return;
        frame = Svc.Framework.LastUpdateUTC; risks.Clear();
        party = GetPartyMembers().Select(p => p.BattleChara).Append(Player.Object)
            .OfType<IBattleChara>().Where(p => !p.IsDead && p.IsTargetable && p.MaxHp > 0)
            .DistinctBy(p => p.GameObjectId).Take(8).ToArray();
        enemies = Svc.Objects.OfType<IBattleChara>().Where(p => p.IsHostile() && !p.IsDead && p.IsTargetable).ToArray();
        long now = Environment.TickCount64;
        attribution.Frame(enemies.Where(e => e.IsCasting).Select(e => new CastWarning(e.GameObjectId, e.CastActionId, e.CastTargetObjectId,
            now - (long)(e.CurrentCastTime * 1000), now + (long)(Math.Max(0, e.TotalCastTime - e.CurrentCastTime) * 1000), e.Position)).ToArray(), now);
        if (enemies.Any(e => e.IsCasting) && CheckForSharedDamageEffect(out _, out var marked, 30) && marked is IBattleChara center)
            foreach (var enemy in enemies.Where(e => e.IsCasting && e.CastTargetObjectId == center.GameObjectId))
            {
                float radius = Data.ActionWatching.ActionSheet.TryGetValue(enemy.CastActionId, out var row) ? row.EffectRange : 0;
                int count = party.Count(p => p.GameObjectId == center.GameObjectId || radius > 0 && System.Numerics.Vector3.Distance(p.Position, center.Position) <= radius);
                if (stacks.Count >= 32) stacks.Remove(stacks.MinBy(s => s.Value.At).Key);
                stacks[(enemy.GameObjectId, enemy.CastActionId)] = (center.GameObjectId, radius, Math.Max(1, count), now);
            }
        foreach (var key in stacks.Where(s => now - s.Value.At >= 10000).Select(s => s.Key).ToArray()) stacks.Remove(key);
        foreach (var member in party)
        {
            if (!trends.TryGetValue(member.GameObjectId, out var trend)) trends[member.GameObjectId] = trend = new();
            trend.Observe(100f * EffectiveHealth(member) / member.MaxHp, now);
        }
        foreach (var id in trends.Keys.Where(id => !party.Any(p => p.GameObjectId == id)).ToArray()) trends.Remove(id);
        foreach (var key in hits.Where(h => now - h.Value.At > 120000).Select(h => h.Key).ToArray()) hits.Remove(key);
    }
    private static uint EffectiveHealth(IBattleChara member) => confirmedHealth.Read(member.GameObjectId, member.CurrentHp, member.MaxHp, Environment.TickCount64);
    private static float Reduction(IBattleChara member)
    {
        float factor = 1;
        if (member.HasStatus(1191)) factor *= .8f; // Rampart
        if (member.HasStatus(GNB.Buffs.Nebula)) factor *= .7f;
        if (member.HasStatus(GNB.Buffs.GreatNebula)) factor *= .6f;
        if (member.HasStatus(GNB.Buffs.Camouflage)) factor *= .9f;
        if (member.HasStatus(GNB.Buffs.HeartOfStone) || member.HasStatus(GNB.Buffs.HeartOfCorundum)) factor *= .85f;
        if (member.HasStatus(GNB.Buffs.ClarityOfCorundum)) factor *= .85f;
        return factor;
    }
    private static SurvivalRisk Risk(IBattleChara member)
    {
        if (risks.TryGetValue(member.GameObjectId, out var cached)) return cached;
        float health = 100f * EffectiveHealth(member) / member.MaxHp;
        float seconds = 3.5f;
        var incoming = new List<(float Due, float Loss)>();
        foreach (var enemy in enemies)
        {
            if (!enemy.IsCasting) continue;
            float due = enemy.TotalCastTime - enemy.CurrentCastTime;
            if (due is < 0 or > 3.5f) continue;
            bool targeted = enemy.CastTargetObjectId == member.GameObjectId;
            bool raidwide = Data.BattleData.BattleData.IsRaidwide(enemy.CastActionId);
            bool stackHit = stacks.TryGetValue((enemy.GameObjectId, enemy.CastActionId), out var stack) &&
                enemy.CastTargetObjectId == stack.Center &&
                party.FirstOrDefault(p => p.GameObjectId == stack.Center) is { } center &&
                (member.GameObjectId == stack.Center || stack.Radius > 0 && System.Numerics.Vector3.Distance(member.Position, center.Position) <= stack.Radius);
            var learned = attribution.Predict(enemy.GameObjectId, enemy.CastActionId, member.GameObjectId, Environment.TickCount64);
            bool otherPartyTarget = party.Any(p => p.GameObjectId == enemy.CastTargetObjectId && p.GameObjectId != member.GameObjectId);
            if (otherPartyTarget && !raidwide && !stackHit) learned = [];
            if (!targeted && !raidwide && !stackHit && learned.Count == 0) continue;
            if (hits.TryGetValue((enemy.GameObjectId, enemy.CastActionId, member.GameObjectId), out var sample))
            {
                float sharing = stackHit && stack.Radius > 0 && sample.SharedBy > 0 ? (float)sample.SharedBy / stack.Count : 1;
                incoming.Add((due, sample.Damage * sharing * Reduction(member) / member.MaxHp * 100));
            }
            foreach (var linked in learned)
            {
                if (linked.EffectAction == enemy.CastActionId && hits.ContainsKey((enemy.GameObjectId, enemy.CastActionId, member.GameObjectId))) continue;
                float sharing = stackHit && stack.Radius > 0 && linked.SharedBy > 0 ? (float)linked.SharedBy / stack.Count : 1;
                incoming.Add((due, linked.Damage * sharing * Reduction(member) / member.MaxHp * 100));
            }
        }
        // An incoming forecast without an amount is only a timing signal. Use
        // observed ongoing loss for it, never mark a healthy actor lethal by fiat.
        var buster = EncounterDamage.Tankbuster(member.GameObjectId);
        float? dueForecast = buster.Recipient == member.GameObjectId ? buster.Seconds : null;
        if (BossForecastProvider.Raidwide is { } raid) dueForecast = EncounterForecast.Earliest(dueForecast, raid);
        if (dueForecast is >= 0 and <= 3.5f) seconds = Math.Min(seconds, dueForecast.Value);
        float shield = member.RawShieldValue() * 100f / member.MaxHp;
        long now = Environment.TickCount64;
        float rate = trends[member.GameObjectId].ExpectedLoss(1, now);
        if (rate > 0 && (health + shield) / rate < seconds) seconds = Math.Max(0, (health + shield) / rate);
        float ongoing = trends[member.GameObjectId].ExpectedLoss(seconds + .7f, now);
        // A cast sample and health trend can describe the same damage source.
        // Take the larger estimate rather than counting a repeated hit twice.
        var result = new SurvivalRisk(health, shield, ongoing, seconds);
        float cumulative = 0;
        foreach (var hit in incoming.OrderBy(h => h.Due))
        {
            cumulative += hit.Loss;
            var atHit = new SurvivalRisk(health, shield, Math.Max(cumulative, trends[member.GameObjectId].ExpectedLoss(hit.Due + .7f, now)), hit.Due);
            if (atHit.Lethal) { if (!result.Lethal || atHit.Seconds < result.Seconds) result = atHit; break; }
            if (!result.Lethal && atHit.Loss > result.Loss) result = atHit;
        }
        return risks[member.GameObjectId] = result;
    }
    internal static bool Reserve => IsUnsynced() && party.Any(p => p.GameObjectId != Player.Object!.GameObjectId);
    private static bool IsUnsynced()
    {
        if (!Svc.Condition[ConditionFlag.BoundByDuty] && !Svc.Condition[ConditionFlag.BoundByDuty56]) return false;
        var finder = ContentsFinder.Instance();
        // Use the entered duty's queue snapshot, not the mutable DF menu setting.
        return finder != null && finder->QueueInfo.PoppedContentIsUnrestrictedParty && !finder->QueueInfo.PoppedContentIsLevelSync;
    }
    internal static bool ShortNeeded(TankPressure pressure)
    {
        Capture();
        return GunbreakerSurvivalPlan.Corundum(pressure, Reserve, Risk(Player.Object!));
    }
    internal static bool Emergency { get { Capture(); return Risk(Player.Object!).Lethal || IsUnsynced() && party.Any(p => Risk(p).Lethal); } }
    internal static bool TrySelect(TankPressure pressure, bool protection, bool recovery, bool shorts, out uint action, out ulong recipient, out string reason)
    {
        action = 0; recipient = Player.Object!.GameObjectId; reason = "";
        ulong selfId = recipient;
        Capture();
        var self = Risk(Player.Object!);
        float landing = Math.Max(NativeExecution.Capture().AnimationLock, NativeExecution.Capture().CastRemaining) + .7f;
        float gcdPeriod = NativeExecution.Capture().GcdTotal > 0 ? NativeExecution.Capture().GcdTotal : 2.5f;
        var options = new List<SurvivalOption>();
        if (self.Lethal)
        {
            // Corundum precedes the invuln, including while reserved for an ally.
            if (shorts) Add(GNB.HeartOfStone, OriginalHook(GNB.HeartOfStone) == GNB.HeartOfCorundum ? .2775f : .15f,
                GNB.Buffs.HeartOfStone, GNB.Buffs.HeartOfCorundum);
            if (protection)
            {
                Add(GNB.Nebula, OriginalHook(GNB.Nebula) == GNB.Nebula ? .3f : .4f, GNB.Buffs.Nebula, GNB.Buffs.GreatNebula);
                Add(RoleActions.Tank.Rampart, .2f, 1191);
                Add(GNB.Camouflage, .1f, GNB.Buffs.Camouflage);
                var threats = enemies.Where(e => e.TargetObjectId == selfId || e.IsCasting).ToArray();
                bool ongoingSurvivable = trends.TryGetValue(selfId, out var trend) && trend.ExpectedLoss(self.Seconds + .7f, Environment.TickCount64) < self.Health + self.Shield;
                if (ongoingSurvivable && threats.Length == 1 && threats[0].IsCasting && threats[0].IsCastInterruptible &&
                    ExperimentalSelection.AutoRoleMechanics && Ready(RoleActions.Tank.Interject, threats[0].GameObjectId))
                    options.Insert(0, new(RoleActions.Tank.Interject, 1, 0, landing, Recipient: threats[0].GameObjectId));
                if (ongoingSurvivable && threats.Length > 0 && threats.All(e => e.IsCasting &&
                    Data.ActionWatching.ActionSheet.TryGetValue(e.CastActionId, out var row) && row.AttackType.RowId == 5))
                    Add(GNB.HeartOfLight, .1f, GNB.Buffs.HeartOfLight);
                if (threats.Length > 0 && threats.All(e => System.Numerics.Vector3.Distance(e.Position, Player.Object!.Position) - e.HitboxRadius - Player.Object.HitboxRadius <= 5 &&
                        e.CanApplyStatus(RoleActions.Tank.Debuffs.Reprisal) && !e.HasStatus(RoleActions.Tank.Debuffs.Reprisal)))
                    Add(RoleActions.Tank.Reprisal, .1f);
            }
            if (recovery)
            {
                uint cure = Variant.Cure;
                if (cure != 0 && IsEnabled(Combos.Preset.Variant_Tank_Cure) && ActionLearned(cure) && ActionRoutes.Allowed(cure) && NativeExecution.BaseAvailable(cure, recipient))
                    options.Add(new(cure, 0, heals.GetValueOrDefault(cure), Math.Max(landing, NativeExecution.Capture().GcdRemaining + NativeExecution.CastTime(cure) + .7f), Recast: gcdPeriod));
                if (!Player.Object.HasStatus(GNB.Buffs.Aurora) && Ready(GNB.Aurora, recipient) && self.Seconds >= 3)
                    options.Add(new(GNB.Aurora, 0, heals.GetValueOrDefault(GNB.Aurora), 3));
                if (ComboTimer > 0 && ComboAction == GNB.KeenEdge && Ready(GNB.BrutalShell, CurrentTarget?.GameObjectId ?? 0))
                    options.Add(new(GNB.BrutalShell, 0, heals.GetValueOrDefault(GNB.BrutalShell), Math.Max(landing, NativeExecution.Capture().GcdRemaining + .7f), Recast: gcdPeriod));
                var pot = Potion();
                if (pot.Action != 0) options.Add(pot with { Landing = landing + .4f, Lock = 1.1f });
            }
            var save = GunbreakerSurvivalPlan.Save(self, options);
            // A first, unmeasured direct heal may still be useful. Try it only
            // when its landing leaves another ability window for the fallback.
            save ??= options.Where(o => o.Action == Variant.Cure || o.Action == GNB.BrutalShell)
                .Where(o => o.Heal == 0 && o.Landing + .7f <= self.Seconds).Cast<SurvivalOption?>().FirstOrDefault();
            if (save is { } alternative)
            {
                action = alternative.Item ? Items.UseItem(alternative.Action % 1000000) : alternative.Action;
                if (alternative.Recipient != 0) recipient = alternative.Recipient;
                if (action == GNB.BrutalShell) recipient = CurrentTarget!.GameObjectId;
                reason = "Lethal forecast: viable mitigation or recovery before Superbolide";
            }
            else if (protection && !bolideUsed && Ready(GNB.Superbolide, recipient))
            {
                action = GNB.Superbolide;
                reason = "Last resort: lethal forecast with no sufficient alternative before impact";
            }
            void Add(uint root, float reduction, params ushort[] statuses)
            {
                if (!statuses.Any(s => Player.Object.HasStatus(s)) && Ready(root, Player.Object.GameObjectId))
                    options.Add(new(OriginalHook(root), reduction, root == GNB.Nebula && OriginalHook(root) != root ? 20 : 0, landing));
            }
        }
        if (action == 0 && protection && shorts && IsUnsynced() && !self.Lethal && Ready(GNB.HeartOfStone, recipient))
        {
            foreach (var ally in party.Where(p => p.GameObjectId != selfId)
                         .OrderBy(p => Risk(p).Health + Risk(p).Shield - Risk(p).Loss))
            {
                var danger = Risk(ally);
                if (!danger.Lethal || landing > danger.Seconds || ally.HasStatus(GNB.Buffs.HeartOfStone) || ally.HasStatus(GNB.Buffs.HeartOfCorundum) ||
                    !Ready(GNB.HeartOfStone, ally.GameObjectId)) continue;
                // Even when the hit exceeds Corundum alone, attempt the ally save;
                // concurrent healing/mitigation can still make the difference.
                action = OriginalHook(GNB.HeartOfStone); recipient = ally.GameObjectId;
                reason = "Unsynced ally reserve: predicted lethal incoming damage"; break;
            }
        }
        if (Environment.TickCount64 >= diagnosticAt || action != lastAction || recipient != lastRecipient)
        {
            diagnosticAt = Environment.TickCount64 + 1000;
            lastAction = action; lastRecipient = recipient;
            uint selected = action; ulong target = recipient; string why = reason;
            AccordDiagnostics.DiagnosticLog.Event("Tank.Gunbreaker.Survival", () => new { Self = self, Reserved = Reserve,
                Selected = selected, Recipient = target, Reason = why, Landing = landing, BolideUsed = bolideUsed,
                Protection = protection, Recovery = recovery, Shorts = shorts, Alternatives = options.ToArray(),
                Party = party.Select(p => new { Id = p.GameObjectId, Risk = Risk(p) }).ToArray() });
        }
        return action != 0;
    }
    private static bool Ready(uint root, ulong target) => ActionLearned(root) && ActionRoutes.Allowed(OriginalHook(root)) &&
        ActionReadyForTarget(OriginalHook(root), target, true, true) &&
        (target == Player.Object!.GameObjectId || Svc.Objects.SearchById(target) is IBattleChara actor && InActionRange(OriginalHook(root), actor));

    private static SurvivalOption Potion()
    {
        var inventory = InventoryManager.Instance(); var manager = ActionManager.Instance();
        if (inventory == null || manager == null) return default;
        if (Environment.TickCount64 < nextPotions)
        {
            if (potion.Action == 0 || manager->GetActionStatus(ActionType.Item, potion.Action) == 0 &&
                inventory->GetInventoryItemCount(potion.Action % 1000000, potion.Action >= 1000000) > 0) return potion;
            // A potion used manually or by another integration must not remain
            // a phantom alternative during the inventory scan interval.
        }
        nextPotions = Environment.TickCount64 + 500; potion = default;
        potions ??= Svc.Data.GetExcelSheet<Item>().Where(i => i.ItemSearchCategory.RowId == 43 && i.FilterGroup == 8 && i.ItemAction.IsValid).ToArray();
        foreach (var item in potions)
            foreach (bool hq in new[] { true, false })
            {
                uint id = item.RowId + (hq ? 1000000u : 0);
                if (inventory->GetInventoryItemCount(item.RowId, hq) == 0 || manager->GetActionStatus(ActionType.Item, id) != 0) continue;
                var data = hq ? item.ItemAction.Value.DataHQ : item.ItemAction.Value.Data;
                if (hq && data[0] == 0 && data[1] == 0) data = item.ItemAction.Value.Data;
                float heal = Math.Min(Player.Object!.MaxHp * data[0] / 100f, data[1]) * 100f / Player.Object.MaxHp;
                if (heal > potion.Heal && ActionRoutes.Allowed(All.Items + item.RowId)) potion = new(id, 0, heal, .7f, true);
            }
        return potion;
    }
    internal static bool ExecutePotion(SelectionDecision decision)
    {
        if (!Active || RotationInterop.ManualLimitBreak.Waiting() || !NativeExecution.Capture(fresh: true).CanSubmit(false, 0)) return false;
        var pot = Potion();
        if (pot.Action == 0 || decision.Action != All.Items + pot.Action % 1000000 || !Risk(Player.Object!).Lethal) return false;
        var manager = ActionManager.Instance();
        if (manager == null || manager->GetActionStatus(ActionType.Item, pot.Action) != 0) return false;
        bool accepted = manager->UseAction(ActionType.Item, pot.Action, Player.Object!.GameObjectId, 65535);
        NativeExecution.ObserveResult(accepted); nextPotions = 0;
        AccordDiagnostics.DiagnosticLog.Event("Tank.Gunbreaker.Potion", () => new { Item = pot.Action, Accepted = accepted });
        return accepted;
    }
    internal static bool WaitingForRecovery(SelectionDecision decision) => Active &&
        (decision.Action == Variant.Cure || decision.Action == GNB.BrutalShell) &&
        Risk(Player.Object!).Lethal && ActionRoutes.Allowed(decision.Action) &&
        !NativeExecution.CanSubmit(decision.Action);
}
