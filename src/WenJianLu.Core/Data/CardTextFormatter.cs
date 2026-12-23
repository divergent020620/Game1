using System.Text;

namespace WenJianLu.Core.Data;

/// <summary>
/// Single source of truth for player-facing card rule text and enemy intent text.
/// Shared by the headless preview (<c>EffectiveCardView.RulesDescription</c>) and the Godot UI.
/// </summary>
public static class CardTextFormatter
{
    public static string FormatComboRoleCn(string? comboRole) => (comboRole ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "OPENER" => "一·起手",
        "CHAINER" => "二·承接",
        "FINISHER" => "三·收势",
        _ => string.Empty,
    };

    public static string FormatRarityCn(string? rarity) => (rarity ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "STARTER" or "BASIC" => "基础",
        "COMMON" => "寻常",
        "RARE" => "珍稀",
        "ULTIMATE" => "绝学",
        "POLLUTION" => "污染",
        _ => string.Empty,
    };

    public static string FormatParryStyleCn(string? parryStyle) => (parryStyle ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "SOFT" => "柔破刚",
        "HARD" => "刚破快",
        _ => string.Empty,
    };

    public static string FormatCardTypeCn(string? cardType) => (cardType ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "ATTACK" => "攻招",
        "PARRY" => "招架",
        "SKILL" => "身法",
        "POWER" => "功法",
        "POLLUTION" => "污染",
        _ => string.Empty,
    };

    /// <summary>
    /// Renders the complete, player-readable rule text for a card in its effective dual state.
    /// Never falls back to FlavorText while the card carries effects and never prints raw enum ids.
    /// </summary>
    public static string FormatCardRules(
        CardDefinition card,
        bool isCorruptedTier = false,
        bool upgraded = false,
        Func<int, int>? damageScaler = null,
        Func<int, int>? blockScaler = null,
        int currentSwordIntent = 0,
        bool isChainerActive = false,
        bool isFinisherActive = false)
    {
        ArgumentNullException.ThrowIfNull(card);
        var state = isCorruptedTier && card.AltState is not null ? card.AltState : card.NormalState;
        var ctx = new FormatContext(card, state, upgraded, damageScaler, blockScaler, currentSwordIntent, isChainerActive, isFinisherActive);

        var clauses = new List<string>();
        string? playCondition = PlayConditionText(card, state);
        if (playCondition is not null) clauses.Add(playCondition);
        foreach (var effect in state.Effects)
        {
            string text = DescribeEffect(effect, ctx);
            if (!string.IsNullOrEmpty(text)) clauses.Add(text);
        }

        if (card.ExhaustOnPlay) clauses.Add("消耗");
        if (card.RetainInHand) clauses.Add("保留");
        if (card.Unplayable) clauses.Insert(0, "不可打出");

        string output = clauses.Count > 0 ? string.Join("；", clauses) + "。" : string.Empty;
        if (string.IsNullOrEmpty(output) || string.Equals(output, state.FlavorText, StringComparison.Ordinal))
        {
            output = "暂无额外规则。";
        }

        return output;
    }

    /// <summary>Concise "base → upgraded(+)" summary for the reward/inn/codex upgrade preview.</summary>
    public static string FormatCardUpgradeDiff(CardDefinition card, bool isCorruptedTier = false)
    {
        ArgumentNullException.ThrowIfNull(card);
        var state = isCorruptedTier && card.AltState is not null ? card.AltState : card.NormalState;
        var parts = new List<string>();
        CollectUpgradeDiff(state.Effects, parts);
        string body = parts.Count > 0 ? string.Join("；", parts.Distinct(StringComparer.Ordinal)) : "升级后数值不变";
        return $"原版 → 升级(+)：{body}";
    }

