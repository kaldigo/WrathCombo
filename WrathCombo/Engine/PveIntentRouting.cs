using System;
using System.Linq;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using WrathCombo.Combos.PvE;
using WrathCombo.Core;
using WrathCombo.Extensions;
using WrathCombo.Native;
using WrathCombo.Services;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static class PveIntentRouting
{
    internal const uint FullRotation = 1_000_016;
    private static readonly Selection.AdaptiveDamage choice = new();
    private static string context = "";
    private static bool active, area, previewArea;
    private static uint syncedInput;
    private static ulong? gatheringTarget;
    private static (uint Action, bool Area, long At) pending;
    internal static bool IsDamageButton(uint input) => input is All.SingleTargetDPS or All.AoEDPS or FullRotation;
    internal static bool Area => active && area;
    internal static ulong? GatheringRecipient => active ? gatheringTarget : null;
    internal static uint RouteInput(uint input) => input == FullRotation && !InPvP() ? ((active ? area : previewArea) ? All.AoEDPS : All.SingleTargetDPS) : input;
    private static void Context()
    {
        string current = $"{Player.Object?.GameObjectId}:{Options.Job}:{Player.Level}:{InPvP()}:{Player.IsDead}:{Svc.ClientState.TerritoryType}";
        if (current == context) return;
        context = current; choice.Reset(); pending = default; combinedPreview = default;
    }
    internal static IDisposable Enter(uint input, bool syncedSingle = false)
    {
        Context();
        var previous = (active, area, gatheringTarget, syncedInput);
        syncedInput = syncedSingle ? input : 0;
        active = input == FullRotation && !InPvP();
        gatheringTarget = null;
        if (active)
        {
            uint root = Options.Job switch
            {
                19 => PLD.TotalEclipse, 21 => WAR.Overpower, 32 => DRK.Unleash, 37 => GNB.DemonSlice,
                24 => WHM.Holy, 28 => SCH.ArtOfWar, 33 => AST.Gravity, 40 => SGE.Dyskrasia,
                20 => MNK.ArmOfTheDestroyer, 22 => DRG.DoomSpike, 30 => NIN.DeathBlossom,
                34 => SAM.Fuga, 39 => RPR.SpinningScythe, 41 => VPR.SteelMaw,
                23 => BRD.QuickNock, 31 => MCH.SpreadShot, 38 => DNC.Windmill,
                25 => BLM.Fire2, 27 => SMN.Outburst, 35 => RDM.Scatter, 42 => PCT.FireIIinRed,
                _ => 0,
            };
            bool available = root != 0 && ActionLearned(root) && ActionReplacer.FilteredCombos?.Any(c =>
                c.Preset.Attributes().AutoAction is { IsAoE: true, IsHeal: false } && IsEnabled(c.Preset)) == true;
            int hits = available ? SelectionRuntime.DamageCoverage(root) ?? NumberOfEnemiesInRange(OriginalHook(root), CurrentTarget, true) : 0;
            int threshold = Service.Configuration.RotationConfig.DPSSettings.DPSAoETargets ?? int.MaxValue;
            area = choice.Select(available, hits, threshold, Options.Job == 30 && NIN.InMudra);
            if (available && TankPull.GatheringTarget() is { } nearby)
            {
                gatheringTarget = nearby;
                area = true;
            }
            previewArea = area;
        }
        return new Scope(() => (active, area, gatheringTarget, syncedInput) = previous);
    }
    private sealed class Scope(Action exit) : IDisposable { public void Dispose() => exit(); }
    internal static bool? Matches(uint input, CustomActionType type) => syncedInput != 0 && input == syncedInput
        ? type == CustomActionType.SingleTargetDPS
        : active && input == FullRotation
        ? type == (area ? CustomActionType.AoEDPS : CustomActionType.SingleTargetDPS) : null;
    internal static bool? CaptureMode(uint input) => input == FullRotation && !InPvP() ? previewArea : null;
    private static (uint Action, bool Area, long At) combinedPreview;
    internal static void RecordResult(uint input, uint result)
    {
        if (input == FullRotation && active) combinedPreview = (result, area, Environment.TickCount64);
    }
    internal static bool? ReplayMode(uint input, uint action, long since, long now) =>
        input == FullRotation && combinedPreview.Action == action && combinedPreview.At >= since &&
        now - combinedPreview.At is >= 0 and < 500 ? combinedPreview.Area : null;
    internal static void SubmitMode(bool? mode, uint action)
    {
        if (mode is not { } selected) return;
        Context();
        pending = (action, selected, Environment.TickCount64);
    }
    internal static void Confirm(uint action)
    {
        Context();
        if (Environment.TickCount64 - pending.At is < 0 or > 3000) return;
        if (pending.Action != action && !(Options.Job == 30 && NIN.MudraSigns.Contains(action) &&
            NIN.MudraToBase(pending.Action) == NIN.MudraToBase(action))) return;
        choice.Confirm(pending.Area); pending = default;
    }
}
