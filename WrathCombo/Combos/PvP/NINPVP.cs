using ECommons.GameHelpers;
using WrathCombo.CustomComboNS;
using WrathCombo.CustomComboNS.Functions;
using WrathCombo.Extensions;
using WrathCombo.Native;
using static WrathCombo.Combos.PvP.NINPvP.Config;
using static WrathCombo.Window.Functions.UserConfig;

namespace WrathCombo.Combos.PvP;

internal static class NINPvP
{
    #region IDS
    internal class Role : PvPMelee;
    internal const uint
        SpinningEdge = 29500,
        GustSlash = 29501,
        AeolianEdge = 29502,
        FumaShuriken = 29505,
        Dokumori = 41451,
        ThreeMudra = 29507,
        Bunshin = 29511,
        Shukuchi = 29513,
        SeitonTenchu = 29515,
        ForkedRaiju = 29510,
        FleetingRaiju = 29707,
        HyoshoRanryu = 29506,
        GokaMekkyaku = 29504,
        Meisui = 29508,
        Huton = 29512,
        Doton = 29514,
        Assassinate = 29503,
        ZeshoMeppo = 41452;

    internal class Buffs
    {
        internal const ushort
            ThreeMudra = 1317,
            Hidden = 1316,
            Bunshin = 2010,
            ShadeShift = 2011,
            SeitonUnsealed = 3192,
            FleetingRaijuReady = 3211,
            ZeshoMeppoReady = 4305;
    }
    internal class Debuffs
    {
        internal const ushort
            SealedHyoshoRanryu = 3194,
            SealedGokaMekkyaku = 3193,
            SealedHuton = 3196,
            SealedDoton = 3197,
            SealedForkedRaiju = 3195,
            SealedMeisui = 3198,
            Dokumori = 4303;
    }
    #endregion

    #region Config
    public static class Config
    {
        public static UserInt
            NINPvP_Meisui_ST = new("NINPvP_Meisui_ST"),
            NINPvP_ST_FumaShuriken_RangedCharges = new("NINPvP_ST_FumaShuriken_RangedCharges"),
            NINPvP_Meisui_AoE = new("NINPvP_Meisui_AoE"),
            NINPvP_AoE_FumaShuriken_RangedCharges = new("NINPvP_AoE_FumaShuriken_RangedCharges"),
            NINPVP_SeitonTenchu = new("NINPVP_SeitonTenchu"),
            NINPVP_SeitonTenchuAoE = new("NINPVP_SeitonTenchuAoE"),
            NINPvP_SmiteThreshold = new("NINPvP_SmiteThreshold");

        public static UserBoolArray
            NINPvP_ST_MudraOption = new("NINPvP_ST_MudraOption", [true, true, true]),
            NINPvP_AoE_MudraOption = new("NINPvP_AoE_MudraOption", [true, true, true]);

        public static UserIntArray
            NINPvP_ST_MudraPriority = new("NINPvP_ST_MudraPriority", [1, 2, 3]),
            NINPvP_AoE_MudraPriority = new("NINPvP_AoE_MudraPriority", [1, 2, 3]);

