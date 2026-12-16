using System;
using System.Numerics;
using AccordDiagnostics;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Core;
using WrathCombo.Engine.Selection;
using WrathCombo.Combos.PvE;
using WrathCombo.Combos.PvP;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static unsafe partial class PvpMatch
{
    private static readonly MatchExecution execution=new();
    private static bool DisplayActive => Svc.Condition[Dalamud.Game.ClientState.Conditions.ConditionFlag.PvPDisplayActive];
    internal static void ResetExecution() => execution.Reset();
    internal static void DutyStarted(Dalamud.Game.DutyState.IDutyStateEventArgs args) => ResetExecution();
    internal static void DutyCompleted(Dalamud.Game.DutyState.IDutyStateEventArgs args)
    {
        if (args.TerritoryType.RowId==Svc.ClientState.TerritoryType && Mode!=MatchMode.None) execution.Complete();
    }

    internal static bool MaySubmit(uint action,ulong target,out uint status)
    {
        status=0;
        if (!SelectionRuntime.Automatic || !Active) return true;
        if (!execution.CanRun(DisplayActive)) return DiagnosticLog.Reject("PvP results active");
        status=ActionManager.Instance()->GetActionStatus(ActionType.Action,action,target,
            checkRecastActive:false,checkCastingActive:false);
        if (execution.Ready(action,target,status,Environment.TickCount64)) return true;
        return DiagnosticLog.Reject("PvP unchanged rejection retry delay");
    }

    internal static void RecordAttempt(uint action,ulong target,uint status,bool accepted)
    {
        if (!SelectionRuntime.Automatic || !Active) return;
        execution.Result(action,target,status,Environment.TickCount64,accepted);
        DiagnosticLog.Event("PvP.Submission",()=>new {action,target,status,accepted});
    }

    private static ulong excluded, candidate;
    private static bool deliberate;
    private static long acquired;
    internal static uint? RetryAction { get; private set; }
    internal static bool Ranking => PvPIntentRouting.DamageInput && Active && ExperimentalSelection.ActiveTargets;
    internal static bool Begin(uint input)
    {
        if (!Damage(input) || !Active) return false;
        excluded = 0;
        RetryAction = null;
        deliberate = false;
        return true;
    }
    internal static void Reject(uint action, ulong? id)
    {
        if (!PvpMatchPolicy.CanRetry(id,excluded,deliberate,ExperimentalSelection.Fallback,SelectionRuntime.Automatic)) return;
        excluded = id.GetValueOrDefault();
        RetryAction = action;
    }
    internal static bool Retry()
    {
        if (!RetryAction.HasValue) return false;
        DiagnosticLog.Event("PvP.Reevaluate",()=>new { excluded, RetryAction });
        return true;
    }
    internal static bool Owns(ulong? id) => id != null && ownTarget == id && Active;
    internal static void Followed(ulong id) { if (Active) ownTarget=id; }

    internal static TargetDecision Choose(TargetSelectionInput view, ulong? hard, uint root)
    {
        using var timing = PerformanceTimings.Measure(TimedPath.PvpRanking);
        Refresh();
        if (hard != ownTarget) ownTarget=0;
        long now = Environment.TickCount64;
        ulong best=0;
        double high=double.NegativeInfinity;
        bool auto=SelectionRuntime.Automatic;
        bool manualOverride=false;
        var mode=Mode;
        foreach(var actor in view.Candidates)
        {
            if (!actor.Eligible || actor.Id==excluded || !units.TryGetValue(actor.Id,out var u) || !u.Hostile) continue;
            float distance=Vector3.Distance(view.Caster,actor.Position);
            if (distance > view.Action.Range+actor.Radius+view.CasterRadius) continue;
            int priority=0;
            int order=100;
            foreach(var o in view.Overrides)
            {
                if(o.Id==actor.Id && (!auto || ownTarget!=actor.Id)) { priority=order; break; }
                order--;
            }
            if (auto && hard==actor.Id && ownTarget!=actor.Id && priority==0) priority=50;
            if (priority==0 && (!view.Policy.Automatic || u.Stop || !u.Player)) continue;
            if (u.Guarded && (auto || priority==0)) continue;
            var target=new MatchTarget(distance,u.Health,u.Mp,u.Focus,u.Exposure,u.Hits,u.Marked,u.Stop,
                sticky==actor.Id && now<stickyUntil,u.Threatening,guards.TryGetValue(u.Id,out var spent) && now-spent is >4000 and <29000,
                u.Objective,u.Player);
            double score=priority*20000d+PvpMatchPolicy.Score(mode,target);
            if(score>high || score==high && actor.Id<best)
            {
                best=actor.Id; high=score; manualOverride=priority>0;
            }
        }
        if(!auto && excluded==0 && !view.Policy.FallbackOnInvalidOverride && view.Overrides.Length>0 &&
            best!=view.Overrides[0].Id) best=0;
        deliberate=manualOverride;
        if (candidate!=best) { candidate=best; acquired=now; }
        if (loggedTarget!=best || engaged && now-lastTargetLog>1000)
        {
            loggedTarget=best; lastTargetLog=now;
            DiagnosticLog.Event("PvP.Target",()=>new { Mode=mode.ToString(),root,hard,best,auto,deliberate,excluded,
                Score=best==0?0:high,Count=view.Candidates.Length, Objective=units.TryGetValue(best,out var picked) && picked.Objective,
                Focus=picked?.Focus, Exposure=picked?.Exposure, Hits=picked?.Hits, Marked=picked?.Marked, Reason=best==0?"no eligible target":deliberate?"override":"ranked" });
        }
        return best==0 ? TargetDecision.None("PvP no eligible target") :
            TargetSelection.Select(view with { Overrides=[new(TargetSource.Explicit,best)] });
    }

    internal static bool? PresetDecision(Preset preset)
    {
        if (preset is Preset.PvP_EmergencyHeals or Preset.PvP_EmergencyGuard or Preset.PvP_QuickPurify or
            Preset.WHMPvP_AfflatusPurgation or Preset.MNKPvP_Burst_Meteodrive or Preset.NINPvP_ST_SeitonTenchu or
            Preset.NINPvP_AoE_SeitonTenchu or Preset.SAMPvP_Zantetsuken or Preset.MCHPvP_BurstMode_MarksmanSpite) return false;
        uint action = preset switch
        {
            Preset.PLDPvP_Rampart or Preset.WARPvP_Rampart or Preset.GNBPvP_Rampart or Preset.DRKPvP_Rampart => 43244,
            Preset.WHMPvP_Diabrosis or Preset.SCHPvP_Diabrosis or Preset.ASTPvP_Diabrosis or Preset.SGEPvP_Diabrosis => 43257,
            Preset.BRDPvP_Eagle or Preset.MCHPvP_Eagle or Preset.DNCPvP_Eagle => 43251,
            Preset.MNKPvP_Smite or Preset.DRGPvP_Smite or Preset.NINPvP_Smite or Preset.SAMPvP_Smite or
                Preset.RPRPvP_Smite or Preset.VPRPvP_Smite => 43248,
            Preset.BLMPvP_PhantomDart or Preset.RDMPvP_PhantomDart or Preset.SMNPvP_PhantomDart or Preset.PCTPvP_PhantomDart => 43291,
            _ => 0
        };
        if (action!=0)
            return Mode==MatchMode.Frontline && ExperimentalSelection.AutoRoleMechanics && ActionRoutes.Allowed(action);
        bool dash = preset is Preset.PLDPvP_Intervene or Preset.WARPvP_BurstMode_Onslaught or Preset.DRKPvP_Plunge or
            Preset.GNBPvP_RoughDivide or Preset.WHMPvP_Seraph_Strike or Preset.MNKPvP_Burst_Thunderclap or
            Preset.DRGPvP_HighJump or Preset.SAMPvP_Soten or Preset.VPRPvP_Slither or Preset.SMNPvP_BurstMode_CrimsonCyclone or
            Preset.RDMPvP_Corps or Preset.RDMPvP_Displacement;
        bool starter = preset is Preset.MCHPvP_BurstMode_Wildfire or Preset.SCHPvP_ChainStratagem or
            Preset.RPRPvP_Burst_ArcaneCircle or Preset.NINPvP_ST_Bunshin or Preset.NINPvP_AoE_Bunshin or
            Preset.PLDPvP_Imperator or Preset.SAMPvP_Meikyo or Preset.MNKPvP_Burst_RisingPhoenix;
        if (!SelectionRuntime.Automatic) dash=false;
        if(!dash && !starter) return null;
        if(!units.TryGetValue(SelectionRuntime.EvaluationTarget?.GameObjectId ?? Svc.Targets.Target?.GameObjectId ?? 0,out var u))
            return dash ? false : null;
        if (dash && (u.Guarded || !(preset==Preset.RDMPvP_Displacement
            ? SafeLanding(u,true)
            : PvpMatchPolicy.Commit(Mode,Vector3.Distance(Player.Position,u.Position),u.Exposure,threat,false)))) return false;
        if(starter && (u.Guarded || Environment.TickCount64-acquired<1800 &&
            !PvpMatchPolicy.Burst(Mode,u.Health,u.Focus,u.Marked,u.Hits,u.Guarded))) return false;
        return null;
    }

    internal static int Threshold(string key,int value) =>
        context.Self!=0 && PvPIntentRouting.Active && Active ? PvpMatchPolicy.Threshold(key,value,PvpMatchPolicy.Pressure(Mode,threat)) : value;

    internal static float AllyHealth(ulong id,float hp) =>
        units.TryGetValue(id,out var ally) && !ally.Hostile ? PvpMatchPolicy.AllyHealth(hp,ally.Incoming) : hp;

    internal static void Run()
    {
        if (!Active || AutomationOwnership.PvpTerritory!=Svc.ClientState.TerritoryType) return;
        if (!execution.CanRun(DisplayActive)) { DiagnosticLog.Exit("PvP match ended or results active"); return; }
        Refresh();
        long now=Environment.TickCount64;
        var player=Player.Object!;
        var manager=ActionManager.Instance();
        if (now<nextAttempt) return;
        if (now<manualUntil) { DiagnosticLog.Exit("PvP manual input priority"); return; }
        if (player.IsCasting || manager->AnimationLock>0) { DiagnosticLog.Exit("PvP cast or animation lock"); return; }
        if (Protected(player) || now<guardUntil) { DiagnosticLog.Exit("PvP Guard protected"); return; }
        if (!engaged) { DiagnosticLog.Exit("PvP waiting for engagement"); return; }
        nextAttempt=now+100;
        uint input=PvPIntentRouting.FullRotation;
        // Require actual engagement for offense. In pre-combat only submit a validated self rescue.
        if (!InCombat())
        {
            using var route=PvPIntentRouting.Enter(input);
            uint action=Emergency(input);
            if (action is 0 or All.Cease) return;
            bool saved=manager->UseAction(ActionType.Action,action,player.GameObjectId);
            DiagnosticLog.Event("PvP.SelfRescue",()=>new {action,saved});

            return;
        }
        bool accepted=manager->UseAction(ActionType.Action,input,Svc.Targets.Target?.GameObjectId ?? 0xE0000000);
        DiagnosticLog.Event("PvP.Attempt",()=>new { input,accepted,candidate,Mode=Mode.ToString() });
    }
}
