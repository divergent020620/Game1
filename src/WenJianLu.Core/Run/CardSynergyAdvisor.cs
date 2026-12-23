using WenJianLu.Core.Data;

namespace WenJianLu.Core.Run;

/// <summary>
/// Builds a one-line, honest Chinese deck-building hint for a candidate card against the
/// current <see cref="RunState.Deck"/> (max 24 characters). Pure function, no RNG.
/// </summary>
public static class CardSynergyAdvisor
{
    public static string BuildHint(CardDefinition card, RunState state)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(state);

        var deck = state.Deck;

        // Debt consumers are useless without a debt source in the deck, so warn before role advice.
        bool cardConsumesDebt = HasOp(card, "CONSUME_DEBT_DAMAGE") || HasOp(card, "DOUBLE_DEBT");
        bool deckHasDebtSource = deck.Any(c => HasOp(c, "APPLY_DEBT"));
        if (cardConsumesDebt && !deckHasDebtSource)
        {
            return "当前牌库暂无上欠账手段";
        }

        // Sword-intent consumers need a GAIN_RESOURCE SWORD_INTENT card to actually pay off.
        bool cardConsumesSwordIntent = HasEffect(card, e =>
            string.Equals(e.Op, "CONSUME_RESOURCE_DAMAGE", StringComparison.OrdinalIgnoreCase)
            && IsSwordIntent(e.Resource));
        bool deckHasSwordIntentSource = deck.Any(c => HasEffect(c, e =>
            string.Equals(e.Op, "GAIN_RESOURCE", StringComparison.OrdinalIgnoreCase)
            && IsSwordIntent(e.Resource)));
        if (cardConsumesSwordIntent && !deckHasSwordIntentSource)
        {
            return "当前缺少剑意来源，需搭配蓄意牌";
        }

        if (string.Equals(card.ComboRole, "CHAINER", StringComparison.OrdinalIgnoreCase))
        {
            int openers = deck.Count(c => string.Equals(c.ComboRole, "OPENER", StringComparison.OrdinalIgnoreCase));
            return openers > 0
                ? $"牌库已有 {openers} 张起手可接此招"
                : "牌库暂无起手牌，需先补起手";
        }

        if (string.Equals(card.ComboRole, "FINISHER", StringComparison.OrdinalIgnoreCase))
        {
            int chainers = deck.Count(c => string.Equals(c.ComboRole, "CHAINER", StringComparison.OrdinalIgnoreCase));
            return chainers > 0
                ? $"已有 {chainers} 张承接，可打完整三段"
                : "尚缺承接牌，暂难触发收势";
        }

        if (string.Equals(card.ComboRole, "OPENER", StringComparison.OrdinalIgnoreCase))
        {
            int openers = deck.Count(c => string.Equals(c.ComboRole, "OPENER", StringComparison.OrdinalIgnoreCase));
            if (openers == 0)
            {
                return "补齐首张起手，开启三段连招";
            }

            return HasParry(card)
                ? "起手兼可防反敌方意图"
                : "提升起手上手率，稳固连招";
        }

        if (HasOp(card, "APPLY_DEBT"))
        {
            return "施加欠账，配合敌方拖欠加息";
        }

        if (string.Equals(card.ParryStyle, "SOFT", StringComparison.OrdinalIgnoreCase)
            || HasEffect(card, e => string.Equals(e.Op, "APPLY_PARRY", StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.ParryStyle, "SOFT", StringComparison.OrdinalIgnoreCase)))
        {
            return "柔劲招架，化解敌方攻势";
        }

        if (string.Equals(card.ParryStyle, "HARD", StringComparison.OrdinalIgnoreCase)
            || HasEffect(card, e => string.Equals(e.Op, "APPLY_PARRY", StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.ParryStyle, "HARD", StringComparison.OrdinalIgnoreCase)))
        {
            return "刚劲招架，硬吃攻势反震对手";
        }

        if (string.Equals(card.CardType, "PARRY", StringComparison.OrdinalIgnoreCase)
            || HasOp(card, "GAIN_BLOCK"))
        {
            return "补足护体格挡，稳住出招回合";
        }

        if (HasEffect(card, e => string.Equals(e.Op, "GAIN_RESOURCE", StringComparison.OrdinalIgnoreCase)
            && IsSwordIntent(e.Resource)))
        {
            return "补充剑意，衔接消耗剑意的杀招";
        }

        return "补强牌库，按招架与连招配合出牌";
    }

    private static bool IsSwordIntent(string? resource)
        => string.Equals(resource, "SWORD_INTENT", StringComparison.OrdinalIgnoreCase);

    private static bool HasParry(CardDefinition card)
    {
        if (string.Equals(card.ParryStyle, "SOFT", StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.ParryStyle, "HARD", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return HasEffect(card, e =>
            string.Equals(e.Op, "APPLY_PARRY", StringComparison.OrdinalIgnoreCase)
            || string.Equals(e.Op, "GAIN_BLOCK", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasOp(CardDefinition card, string op)
        => HasEffect(card, e => string.Equals(e.Op, op, StringComparison.OrdinalIgnoreCase));

    private static bool HasEffect(CardDefinition card, Func<CardEffectDefinition, bool> predicate)
    {
        if (HasEffectInState(card.NormalState, predicate)) return true;
        return card.AltState is not null && HasEffectInState(card.AltState, predicate);
    }

    private static bool HasEffectInState(CardStateDefinition state, Func<CardEffectDefinition, bool> predicate)
    {
        foreach (var effect in state.Effects)
        {
            if (EffectMatches(effect, predicate)) return true;
        }
        return false;
    }

    private static bool EffectMatches(CardEffectDefinition effect, Func<CardEffectDefinition, bool> predicate)
    {
        if (predicate(effect)) return true;
        if (effect.Then is not null && effect.Then.Any(e => EffectMatches(e, predicate))) return true;
        if (effect.IfTrue is not null && effect.IfTrue.Any(e => EffectMatches(e, predicate))) return true;
        if (effect.IfFalse is not null && effect.IfFalse.Any(e => EffectMatches(e, predicate))) return true;
        if (effect.ParryCounterEffects is not null && effect.ParryCounterEffects.Any(e => EffectMatches(e, predicate))) return true;
        return false;
    }
}