        internal static void Draw(Preset preset)
        {
            switch (preset)
            {
                case Preset.NINPvP_ST_MudraMode:
                    DrawHorizontalMultiChoice(NINPvP_ST_MudraOption, "Huton", "Use Huton in the Mudra sequence.", 3, 0);
                    DrawPriorityInput(NINPvP_ST_MudraPriority, 3, 0, "Huton Priority");
                    DrawHorizontalMultiChoice(NINPvP_ST_MudraOption, "Hyosho Ranryu", "Use Hyosho Ranryu in the Mudra sequence.", 3, 1);
                    DrawPriorityInput(NINPvP_ST_MudraPriority, 3, 1, "Hyosho Ranryu Priority");
                    DrawHorizontalMultiChoice(NINPvP_ST_MudraOption, "Forked Raiju", "Use Forked Raiju in the Mudra sequence.", 3, 2);
                    DrawPriorityInput(NINPvP_ST_MudraPriority, 3, 2, "Forked Raiju Priority");
                    break;

                case Preset.NINPvP_AoE_MudraMode:
                    DrawHorizontalMultiChoice(NINPvP_AoE_MudraOption, "Huton", "Use Huton in the Mudra sequence.", 3, 0);
                    DrawPriorityInput(NINPvP_AoE_MudraPriority, 3, 0, "Huton Priority");
                    DrawHorizontalMultiChoice(NINPvP_AoE_MudraOption, "Doton", "Use Doton in the Mudra sequence.", 3, 1);
                    DrawPriorityInput(NINPvP_AoE_MudraPriority, 3, 1, "Doton Priority");
                    DrawHorizontalMultiChoice(NINPvP_AoE_MudraOption, "Goka Mekkyaku", "Use Goka Mekkyaku in the Mudra sequence.", 3, 2);
                    DrawPriorityInput(NINPvP_AoE_MudraPriority, 3, 2, "Goka Mekkyaku Priority");
                    break;
                case Preset.NINPvP_ST_SeitonTenchu:
                    DrawSliderInt(1, 50, NINPVP_SeitonTenchu, "Target's HP% to be at or under", 200);
                    break;
                case Preset.NINPvP_AoE_SeitonTenchu:
                    DrawSliderInt(1, 50, NINPVP_SeitonTenchuAoE, "Target's HP% to be at or under", 200);
                    break;
                case Preset.NINPvP_Smite:
                    DrawSliderInt(0, 100, NINPvP_SmiteThreshold,
                        "Target HP% to smite, Max damage below 25%");
                    break;
                case Preset.NINPvP_ST_FumaShuriken:
                    DrawSliderInt(0, 3, NINPvP_ST_FumaShuriken_RangedCharges,
                        "How many charges to retain for Ranged only. Set 0 to use all in melee. Set 3 use at range only.");
                    break;

                case Preset.NINPvP_AoE_FumaShuriken:
                    DrawSliderInt(0, 3, NINPvP_AoE_FumaShuriken_RangedCharges,
                        "How many charges to retain for Ranged only. Set 0 to use all in melee. Set 3 use at range only.");
                    break;

                case Preset.NINPvP_ST_Meisui:
                    string descriptionST = "Set the HP percentage to be at or under for the feature to kick in.\n100% is considered to start at 8,000 less than your max HP to prevent wastage.";

                    if (Player.Object != null)
                    {
                        uint maxHP = Player.Object.MaxHp <= 8000 ? 0 : Player.Object.MaxHp - 8000;
                        if (maxHP > 0)
                        {
                            float hpThreshold = (float)maxHP / 100 * NINPvP_Meisui_ST;

                            descriptionST += $"\nHP Value to be at or under: {hpThreshold}";
                        }
                    }
                    DrawSliderInt(1, 100, NINPvP_Meisui_ST, descriptionST);
                    break;

                case Preset.NINPvP_AoE_Meisui:
                    string descriptionAoE = "Set the HP percentage to be at or under for the feature to kick in.\n100% is considered to start at 8,000 less than your max HP to prevent wastage.";

                    if (Player.Object != null)
                    {
                        uint maxHP = Player.Object.MaxHp <= 8000 ? 0 : Player.Object.MaxHp - 8000;
                        if (maxHP > 0)
                        {
                            float hpThreshold = (float)maxHP / 100 * NINPvP_Meisui_AoE;

                            descriptionAoE += $"\nHP Value to be at or under: {hpThreshold}";
                        }
                    }
                    DrawSliderInt(1, 100, NINPvP_Meisui_AoE, descriptionAoE);
                    break;
            }
        }
    }
    #endregion

    private static bool UsableMudra(uint action, ushort seal)
    {
        if (CustomComboFunctions.LocalPlayer.HasStatus(seal)) return false;
        if (!Engine.PvPIntentRouting.Active) return true;
        if (action is Huton or Meisui) return CustomComboFunctions.ActionReady(action);
        return CustomComboFunctions.CurrentTarget is { } target &&
            Engine.PvpTargetEligibility.CanDamage(action, target) &&
            CustomComboFunctions.InActionRange(action, target) &&
            CustomComboFunctions.ActionReadyForTarget(action, target.GameObjectId);
    }

