using WenJianLu.Core.Data;

namespace WenJianLu.Core.Domain;

/// <summary>Result of a single <see cref="InsightService.ModifyInsight"/> call.</summary>
/// <param name="AppliedDelta">Signed change actually applied after the zero floor clamp (<c>NewInsight - OldInsight</c>).</param>
/// <param name="TierChanged">True when the call flipped <see cref="InsightService.IsCorruptedTier"/> in either direction.</param>
public sealed record InsightModificationResult(
    int OldInsight,
    int NewInsight,
    int AppliedDelta,
    bool TierChanged,
    bool IsCorruptedTier);

/// <summary>
/// 窥真双态服务：维护窥真值（下限 0）、60 线阈值与双态解析规则。
/// <para>
/// The service is a pure query/state holder; the engine keeps a single instance per combat and
/// decides when to emit <c>InsightChangedEvent</c> / <c>InsightTierChangedEvent</c> from the
/// <see cref="InsightModificationResult"/> returned by <see cref="ModifyInsight"/>.
/// </para>
/// </summary>
public sealed class InsightService
{
    /// <summary>Default threshold at which the world's painted skin peels away.</summary>
    public const int DefaultThreshold = 60;

    /// <summary>Card corruptionBehavior value: mutated into <c>AltState</c> at or above the threshold.</summary>
    public const string BehaviorCorrupt = "CORRUPT";

    /// <summary>Card corruptionBehavior value: mortal-market cards awaken into <c>AltState</c> at or above the threshold or once permanently locked.</summary>
    public const string BehaviorAwakenPurify = "AWAKEN_PURIFY";

    public InsightService(int initialInsight = 0, int threshold = DefaultThreshold)
    {
        if (threshold < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, "Insight threshold must be at least 1.");
        }

        Threshold = threshold;
        CurrentInsight = Math.Max(0, initialInsight);
    }

    /// <summary>Current insight value; never negative.</summary>
    public int CurrentInsight { get; private set; }

    /// <summary>Threshold for the corrupted tier (default 60, configurable per combat).</summary>
    public int Threshold { get; }

    /// <summary>Sprint 3 hook: once true, AWAKEN_PURIFY cards stay awakened even below <see cref="Threshold"/>.</summary>
    public bool PermanentPurifyAwakened { get; set; }

    public bool IsCorruptedTier => CurrentInsight >= Threshold;

    /// <summary>
    /// Applies <paramref name="delta"/> with a zero floor and reports whether the corrupted tier flipped
    /// (<c>false → true</c> or <c>true → false</c>).
    /// </summary>
    public InsightModificationResult ModifyInsight(int delta)
    {
        var oldInsight = CurrentInsight;
        var wasCorrupted = IsCorruptedTier;
        var newInsight = (int)Math.Clamp((long)oldInsight + delta, 0, int.MaxValue);
        CurrentInsight = newInsight;
        var nowCorrupted = IsCorruptedTier;

        return new InsightModificationResult(
            oldInsight,
            newInsight,
            newInsight - oldInsight,
            wasCorrupted != nowCorrupted,
            nowCorrupted);
    }

    /// <summary>
    /// Resolves the state a card should use right now:
    /// CORRUPT cards mutate at or above the threshold; AWAKEN_PURIFY cards awaken at or above
    /// the threshold or when <see cref="PermanentPurifyAwakened"/> is set; everything else stays in its normal state.
    /// </summary>
    public CardStateDefinition GetEffectiveCardState(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (card.AltState is null)
        {
            return card.NormalState;
        }

        var behavior = NormalizeBehavior(card.CorruptionBehavior);
        if (behavior == BehaviorCorrupt && IsCorruptedTier)
        {
            return card.AltState;
        }

        if (behavior == BehaviorAwakenPurify && (IsCorruptedTier || PermanentPurifyAwakened))
        {
            return card.AltState;
        }

        return card.NormalState;
    }

    /// <summary>True when the card is an AWAKEN_PURIFY card currently resolving to its awakened alt state.</summary>
    public bool IsCardPurifyAwakened(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return (IsCorruptedTier || PermanentPurifyAwakened)
            && card.AltState is not null
            && NormalizeBehavior(card.CorruptionBehavior) == BehaviorAwakenPurify;
    }

    /// <summary>True when the card is a CORRUPT card currently resolving to its mutated alt state.</summary>
    public bool IsCardCorrupted(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);

        return IsCorruptedTier
            && card.AltState is not null
            && NormalizeBehavior(card.CorruptionBehavior) == BehaviorCorrupt;
    }

    public string GetEffectiveEnemyName(EnemyDefinition enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);

        return IsCorruptedTier ? enemy.CorruptedName : enemy.NormalName;
    }

    /// <summary>
    /// Posture cap for the current tier. In the corrupted tier a declared
    /// <see cref="EnemyDefinition.CorruptedMaxPosture"/> is clamped to at least 1.
    /// </summary>
    public int GetEffectiveEnemyMaxPosture(EnemyDefinition enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);

        if (IsCorruptedTier && enemy.CorruptedMaxPosture.HasValue)
        {
            return Math.Max(1, enemy.CorruptedMaxPosture.Value);
        }

        return enemy.BaseMaxPosture;
    }

    /// <summary>Current intent for a loop step: the corrupted variant in the corrupted tier when present, else the normal one.</summary>
    public EnemyIntentDefinition GetEffectiveEnemyIntent(EnemyLoopActionDefinition action)
    {
        ArgumentNullException.ThrowIfNull(action);

        return IsCorruptedTier && action.Corrupted is not null ? action.Corrupted : action.Normal;
    }

    private static string NormalizeBehavior(string? behavior)
        => (behavior ?? string.Empty).Trim().ToUpperInvariant();
}