    /// <summary>Complete enemy intent line: style tag, attack/block numbers and every side effect.</summary>
    public static string FormatEnemyIntent(EnemyIntentDefinition intent, bool isStunned = false)
    {
        if (isStunned) return "✦ 门户大开 · 眩晕";
        ArgumentNullException.ThrowIfNull(intent);

        var parts = new List<string>();
        if (intent.Damage > 0)
        {
            int hits = Math.Max(1, intent.Hits);
            parts.Add(hits > 1 ? $"伤{intent.Damage}×{hits}" : $"伤{intent.Damage}");
        }
        if (intent.Block > 0) parts.Add($"架+{intent.Block}");
        if (intent.Pierce) parts.Add("穿甲");
        if (intent.InternalInjury > 0) parts.Add($"内伤+{intent.InternalInjury}");
        if (intent.PlayerWeakTurns > 0) parts.Add($"虚弱{intent.PlayerWeakTurns}T");
        if (intent.PlayerDrawDelta < 0) parts.Add($"下回合少抽{-intent.PlayerDrawDelta}张");
        else if (intent.PlayerDrawDelta > 0) parts.Add($"下回合多抽{intent.PlayerDrawDelta}张");
        if (!string.IsNullOrWhiteSpace(intent.InjectCardId))
        {
            int count = Math.Max(1, intent.InjectCount);
            parts.Add($"塞入呓语×{count}");
        }
        if (intent.SelfStrength > 0) parts.Add($"力量+{intent.SelfStrength}");
        if (intent.Thorns > 0) parts.Add($"反震+{intent.Thorns}");
        if (intent.CleanseDebuffs) parts.Add("清负面");
        if (intent.ResetPosture) parts.Add("重置定力");
        if (intent.DiscardRandomHandOnHit) parts.Add("命中弃牌");
        if (!string.IsNullOrWhiteSpace(intent.EnableAura)) parts.Add("开启领域");
        if (intent.PlayerInsightDelta > 0) parts.Add($"窥真+{intent.PlayerInsightDelta}");
        else if (intent.PlayerInsightDelta < 0) parts.Add($"窥真{intent.PlayerInsightDelta}");
        if (intent.RandomHandCostMod != 0) parts.Add(intent.RandomHandCostMod < 0 ? $"随机改费{intent.RandomHandCostMod}" : $"随机加费+{intent.RandomHandCostMod}");
        if (intent.AllyStrengthBuff > 0 || intent.AllyBlockBuff > 0)
        {
            var ally = new List<string>();
            if (intent.AllyStrengthBuff > 0) ally.Add($"力量+{intent.AllyStrengthBuff}");
            if (intent.AllyBlockBuff > 0) ally.Add($"架+{intent.AllyBlockBuff}");
            parts.Add($"增益友军({string.Join("/", ally)})");
        }
        if (intent.ImmuneComboBonus) parts.Add("免疫连招加成");
        if (intent.HalveSelfInternalInjury) parts.Add("内伤减半");
        if (intent.OnNotStaggeredInjectWhisper) parts.Add("未破招塞入呓语");

        string style = IntentStyleCn(intent.Style);
        string prefix = string.IsNullOrEmpty(style) ? $"【{intent.Name}】" : $"【{style}】{intent.Name}";
        return parts.Count > 0 ? $"{prefix}：{string.Join(" · ", parts)}" : prefix;
    }

    private static string IntentStyleCn(string? style) => (style ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "HARD" => "刚",
        "FAST" => "快",
        "TOXIC" => "毒",
        "BUFF" => "蓄",
        _ => string.Empty,
    };

    private static string? PlayConditionText(CardDefinition card, CardStateDefinition state)
    {
        if (card.Id == "qc_qingfeng" && ReferenceEquals(state, card.NormalState)) return "仅本回合首张牌可打出";
        if (card.Id == "qc_taixu" && ReferenceEquals(state, card.NormalState)) return "仅在连招状态下可打出";
        if (card.Id == "sj_cuikou") return "仅在触发承接连招时可打出";
        return null;
    }

    private sealed class FormatContext
    {
        public FormatContext(CardDefinition card, CardStateDefinition state, bool upgraded,
            Func<int, int>? damageScaler, Func<int, int>? blockScaler, int currentSwordIntent,
            bool isChainerActive, bool isFinisherActive)
        {
            Card = card;
            State = state;
            Upgraded = upgraded;
            DamageScaler = damageScaler;
            BlockScaler = blockScaler;
            CurrentSwordIntent = currentSwordIntent;
            IsChainerActive = isChainerActive;
            IsFinisherActive = isFinisherActive;
        }

        public CardDefinition Card { get; }
        public CardStateDefinition State { get; }
        public bool Upgraded { get; }
        public Func<int, int>? DamageScaler { get; }
        public Func<int, int>? BlockScaler { get; }
        public int CurrentSwordIntent { get; }
        public bool IsChainerActive { get; }
        public bool IsFinisherActive { get; }

        public int Value(CardEffectDefinition effect) => Upgraded ? effect.Upgraded : effect.Base;
        public int ScaleDamage(int raw) => raw <= 0 ? Math.Max(0, raw) : DamageScaler?.Invoke(raw) ?? raw;
        public int ScaleBlock(int raw) => raw <= 0 ? Math.Max(0, raw) : BlockScaler?.Invoke(raw) ?? raw;
    }