    private static uint Protection(bool mudra, bool heal, bool enabled)
    {
        bool requested = Engine.PvPIntentRouting.Requested(Engine.CombatRequest.Defense);
        if (!requested && !(Engine.PvPIntentRouting.Active && enabled && heal)) return 0;
        bool canHeal = heal && !CustomComboFunctions.LocalPlayer.HasStatus(Debuffs.SealedMeisui);
        bool canShield = !CustomComboFunctions.LocalPlayer.HasStatus(Debuffs.SealedHuton);
        if (!mudra)
            return (canHeal || canShield) && CustomComboFunctions.ActionReady(ThreeMudra) ? ThreeMudra : 0;
        if (canHeal && CustomComboFunctions.ActionReady(Meisui)) return Meisui;
        return canShield && CustomComboFunctions.ActionReady(Huton) ? Huton : 0;
    }

    // Keep the configured order. An unavailable or sealed result must not
    // pre-empt the next legal choice or force an unrequested gap closer.
    private static uint ChooseMudra(bool area, bool shield, bool bunshin, bool near, bool ranged,
        bool[] enabled, int[] priority)
    {
        uint best = 0;
        int rank = int.MaxValue;
        for (int i = 0; i < 3 && i < enabled.Length; ++i)
        {
            int order = i < priority.Length ? priority[i] : int.MaxValue;
            if (!enabled[i] || best != 0 && order >= rank) continue;
            (uint action, ushort seal, bool eligible) = i switch
            {
                0 => (Huton, Debuffs.SealedHuton, shield),
                1 when area => (Doton, Debuffs.SealedDoton, near),
                1 => (HyoshoRanryu, Debuffs.SealedHyoshoRanryu, true),
                _ when area => (GokaMekkyaku, Debuffs.SealedGokaMekkyaku, ranged),
                _ => (ForkedRaiju, Debuffs.SealedForkedRaiju, bunshin)
            };
            if (!eligible || action == ForkedRaiju && !Engine.PvpMatch.AllowEngage() || !UsableMudra(action, seal)) continue;
            best = action;
            rank = order;
        }
        return best;
    }

    internal class NINPvP_ST_BurstMode : CustomCombo
    {
        protected internal override Preset Preset => Preset.NINPvP_ST_BurstMode;

