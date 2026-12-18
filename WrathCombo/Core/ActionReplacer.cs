#region

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Hooking;
using ECommons;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameHelpers;
using ECommons.Throttlers;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using WrathCombo.Combos.PvE;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Data;
using WrathCombo.Data.BattleData;
using WrathCombo.Extensions;
using WrathCombo.Services;
using static WrathCombo.CustomComboNS.Functions.Jobs;

#endregion

namespace WrathCombo.Core;

/// <summary> This class facilitates action+icon replacement. </summary>
internal sealed class ActionReplacer : IDisposable
{
    public delegate uint GetActionDelegate(IntPtr actionManager, uint actionID);

    public readonly List<CustomCombo> CustomCombos;
    public readonly Hook<GetActionDelegate> getActionHook;
    public bool ActionReplacingEnabled => getActionHook.IsEnabled;
    private readonly Hook<IsActionReplaceableDelegate> isActionReplaceableHook;

    public readonly Dictionary<uint, uint> LastActionInvokeFor = [];
    private readonly Dictionary<uint, uint> automaticActions = [];
    internal void RecordActionInvoke(uint input, uint action) =>
        (Engine.SelectionRuntime.Automatic ? automaticActions : LastActionInvokeFor)[input] = action;
    internal bool TryGetLastAction(uint input, out uint action) =>
        (Engine.SelectionRuntime.Automatic ? automaticActions : LastActionInvokeFor).TryGetValue(input, out action);
    internal void ClearActionCache() { LastActionInvokeFor.Clear(); automaticActions.Clear(); idleIcons.Clear(); }
    private readonly Dictionary<uint, (uint Action, Job Job, uint Territory, int Level)> idleIcons = [];
    internal void RememberIdleIcon(uint input, uint action)
    {
        if (!Engine.SelectionRuntime.Automatic) idleIcons[input] = (action, Player.Job, Svc.ClientState.TerritoryType, Player.Level);
    }
    private uint DisplayAction(uint input, uint result) =>
        (result == All.Cease || result == input && Engine.PveIntentRouting.IsDamageButton(input)) && !Engine.SelectionRuntime.HandlingPress && !Engine.SelectionRuntime.Automatic &&
        idleIcons.TryGetValue(input, out var icon) && icon.Job == Player.Job && icon.Level == Player.Level &&
        icon.Territory == Svc.ClientState.TerritoryType && Engine.SelectionRuntime.IdleDamageDisplayAllowed
            ? icon.Action : result;

    /// <summary>
    ///     Critical for the hook, do not remove or modify.
    /// </summary>
    // ReSharper disable once FieldCanBeMadeReadOnly.Local
    private IntPtr _actionManager = IntPtr.Zero;

    /// <summary> Initializes a new instance of the <see cref="ActionReplacer" /> class. </summary>
    public ActionReplacer()
    {
        CustomCombos = Assembly.GetAssembly(typeof(CustomCombo))!.GetTypes()
            .Where(t => !t.IsAbstract && t.BaseType == typeof(CustomCombo))
            .Select(Activator.CreateInstance)
            .Cast<CustomCombo>()
            .OrderByDescending(x => x.Preset)
            .ToList();

        // ReSharper disable once RedundantCast
        // Must keep the nint cast
        getActionHook = Svc.Hook.HookFromAddress<GetActionDelegate>((nint)ActionManager.Addresses.GetAdjustedActionId.Value, GetAdjustedActionDetour);
        isActionReplaceableHook = Svc.Hook.HookFromAddress<IsActionReplaceableDelegate>(Service.Address.IsActionIdReplaceable, IsActionReplaceableDetour);

        if (Service.Configuration.ActionChanging)
        {
            getActionHook.Enable();
            isActionReplaceableHook.Enable();
        }
    }

    public void Dispose()
    {
        getActionHook.Disable();
        getActionHook.Dispose();
        isActionReplaceableHook.Disable();
        isActionReplaceableHook.Dispose();
    }

    private ulong IsActionReplaceableDetour(uint actionID)
    {
        if (actionID >= All.SingleTargetDPS && Service.Configuration.CustomActionSettings.AlwaysShowIcon)
            return 0;

        return 1;
    }

    /// <summary> Calls the original hook. </summary>
    /// <param name="actionID"> Action ID. </param>
    /// <returns> The result from the hook. </returns>
    internal uint OriginalHook(uint actionID) =>
        getActionHook.Original(_actionManager, actionID);

