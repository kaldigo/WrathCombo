using System;
using Dalamud.Game.ClientState.Objects.Types;
using ECommons.DalamudServices;
using WrathCombo.Engine.Selection;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static class PvpAllySelection
{
    internal static bool Active => InPvP() && ExperimentalSelection.PvpTargeting;
    internal static IBattleChara? Resolve(uint action, Func<IBattleChara, bool>? eligible = null, ulong? retained = null)
    {
        if (!Active || !ActionRoutes.Allowed(action)) return null;
        var choice = SelectionRuntime.SelectAlly(action, retained, eligible);
        if (choice.Source == TargetSource.Automatic && choice.Recipient is {} first && PvpMatch.Ranking &&
            Svc.Objects.SearchById(first) is IBattleChara patient)
        {
            float score=PvpMatch.AllyHealth(first, GetTargetHPPercent(patient)/100f);
            foreach (var member in GetPartyMembers())
            {
                if (member.BattleChara is not {} ally || ally.GameObjectId==first || ally.IsDead) continue;
                float rank=PvpMatch.AllyHealth(ally.GameObjectId,GetTargetHPPercent(ally)/100f);
                if (rank>=score || eligible?.Invoke(ally)==false) continue;
                var check=SelectionRuntime.SelectAlly(action,ally.GameObjectId,eligible);
                if(check.Recipient!=ally.GameObjectId) continue;
                score=rank;
                choice=check;
            }
        }
        return choice.Recipient is { } id ? Svc.Objects.SearchById(id) as IBattleChara : null;
    }
    internal static uint Publish(uint input, uint action, IBattleChara recipient, string reason) =>
        SelectionRuntime.Publish(input, new SelectionDecision(action, action, recipient.GameObjectId, 0,
            reason, Environment.TickCount64, SelectionRuntime.Generation));
}