        protected override uint Invoke(uint actionID)
        {
            if (!CustomActionHelper.OneButtonRotationChecker(actionID, CustomActionType.SingleTargetDPS, SpinningEdge, GustSlash, AeolianEdge))
                return actionID;

            // Cached variables for repeated conditions
            var bunshinStacks = LocalPlayer.HasStatus(Buffs.Bunshin) ? LocalPlayer.Status(Buffs.Bunshin).Stacks : 0;
            bool mudraMode = LocalPlayer.HasStatus(Buffs.ThreeMudra);
            var jobMaxHp = LocalPlayer.MaxHp;
            var maxHPThreshold = jobMaxHp - 8000;
            float remainingPercentage = (float)LocalPlayer.CurrentHp / maxHPThreshold;
            bool inMeisuiRange = NINPvP_Meisui_ST >= remainingPercentage * 100;
            // Hidden state actions
            if (LocalPlayer.HasStatus(Buffs.Hidden))
                return OriginalHook(Assassinate);

            bool protection = IsEnabled(Preset.NINPvP_ST_Meisui);
            uint defense = Protection(mudraMode, inMeisuiRange, protection);
            if (defense != 0) return defense;
            uint Ninjutsu()
            {
                bool managed = Engine.PvPIntentRouting.Active;
                if (protection && inMeisuiRange && UsableMudra(Meisui, Debuffs.SealedMeisui))
                    return OriginalHook(Meisui);
                if (IsEnabled(Preset.NINPvP_ST_MudraMode))
                {
                    bool allowShield = !managed || protection && inMeisuiRange;
                    uint selected = ChooseMudra(false, allowShield, bunshinStacks > 0, false, false,
                        NINPvP_ST_MudraOption, NINPvP_ST_MudraPriority);
                    if (selected != 0) return OriginalHook(selected);
                }
                return managed ? PvE.All.Cease : ForkedRaiju;
            }
            if (mudraMode && Engine.PvPIntentRouting.Active &&
                !Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Defense)) return Ninjutsu();
            if (Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Defense)) return PvE.All.Cease;
            if (!mudraMode && Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Mechanic))
                return ActionReady(ThreeMudra) ? ThreeMudra : PvE.All.Cease;

            if (IsEnabled(Preset.NINPvP_Smite) && GetTargetHPPercent() <= NINPvP_SmiteThreshold &&
                Engine.PvpTargetEligibility.GuardedBypass(PvPMelee.Smite)) return PvPMelee.Smite;

            if (!PvPCommon.TargetImmuneToDamage())
            {
                // Seiton Tenchu priority for targets below 50% HP
                if (IsEnabled(Preset.NINPvP_ST_SeitonTenchu) && GetTargetHPPercent() < NINPVP_SeitonTenchu &&
                    (IsLB1Ready || LocalPlayer.HasStatus(Buffs.SeitonUnsealed)))  // Limit Break or Unsealed buff
                    return OriginalHook(SeitonTenchu);

                //Smite
                if (IsEnabled(Preset.NINPvP_Smite) && PvPMelee.CanSmite() && InActionRange(PvPMelee.Smite) && HasTarget() &&
                    GetTargetHPPercent() <= NINPvP_SmiteThreshold)
                    return PvPMelee.Smite;

                // Zesho Meppo
                if (LocalPlayer.HasStatus(Buffs.ZeshoMeppoReady) && InMeleeRange())
                    return ZeshoMeppo;

                if (CanWeave())
                {
                    // Melee range actions
                    if (IsEnabled(Preset.NINPvP_ST_Dokumori) && InActionRange(Dokumori) && ActionReady(Dokumori))
                        return OriginalHook(Dokumori);

                    // Bunshin
                    if (IsEnabled(Preset.NINPvP_ST_Bunshin) && ActionReady(Bunshin))
                        return OriginalHook(Bunshin);

                    // Three Mudra
                    if (IsEnabled(Preset.NINPvP_ST_ThreeMudra) && HasCharges(ThreeMudra) && !mudraMode)
                    {
                        if (!IsEnabled(Preset.NINPvP_ST_ThreeMudraPool) || LocalPlayer.HasStatus(Buffs.Bunshin))
                            return OriginalHook(ThreeMudra);
                    }
                }
                if (mudraMode && !Engine.PvPIntentRouting.Active) return Ninjutsu();

                if (IsEnabled(Preset.NINPvP_ST_FumaShuriken) && !LocalPlayer.HasStatus(Buffs.FleetingRaijuReady) && HasCharges(FumaShuriken) &&
                    (!InMeleeRange() && GetRemainingCharges(FumaShuriken) > 0 ||
                     InMeleeRange() && GetRemainingCharges(FumaShuriken) > NINPvP_ST_FumaShuriken_RangedCharges))
                    return OriginalHook(FumaShuriken);
            }

            if (LocalPlayer.HasStatus(Buffs.Hidden))
                return Assassinate;

            if (mudraMode)
                return Engine.PvPIntentRouting.Active ? PvE.All.Cease : ForkedRaiju;

            if (Engine.PvpMatch.AllowEngage() && ActionReady(FleetingRaiju))
                return FleetingRaiju;

            if (LocalPlayer.HasStatus(Buffs.ZeshoMeppoReady))
                return ZeshoMeppo;

            if (ActionReady(GustSlash))
                return GustSlash;

            if (ActionReady(AeolianEdge))
                return AeolianEdge;

            return SpinningEdge;
        }
    }

    internal class NINPvP_AoE_BurstMode : CustomCombo
    {
        protected internal override Preset Preset => Preset.NINPvP_AoE_BurstMode;

        protected override uint Invoke(uint actionID)
        {
            if (actionID is not FumaShuriken && !(Engine.PvPIntentRouting.Area && actionID is PvE.All.AoEDPS or Engine.PvPIntentRouting.FullRotation))
                return actionID;
            if(Engine.PvPIntentRouting.Area)actionID=FumaShuriken;

            bool mudraMode = LocalPlayer.HasStatus(Buffs.ThreeMudra);
            var jobMaxHp = LocalPlayer.MaxHp;
            var maxHPThreshold = jobMaxHp - 8000;
            var remainingPercentage = (float)LocalPlayer.CurrentHp / (float)maxHPThreshold;
            bool inMeisuiRange = NINPvP_Meisui_AoE >= remainingPercentage * 100;
            bool protection = IsEnabled(Preset.NINPvP_AoE_Meisui);
            uint defense = Protection(mudraMode, inMeisuiRange, protection);
            if (defense != 0) return defense;
            uint Ninjutsu()
            {
                bool managed = Engine.PvPIntentRouting.Active;
                if (protection && inMeisuiRange && UsableMudra(Meisui, Debuffs.SealedMeisui))
                    return OriginalHook(Meisui);
                if (IsEnabled(Preset.NINPvP_AoE_MudraMode))
                {
                    bool allowShield = !managed || protection && inMeisuiRange;
                    uint selected = ChooseMudra(true, allowShield, false, IsInRange(null, 8), GetTargetDistance() <= 20,
                        NINPvP_AoE_MudraOption, NINPvP_AoE_MudraPriority);
                    if (selected != 0) return OriginalHook(selected);
                }
                return managed ? PvE.All.Cease : actionID;
            }
            if (mudraMode && Engine.PvPIntentRouting.Active &&
                !Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Defense)) return Ninjutsu();
            if (Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Defense)) return PvE.All.Cease;
            if (!mudraMode && Engine.PvPIntentRouting.Explicit(Engine.CombatRequest.Mechanic))
                return ActionReady(ThreeMudra) ? ThreeMudra : PvE.All.Cease;
            bool hasBunshin = LocalPlayer.HasStatus(Buffs.Bunshin);

            if (LocalPlayer.HasStatus(Buffs.Hidden))
                return OriginalHook(Assassinate);

            if (!PvPCommon.TargetImmuneToDamage())
            {
                // Seiton Tenchu priority for targets below 50% HP
                if (IsEnabled(Preset.NINPvP_AoE_SeitonTenchu) && GetTargetHPPercent() < (NINPVP_SeitonTenchu) && IsLB1Ready)
                    return OriginalHook(SeitonTenchu);

                if (CanWeave())
                {
                    // Overarching Priority: Bunshin first
                    if (IsEnabled(Preset.NINPvP_AoE_Bunshin) && !GetCooldown(Bunshin).IsCooldown)
                        return OriginalHook(Bunshin);

                    // Dokumori requires Bunshin and range check (8y)
                    if (IsEnabled(Preset.NINPvP_AoE_Dokumori) && hasBunshin && IsInRange(null, 8) && !GetCooldown(Dokumori).IsCooldown)
                        return OriginalHook(Dokumori);

                    // Three Mudra waits for Bunshin
                    if (IsEnabled(Preset.NINPvP_AoE_ThreeMudra) && HasCharges(ThreeMudra) && !mudraMode)
                    {
                        if (!IsEnabled(Preset.NINPvP_AoE_ThreeMudraPool) || hasBunshin)
                            return OriginalHook(ThreeMudra);
                    }
                }

                if (mudraMode && !Engine.PvPIntentRouting.Active) return Ninjutsu();

                if (IsEnabled(Preset.NINPvP_AoE_FumaShuriken) && !LocalPlayer.HasStatus(Buffs.FleetingRaijuReady) && HasCharges(FumaShuriken) &&
                    (!InMeleeRange() && GetRemainingCharges(FumaShuriken) > 0 ||
                     InMeleeRange() && GetRemainingCharges(FumaShuriken) > NINPvP_AoE_FumaShuriken_RangedCharges))
                    return OriginalHook(FumaShuriken);

                if (InMeleeRange()) // Melee Combo
                {
                    switch (ComboTimer > 0 ? ComboAction : 0u)
                    {
                        case GustSlash:
                            return OriginalHook(AeolianEdge);
                        case SpinningEdge:
                            return OriginalHook(GustSlash);
                        default:
                            return OriginalHook(SpinningEdge);
                    }
                }
            }
            return actionID;
        }
    }
}
