using System;
using System.Numerics;
using AccordDiagnostics;
using ECommons.GameHelpers;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using WrathCombo.Engine.Selection;
using static WrathCombo.CustomComboNS.Functions.CustomComboFunctions;

namespace WrathCombo.Engine;

internal static unsafe partial class PvpMatch
{
    internal static bool DancerDash(uint charges,int reserve,bool primed,bool building)
    {
        if (!SelectionRuntime.Automatic) return !primed && charges>reserve;
        if (CurrentTarget is not {} target || !units.TryGetValue(target.GameObjectId,out var u) ||
            !u.Hostile || u.Guarded) return false;
        bool burst=PvpMatchPolicy.Burst(Mode,u.Health,u.Focus,u.Marked,u.Hits,u.Guarded);
        if (!PvpActionPolicy.SpendDash(charges,reserve,primed,building,burst)) return false;
        return SafeLanding(u,false);
    }

    // Directional PvP movement has no encounter module. Check local terrain
    // and pressure in the intended landing area, without moving the player.
    private static bool SafeLanding(Unit enemy,bool backward)
    {
        if (Player.Object is not {} self || Framework.Instance()==null ||
            Framework.Instance()->BGCollisionModule==null) return false;
        Vector3 from=self.Position;
        if (!PvpActionPolicy.Destination(from,enemy.Position,self.Rotation,backward,out var to)) return false;
        int before=0,after=0,enemies=0;
        foreach (var actor in units.Values)
        {
            if (!actor.Player || actor.Id==self.GameObjectId) continue;
            if (Vector3.DistanceSquared(from,actor.Position)<=100) before+=actor.Hostile ? 1 : -1;
            if (Vector3.DistanceSquared(to,actor.Position)>100) continue;
            if (actor.Hostile) enemies++;
            after+=actor.Hostile ? 1 : -1;
        }
        bool safe=PvpActionPolicy.Landing(Mode,before,after,enemies,PvpMatchPolicy.Pressure(Mode,threat)) &&
            ClearPath(from,to);
        DiagnosticLog.Event("PvP.Dash",()=>new { backward,from,to,before,after,enemies,safe });
        return safe;
    }

    private static bool ClearPath(Vector3 from,Vector3 to)
    {
        var collision=Framework.Instance()->BGCollisionModule;
        Vector3 start=from+Vector3.UnitY;
        Vector3 direction=Vector3.Normalize(to-from);
        var flags=stackalloc int[] { 0x4000,0,0x4000,0 };
        RaycastHit hit;
        if (collision->RaycastMaterialFilter(&hit,&start,&direction,Vector3.Distance(from,to),1,flags))
            return false;
        for (int step=1;step<=3;step++)
        {
            var sample=Vector3.Lerp(from,to,step/3f);
            if (!IsOverGround(sample+2*Vector3.UnitY,out var floor) || MathF.Abs(floor.Y-from.Y)>2)
                return false;
        }
        return true;
    }
}
