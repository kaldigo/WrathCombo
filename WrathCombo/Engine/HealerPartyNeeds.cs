using System;
using System.Collections.Generic;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using ECommons.GameHelpers;
using WrathCombo.Combos.PvE;
using WrathCombo.Data;
using WrathCombo.Engine.Selection;
using WrathCombo.Extensions;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static class HealerPartyNeeds
{
    private static DateTime frame;
    private static ulong player;
    private static uint job;
    private static PartyRecoveryPlan current;

    internal static PartyRecoveryPlan Current
    {
        get
        {
            if (!Player.Available || Player.Object is not { } self) return new(0, 0, 100);
            uint nextJob = (uint)Player.Job;
            if (frame == Svc.Framework.LastUpdateUTC && player == self.GameObjectId && job == nextJob) return current;
            frame = Svc.Framework.LastUpdateUTC; player = self.GameObjectId; job = nextJob;
            uint spell = Options.Job switch
            {
                24 => ActionLearned(WHM.AfflatusRapture) ? WHM.AfflatusRapture : WHM.Medica1,
                28 => OriginalHook(SCH.Succor), 33 => AST.Helios, _ => SGE.Prognosis,
            };
            float radius = ActionWatching.ActionSheet.TryGetValue(spell, out var row) ? row.EffectRange : 20;
            var party = new List<PartyRecoveryMember>(8);
            var seen = new HashSet<ulong>();
            foreach (var member in GetHealingMembers())
                if ((!member.IsOutOfPartyNPC || member.HealingGuest) && member.BattleChara is { } actor && seen.Add(actor.GameObjectId)) Add(actor);
            if (seen.Add(self.GameObjectId)) Add(self);
            void Add(IBattleChara actor) => party.Add(new(actor.Position, actor.HitboxRadius,
                GetTargetHPPercent(actor, forceUsePending: true), !actor.IsDead && actor.IsTargetable &&
                !StatusCache.HasStatusInCacheList(StatusCache.DoNotHealStatuses, actor)));
            current = PartyRecovery.Evaluate(self.Position, radius, party);
            AccordDiagnostics.DiagnosticLog.Event("Decision.Healing.PartyNeeds", () => new { Job = job, Radius = radius,
                current.Nearby, current.Injured, current.Health, current.PreferArea });
            return current;
        }
    }

    internal static bool UseArea(bool requestedArea, bool damageInput) =>
        SelectionRuntime.Automatic || damageInput ? Current.PreferArea : requestedArea;
}