    public void EnableActionReplacingIfRequired()
    {
        if (Service.Configuration.ActionChanging)
            Service.ActionReplacer.getActionHook.Enable();
    }

    public void DisableActionReplacingIfRequired()
    {
        Service.ActionReplacer.getActionHook.Disable();
    }

#pragma warning disable CS1573
    /// <summary>
    ///     Throttles access to <see cref="GetAdjustedAction(uint)" />.
    /// </summary>
    /// <param name="actionID">The action a combo replaces.</param>
    /// <returns>The action a combo returns.</returns>
    /// <remarks>
    ///     The <see langword="IntPtr" /> parameter is necessary for the hook
    ///     delegate, but is not used in the method.<br />
    ///     Do not remove or modify the <see langword="IntPtr" /> parameter.
    /// </remarks>
    private uint GetAdjustedActionDetour(IntPtr _, uint actionID)
    {
        using var timing = AccordDiagnostics.PerformanceTimings.Measure(AccordDiagnostics.TimedPath.Preview);
        if (actionID is Engine.EmergencyRotation.Single or Engine.EmergencyRotation.Area) return actionID;
        if (Engine.AutomationOwnership.ExternalAction) return OriginalHook(actionID);
        uint replay = Engine.SelectionRuntime.QueuedReplacement(actionID);
        if (replay != 0) return replay;
        try
        {
            // A validated targetless result must bypass the icon cache as well as rotation replacement.
            if (Engine.RotationBehaviour.CheckedAction == actionID) return OriginalHook(actionID);
            if (FilteredCombos is null)
                UpdateFilteredCombos();

            // Bail if not wanting to replace actions in this manner
            if (!Player.Available || !Svc.ClientState.IsLoggedIn || !GenericHelpers.IsScreenReady() ||
                Svc.Condition[ConditionFlag.BetweenAreas] || Svc.Condition[ConditionFlag.BetweenAreas51])
                return OriginalHook(actionID);

            // Automatic selection owns fresh action/recipient decisions. It must
            // neither consume a manual icon result nor write its movement/urgency
            // rejection into the manual preview's throttle or cache.
            if (Engine.SelectionRuntime.Automatic)
            {
                uint automaticAction = GetAdjustedAction(actionID);
                RecordActionInvoke(actionID, automaticAction);
                return automaticAction;
            }

            // Only refresh manual previews every so often.
            if (!Engine.SelectionRuntime.ConsumePressRefresh() && !EzThrottler.Throttle("Actions" + actionID,
                    Service.Configuration.Throttle) && LastActionInvokeFor.TryGetValue(actionID, out var cached))
                return DisplayAction(actionID, cached);

            // Actually get the action
            idleIcons.Remove(actionID);
            LastActionInvokeFor[actionID] = GetAdjustedAction(actionID);
            return DisplayAction(actionID, LastActionInvokeFor[actionID]);
        }
        catch (Exception e)
        {
            e.Log();
            return actionID;
        }
    }
#pragma warning restore CS1573

    /// <summary>
    ///     Replaces an action with the result from a combo.
    /// </summary>
    /// <param name="actionID">The action a combo replaces.</param>
    /// <returns>The action a combo returns.</returns>
    private unsafe uint GetAdjustedAction(uint actionID)
    {
        bool match = Engine.PvpMatch.Begin(actionID);
        uint result = ResolveAdjustedAction(actionID);
        if (match && result == All.Cease && Engine.PvpMatch.Retry())
            result = ResolveAdjustedAction(actionID);
        Engine.TestingApi.Observe("Selection", actionID, result);
        return result;
    }