    private static string DescribeEffect(CardEffectDefinition effect, FormatContext ctx)
    {
        if (effect is null) return string.Empty;
        int value = ctx.Value(effect);
        string op = (effect.Op ?? string.Empty).Trim().ToUpperInvariant();
        switch (op)
        {
            case "DEAL_DAMAGE":
                {
                    int dmg = ctx.ScaleDamage(value);
                    string hits = effect.Hits > 1 ? $"{dmg}×{effect.Hits}" : $"{dmg}";
                    var sb = new StringBuilder();
                    sb.Append($"{TargetForDamage(effect.Target, ctx)}造成 {hits} 点伤害");
                    if (!string.IsNullOrWhiteSpace(effect.ScaleBy))
                    {
                        sb.Append($"（{ScaleText(effect.ScaleBy!, ctx)}）");
                    }
                    if (effect.IgnoreBlock) sb.Append("，无视架势");
                    if (effect.IgnoreBoneArmor || effect.IncludeBoneArmor) sb.Append("，无视骨甲");
                    return sb.ToString();
                }
            case "CONSUME_RESOURCE_DAMAGE":
                {
                    string target = TargetForDamage(effect.Target, ctx);
                    string resource = ResourceName(effect.Resource);
                    int perStack = ctx.Upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
                    bool sword = IsSwordIntent(effect.Resource);
                    int totalRaw = sword ? value + ctx.CurrentSwordIntent * perStack : value;
                    int total = ctx.ScaleDamage(totalRaw);
                    if (sword && ctx.CurrentSwordIntent > 0)
                    {
                        return $"{target}消耗全部{resource}，造成 {total} 点伤害（基础 {value} + {ctx.CurrentSwordIntent} 层{resource}×{perStack}）";
                    }
                    return $"{target}消耗全部{resource}，造成 {total} 点伤害（基础 {value}，每层{resource}额外 +{perStack}）";
                }
            case "CONSUME_DEBT_DAMAGE":
                {
                    string target = TargetForDamage(effect.Target, ctx);
                    int perStack = ctx.Upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
                    string ratio = effect.RatioPercent >= 100
                        ? "全部欠账"
                        : effect.RatioPercent == 50 ? "一半欠账（50%，向上取整）" : $"{effect.RatioPercent}% 欠账";
                    var sb = new StringBuilder();
                    sb.Append($"{target}结算{ratio}，造成 {value} 点基础伤害，每层欠账额外 +{perStack} 点真伤");
                    if (effect.IgnoreBlock) sb.Append("（无视架势）");
                    if (effect.IgnoreBoneArmor || effect.IncludeBoneArmor) sb.Append("（无视骨甲）");
                    if (effect.HealPerStack > 0) sb.Append($"，每结算 1 层回复 {effect.HealPerStack} 点生命");
                    if (effect.PostureBreakPerStacks > 0) sb.Append($"，每结算 {effect.PostureBreakPerStacks} 层削减 1 点定力");
                    if (effect.QiPerStacks > 0) sb.Append($"，每结算 {effect.QiPerStacks} 层回复 1 点真气");
                    return sb.ToString();
                }
            case "GAIN_BLOCK":
                {
                    int blk = ctx.ScaleBlock(value);
                    return $"{TargetForGain(effect.Target)}获得 {blk} 点架势";
                }
            case "APPLY_PARRY":
                {
                    int blk = ctx.ScaleBlock(value);
                    bool soft = string.Equals(effect.ParryStyle, "SOFT", StringComparison.OrdinalIgnoreCase);
                    string style = soft ? "柔劲招架（柔破刚）" : "刚劲招架（刚破快）";
                    var sb = new StringBuilder();
                    sb.Append($"获得 {blk} 点架势并进入{style}");
                    if (effect.CounterReflectPercent > 0) sb.Append($"，化解时反弹 {effect.CounterReflectPercent}% 伤害");
                    if (effect.ParryCounterEffects is { Count: > 0 })
                    {
                        sb.Append($"，化解时触发：{DescribeFullList(effect.ParryCounterEffects, ctx)}");
                    }
                    return sb.ToString();
                }
            case "BREAK_POSTURE":
                return $"{TargetShort(effect.Target)}削减 {value} 点定力";
            case "DRAW_CARDS":
                return $"抽 {value} 张牌";
            case "GAIN_QI":
                return $"回复 {value} 点真气";
            case "GAIN_RESOURCE":
                {
                    if (IsSwordIntent(effect.Resource)) return $"获得 {value} 层「剑意」";
                    if (IsQiResource(effect.Resource)) return $"回复 {value} 点真气";
                    if (string.Equals(effect.Resource, "SILVER", StringComparison.OrdinalIgnoreCase)) return $"获得 {value} 两银子";
                    return $"获得 {value} 点{ResourceName(effect.Resource)}";
                }
            case "APPLY_DEBT":
                return $"{TargetShort(effect.Target)}施加 {value} 层「欠账」";
            case "DOUBLE_DEBT":
                return $"{TargetShort(effect.Target)}「欠账」翻倍";
            case "MODIFY_INSIGHT":
                return value >= 0 ? $"窥真 +{value}" : $"窥真 {value}";
            case "BURN_POLLUTION":
                {
                    int count = value > 0 ? value : 0;
                    string zone = ZoneName(effect.Zone);
                    string filter = FormatCardFilter(effect.CardFilter, effect.CardId);
                    string verb = count > 0 ? $"焚毁{zone}中至多 {count} 张污染牌" : $"焚毁{zone}中全部污染牌";
                    var sb = new StringBuilder(verb);
                    if (!string.IsNullOrEmpty(filter)) sb.Append($"（{filter}）");
                    if (effect.Then is { Count: > 0 })
                    {
                        sb.Append(count == 1 ? "，若成功焚毁：" : "，每焚毁 1 张：");
                        sb.Append(DescribeFullList(effect.Then, ctx));
                    }
                    return sb.ToString();
                }
            case "INJECT_CARD":
                {
                    int count = effect.Count > 0 ? effect.Count : 1;
                    string name = PollutionCardName(effect.CardId);
                    string zone = ZoneName(effect.Zone);
                    return $"向{zone}塞入 {count} 张【{name}】";
                }
            case "GRANT_LEDGER_GRUDGE":
                return $"工钱怨念 +{value}";
            case "HEAL":
                {
                    string suffix = effect.MaxTriggersPerCombat > 0 ? $"（每场战斗最多 {effect.MaxTriggersPerCombat} 次）" : string.Empty;
                    return $"{TargetShort(effect.Target)}回复 {value} 点生命{suffix}";
                }
            case "LOSE_HP":
                return effect.Target == "SELF" ? $"自身失去 {value} 点生命" : $"{TargetShort(effect.Target)}失去 {value} 点生命";
            case "APPLY_STATUS":
                {
                    string status = StatusText(effect.Status, value);
                    if (effect.Target == "SELF") return status;
                    return $"对{TargetShort(effect.Target)}施加：{status}";
                }
            case "REGISTER_POWER":
                {
                    string name = PowerName(effect.PowerId);
                    string trigger = PowerTriggerText(effect.PowerId);
                    string then = effect.Then is { Count: > 0 } ? DescribeFullList(effect.Then, ctx) : "生效";
                    return $"获得能力【{name}】：{trigger}{then}";
                }
            case "PULL_CARD":
                {
                    int count = effect.Count > 0 ? effect.Count : Math.Max(1, value);
                    string zone = ZoneName(effect.Zone);
                    string filter = FormatTag(effect.FilterTag);
                    var sb = new StringBuilder($"从{zone}检索 {count} 张{filter}牌置入手牌");
                    if (effect.CostDelta < 0) sb.Append($"，并使其费用 -{-effect.CostDelta}");
                    else if (effect.CostDelta > 0) sb.Append($"，并使其费用 +{effect.CostDelta}");
                    return sb.ToString();
                }
            case "DISCARD_CARDS":
                {
                    int count = effect.Count > 0 ? effect.Count : Math.Max(1, value);
                    var sb = new StringBuilder($"丢弃最多 {count} 张手牌");
                    if (effect.Then is { Count: > 0 })
                    {
                        sb.Append($"；每丢弃 1 张：{DescribeFullList(effect.Then, ctx)}");
                    }
                    return sb.ToString();
                }
            case "CLEANSE_SELF_DEBUFF":
                return value >= 99 ? "清除自身全部负面状态" : $"清除自身 {Math.Max(1, value)} 项负面状态";
            case "MODIFY_NEXT_CARD_COST":
                {
                    int delta = effect.CostDelta != 0 ? effect.CostDelta : value;
                    string filter = FormatTag(effect.FilterTag);
                    string sign = delta <= 0 ? $"-{Math.Abs(delta)}" : $"+{delta}";
                    return $"本回合下张{filter}牌费用 {sign}";
                }
            case "BREAK_ALL_BLOCK":
                {
                    string target = TargetShort(effect.Target);
                    string text = value > 0 ? $"{target}至多 {value} 点架势被清除" : $"清除{target}全部架势";
                    if (effect.IncludeBoneArmor || effect.IgnoreBoneArmor) text += "并粉碎其骨甲";
                    return text;
                }
            case "FREE_AUDIT_LEDGER":
                return "免费发动【核对账目】焚毁手中全部污染牌";
            case "GRANT_SILVER":
                return $"获得 {value} 两银子";
            case "CONDITIONAL":
                return DescribeConditional(effect, ctx);
            case "BRANCH_DAMAGE":
                return DescribeBranchPair(effect.Condition, effect.IfTrue, effect.IfFalse, ctx);
            default:
                return "特殊效果";
        }
    }

