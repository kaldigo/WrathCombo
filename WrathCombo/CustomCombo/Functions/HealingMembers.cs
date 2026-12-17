using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.ExcelServices;
using ECommons.GameFunctions;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.Game;
using WrathCombo.Combos.PvE;
using WrathCombo.Engine;
using WrathCombo.Extensions;
using NativeNpc = FFXIVClientStructs.FFXIV.Client.Game.Object.BattleNpcSubKind;

namespace WrathCombo.CustomComboNS.Functions;

internal abstract partial class CustomComboFunctions
{
    // Never append guests to the party cache. Pulls, raises and combat state
    // must continue to use actual party membership.
    private static readonly List<ulong> dutyNpcs = new();
    private static uint healingTerritory;
    private static bool questBattle;
    private static long nextNpcScan;
    private static (DateTime Frame, ulong Self, uint Zone, uint Job, ulong Focus, bool Duty) healingKey;
    private static List<WrathPartyMember>? healingRoster;

    internal static unsafe List<WrathPartyMember> GetHealingMembers()
    {
        var party = GetPartyMembers();
        if (!Player.Available || Svc.ClientState.IsPvP) return party;
        uint job = Options.Job;
        uint heal = job switch { 24 => WHM.Cure, 28 => SCH.Physick, 33 => AST.Benefic, 40 => SGE.Diagnosis, _ => 0 };
        if (heal == 0 || RotationBehaviour.Support == false) return party;

        var zone = Svc.ClientState.TerritoryType;
        if (zone != healingTerritory)
        {
            healingTerritory = zone;
            questBattle = ExcelTerritoryHelper.GetTerritoryIntendedUse(zone) is
                TerritoryIntendedUseEnum.Quest_Battle or TerritoryIntendedUseEnum.Quest_Battle_2;
            dutyNpcs.Clear();
            nextNpcScan = 0;
        }
        bool duty = questBattle && (Svc.Condition[ConditionFlag.BoundByDuty] || Svc.Condition[ConditionFlag.BoundByDuty56]);
        ulong focus = Svc.Targets.FocusTarget is IBattleNpc npc ? npc.GameObjectId : 0;
        if ((!duty && focus == 0) || !SelectionRuntime.AllySelectionAvailable) return party;
        var key = (Svc.Framework.LastUpdateUTC, Player.Object!.GameObjectId, zone, job, focus, duty);
        if (key == healingKey && healingRoster != null) return healingRoster;

        // Discover actors at most twice a second. Only keep IDs across frames.
        // Focus changes bypass discovery and live HP comes from BattleChara.
        if (duty && Environment.TickCount64 >= nextNpcScan)
        {
            nextNpcScan = Environment.TickCount64 + 500;
            dutyNpcs.Clear();
            foreach (var actor in Svc.Objects.OfType<IBattleNpc>())
                if (actor.IsTargetable && !actor.IsDead && actor.MaxHp > 0 &&
                    ActionManager.CanUseActionOnTarget(heal, actor.GameObject()))
                    dutyNpcs.Add(actor.GameObjectId);
        }
        List<WrathPartyMember>? expanded = null;
        if (focus != 0) Add(focus);
        if (duty)
            foreach (var id in dutyNpcs)
                if (id != focus) Add(id);

        healingKey = key;
        return healingRoster = expanded ?? party;

        void Add(ulong id)
        {
            if (Svc.Objects.SearchById(id) is not IBattleNpc ally || !ally.IsTargetable || ally.IsDead ||
                ally.MaxHp == 0 || ally.BattleNpcKind == BattleNpcSubKind.Pet ||
                ally.Struct()->BattleNpcSubKind == NativeNpc.Buddy ||
                !ActionManager.CanUseActionOnTarget(heal, ally.GameObject())) return;
            int index = (expanded ?? party).FindIndex(m => m.GameObjectId == id);
            if (index >= 0 && !(expanded ?? party)[index].IsOutOfPartyNPC) return;
            expanded ??= new(party);
            var guest = new WrathPartyMember { GameObjectId = id, CurrentHP = ally.CurrentHp,
                IsOutOfPartyNPC = true, HealingGuest = true };
            if (index >= 0) expanded[index] = guest;
            else expanded.Add(guest);
        }
    }
}