    private unsafe uint ResolveAdjustedAction(uint actionID)
    {
        try
        {
            if (ClassLocked() ||
                Player.Object is null ||
                !GenericHelpers.IsScreenReady() ||
                !Svc.ClientState.IsLoggedIn ||
                (DisabledJobsPVE.Any(x => x == Player.Job) && !Svc.ClientState.IsPvP) ||
                (DisabledJobsPVP.Any(x => x == Player.Job) && Svc.ClientState.IsPvP))
                return OriginalHook(actionID);

            if (actionID == Engine.TankPull.Button) return Engine.TankPull.Preview();
            using var intent = Engine.PvPIntentRouting.Enter(actionID);
            using var adaptive = Engine.PveIntentRouting.Enter(actionID, UseSyncedSingle(actionID));
            var route = Engine.ActionRoutes.For(actionID);
            if (route?.Direct == true) return OriginalHook(route.Target == 0 ? actionID : route.Target);
            using var actionRoute = new WrathFork.Contract.ActionRouteContext(route);
            var emergency = Engine.PvpMatch.Emergency(actionID);
            if (emergency != 0) return emergency;
            var release=Engine.PvPIntentRouting.ReleaseAction(actionID);
            if(release!=0)return Service.Configuration.PenaltyPause>0 && CustomComboFunctions.PlayerHasActionPenalty(false) ? All.Cease:release;
            var protection = Engine.IntentRouting.Protection(actionID);
            if (protection != 0 && Engine.ActionRoutes.Allowed(protection) &&
                !(Service.Configuration.BlockSpellOnMove && ActionManager.GetAdjustedCastTime(ActionType.Action, protection) > 0 && CustomComboFunctions.TimeMoving.Ticks > 0) &&
                !(Service.Configuration.PenaltyPause > 0 && CustomComboFunctions.PlayerHasActionPenalty(false)))
                return protection;

            foreach (CustomCombo? combo in FilteredCombos)
            {
                if (combo.TryInvoke(actionID, out uint newActionID))
                {
                    if ((Service.Configuration.BlockSpellOnMove &&
                        ActionManager.GetAdjustedCastTime(ActionType.Action, newActionID) > 0 &&
                        CustomComboFunctions.TimeMoving.Ticks > 0) || (Service.Configuration.PenaltyPause > 0 && CustomComboFunctions.PlayerHasActionPenalty(false)))
                    {
                        return All.Cease;
                    }

                    var selected = Engine.ActionRoutes.Filter(newActionID);
                    if (selected == All.Cease && !idleIcons.ContainsKey(actionID))
                        RememberProviderStarter(actionID, combo);
                    Engine.PveIntentRouting.RecordResult(actionID, selected);
                    return selected;
                }
            }

            // Some enabled rotations decline the input entirely when no enemy exists.
            if (Engine.PveIntentRouting.IsDamageButton(actionID) && Engine.SelectionRuntime.IdleDamageDisplayAllowed)
                foreach (var combo in FilteredCombos)
                    if (CustomComboFunctions.IsEnabled(combo.Preset) && RememberProviderStarter(actionID, combo)) break;

            return Engine.PvPIntentRouting.Active || actionID == Engine.PveIntentRouting.FullRotation ? All.Cease : Engine.ActionRoutes.Filter(OriginalHook(actionID));
        }

        catch (Exception ex)
        {
            Svc.Log.Error(ex, "Preset error");
            return OriginalHook(actionID);
        }
    }

    private readonly HashSet<uint> areaInputs = [];
    private readonly List<CustomCombo> damageProviders = [];

    private bool UseSyncedSingle(uint input)
    {
        if (input != All.AoEDPS && !areaInputs.Contains(input) ||
            Svc.ClientState.IsPvP || Engine.SelectionRuntime.Automatic || Engine.EmergencyRotation.Resolving ||
            Player.Job == Job.BLU || (uint)Player.Job == 43) return false;
        bool custom = Native.CustomActionHelper.CustomActionEnabled(Native.CustomActionType.AoEDPS);
        if (custom != (input == All.AoEDPS)) return false;

        bool area = false, single = false;
        foreach (var combo in damageProviders)
        {
            var info = combo.Preset.Attributes();
            if (info.ReplaceSkill?.ActionIDs is not { Count: > 0 } roots ||
                !CustomComboFunctions.IsEnabled(combo.Preset)) continue;
            if (info.AutoAction!.IsAoE)
            {
                if (!custom && !roots.Contains(input)) continue;
                // Check every declared rank. An unavailable upgrade alone
                // does not mean the whole AoE rotation is unavailable.
                if (roots.Any(CustomComboFunctions.ActionLearned)) return false;
                area = true;
            }
            else if (!single)
                single = roots.Any(CustomComboFunctions.ActionLearned);
        }
        return area && single && (CustomComboFunctions.InCombat() || CustomComboFunctions.HasBattleTarget());
    }

