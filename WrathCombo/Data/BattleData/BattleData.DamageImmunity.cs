using ECommons.ExcelServices;
using ECommons.GameHelpers;
using System.Collections.Generic;

namespace WrathCombo.Data.BattleData;

internal static partial class BattleData
{
    // Only unconditional immunity or reflection. Partial resistance and consumable
    // shields must remain attackable. Check IDs before looking up the player's role.
    private static bool BlocksRoleDamage(HashSet<uint> statuses)
    {
        foreach (uint status in statuses)
        {
            switch (status)
            {
                case 477:  // Mantle of the Whorl
                case 942:  // Magic Resistance
                case 3621: // Magic Resistance
                case 1649: // Reflect L
                case 2337: // Reflect
                    if (Player.Job.IsHealer() || Player.Job.IsMagicalRangedDps()) return true;
                    break;
                case 478: // Veil of the Whorl
                case 584: // Energy Field
                case 941: // Ranged Resistance
                    if (Player.Job.IsPhysicalRangedDps()) return true;
                    break;
            }
        }
        return false;
    }
}