    private static string DescribeConditional(CardEffectDefinition effect, FormatContext ctx)
    {
        bool hasBranches = effect.IfTrue is { Count: > 0 } || effect.IfFalse is { Count: > 0 };
        if (hasBranches)
        {
            string branchText = DescribeBranchPair(effect.Condition, effect.IfTrue, effect.IfFalse, ctx);
            if (effect.Then is { Count: > 0 })
            {
                branchText = string.IsNullOrEmpty(branchText)
                    ? DescribeFullList(effect.Then, ctx)
                    : $"{branchText}；另外{DescribeFullList(effect.Then, ctx)}";
            }
            return branchText;
        }
        if (effect.Then is { Count: > 0 })
        {
            return $"若{FormatConditionCn(effect.Condition)}：{DescribeFullList(effect.Then, ctx)}";
        }
        return string.Empty;
    }

    private static string DescribeBranchPair(string? condition, IReadOnlyList<CardEffectDefinition>? ifTrue,
        IReadOnlyList<CardEffectDefinition>? ifFalse, FormatContext ctx)
    {
        string cond = (condition ?? string.Empty).Trim().ToUpperInvariant();
        string trueDesc = ifTrue is { Count: > 0 } ? DescribeCompactList(ifTrue, ctx) : string.Empty;
        string falseDesc = ifFalse is { Count: > 0 } ? DescribeCompactList(ifFalse, ctx) : string.Empty;

        if (cond == "COMBO_CHAINER_TRIGGERED")
        {
            if (trueDesc.Length > 0 && falseDesc.Length > 0) return $"单出 {falseDesc}；承接改为 {trueDesc}";
            if (trueDesc.Length > 0) return $"承接触发后：{trueDesc}";
            return $"单出 {falseDesc}";
        }
        if (cond == "COMBO_FINISHER_TRIGGERED")
        {
            if (trueDesc.Length > 0 && falseDesc.Length > 0) return $"单出 {falseDesc}；收势改为 {trueDesc}";
            if (trueDesc.Length > 0) return $"收势触发后：{trueDesc}";
            return $"单出 {falseDesc}";
        }
        if (cond == "TARGET_HAS_BLOCK_OR_DEFEND_INTENT")
        {
            if (trueDesc.Length > 0 && falseDesc.Length > 0) return $"造成 {falseDesc}；对手有架势或防守时改为 {trueDesc}";
            if (trueDesc.Length > 0) return $"对手有架势或防守时：{trueDesc}";
            return $"造成 {falseDesc}";
        }

        string cn = FormatConditionCn(cond);
        if (trueDesc.Length > 0 && falseDesc.Length > 0) return $"通常：{falseDesc}；若{cn}：{trueDesc}";
        if (trueDesc.Length > 0) return $"若{cn}：{trueDesc}";
        if (falseDesc.Length > 0) return $"若不{cn}：{falseDesc}";
        return string.Empty;
    }

