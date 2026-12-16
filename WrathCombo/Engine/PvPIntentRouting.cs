using System;
using System.Collections.Generic;
using System.Linq;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using ECommons.GameFunctions;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.Native;
using WrathCombo.Extensions;
using WrathFork.Contract;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static class PvPIntentRouting
{
    internal const uint Offense=1_000_010, Defense=1_000_011, Support=1_000_012, Mechanic=1_000_013;
    internal const uint Release=1_000_014;
    internal const uint FullRotation=1_000_015;
    private static readonly PvPRequestState Requests=new();
    private static readonly Selection.AcceptedRelease acceptedRelease = new();
    private static uint evaluating;
    private static readonly PvPAreaChoice AreaChoice = new();
    private static bool automaticArea;
    private static bool previewArea, wasPvp;
    private static (uint Input, uint Action, ulong Target, long At) queue;
    internal static bool Explicit(CombatRequest kind) => Active && Kind(evaluating) == kind;
    private static (uint Job,ulong Character,ulong Target,long At,long Generation) healingRecipient;
    internal static bool Enabled => InPvP() && Options.Enabled(Feature.PvPIntentRoutes);
    internal static bool Active => Enabled && evaluating!=0;
    internal static bool DamageInput => Active && PvpMatch.Damage(evaluating);
    internal static bool Area => Active && (evaluating==All.AoEDPS || evaluating==FullRotation && automaticArea);
    internal static uint ReleaseAction(uint input)
    {
        if(!Enabled || !Player.Available || Player.IsDead)return 0;
        uint source=Options.Job switch {31=>29409,38=>29422,39=>29549,_=>0};
        bool combined = ExperimentalSelection.PvpScheduling && input == (Options.Job == 38 ? Mechanic : Offense) && source != 0;
        if(input!=Release && !combined)return 0;
        SelectionRuntime.BeginPreview(input);
        if(source==0)return All.Cease;
        uint result=OriginalHook(source);
        if (result == source) return combined ? 0 : All.Cease;
        return BoundRelease(input, source, result);
    }
    internal static uint BoundRelease(uint input, uint source, uint result)
    {
        if (result == source || result == 0) return All.Cease;
        var recipient = Svc.Objects.SearchById(acceptedRelease.Recipient);
        bool active = recipient != null && (Options.Job switch
        {
            31 => recipient.HasStatus(Combos.PvP.MCHPvP.Debuffs.Wildfire),
            39 => recipient.HasStatus(Combos.PvP.RPRPvP.Debuffs.DeathWarrant),
            38 => LocalPlayer.HasStatus(Combos.PvP.DNCPvP.Buffs.Acclaim) || LocalPlayer.HasStatus(Combos.PvP.DNCPvP.Buffs.HoningDance) || LocalPlayer.HasStatus(Combos.PvP.DNCPvP.Buffs.HoningOvation),
            _ => false,
        });
        if (!acceptedRelease.Valid(source, Environment.TickCount64, SelectionRuntime.Generation,
                recipient is not null && !recipient.IsDead() && recipient.IsTargetable, active))
            return All.Cease;
        if (!ActionRoutes.Allowed(source) || !ActionRoutes.Allowed(result)) return All.Cease;
        var row = Svc.Data.GetExcelSheet<Lumina.Excel.Sheets.Action>().GetRow(result);
        ulong delivery = row.CanTargetSelf && !row.CanTargetHostile ? LocalPlayer.GameObjectId : acceptedRelease.Recipient;
        if (row.CanTargetHostile && (recipient == null || !PvpTargetEligibility.CanDamage(result, recipient) ||
            !InActionRange(result, recipient))) return All.Cease;
        SelectionRuntime.BeginPreview(input);
        return SelectionRuntime.Publish(input, new(result, result, delivery, 0,
            "Release own accepted initiation", Environment.TickCount64, SelectionRuntime.Generation));
    }
    internal static bool Requested(CombatRequest kind) => Active &&
        (Kind(evaluating)==kind || Requests.Active(kind,Environment.TickCount64));
    private static CombatRequest? Kind(uint action) => action is >=Offense and <=Mechanic ? (CombatRequest)(action-Offense) : null;
    private static PvPIntentPolicy.Family[] Families => PvPIntentPolicy.Jobs.GetValueOrDefault(Options.Job) ?? [];
    internal static void Reset()
    {
        Requests.Reset(); acceptedRelease.Reset(); evaluating = 0; healingRecipient = default;
        AreaChoice.Reset(); automaticArea = previewArea = false; queue = default;
    }
    internal static void Tick()
    {
        CheckContext();
        if (Enabled && Options.Job == 30 && Player.Available && !Player.IsDead)
            AreaChoice.Tick(LocalPlayer.HasStatus(Combos.PvP.NINPvP.Buffs.ThreeMudra), Environment.TickCount64);
    }
    internal static void ConfirmRecipient(uint action,ulong target)
    {
        if((Enabled || PvpAllySelection.Active) && action==29243)healingRecipient=(Options.Job,Svc.PlayerState.ContentId,target,Environment.TickCount64,SelectionRuntime.Generation);
        if (Enabled && action == (Options.Job switch { 31 => 29409u, 38 => 29422u, 39 => 29549u, _ => 0u }))
            acceptedRelease.Confirm(action, Options.Job == 38 ? LocalPlayer.GameObjectId : target,
                Environment.TickCount64, SelectionRuntime.Generation);
        else if (acceptedRelease.Source != 0 && OriginalHook(acceptedRelease.Source) == action)
            acceptedRelease.Reset();
    }
    internal static Dalamud.Game.ClientState.Objects.Types.IGameObject? HealingRecipient =>
        healingRecipient.Job==Options.Job && healingRecipient.Character==Svc.PlayerState.ContentId &&
        healingRecipient.Generation==SelectionRuntime.Generation &&
        Environment.TickCount64-healingRecipient.At is >=0 and <15000
            ? Svc.Objects.FirstOrDefault(o=>o.GameObjectId==healingRecipient.Target):null;
    private static void CheckContext()
    {
        if (!InPvP() && !wasPvp) return;
        wasPvp = InPvP();
        if (Requests.Context(Options.Job, Svc.PlayerState.ContentId,
            Enabled && Player.Available && !Player.IsDead && Svc.ClientState.IsLoggedIn, Svc.ClientState.TerritoryType))
        {
            acceptedRelease.Reset(); AreaChoice.Reset(); previewArea = false; queue = default;
            if (!PvpAllySelection.Active || !Player.Available || Player.IsDead) healingRecipient = default;
        }
    }
    internal static IDisposable Enter(uint action)
    {
        CheckContext();
        var previous = (evaluating, automaticArea);
        bool automatic=Enabled && Options.Job==30 && Player.Available && !Player.IsDead &&
            Options.Enabled(Feature.PvPNinAutomaticArea);
        if(action==FullRotation)automaticArea=AreaChoice.Preview(automatic,
            automatic && LocalPlayer.HasStatus(Combos.PvP.NINPvP.Buffs.ThreeMudra),
            automatic && HasBattleTarget() && InActionRange(Combos.PvP.NINPvP.GokaMekkyaku)
                ? NumberOfEnemiesInRange(Combos.PvP.NINPvP.GokaMekkyaku,CurrentTarget):0, Environment.TickCount64);
        evaluating=Enabled && (action is All.SingleTargetDPS or All.AoEDPS or FullRotation || Kind(action)!=null) ? action:0;
        return new Scope(() =>
        {
            if (action == FullRotation) previewArea = automaticArea;
            (evaluating, automaticArea) = previous;
        });
    }
    private sealed class Scope(Action exit):IDisposable { public void Dispose()=>exit(); }
    internal static bool? Matches(uint action,CustomActionType type)
    {
        if(!Active || action!=evaluating)return null;
        return type==(Options.Job==30 && Area ? CustomActionType.AoEDPS:CustomActionType.SingleTargetDPS);
    }
    private static bool? Allows(PvPIntentPolicy.Family? family, Preset? preset = null, Feature? feature = null)
    {
        if (!Active || family == null) return null;
        if (Kind(evaluating) is { } requested) return family.Kind == requested;
        // A confirmed press only delegates the next step, never an entire family
        // (which can also contain movement, new commitments and limit breaks).
        uint start = Requests.Start(family.Kind, Environment.TickCount64);
        return PvPIntentPolicy.Continues(start, preset, feature) ? true : null;
    }
    internal static bool? PresetOverride(Preset preset)
    {
        if(!Active)return null;
        if(DamageInput && PvpMatch.Active && PvpMatch.PresetDecision(preset) is {} decision) return decision;
        if(PvPIntentPolicy.Actions.TryGetValue(preset,out var action) && !ActionRoutes.Allowed(action))return false;
        (Feature Feature, CombatRequest Kind)? common=preset switch
        {
            Preset.PvP_EmergencyHeals => (Feature.PvPCommonHealing, CombatRequest.Support),
            Preset.PvP_EmergencyGuard => (Feature.PvPCommonGuard, CombatRequest.Defense),
            Preset.PvP_QuickPurify => (Feature.PvPCommonPurify, CombatRequest.Defense),
            _ => null,
        };
        if(common is {} c)return Kind(evaluating) is {} request ? request==c.Kind : Options.Enabled(c.Feature);
        return Allows(Families.FirstOrDefault(f=>f.Presets.Contains(preset)), preset: preset);
    }
    internal static bool? FeatureOverride(Feature feature) => feature==Feature.PvPIntentRoutes || !Active ? null :
        feature==Feature.PvPWarRendInitiation && !PvpMatch.AllowEngage() ? false :
        Allows(Families.FirstOrDefault(f=>f.Features.Contains(feature)), feature: feature);
    internal static uint Filter(uint action)
    {
        if(!Active || Kind(evaluating) is not {} requested)return action;
        if(action==All.Cease)return action;
        // The job owns tactical choices. Never iterate arbitrary ready actions (LB,
        // movement, Guard, etc.) when the provider declined its own conditions.
        if (PvPIntentPolicy.Matches(Options.Job, requested, action, OriginalHook))
            return SelfTarget(action, requested);
        // Dedicated personal protection is an explicit early request even above
        // the automatic HP threshold. Never substitute shared Guard or Purify.
        if (requested == CombatRequest.Defense)
        {
            uint personal = Options.Job switch
            {
                19 => 29067, 21 => 29082, 32 => 29093, 37 => 41443, 34 => 29533,
                39 => 29552, 23 => 29400, 27 => 29670, 35 => 41496, _ => 0
            };
            if (personal != 0 && OriginalHook(personal) == personal &&
                ActionReadyForTarget(personal, LocalPlayer.GameObjectId)) return SelfTarget(personal, requested);
        }
        return All.Cease;
    }
    private static uint SelfTarget(uint action,CombatRequest kind) => kind==CombatRequest.Defense && action is 29093 or 41443 or 29670 or 29400
        ? action.Retarget(evaluating,LocalPlayer):action;
    internal static bool? CaptureArea(uint input, uint action)
    {
        if (action != 29507 || !Enabled || !Options.Enabled(Feature.PvPNinAutomaticArea)) return null;
        if (input == FullRotation) return previewArea;
        if (input != Mechanic) return null;
        return HasBattleTarget() && InActionRange(Combos.PvP.NINPvP.GokaMekkyaku) &&
            NumberOfEnemiesInRange(Combos.PvP.NINPvP.GokaMekkyaku, CurrentTarget) >= 2;
    }

    internal static void Submit(uint input, uint action, ulong target, ushort source, bool sent, bool queued, bool? area)
    {
        if (!Enabled) return;
        long now = Environment.TickCount64;
        if (queued) queue = (input, action, target, now);
        else if (sent && input == queue.Input && action == queue.Action) queue = default;
        Requests.Submit(Kind(input), action, now, source, sent, queued, area);
    }

    internal static bool Replay(uint input, ulong targetId, SelectionRuntime.PressScope press)
    {
        CheckContext();
        var q = queue;
        if (q.Action == 0 || q.Input is not (All.SingleTargetDPS or All.AoEDPS or FullRotation or Offense or Defense or Mechanic or Support or Release) ||
            input != q.Input && input != q.Action || Environment.TickCount64 - q.At is < 0 or > 3000) return true;
        if (q.Target != targetId && q.Target is not (0 or 0xE0000000)) return false;
        if (q.Input == Release && ReleaseAction(Release) != q.Action) return false;
        if (q.Action == 29537 && (targetId is 0 or 0xE0000000 ||
            !Svc.Objects.SearchById(targetId).HasStatus(Combos.PvP.SAMPvP.Debuffs.Kuzushi))) return false;
        if (targetId is not (0 or 0xE0000000))
        {
            var recipient = Svc.Objects.SearchById(targetId);
            if (recipient is null || recipient.IsDead() || !recipient.IsTargetable ||
                recipient.IsHostile() && !PvpTargetEligibility.CanDamage(q.Action, recipient) ||
                recipient.GameObjectId != LocalPlayer.GameObjectId && !InActionRange(q.Action, recipient)) return false;
        }
        if (!ActionReadyForTarget(q.Action, targetId)) return false;
        press.ReplayInput = input;
        press.ReplayAction = q.Action;
        return true;
    }

    internal static void QueueSent(uint action, ushort source)
    {
        if (action == 0) return;
        queue = default;
        Requests.QueueSent(action, source, Environment.TickCount64);
    }

    internal static void Interrupt(uint action) => Requests.Interrupt(action);

    internal static void Confirm(uint action, ushort source)
    {
        if (!Enabled) return;
        CheckContext();
        long now = Environment.TickCount64;
        if (Requests.Confirm(action, now, source) is { } area) AreaChoice.Confirm(area, now);
        if (Options.Job == 30 && action is 29508 or 29512 or 29510 or 29506 or 29504 or 29514)
            AreaChoice.Reset();
    }
}
