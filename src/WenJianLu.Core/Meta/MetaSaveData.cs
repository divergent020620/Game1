namespace WenJianLu.Core.Meta;

/// <summary>
/// Cross-run meta-progression root data model serialized to <c>meta_save.json</c>.
/// Pure C# data container with zero engine dependencies.
/// </summary>
public sealed class MetaSaveData
{
    public const int CurrentSaveVersion = 1;

    public int SaveVersion { get; set; } = CurrentSaveVersion;

    public MetaCurrencies Currencies { get; set; } = new();

    /// <summary>Meridian id -> unlocked tier (0..3).</summary>
    public Dictionary<string, int> Meridians { get; set; } = CreateDefaultMeridians();

    public SigilRevealState SigilReveal { get; set; } = new();

    public LibraryCodexState Codex { get; set; } = new();

    public ActiveLoadoutConfig ActiveLoadout { get; set; } = new();

    public MetaNarrativeFlags NarrativeFlags { get; set; } = new();

    public static Dictionary<string, int> CreateDefaultMeridians() => new(StringComparer.Ordinal)
    {
        [MeridianService.IdRen] = 0,
        [MeridianService.IdChong] = 0,
        [MeridianService.IdDu] = 0,
        [MeridianService.IdDai] = 0,
        [MeridianService.IdYangQiao] = 0,
        [MeridianService.IdYinQiao] = 0,
        [MeridianService.IdYangWei] = 0,
        [MeridianService.IdYinWei] = 0,
    };

    public int GetMeridianTier(string meridianId)
        => Meridians.TryGetValue(meridianId, out int tier) ? tier : 0;
}

public sealed class MetaCurrencies
{
    /// <summary>实战感悟：用于打通奇经八脉。</summary>
    public int CombatInsight { get; set; }

    /// <summary>武学残卷：用于藏经阁图鉴永久解锁。</summary>
    public int MartialScrolls { get; set; }
}

/// <summary>
/// 第 7/8 脉旧日印记翻转接口状态位（供 Sprint 6 破庙铜人 Shader / 演出直接读取）。
/// </summary>
public sealed class SigilRevealState
{
    public bool CopperFigureCracked { get; set; }

    public bool OldGodSigilRevealed { get; set; }
}

/// <summary>藏经阁两步解锁图鉴：局内见过（Seen）→ 消耗武学残卷解锁（Unlocked）。</summary>
public sealed class LibraryCodexState
{
    public HashSet<string> SeenCardIds { get; set; } = new(StringComparer.Ordinal);

    public HashSet<string> UnlockedCardIds { get; set; } = new(StringComparer.Ordinal);

    public HashSet<string> SeenKungFuIds { get; set; } = new(StringComparer.Ordinal);

    public HashSet<string> UnlockedKungFuIds { get; set; } = new(StringComparer.Ordinal);

    public HashSet<string> UnlockedTokenIds { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>12 点悟性开局配装方案。</summary>
public sealed class ActiveLoadoutConfig
{
    /// <summary>替换基础牌库卡位的已解锁卡牌 ID 列表（普通 2 点最多 3 张，稀有 4 点最多 1 张）。</summary>
    public List<string> ReplacedCardIds { get; set; } = new();

    /// <summary>可选移除的基础牌槽位索引（0..7，对应 4 拳脚 / 4 招架），消耗 3 点，最多 1 张。</summary>
    public int? RemovedBaseSlotIndex { get; set; }

    /// <summary>可选携带的初始内功 ID（蓝 3 点 / 紫 6 点，互斥，严禁金色内功）。</summary>
    public string? EquippedKungFuId { get; set; }

    /// <summary>可选携带的门派信物 ID（2 点，最多 1 件）。</summary>
    public string? OriginTokenId { get; set; }
}

public sealed class MetaNarrativeFlags
{
    public int CompletedRuns { get; set; }

    public int Victories { get; set; }

    public int HighestActReached { get; set; }

    public HashSet<string> StoryFlags { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Aggregated run-time modifiers computed from unlocked meridians (primarily Meridians 1–4 + 5–8 hooks).</summary>
public sealed record MetaRunModifiers(
    int BaseMaxHp,
    int PostCombatHeal,
    int InnHealPercent,
    bool SubKungFuSlotUnlocked,
    int BreakthroughThresholdReductionPercent,
    int MaxRespecTraits,
    bool UltimateSlotUnlocked,
    bool UltimateStartReady,
    bool StealTwoOfOneUnlocked,
    int StartingSilverBonus,
    int PotionSlots,
    int MarketDiscountPercent,
    int FreeMarketRefreshCount,
    bool InnMartialFusionUnlocked,
    int FirstTurnExtraDraw,
    int StartingGrudge,
    int MarketRemoveDiscount,
    int MaxLoadoutBudget,
    bool CopperFigureCracked,
    bool OldGodSigilRevealed);
