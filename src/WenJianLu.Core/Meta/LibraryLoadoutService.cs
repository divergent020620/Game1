using WenJianLu.Core.Data;

namespace WenJianLu.Core.Meta;

public sealed record OriginTokenDefinition(string Id, string Name, string Description, int UnlockScrollCost, int LoadoutPointCost);

public sealed record LoadoutValidationResult(bool IsValid, int UsedPoints, int MaxPoints, string? Error);

public sealed record BuiltStartingLoadout(
    IReadOnlyList<CardDefinition> StartingDeck,
    KungFuDefinition MainKungFu,
    string? OriginTokenId,
    int UsedPoints,
    int MaxPoints);

/// <summary>
/// 藏经阁两步解锁（见过 → 消耗残卷解锁）与 12 点悟性开局配装校验 / 构建服务。
/// 严禁任何 ULTIMATE 绝学牌或 LEGENDARY 金色内功进入开局配装。
/// </summary>
public static class LibraryLoadoutService
{
    public const string TokenQingChengTassel = "tok_qc_tassel";
    public const string TokenRedContract = "tok_red_contract";
    public const string DefaultStarterKungFuId = "kf_tuna";

    public const int CommonCardUnlockScrolls = 3;
    public const int RareCardUnlockScrolls = 8;
    public const int RareKungFuUnlockScrolls = 10;
    public const int EpicKungFuUnlockScrolls = 22;
    public const int OriginTokenUnlockScrolls = 15;

    public const int CommonCardLoadoutPoints = 2;
    public const int RareCardLoadoutPoints = 4;
    public const int RemoveBaseCardLoadoutPoints = 3;
    public const int RareKungFuLoadoutPoints = 3;
    public const int EpicKungFuLoadoutPoints = 6;
    public const int OriginTokenLoadoutPoints = 2;

    public const int MaxCommonCardReplacements = 3;
    public const int MaxRareCardReplacements = 1;
    public const int MaxRemovableBaseSlotIndex = 7;

    public static IReadOnlyList<OriginTokenDefinition> AllOriginTokens { get; } =
    [
        new OriginTokenDefinition(
            TokenQingChengTassel,
            "青城破损剑穗",
            "开局偏向青城剑派牌池，首战附带 1 层「剑意」契机。",
            OriginTokenUnlockScrolls,
            OriginTokenLoadoutPoints),
        new OriginTokenDefinition(
            TokenRedContract,
            "撕裂的红契",
            "开局偏向市井讨薪牌池，首战工钱账本更易积攒怨念。",
            OriginTokenUnlockScrolls,
            OriginTokenLoadoutPoints),
    ];

    private static readonly Dictionary<string, OriginTokenDefinition> TokensById =
        AllOriginTokens.ToDictionary(t => t.Id, StringComparer.Ordinal);

    public static bool TryUnlockCard(MetaSaveData meta, CardCatalog cards, string cardId, out string? error)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(cards);

        if (!cards.CardsById.TryGetValue(cardId, out var card))
        {
            error = $"未知卡牌：{cardId}";
            return false;
        }

        if (card.CanSlotAsUltimate || string.Equals(card.Rarity, "ULTIMATE", StringComparison.OrdinalIgnoreCase))
        {
            error = $"绝学牌「{card.NormalState.Name}」严禁加入藏经阁开局配装。";
            return false;
        }

        if (card.IsPollution || string.Equals(card.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase))
        {
            error = $"基础牌或污染牌「{card.NormalState.Name}」不可通过藏经阁解锁。";
            return false;
        }

        if (meta.Codex.UnlockedCardIds.Contains(cardId))
        {
            error = $"卡牌「{card.NormalState.Name}」已解锁。";
            return false;
        }

        if (!meta.Codex.SeenCardIds.Contains(cardId))
        {
            error = $"需先在局内见过卡牌「{card.NormalState.Name}」，方可消耗残卷解锁。";
            return false;
        }

        int cost = GetCardUnlockScrollCost(card);
        if (cost <= 0)
        {
            error = $"卡牌「{card.NormalState.Name}」稀有度（{card.Rarity}）不支持开局配装解锁。";
            return false;
        }

        if (meta.Currencies.MartialScrolls < cost)
        {
            error = $"武学残卷不足：需要 {cost}，当前 {meta.Currencies.MartialScrolls}。";
            return false;
        }

