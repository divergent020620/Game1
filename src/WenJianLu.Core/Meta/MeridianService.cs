namespace WenJianLu.Core.Meta;

public sealed record MeridianTierDefinition(int Tier, int Cost, string EffectSummary);

public sealed record MeridianDefinition(
    string Id,
    int Order,
    string Name,
    string? PrerequisiteMeridianId,
    IReadOnlyList<MeridianTierDefinition> Tiers);

/// <summary>
/// 奇经八脉养成树服务：维护 8 脉 × 3 重完整目录、前置与货币校验、
/// 第 7/8 脉旧日印记翻转标志，以及前 4 脉（含 5~8 脉接口）局内修正聚合。
/// </summary>
public static class MeridianService
{
    public const string IdRen = "01_ren";
    public const string IdChong = "02_chong";
    public const string IdDu = "03_du";
    public const string IdDai = "04_dai";
    public const string IdYangQiao = "05_yangqiao";
    public const string IdYinQiao = "06_yinqiao";
    public const string IdYangWei = "07_yangwei";
    public const string IdYinWei = "08_yinwei";

    public const int BaseMaxHp = 60;
    public const int BaseLoadoutBudget = 2;
    public const int MaxLoadoutBudgetCap = 12;

    public static IReadOnlyList<MeridianDefinition> AllMeridians { get; } =
    [
        new MeridianDefinition(
            IdRen, 1, "任脉", null,
            [
                new MeridianTierDefinition(1, 30, "初始生命上限 +6 (66)"),
                new MeridianTierDefinition(2, 60, "初始生命上限 +6 (72)，每场战后回复 2 HP"),
                new MeridianTierDefinition(3, 100, "初始生命上限 +6 (78)，客栈休整回血提升至 40%"),
            ]),
        new MeridianDefinition(
            IdChong, 2, "冲脉", IdRen,
            [
                new MeridianTierDefinition(1, 50, "解锁丹田辅修内功槽（50% 衰减生效）"),
                new MeridianTierDefinition(2, 100, "内功临阵突破条件阈值降低 20%"),
                new MeridianTierDefinition(3, 160, "单局散功重修底蕴上限提升至 2 个"),
            ]),
        new MeridianDefinition(
            IdDu, 3, "督脉", IdChong,
            [
                new MeridianTierDefinition(1, 80, "解锁 1 号独立绝学槽"),
                new MeridianTierDefinition(2, 150, "绝学开局就绪且冷却充能速度 +25%"),
                new MeridianTierDefinition(3, 240, "Boss 偷师改为二选一"),
            ]),
        new MeridianDefinition(
            IdDai, 4, "带脉", IdDu,
            [
                new MeridianTierDefinition(1, 100, "初始银两 +30，丹药槽位 +1"),
                new MeridianTierDefinition(2, 180, "集市商品享 85 折且每处集市免费刷新 1 次"),
                new MeridianTierDefinition(3, 280, "解锁客栈武学融汇（市井 + 异化绝学自创）"),
            ]),
        new MeridianDefinition(
            IdYangQiao, 5, "阳跷脉", IdDai,
            [
                new MeridianTierDefinition(1, 140, "开局配装悟性上限 +2 (4 点)"),
                new MeridianTierDefinition(2, 240, "悟性上限 +3 (7 点)，每战首回合额外抽 1 张牌"),
                new MeridianTierDefinition(3, 360, "悟性上限 +3 (10 点)，开局自带 1 层工钱怨念"),
            ]),
        new MeridianDefinition(
            IdYinQiao, 6, "阴跷脉", IdYangQiao,
            [
                new MeridianTierDefinition(1, 180, "集市删牌费用 -25 银两"),
                new MeridianTierDefinition(2, 300, "奇遇事件双态隐藏选项解锁率提升"),
                new MeridianTierDefinition(3, 450, "每幕首次致命伤保留 1 HP（接口预留）"),
            ]),
        new MeridianDefinition(
            IdYangWei, 7, "阳维脉", IdYinQiao,
            [
                new MeridianTierDefinition(1, 260, "破庙铜人出现裂纹（旧日印记前兆）"),
                new MeridianTierDefinition(2, 400, "窥真 ≥ 60 时破招额外削减 1 点定力"),
                new MeridianTierDefinition(3, 580, "破庙闭关可预览高窥真异化牌面"),
            ]),
        new MeridianDefinition(
            IdYinWei, 8, "阴维脉", IdYangWei,
            [
                new MeridianTierDefinition(1, 350, "铜人崩裂显露旧日印记（OldGodSigilRevealed = true）"),
                new MeridianTierDefinition(2, 520, "解锁真结局叙事分支接口"),
                new MeridianTierDefinition(3, 750, "开局配装悟性上限 +2 (满额 12 点)"),
            ]),
    ];

    private static readonly Dictionary<string, MeridianDefinition> MeridiansById =
        AllMeridians.ToDictionary(m => m.Id, StringComparer.Ordinal);

    public static MeridianDefinition GetDefinition(string meridianId)
    {
        if (!MeridiansById.TryGetValue(meridianId, out var def))
        {
            throw new ArgumentException($"Unknown meridian id '{meridianId}'.", nameof(meridianId));
        }

        return def;
    }

    public static bool TryGetDefinition(string meridianId, out MeridianDefinition? definition)
        => MeridiansById.TryGetValue(meridianId, out definition);

