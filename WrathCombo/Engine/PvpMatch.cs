using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AccordDiagnostics;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using ECommons.DalamudServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using WrathCombo.Combos;
using WrathCombo.Combos.PvE;
using WrathCombo.Combos.PvP;
using WrathCombo.CustomComboNS;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static unsafe partial class PvpMatch
{
    internal static MatchMode Mode => Svc.ClientState.IsPvP ? PvpMatchPolicy.Mode(Svc.ClientState.TerritoryType) : MatchMode.None;
    internal static bool Active => Mode != MatchMode.None && PvPIntentRouting.Enabled;
    internal static bool Damage(uint input) => input is All.SingleTargetDPS or All.AoEDPS or PvPIntentRouting.FullRotation;
    private sealed record Unit(ulong Id, Vector3 Position, bool Hostile, bool Player, ulong Target,
        ulong Cast, float Health, uint Mp, bool Guarded, bool Marked, bool Stop)
    {
        internal int Focus, Exposure, Hits, Incoming;
        internal bool Threatening, Objective;
    }
    private static readonly List<Vector3> objectives=new();
    private static readonly Dictionary<ulong,Unit> units = new();
    private static readonly Dictionary<ulong,long> guards = new();
    private static readonly Queue<(long At,int Hp)> history = new();
    private static long refresh, logAt, guardUntil, manualUntil, nextAttempt, stickyUntil;
    private static ulong sticky, ownTarget;
    private static (ulong Self, uint Job, uint Map) context;
    private static Threat threat;
    private static bool engaged;
    private static Rescue last;
    private static long lastTargetLog;
    private static ulong loggedTarget;
    private static readonly HashSet<uint> attackSigns = new(), stopSigns = new();
    private static bool Protected(IBattleChara a) => a.HasStatus(PvPCommon.Buffs.Guard,true) ||
        a.HasStatus(PvPCommon.Buffs.WeakenedGuard,true);
    private static bool Controlled(IGameObject actor) =>
        actor.HasStatus(PvPCommon.Debuffs.Stun,true) || actor.HasStatus(PvPCommon.Debuffs.Silence,true) ||
        actor.HasStatus(PvPCommon.Debuffs.DeepFreeze,true) || actor.HasStatus(PvPCommon.Debuffs.MiracleOfNature,true);
    private static bool Snared(IGameObject actor) =>
        actor.HasStatus(PvPCommon.Debuffs.Bind,true) || actor.HasStatus(PvPCommon.Debuffs.Heavy,true);

    internal static uint Cleanse(uint input,uint action,bool allowSelf)
    {
        if (!PvpAllySelection.Active || !ActionRoutes.Allowed(action)) return 0;
        bool Eligible(IBattleChara actor) => (allowSelf || actor.GameObjectId!=Player.Object!.GameObjectId) &&
            !actor.HasStatus(PvPCommon.Buffs.Resilience,true) && (Controlled(actor) || Snared(actor));
        var ally=PvpAllySelection.Resolve(action,Eligible);
        if (ally==null || !ActionReadyForTarget(action,ally.GameObjectId)) return 0;
        return PvpAllySelection.Publish(input,action,ally,"PvP removable control");
    }

    private static void Refresh()
    {
        long now = Environment.TickCount64;
        var self = Player.Object!;
        var key = (self.GameObjectId, (uint)Player.Job, (uint)Svc.ClientState.TerritoryType);
        if (key != context)
        {
            context = key;
            execution.ClearRetry();
            history.Clear(); guards.Clear(); units.Clear();
            sticky = ownTarget = candidate = 0;
            refresh = guardUntil = manualUntil = nextAttempt = stickyUntil = 0;
        }
        if (now < refresh) return;
        using var timing = PerformanceTimings.Measure(TimedPath.PvpSnapshot);
        if (Svc.Targets.Target?.GameObjectId != ownTarget) ownTarget = 0;
        refresh = now + (Mode == MatchMode.Frontline ? 120 : 75);
        units.Clear(); attackSigns.Clear(); stopSigns.Clear();
        var marks = MarkingController.Instance();
        if (marks != null)
            for (int i=0; i<marks->Markers.Length && i<17; i++)
            {
                uint id = marks->Markers[i].ObjectId;
                if (id is 0 or 0xE0000000) continue;
                if (i < 5 || i >= 14) attackSigns.Add(id);
                if (i is 8 or 9) stopSigns.Add(id);
            }
        var mode=Mode;
        objectives.Clear();
        foreach (var actor in Svc.Objects.GetBattleCharas(searchNonNetwork: mode==MatchMode.Conflict))
        {
            if (actor is IBattleNpc npc && PvpMatchPolicy.Objective(mode,npc.NameId) &&
                (mode==MatchMode.Conflict || actor.IsTargetable && !actor.IsDead))
                objectives.Add(actor.Position);
            if (actor.IsDead || !actor.IsTargetable || actor.MaxHp == 0) continue;
            if (actor is not IPlayerCharacter && mode==MatchMode.Conflict) continue;
            bool hostile = actor.IsHostile();
            if (!hostile && actor is not IPlayerCharacter) continue;
            ulong id = actor.GameObjectId;
            units[id] = new(id, actor.Position, hostile, actor is IPlayerCharacter, actor.TargetObjectId,
                actor.IsCasting ? actor.CastTargetObjectId : 0, (float)actor.CurrentHp/actor.MaxHp, actor.CurrentMp,
                Protected(actor) || actor.HasStatus(VPRPvP.Buffs.HardenedScales,true) || PvPCommon.TargetImmuneToDamage(false,actor),
                attackSigns.Contains(actor.EntityId),stopSigns.Contains(actor.EntityId));
        }
        int enemies=0, allies=0, focus=0, casting=0;
        foreach (var a in units.Values)
        {
            if (a.Id == self.GameObjectId || !a.Player) continue;
            float d = Vector3.DistanceSquared(a.Position,self.Position);
            if (a.Hostile)
            {
                foreach (var point in objectives)
                    if (Vector3.DistanceSquared(point,a.Position)<= (mode==MatchMode.Conflict ? 36 : 144)) { a.Objective=true; break; }
                if (d <= 225) enemies++;
                if (d <= 1225 && a.Target == self.GameObjectId) focus++;
                if (d <= 1225 && a.Cast == self.GameObjectId) casting++;
                if (units.TryGetValue(a.Target,out var victim) && !victim.Hostile)
                { victim.Incoming++; a.Threatening = true; }
                if (d>1600) continue;
                foreach (var b in units.Values)
                {
                    if (a.Id == b.Id || !b.Player) continue;
                    float distance = Vector3.DistanceSquared(a.Position,b.Position);
                    if (distance <= 100) a.Exposure += b.Hostile ? 1 : -1;
                    if (distance <= 25 && b.Hostile && !b.Guarded) a.Hits++;
                }
            }
            else
            {
                if (d <= 400) allies++;
                if (units.TryGetValue(a.Target,out var enemy) && enemy.Hostile) enemy.Focus++;
            }
        }
        while (history.TryPeek(out var sample) && sample.At < now-1100) history.Dequeue();
        history.Enqueue((now,(int)self.CurrentHp));
        int lost = history.Max(v=>v.Hp)-(int)self.CurrentHp;
        engaged = InCombat() || focus > 0 || casting > 0 || lost > 0;
        bool Has(ushort status) => self.HasStatus(status,true);
        threat = new((int)self.CurrentHp,(int)self.MaxHp,(int)self.CurrentMp,lost,focus,casting,allies,enemies,
            Protected(self) || now < guardUntil,
            Controlled(self), Snared(self),
            Options.Job == 34 && Has(SAMPvP.Buffs.Chiten),
            Has(PLDPvP.Buffs.HallowedGround) || Has(DRKPvP.Buffs.UndeadRedemption) ||
            Has(DRGPvP.Buffs.SkyHigh) || Has(VPRPvP.Buffs.HardenedScales));
    }

    internal static void Tick()
    {
        if (!Active || !Player.Available || Player.IsDead)
        {
            if (context.Self != 0) { context=default; units.Clear(); guards.Clear(); history.Clear(); guardUntil=0; }
            return;
        }
        Refresh();
    }

    internal static void Effect(ulong source,uint action)
    {
        if (action != PvPCommon.Guard || !Active || !Player.Available) return;
        guards[source] = Environment.TickCount64;
        if (source == Player.Object!.GameObjectId) guardUntil = Environment.TickCount64 + 500;
    }
    internal static void Manual(uint action)
    {
        if (SelectionRuntime.Automatic || !Active || !Player.Available) return;
        execution.ClearRetry();
        manualUntil = Environment.TickCount64 + (action == PvPCommon.Guard ? 550 : 350);
    }
    internal static void Sent(uint action,ulong target)
    {
        if (context.Self!=0 && units.TryGetValue(target,out var victim) && victim.Hostile)
        {
            sticky=target;
            stickyUntil=Environment.TickCount64+1400;
        }
        if (action != PvPCommon.Guard || !Active) return;
        guardUntil = Environment.TickCount64 + 450;
        DiagnosticLog.Event("PvP.GuardSent",()=>new { guardUntil });
    }

    internal static bool AllowEngage()
    {
        if (!SelectionRuntime.Automatic || !PvPIntentRouting.DamageInput || !Active) return true;
        return units.TryGetValue(SelectionRuntime.EvaluationTarget?.GameObjectId ?? Svc.Targets.Target?.GameObjectId ?? 0,out var u)
            && !u.Guarded && PvpMatchPolicy.Commit(Mode,Vector3.Distance(Player.Position,u.Position),u.Exposure,threat,false);
    }

    internal static uint Emergency(uint input)
    {
        if (input<1_000_000 || !PvPIntentRouting.Active || !Active || !Player.Available || Player.IsDead) return 0;
        if (!Damage(input)) return Protected(Player.Object!) || Environment.TickCount64<guardUntil ? All.Cease : 0;
        using var timing = PerformanceTimings.Measure(TimedPath.PvpSurvival);
        Refresh();
        var self=Player.Object!;
        bool Has(ushort status)=>self.HasStatus(status,true);
        long now=Environment.TickCount64;
        bool hold = Protected(self) || now < guardUntil;
        var t=threat with { Hp=(int)self.CurrentHp, Mp=(int)self.CurrentMp, Guarded=hold,
            HardControl=Controlled(self), Snared=Snared(self) };
        bool Ready(uint id)=>ActionRoutes.Allowed(id) && ActionReadyForTarget(id,self.GameObjectId);
        bool purify = (t.HardControl || t.Snared) && Options.Enabled(Feature.PvPCommonPurify) &&
            !Has(PvPCommon.Buffs.Resilience) && Ready(PvPCommon.Purify);
        bool guard = engaged && Options.Enabled(Feature.PvPCommonGuard) && !Has(PvPCommon.Debuffs.Unguarded) &&
            !Has(WARPvP.Buffs.InnerRelease) && Ready(PvPCommon.Guard);
        bool heal = t.Hp < t.Max && Options.Enabled(Feature.PvPCommonHealing) && Ready(PvPCommon.Recuperate);
        var decision = PvpMatchPolicy.Decide(Mode,t,purify,guard,heal);
        if (decision != last || now >= logAt && engaged)
        {
            last=decision; logAt=now+500;
            DiagnosticLog.Event("PvP.Survival",()=>new { Mode=Mode.ToString(), Threat=t, purify, guard, heal,
                Decision=decision.ToString(), Objectives=objectives.Count, SelectionRuntime.Automatic, SelectionRuntime.HandlingPress });
        }
        uint action=decision switch { Rescue.Purify=>PvPCommon.Purify, Rescue.Guard=>PvPCommon.Guard,
            Rescue.Recover=>PvPCommon.Recuperate, Rescue.HoldGuard=>All.Cease, _=>0u };
        if (action == 0) return 0;
        SelectionRuntime.BeginPreview(input);
        if (action == All.Cease) return action;
        return SelectionRuntime.Publish(input,new(action,action,self.GameObjectId,0,"PvP "+decision,now,SelectionRuntime.Generation));
    }
}