    private static string DescribeCompactList(IReadOnlyList<CardEffectDefinition> effects, FormatContext ctx)
    {
        var entries = new List<(string Op, string Text)>();
        foreach (var effect in effects)
        {
            if (effect is null) continue;
            string op = (effect.Op ?? string.Empty).Trim().ToUpperInvariant();
            int value = ctx.Value(effect);
            string text = op switch
            {
                "DEAL_DAMAGE" => FormatCompactDamage(effect, value, ctx),
                "CONSUME_RESOURCE_DAMAGE" => FormatCompactConsumeResource(effect, value, ctx),
                "CONSUME_DEBT_DAMAGE" => FormatCompactConsumeDebt(effect, value, ctx),
                "BREAK_POSTURE" => $"削 {value} 定力",
                "LOSE_HP" => $"自损 {value} 血",
                "GAIN_QI" => $"回 {value} 气",
                "GAIN_BLOCK" => $"获得 {ctx.ScaleBlock(value)} 架势",
                "GAIN_RESOURCE" when IsSwordIntent(effect.Resource) => $"获 {value} 剑意",
                "GAIN_RESOURCE" when IsQiResource(effect.Resource) => $"回 {value} 气",
                "APPLY_DEBT" => $"施加 {value} 层欠账",
                "DOUBLE_DEBT" => "欠账翻倍",
                "DRAW_CARDS" => $"抽 {value} 张",
                "HEAL" => $"回 {value} 血",
                "BREAK_ALL_BLOCK" => value > 0 ? $"破 {value} 架势" : "清空架势",
                "MODIFY_INSIGHT" => value >= 0 ? $"窥真+{value}" : $"窥真{value}",
                "INJECT_CARD" => $"塞入 {(effect.Count > 0 ? effect.Count : 1)} 张{PollutionCardName(effect.CardId)}",
                "APPLY_STATUS" => StatusText(effect.Status, value),
                "GRANT_LEDGER_GRUDGE" => $"怨念+{value}",
                "APPLY_PARRY" => $"招架 {ctx.ScaleBlock(value)}",
                _ => DescribeEffect(effect, ctx),
            };
            if (!string.IsNullOrEmpty(text)) entries.Add((op, text));
        }

        if (entries.Count == 0) return string.Empty;
        var sb = new StringBuilder(entries[0].Text);
        for (int i = 1; i < entries.Count; i++)
        {
            bool joinWithAnd = i == 1
                && (entries[0].Op is "DEAL_DAMAGE" or "CONSUME_RESOURCE_DAMAGE" or "CONSUME_DEBT_DAMAGE")
                && entries[i].Op is "BREAK_POSTURE" or "BREAK_ALL_BLOCK";
            sb.Append(joinWithAnd ? "并" : "、");
            sb.Append(entries[i].Text);
        }
        return sb.ToString();
    }

    private static string FormatCompactDamage(CardEffectDefinition effect, int value, FormatContext ctx)
    {
        int dmg = ctx.ScaleDamage(value);
        string baseText = effect.Hits > 1 ? $"{dmg}×{effect.Hits} 伤" : $"{dmg} 伤";
        if (effect.IgnoreBlock) baseText += "（穿架势）";
        if (effect.IgnoreBoneArmor || effect.IncludeBoneArmor) baseText += "（穿骨甲）";
        return baseText;
    }

    private static string FormatCompactConsumeResource(CardEffectDefinition effect, int value, FormatContext ctx)
    {
        int perStack = ctx.Upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
        bool sword = IsSwordIntent(effect.Resource);
        int raw = sword ? value + ctx.CurrentSwordIntent * perStack : value;
        return $"{ctx.ScaleDamage(raw)} 伤";
    }