    private bool RememberProviderStarter(uint input, CustomCombo combo)
    {
        if (!Engine.SelectionRuntime.IdleDamageDisplayAllowed) return false;
        var preset = combo.Preset.Attributes();
        if (preset.IsPvP || preset.AutoAction is not { IsHeal: false } damage ||
            preset.ReplaceSkill?.ActionIDs is not { Count: > 0 } roots) return false;
        var type = damage.IsAoE ? Native.CustomActionType.AoEDPS : Native.CustomActionType.SingleTargetDPS;
        bool virtualInput = Engine.PveIntentRouting.IsDamageButton(input);
        bool matches = Engine.PveIntentRouting.Matches(input, type) ??
            (Native.CustomActionHelper.CustomActionEnabled(type) ? input == Native.CustomActionHelper.GetActionId(type) : roots.Contains(input));
        if (!matches) return false;
        foreach (var root in roots)
        {
            if (!virtualInput && root != input) continue;
            var icon = OriginalHook(root);
            if (icon == 0 || icon >= All.SingleTargetDPS || !CustomComboFunctions.ActionLearned(icon) ||
                !Engine.ActionRoutes.Allowed(root) || !Engine.ActionRoutes.Allowed(icon) ||
                Player.Job == Job.BLU && !CustomComboFunctions.IsSpellActive(root)) continue;
            RememberIdleIcon(input, icon);
            return true;
        }
        return false;
    }

    internal static bool DisableJobCheck = false;

    /// <summary>
    ///     Checks if the player could be on a job instead of a class.
    /// </summary>
    /// <returns>
    ///     <see langword="true" /> if the user could be on a job instead.
    /// </returns>
    public static unsafe bool ClassLocked()
    {
        if (DisableJobCheck) return false;

        if (Player.Object is null) return false;

        if (Player.Level <= 35) return false;

        if (ContentCheck.IsInPOTD)
            return false;

        // DoL and higher except arcanist and rogue
        if (Player.Job is >= Job.MIN and not (Job.ACN or Job.ROG))
            return false;

        if (!UIState.Instance()->IsUnlockLinkUnlockedOrQuestCompleted(66049))
            return false;

        if ((Player.Job is Job.GLA or Job.PGL or Job.MRD or Job.LNC or Job.ARC or Job.CNJ or Job.THM or Job.ACN or Job.ROG) &&
            Svc.Condition[ConditionFlag.BoundByDuty56] && // in an instance duty
            Player.Level > 35) return true;

        return false;
    }

    private delegate ulong IsActionReplaceableDelegate(uint actionID);

    #region Restrict combos to current job

    public static IEnumerable<CustomCombo>? FilteredCombos;

    public void UpdateFilteredCombos()
    {
        ClearActionCache();
        var playerJob = Player.Job;
        var upgradedJob = playerJob.GetUpgradedJob();

        FilteredCombos = CustomCombos.Where(x =>
        {
            var presetData = x.Preset.Attributes();
            if (presetData is null)
                return false;

            if (presetData.IsPvP != CustomComboFunctions.InPvP()) // Are we in PvP?
                return false;

            return presetData.JobInfo.Job switch
            {
                // Role & Content - Custom Combos for Roles & Content are not top level. Read the role from the Root Parent
                Job.ADV => presetData.RootParent.Attributes().JobInfo.Role.MatchesPlayerJob(),

                // DoL - Check role match for gatherer jobs
                Job.BTN or Job.MIN or Job.FSH => presetData.JobInfo.Role.MatchesPlayerJob(),

                // Job Specific - Match against the upgraded job
                _ => presetData.JobInfo.Job == upgradedJob
            };
        });

        var filteredCombos = FilteredCombos as CustomCombo[] ?? FilteredCombos.ToArray();

        areaInputs.Clear();
        damageProviders.Clear();
        foreach (var combo in filteredCombos)
        {
            var info = combo.Preset.Attributes();
            if (info.AutoAction is not { IsHeal: false } damage || info.ReplaceSkill is null) continue;
            damageProviders.Add(combo);
            if (damage.IsAoE) areaInputs.UnionWith(info.ReplaceSkill.ActionIDs);
        }

        Svc.Log.Debug(
            $"Now running {filteredCombos.Length} combos\n" +
            string.Join("\n", filteredCombos.Select(x => x.Preset.Attributes().Name)));
    }

    #endregion
}
