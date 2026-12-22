namespace WenJianLu.Core.Run;

public sealed record PotionDefinition(
    string Id,
    string Name,
    string Description,
    bool CombatOnly,
    bool RequiresEnemyTarget,
    int Price);

/// <summary>
/// Pure C# catalog of Act 1+ Wuxia potions usable during combat (or out-of-combat for healing).
/// </summary>
public static class PotionCatalog
{
    public const string IdJinChuang = "pot_jin_chuang";
    public const string IdHuoQi = "pot_huo_qi";
    public const string IdPoJia = "pot_po_jia";
    public const string IdQingXin = "pot_qing_xin";
    public const string IdTieBu = "pot_tie_bu";

    public static IReadOnlyList<PotionDefinition> AllPotions { get; } =
    [
        new PotionDefinition(IdJinChuang, "金创药", "回复 15 点气血（战斗内外均可使用）", CombatOnly: false, RequiresEnemyTarget: false, Price: 45),
        new PotionDefinition(IdHuoQi, "回气丹", "本回合立刻获得 2 点真气", CombatOnly: true, RequiresEnemyTarget: false, Price: 50),
        new PotionDefinition(IdPoJia, "破定散", "削减指定敌人 3 点定力", CombatOnly: true, RequiresEnemyTarget: true, Price: 50),
        new PotionDefinition(IdQingXin, "清心露", "窥真 -12，立刻抽 2 张牌", CombatOnly: true, RequiresEnemyTarget: false, Price: 55),
        new PotionDefinition(IdTieBu, "铁布衫丸", "本回合获得 12 点架势", CombatOnly: true, RequiresEnemyTarget: false, Price: 45),
    ];

    private static readonly Dictionary<string, PotionDefinition> PotionsById =
        AllPotions.ToDictionary(p => p.Id, StringComparer.Ordinal);

    public static bool TryGet(string id, out PotionDefinition? definition)
        => PotionsById.TryGetValue(id, out definition);

    public static PotionDefinition GetRequired(string id)
    {
        if (!PotionsById.TryGetValue(id, out var def))
        {
            throw new ArgumentException($"Unknown potion id '{id}'.", nameof(id));
        }

        return def;
    }
}