    private static string FormatCompactConsumeDebt(CardEffectDefinition effect, int value, FormatContext ctx)
    {
        int perStack = ctx.Upgraded ? effect.PerStackUpgradedBonus : effect.PerStackBonus;
        string ratio = effect.RatioPercent >= 100 ? "全部欠账" : effect.RatioPercent == 50 ? "一半欠账" : $"{effect.RatioPercent}%欠账";
        return $"结算{ratio}（每层+{perStack}伤）";
    }

    private static string DescribeFullList(IReadOnlyList<CardEffectDefinition>? effects, FormatContext ctx)
    {
        if (effects is null || effects.Count == 0) return string.Empty;
        var texts = new List<string>();
        foreach (var effect in effects)
        {
            string text = DescribeEffect(effect, ctx);
            if (!string.IsNullOrEmpty(text)) texts.Add(text);
        }
        return string.Join("，", texts);
    }

    private static string TargetForDamage(string? target, FormatContext ctx) => (target ?? string.Empty).ToUpperInvariant() switch
    {
        "SELF" => "对自身",
        "ALL_ENEMIES" => "对全体敌人",
        "RANDOM_ENEMY" => "对随机敌人",
        "ATTACKER" => "对攻击者",
        _ => "对敌人",
    };

    private static string TargetForGain(string? target) => (target ?? string.Empty).ToUpperInvariant() switch
    {
        "SELF" => string.Empty,
        "ALL_ENEMIES" => "使全体敌人",
        "RANDOM_ENEMY" => "使随机敌人",
        "ATTACKER" => "使攻击者",
        _ => "使敌人",
    };

    private static string TargetShort(string? target) => (target ?? string.Empty).ToUpperInvariant() switch
    {
        "SELF" => "自身",
        "ALL_ENEMIES" => "全体敌人",
        "RANDOM_ENEMY" => "随机敌人",
        "ATTACKER" => "攻击者",
        _ => "敌人",
    };

    private static string ResourceName(string? resource) => (resource ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "SWORD_INTENT" => "剑意",
        "QI" => "真气",
        "SILVER" => "银子",
        _ => "资源",
    };

    private static bool IsSwordIntent(string? resource) => string.Equals(resource, "SWORD_INTENT", StringComparison.OrdinalIgnoreCase);
    private static bool IsQiResource(string? resource) => string.Equals(resource, "QI", StringComparison.OrdinalIgnoreCase);

    private static string ZoneName(string? zone) => (zone ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "HAND" => "手牌",
        "DRAW_PILE" => "抽牌堆",
        "DISCARD_PILE" => "弃牌堆",
        "EXHAUST_PILE" => "消耗堆",
        _ => "牌堆",
    };

    private static string PollutionCardName(string? cardId) => (cardId ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "pol_whisper" => "呓语",
        "pol_egg" => "活卵",
        "pol_madness" => "癫狂",
        _ => "污染牌",
    };

    private static string FormatCardFilter(IReadOnlyList<string>? filter, string? fallbackCardId)
    {
        if (filter is { Count: > 0 })
        {
            var names = filter.Select(PollutionCardName).Where(n => n.Length > 0).Distinct(StringComparer.Ordinal);
            return string.Join("/", names);
        }
        return string.IsNullOrWhiteSpace(fallbackCardId) ? string.Empty : PollutionCardName(fallbackCardId);
    }

    private static string FormatTag(string? tag)
    {
        string normalized = (tag ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length == 0) return string.Empty;
        string cn = normalized switch
        {
            "OPENER" => "起手",
            "CHAINER" => "承接",
            "FINISHER" => "收势",
            "ATTACK" => "攻招",
            "PARRY" => "招架",
            "SKILL" => "身法",
            "POWER" => "功法",
            "COMMON" => "寻常",
            "RARE" => "珍稀",
            "ULTIMATE" => "绝学",
            "COMMONER" => "市井",
            _ => string.Empty,
        };
        return cn.Length > 0 ? $"【{cn}】" : string.Empty;
    }

    private static string ScaleText(string scaleBy, FormatContext ctx)
    {
        return (scaleBy ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "CARDS_PLAYED_THIS_TURN" => "本回合每已打出 1 张牌额外增伤",
            "BURNED_POLLUTION_COUNT" => "本场每焚毁 1 张污染牌额外增伤",
            "DAMAGE_TAKEN_COUNT" => "本场每承受 1 次伤害额外增伤",
            "HAND_COUNT" => "手牌每有 1 张牌额外增伤",
            "POLLUTION_IN_HAND" => "手中每有 1 张污染牌额外增伤",
            "TARGET_DEBT" => "目标每有欠账额外增伤",
            "COMBO_COUNT_THIS_TURN" => "本回合连招计数额外增伤",
            _ => "随战局动态增伤",
        };
    }