        meta.Currencies.MartialScrolls -= cost;
        meta.Codex.UnlockedCardIds.Add(cardId);
        error = null;
        return true;
    }

    public static bool TryUnlockKungFu(MetaSaveData meta, KungFuCatalog kungFus, string kungFuId, out string? error)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(kungFus);

        if (!kungFus.KungfusById.TryGetValue(kungFuId, out var kf))
        {
            error = $"未知内功：{kungFuId}";
            return false;
        }

        if (string.Equals(kf.Rarity, "LEGENDARY", StringComparison.OrdinalIgnoreCase))
        {
            error = $"金色内功「{kf.Normal.Name}」严禁加入藏经阁开局配装。";
            return false;
        }

        if (string.Equals(kf.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase))
        {
            error = $"基础吐纳「{kf.Normal.Name}」默认自带，无需解锁。";
            return false;
        }

        if (meta.Codex.UnlockedKungFuIds.Contains(kungFuId))
        {
            error = $"内功「{kf.Normal.Name}」已解锁。";
            return false;
        }

        if (!meta.Codex.SeenKungFuIds.Contains(kungFuId))
        {
            error = $"需先在局内见过内功「{kf.Normal.Name}」，方可消耗残卷解锁。";
            return false;
        }

        int cost = GetKungFuUnlockScrollCost(kf);
        if (cost <= 0)
        {
            error = $"内功「{kf.Normal.Name}」稀有度（{kf.Rarity}）不支持开局配装解锁。";
            return false;
        }

        if (meta.Currencies.MartialScrolls < cost)
        {
            error = $"武学残卷不足：需要 {cost}，当前 {meta.Currencies.MartialScrolls}。";
            return false;
        }

        meta.Currencies.MartialScrolls -= cost;
        meta.Codex.UnlockedKungFuIds.Add(kungFuId);
        error = null;
        return true;
    }

    public static bool TryUnlockToken(MetaSaveData meta, string tokenId, out string? error)
    {
        ArgumentNullException.ThrowIfNull(meta);

        if (!TokensById.TryGetValue(tokenId, out var token))
        {
            error = $"未知门派信物：{tokenId}";
            return false;
        }

        if (meta.Codex.UnlockedTokenIds.Contains(tokenId))
        {
            error = $"门派信物「{token.Name}」已解锁。";
            return false;
        }

        if (meta.Currencies.MartialScrolls < token.UnlockScrollCost)
        {
            error = $"武学残卷不足：需要 {token.UnlockScrollCost}，当前 {meta.Currencies.MartialScrolls}。";
            return false;
        }

        meta.Currencies.MartialScrolls -= token.UnlockScrollCost;
        meta.Codex.UnlockedTokenIds.Add(tokenId);
        error = null;
        return true;
    }

    public static LoadoutValidationResult ValidateLoadout(
        MetaSaveData meta,
        ActiveLoadoutConfig config,
        CardCatalog mergedCards,
        KungFuCatalog kungFus,
        int? budgetOverride = null)
    {
        ArgumentNullException.ThrowIfNull(meta);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(mergedCards);
        ArgumentNullException.ThrowIfNull(kungFus);

        int maxPoints = budgetOverride ?? MeridianService.ComputeMaxLoadoutBudget(meta);
        int usedPoints = 0;
        int commonCount = 0;
        int rareCount = 0;

        foreach (string cardId in config.ReplacedCardIds)
        {
            if (!mergedCards.CardsById.TryGetValue(cardId, out var card))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"配装包含未知卡牌：{cardId}");
            }

            if (card.CanSlotAsUltimate || string.Equals(card.Rarity, "ULTIMATE", StringComparison.OrdinalIgnoreCase))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"绝学牌「{card.NormalState.Name}」禁止带入开局配装。");
            }

            if (!meta.Codex.UnlockedCardIds.Contains(cardId))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"卡牌「{card.NormalState.Name}」尚未在藏经阁解锁。");
            }

            if (string.Equals(card.Rarity, "COMMON", StringComparison.OrdinalIgnoreCase))
            {
                commonCount++;
                if (commonCount > MaxCommonCardReplacements)
                {
                    return new LoadoutValidationResult(false, usedPoints, maxPoints, $"普通牌替换上限为 {MaxCommonCardReplacements} 张。");
                }

                usedPoints += CommonCardLoadoutPoints;
            }
            else if (string.Equals(card.Rarity, "RARE", StringComparison.OrdinalIgnoreCase))
            {
                rareCount++;
                if (rareCount > MaxRareCardReplacements)
                {
                    return new LoadoutValidationResult(false, usedPoints, maxPoints, $"稀有牌替换上限为 {MaxRareCardReplacements} 张。");
                }

                usedPoints += RareCardLoadoutPoints;
            }
            else
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"卡牌「{card.NormalState.Name}」稀有度（{card.Rarity}）不可用于开局替换。");
            }
        }

        if (config.RemovedBaseSlotIndex.HasValue)
        {
            int idx = config.RemovedBaseSlotIndex.Value;
            if (idx < 0 || idx > MaxRemovableBaseSlotIndex)
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"移除基础牌槽位索引必须位于 0..{MaxRemovableBaseSlotIndex}（拳脚/招架）。");
            }

            usedPoints += RemoveBaseCardLoadoutPoints;
        }

        if (!string.IsNullOrWhiteSpace(config.EquippedKungFuId))
        {
            string kfId = config.EquippedKungFuId;
            if (!kungFus.KungfusById.TryGetValue(kfId, out var kf))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"配装包含未知内功：{kfId}");
            }

            if (string.Equals(kf.Rarity, "LEGENDARY", StringComparison.OrdinalIgnoreCase))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"金色内功「{kf.Normal.Name}」禁止带入开局配装。");
            }

            if (!string.Equals(kf.Rarity, "BASIC", StringComparison.OrdinalIgnoreCase))
            {
                if (!meta.Codex.UnlockedKungFuIds.Contains(kfId))
                {
                    return new LoadoutValidationResult(false, usedPoints, maxPoints, $"内功「{kf.Normal.Name}」尚未在藏经阁解锁。");
                }

                if (string.Equals(kf.Rarity, "RARE", StringComparison.OrdinalIgnoreCase))
                {
                    usedPoints += RareKungFuLoadoutPoints;
                }
                else if (string.Equals(kf.Rarity, "EPIC", StringComparison.OrdinalIgnoreCase))
                {
                    usedPoints += EpicKungFuLoadoutPoints;
                }
                else
                {
                    return new LoadoutValidationResult(false, usedPoints, maxPoints, $"内功「{kf.Normal.Name}」稀有度（{kf.Rarity}）不可用于开局配装。");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(config.OriginTokenId))
        {
            if (!TokensById.TryGetValue(config.OriginTokenId, out var token))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"未知门派信物：{config.OriginTokenId}");
            }

            if (!meta.Codex.UnlockedTokenIds.Contains(config.OriginTokenId))
            {
                return new LoadoutValidationResult(false, usedPoints, maxPoints, $"门派信物「{token.Name}」尚未解锁。");
            }

            usedPoints += token.LoadoutPointCost;
        }

        if (usedPoints > maxPoints)
        {
            return new LoadoutValidationResult(false, usedPoints, maxPoints, $"悟性点数超支：已用 {usedPoints} / 上限 {maxPoints}。");
        }

        return new LoadoutValidationResult(true, usedPoints, maxPoints, null);
    }

    public static BuiltStartingLoadout BuildStartingLoadout(
        MetaSaveData meta,
        ActiveLoadoutConfig config,
        CardCatalog starterCatalog,
        CardCatalog mergedCards,
        KungFuCatalog kungFus,
        int? budgetOverride = null)
    {
        ArgumentNullException.ThrowIfNull(starterCatalog);

        var validation = ValidateLoadout(meta, config, mergedCards, kungFus, budgetOverride);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException($"Invalid starting loadout: {validation.Error}");
        }

        var deck = new List<CardDefinition>(starterCatalog.StarterDeckCardIds.Count);
        foreach (string id in starterCatalog.StarterDeckCardIds)
        {
            deck.Add(starterCatalog.CardsById.TryGetValue(id, out var starterCard)
                ? starterCard
                : mergedCards.CardsById[id]);
        }

        // Apply replacement cards onto base slots (skipping the removed slot if any)
        int replaceCursor = 0;
        for (int slot = 0; slot < deck.Count && replaceCursor < config.ReplacedCardIds.Count; slot++)
        {
            if (config.RemovedBaseSlotIndex.HasValue && slot == config.RemovedBaseSlotIndex.Value)
            {
                continue;
            }

            deck[slot] = mergedCards.CardsById[config.ReplacedCardIds[replaceCursor++]];
        }

        if (config.RemovedBaseSlotIndex.HasValue && config.RemovedBaseSlotIndex.Value < deck.Count)
        {
            deck.RemoveAt(config.RemovedBaseSlotIndex.Value);
        }

        string mainKfId = string.IsNullOrWhiteSpace(config.EquippedKungFuId)
            ? DefaultStarterKungFuId
            : config.EquippedKungFuId;
        var mainKf = kungFus.KungfusById[mainKfId];

        return new BuiltStartingLoadout(
            StartingDeck: deck,
            MainKungFu: mainKf,
            OriginTokenId: config.OriginTokenId,
            UsedPoints: validation.UsedPoints,
            MaxPoints: validation.MaxPoints);
    }

    public static int GetCardUnlockScrollCost(CardDefinition card)
    {
        if (card.CanSlotAsUltimate || card.IsPollution) return 0;
        return card.Rarity.ToUpperInvariant() switch
        {
            "COMMON" => CommonCardUnlockScrolls,
            "RARE" => RareCardUnlockScrolls,
            _ => 0,
        };
    }

    public static int GetKungFuUnlockScrollCost(KungFuDefinition kf)
    {
        return kf.Rarity.ToUpperInvariant() switch
        {
            "RARE" => RareKungFuUnlockScrolls,
            "EPIC" => EpicKungFuUnlockScrolls,
            _ => 0,
        };
    }
}