    public static bool CanUnlockNextTier(MetaSaveData meta, string meridianId, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(meta);

        if (!MeridiansById.TryGetValue(meridianId, out var def))
        {
            reason = $"未知经脉：{meridianId}";
            return false;
        }

        int currentTier = meta.GetMeridianTier(meridianId);
        if (currentTier >= 3)
        {
            reason = $"{def.Name}已达 3 重圆满。";
            return false;
        }

        if (currentTier == 0 && def.PrerequisiteMeridianId is not null)
        {
            int prereqTier = meta.GetMeridianTier(def.PrerequisiteMeridianId);
            if (prereqTier < 1)
            {
                var prereqDef = MeridiansById[def.PrerequisiteMeridianId];
                reason = $"需先打通前置经脉「{prereqDef.Name}」1 重。";
                return false;
            }
        }

        int cost = def.Tiers[currentTier].Cost;
        if (meta.Currencies.CombatInsight < cost)
        {
            reason = $"实战感悟不足：需要 {cost}，当前 {meta.Currencies.CombatInsight}。";
            return false;
        }

        reason = null;
        return true;
    }

    public static bool TryUnlockNextTier(MetaSaveData meta, string meridianId, out string? error)
    {
        if (!CanUnlockNextTier(meta, meridianId, out error))
        {
            return false;
        }

        var def = MeridiansById[meridianId];
        int currentTier = meta.GetMeridianTier(meridianId);
        int nextTier = currentTier + 1;
        int cost = def.Tiers[currentTier].Cost;

        meta.Currencies.CombatInsight -= cost;
        meta.Meridians[meridianId] = nextTier;

        SyncSigilRevealFlags(meta);
        error = null;
        return true;
    }

    public static void SyncSigilRevealFlags(MetaSaveData meta)
    {
        ArgumentNullException.ThrowIfNull(meta);

        if (meta.GetMeridianTier(IdYangWei) >= 1)
        {
            meta.SigilReveal.CopperFigureCracked = true;
        }

        if (meta.GetMeridianTier(IdYinWei) >= 1)
        {
            meta.SigilReveal.CopperFigureCracked = true;
            meta.SigilReveal.OldGodSigilRevealed = true;
        }
    }

    public static int ComputeMaxLoadoutBudget(MetaSaveData meta)
    {
        ArgumentNullException.ThrowIfNull(meta);

        int budget = BaseLoadoutBudget;
        int yangQiao = meta.GetMeridianTier(IdYangQiao);
        if (yangQiao >= 1) budget += 2;
        if (yangQiao >= 2) budget += 3;
        if (yangQiao >= 3) budget += 3;

        if (meta.GetMeridianTier(IdYinWei) >= 3)
        {
            budget += 2;
        }

        return Math.Min(MaxLoadoutBudgetCap, budget);
    }

    public static MetaRunModifiers ComputeRunModifiers(MetaSaveData meta)
    {
        ArgumentNullException.ThrowIfNull(meta);

        int ren = meta.GetMeridianTier(IdRen);
        int chong = meta.GetMeridianTier(IdChong);
        int du = meta.GetMeridianTier(IdDu);
        int dai = meta.GetMeridianTier(IdDai);
        int yangQiao = meta.GetMeridianTier(IdYangQiao);
        int yinQiao = meta.GetMeridianTier(IdYinQiao);
        int yangWei = meta.GetMeridianTier(IdYangWei);
        int yinWei = meta.GetMeridianTier(IdYinWei);

        int maxHp = BaseMaxHp + Math.Clamp(ren, 0, 3) * 6;
        int postCombatHeal = ren >= 2 ? 2 : 0;
        int innHealPercent = ren >= 3 ? 40 : 30;

        bool subSlot = chong >= 1;
        int breakthroughReduction = chong >= 2 ? 20 : 0;
        int maxRespecTraits = chong >= 3 ? 2 : 1;

        bool ultimateSlot = du >= 1;
        bool ultimateStartReady = du >= 2;
        bool stealTwoOfOne = du >= 3;

        int silverBonus = dai >= 1 ? 30 : 0;
        int potionSlots = dai >= 1 ? 3 : 2;
        int marketDiscount = dai >= 2 ? 15 : 0;
        int freeRefresh = dai >= 2 ? 1 : 0;
        bool innFusion = dai >= 3;

        int firstTurnExtraDraw = yangQiao >= 2 ? 1 : 0;
        int startingGrudge = yangQiao >= 3 ? 1 : 0;
        int marketRemoveDiscount = yinQiao >= 1 ? 25 : 0;

        bool cracked = meta.SigilReveal.CopperFigureCracked || yangWei >= 1 || yinWei >= 1;
        bool revealed = meta.SigilReveal.OldGodSigilRevealed || yinWei >= 1;

        return new MetaRunModifiers(
            BaseMaxHp: maxHp,
            PostCombatHeal: postCombatHeal,
            InnHealPercent: innHealPercent,
            SubKungFuSlotUnlocked: subSlot,
            BreakthroughThresholdReductionPercent: breakthroughReduction,
            MaxRespecTraits: maxRespecTraits,
            UltimateSlotUnlocked: ultimateSlot,
            UltimateStartReady: ultimateStartReady,
            StealTwoOfOneUnlocked: stealTwoOfOne,
            StartingSilverBonus: silverBonus,
            PotionSlots: potionSlots,
            MarketDiscountPercent: marketDiscount,
            FreeMarketRefreshCount: freeRefresh,
            InnMartialFusionUnlocked: innFusion,
            FirstTurnExtraDraw: firstTurnExtraDraw,
            StartingGrudge: startingGrudge,
            MarketRemoveDiscount: marketRemoveDiscount,
            MaxLoadoutBudget: ComputeMaxLoadoutBudget(meta),
            CopperFigureCracked: cracked,
            OldGodSigilRevealed: revealed);
    }
}