    private static string FormatConditionCn(string? condition) => (condition ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "IS_FIRST_CARD_OF_TURN" => "为本回合首张牌",
        "COMBO_CHAINER_TRIGGERED" => "触发承接连招",
        "COMBO_FINISHER_TRIGGERED" => "触发收势连招",
        "COMBO_OPENER_CHAINER_COMPLETED" => "完成起手→承接",
        "IS_COMBO_CHAINER" => "触发连招承接",
        "IS_COMBO_FINISHER" => "触发连招收势",
        "TARGET_HAS_BLOCK_OR_DEFEND_INTENT" => "对手有架势或防守",
        "TARGET_HAS_BLOCK" => "目标有架势",
        "TARGET_HAS_BONE_ARMOR_OR_DIVINE_STATUS" => "目标有骨甲或神性状态",
        "TARGET_INTENT_HEAL" => "目标意图含回血",
        "TARGET_INTENT_TOXIC" => "目标意图含阴毒",
        "ENEMY_INTENT_HAS_POISON" => "敌方意图含阴毒",
        "STAGGER_BREAK_TRIGGERED" => "触发门户大开",
        "TARGET_STAGGERED" => "目标处于门户大开",
        "TARGET_HAS_DEBT" => "目标身负欠账",
        "HAND_HAS_POLLUTION" => "手牌含污染牌",
        "NO_POLLUTION_IN_HAND" => "手中无污染牌",
        "SOLE_WHISPER_IN_HAND" => "手中仅有 1 张呓语",
        "FINISHER_PLAYED_LAST_TURN" => "上回合打出过收势",
        "HIT_TWO_OR_MORE_ENEMIES" => "命中 2 名以上敌人",
        "TARGET_KILLED" => "击杀目标",
        _ => "满足条件",
    };

    private static string StatusText(string? status, int value)
    {
        string key = (status ?? string.Empty).Trim().ToUpperInvariant();
        return key switch
        {
            "INTERNAL_INJURY" => $"内伤 +{value}",
            "WEAK" => $"虚弱 {value} 回合",
            "VULNERABLE" => $"易伤 {value} 回合",
            "ATTACK_DOWN_THIS_TURN" => $"本回合攻击力 -{value}",
            "INTENT_LOCKED" => $"意图锁定 {Math.Max(1, value)} 回合",
            "KEEP_CHAIN_ON_DEFEND_THIS_TURN" => "本回合防御牌不断连",
            "FINISHER_KEEPS_CHAIN_THIS_TURN" => "本回合首次收势不断连",
            "FINISHER_KEEP_SWORD_INTENT_PERCENT" => $"收势保留 {value}% 剑意",
            "COMMONER_DAMAGE_BONUS_THIS_TURN" => $"本回合市井牌伤害 +{value}",
            "NEXT_CHAINER_DAMAGE_BONUS" => $"下张承接伤害 +{value}",
            "NEXT_CHAINER_POSTURE_BREAK_BONUS" => $"下张承接破定 +{value}",
            "NEXT_FINISHER_DAMAGE_PERCENT_BONUS" => $"下张收势伤害 +{value}%",
            "IMMUNE_ALL_DAMAGE_THIS_TURN" => "本回合免疫全部伤害",
            "IMMUNE_POLLUTION_1T" => "本回合免疫污染牌塞入",
            "NEGATE_POLLUTION_TURN" => "本回合抵消污染牌",
            "IMMUNE_COST_FREEZE_TURN" => "本回合免疫改费与冻结",
            "NO_BLOCK_NEXT_TURN" => "下回合无法获得架势",
            "NEXT_TURN_EXTRA_DRAW" => $"下回合额外抽 {value} 张牌",
            "NEXT_TURN_GAIN_QI" => $"下回合真气 +{value}",
            "NEXT_TURN_START_SWORD_INTENT" => $"下回合开始获得 {value} 层剑意",
            "NEXT_TURN_HAND_LIMIT_MINUS_2" => $"下回合手牌上限 -{value}",
            "PREVENT_INSIGHT_REDUCTION_COMBAT" => "本场战斗无法降低窥真",
            "WHISPER_PLAYABLE_COST_0_THIS_TURN" => "本回合呓语可 0 费打出",
            "RESET_EGG_HATCH_TIMER" => "重置活卵孵化倒计时",
            "FAST_INTENT_DAMAGE_REDUCTION_1T" => $"本回合敌方快攻每段伤害 -{value}",
            "NEXT_CARDS_COUNT_AS_OPENER" => $"本回合接下来 {value} 张牌视为满足起手条件",
            "NEXT_CARDS_COUNT_AS_CHAINER" => $"本回合接下来 {value} 张牌视为满足承接条件",
            "WHISPERS_CANNOT_BE_DISCARDED_THIS_TURN" => "本回合呓语无法被丢弃",
            "TURN_END_PENALTY_DRAW_MINUS_1_IF_NO_COMBO" => "若本回合未触发连招，下回合少抽 1 张牌",
            "REFUND_SWORD_INTENT_HALF_ON_KILL" => "击杀敌人时返还一半剑意（向上取整）",
            "POSTURE_BREAK_DEBT_BONUS_THIS_TURN" => $"本回合每次削定力额外施加 {value} 层欠账",
            "CONVERT_HEAL_INTENT_TO_DEBT" => "将目标回血意图转化为等额欠账",
            "DIVINE_COUNT" => $"驱散目标 {Math.Max(1, value)} 层神性计数",
            "INTERRUPT_CHANT_OR_CHARGE" => "打断敌方读条与蓄力",
            "IGNORE_DAMAGE_CAP_THIS_TURN" => "本回合无视单次伤害上限",
            "MORTAL_BODY" => $"凡人肉身 {Math.Max(1, value)} 回合",
            _ => $"特殊状态 +{value}",
        };
    }

    private static string PowerName(string? powerId) => (powerId ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "power_yiqiyujian" => "以气御剑",
        "power_yifengyangjian" => "以疯养剑",
        "power_songfengjianyi" => "松风剑意",
        "power_xingfengguiming" => "星风诡鸣",
        "power_jianxintongming" => "剑心通明",
        "power_suijingzhishi" => "碎镜直视",
        "power_tielv" => "账房铁律",
        "power_tielv_awaken" => "童叟无欺",
        "power_tielv_awaken_end" => "童叟无欺·回合末加息",
        "power_youyanbujin" => "油盐不进",
        "power_youyanbujin_awaken" => "死猪不怕开水烫",
        "power_youyanbujin_awaken_burn" => "死猪不怕开水烫·焚污",
        "power_gongyoutongxin" => "工友同心",
        "power_gongyoutongxin_awaken" => "众人拾柴",
        _ => "功法能力",
    };

    private static string PowerTriggerText(string? powerId) => (powerId ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "power_yiqiyujian" => "每次触发承接时，",
        "power_yifengyangjian" => "每当你抽到或塞入污染牌时，",
        "power_songfengjianyi" => "每完成一次起手→承接时，",
        "power_xingfengguiming" => "每完成一次起手→承接时，",
        "power_jianxintongming" => "每回合首次打出收势时，",
        "power_suijingzhishi" => "每回合首次打出收势时，",
        "power_tielv" or "power_tielv_awaken" => "每次触发承接时，",
        "power_tielv_awaken_end" => "回合末若未受到伤害时，",
        "power_youyanbujin" or "power_youyanbujin_awaken" => "回合开始时，",
        "power_youyanbujin_awaken_burn" => "每焚毁 1 张污染牌时，",
        "power_gongyoutongxin" => "每打出 3 张普通牌时，",
        "power_gongyoutongxin_awaken" => "每打出 3 张普通或市井牌时，",
        _ => "被动触发时，",
    };

    private static void CollectUpgradeDiff(IReadOnlyList<CardEffectDefinition>? effects, List<string> parts)
    {
        if (effects is null) return;
        foreach (var effect in effects)
        {
            if (effect is null) continue;
            string op = (effect.Op ?? string.Empty).Trim().ToUpperInvariant();
            int b = effect.Base;
            int u = effect.Upgraded;
            if (op == "APPLY_STATUS" && b != u)
            {
                parts.Add($"效果 {b} → {u}".Replace("效果", StatusShortLabel(effect.Status)));
            }
            else if (b != u)
            {
                string label = op switch
                {
                    "DEAL_DAMAGE" => "伤害",
                    "CONSUME_RESOURCE_DAMAGE" => "伤害",
                    "CONSUME_DEBT_DAMAGE" => "基础伤害",
                    "GAIN_BLOCK" or "APPLY_PARRY" => "架势",
                    "BREAK_POSTURE" => "破定",
                    "DRAW_CARDS" => "抽牌",
                    "GAIN_QI" => "真气",
                    "GAIN_RESOURCE" => ResourceName(effect.Resource),
                    "APPLY_DEBT" => "欠账",
                    "MODIFY_INSIGHT" => "窥真",
                    "HEAL" => "回复生命",
                    "LOSE_HP" => "自损生命",
                    "BREAK_ALL_BLOCK" => "破架",
                    "MODIFY_NEXT_CARD_COST" => "改费",
                    "GRANT_LEDGER_GRUDGE" => "怨念",
                    "GRANT_SILVER" => "银子",
                    "PULL_CARD" => "检索数",
                    _ => "数值",
                };
                parts.Add($"{label} {b} → {u}");
            }
            if (effect.PerStackBonus != effect.PerStackUpgradedBonus)
            {
                parts.Add($"每层增伤 {effect.PerStackBonus} → {effect.PerStackUpgradedBonus}");
            }
            CollectUpgradeDiff(effect.Then, parts);
            CollectUpgradeDiff(effect.IfTrue, parts);
            CollectUpgradeDiff(effect.IfFalse, parts);
            CollectUpgradeDiff(effect.ParryCounterEffects, parts);
        }
    }

    private static string StatusShortLabel(string? status) => (status ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "INTERNAL_INJURY" => "内伤",
        "WEAK" => "虚弱",
        "VULNERABLE" => "易伤",
        "ATTACK_DOWN_THIS_TURN" => "攻击下降",
        "NEXT_CHAINER_DAMAGE_BONUS" => "承接增伤",
        "NEXT_CHAINER_POSTURE_BREAK_BONUS" => "承接破定",
        "NEXT_FINISHER_DAMAGE_PERCENT_BONUS" => "收势增伤",
        _ => "状态",
    };
}
