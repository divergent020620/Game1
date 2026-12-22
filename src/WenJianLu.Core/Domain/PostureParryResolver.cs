using WenJianLu.Core.Data;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Domain;

/// <summary>
/// One parry listener mounted for the current player turn.
/// <para>
/// <see cref="CounterReflectPercent"/> is the percentage of the incoming hit reflected back to the
/// attacker (0 = no reflection; e.g. 骨节逆折架 uses 60). <see cref="CounterEffects"/> are the card
/// effects queued when the stance matches an enemy attack. <see cref="ConsumeOnTrigger"/> removes
/// the listener after its first trigger; the turn-scoped stances (青城听风架 / 剑脊格挡) keep it
/// false and rely on <see cref="PostureParryResolver.ResetTurn"/> at the start of each player turn.
/// </para>
/// </summary>
public sealed record ActiveParryStance(
    ParryStyle Style,
    string SourceCardId,
    int CounterReflectPercent,
    IReadOnlyList<CardEffectDefinition> CounterEffects,
    bool ConsumeOnTrigger = false);

/// <summary>What a single mounted stance does when an enemy attack hit matches it.</summary>
public sealed record ParryTriggerPlan(
    ActiveParryStance Stance,
    int ReflectedDamage,
    IReadOnlyList<CardEffectDefinition> CounterEffects);

/// <summary>
/// 定力与四象招架裁决器：本回合招架监听表（柔劲化解刚劲、刚劲反震快攻）与定力削减判定。
/// <para>
/// Match table: enemy <see cref="IntentStyle.Hard"/> ↔ player <see cref="ParryStyle.Soft"/>;
/// enemy <see cref="IntentStyle.Fast"/> ↔ player <see cref="ParryStyle.Hard"/>;
/// TOXIC / BUFF match nothing. The engine calls <see cref="EvaluateOnEnemyAttackHit"/> once per
/// enemy hit (so a 4×2 FAST intent evaluates twice, reflecting twice) and then translates each
/// returned <see cref="ParryTriggerPlan"/> into queued counter actions and events.
/// </para>
/// </summary>
public sealed class PostureParryResolver
{
    private readonly List<ActiveParryStance> _activeStances = new();

    /// <summary>Snapshot of the stances currently listening, in registration order.</summary>
    public IReadOnlyList<ActiveParryStance> ActiveStances => _activeStances.ToArray();

    /// <summary>Clears all turn-scoped parry listeners; called at the start of each player turn.</summary>
    public void ResetTurn() => _activeStances.Clear();

    /// <summary>
    /// Mounts a parry listener for the current turn. <see cref="ParryStyle.None"/> is ignored.
    /// <paramref name="counterEffects"/> is copied defensively; listeners are not de-duplicated, so
    /// playing two copies of the same parry card mounts two listeners.
    /// </summary>
    public void RegisterParry(
        ParryStyle style,
        string sourceCardId,
        int counterReflectPercent,
        IReadOnlyList<CardEffectDefinition>? counterEffects,
        bool consumeOnTrigger = false)
    {
        ArgumentNullException.ThrowIfNull(sourceCardId);
        if (string.IsNullOrWhiteSpace(sourceCardId))
        {
            throw new ArgumentException("Source card id must not be empty or whitespace.", nameof(sourceCardId));
        }

        if (style is not (ParryStyle.Soft or ParryStyle.Hard))
        {
            return;
        }

        if (counterReflectPercent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(counterReflectPercent), counterReflectPercent, "Reflect percent must be non-negative.");
        }

        IReadOnlyList<CardEffectDefinition> effects = counterEffects is null || counterEffects.Count == 0
            ? Array.Empty<CardEffectDefinition>()
            : Array.AsReadOnly(counterEffects.ToArray());

        _activeStances.Add(new ActiveParryStance(style, sourceCardId, counterReflectPercent, effects, consumeOnTrigger));
    }

    /// <summary>Parses a card's parryStyle field; unknown or empty values fall back to <see cref="ParryStyle.None"/>.</summary>
    public static ParryStyle ParseParryStyle(string? style)
    {
        if (string.IsNullOrWhiteSpace(style))
        {
            return ParryStyle.None;
        }

        return style.Trim().ToUpperInvariant() switch
        {
            "SOFT" => ParryStyle.Soft,
            "HARD" => ParryStyle.Hard,
            _ => ParryStyle.None,
        };
    }

    /// <summary>
    /// Parses an enemy intent style field. Unknown or empty values fall back to
    /// <see cref="IntentStyle.Buff"/> so malformed data never crashes combat and never falsely
    /// matches a parry listener.
    /// </summary>
    public static IntentStyle ParseIntentStyle(string? style)
    {
        if (string.IsNullOrWhiteSpace(style))
        {
            return IntentStyle.Buff;
        }

        return style.Trim().ToUpperInvariant() switch
        {
            "HARD" => IntentStyle.Hard,
            "FAST" => IntentStyle.Fast,
            "TOXIC" => IntentStyle.Toxic,
            "BUFF" => IntentStyle.Buff,
            _ => IntentStyle.Buff,
        };
    }

    /// <summary>
    /// Evaluates one enemy attack hit against the mounted listeners and returns the triggered plans
    /// in registration order. Reflected damage is <c>rawHitDamage * CounterReflectPercent / 100</c>
    /// (integer division, truncated); negative raw damage is treated as zero.
    /// </summary>
    public IReadOnlyList<ParryTriggerPlan> EvaluateOnEnemyAttackHit(IntentStyle attackStyle, int rawHitDamage)
    {
        if (_activeStances.Count == 0)
        {
            return Array.Empty<ParryTriggerPlan>();
        }

        var effectiveDamage = Math.Max(0, rawHitDamage);
        var plans = new List<ParryTriggerPlan>();
        List<int>? consumedIndices = null;

        for (var i = 0; i < _activeStances.Count; i++)
        {
            var stance = _activeStances[i];
            if (!Matches(attackStyle, stance.Style))
            {
                continue;
            }

            var reflected = stance.CounterReflectPercent > 0
                ? (int)((long)effectiveDamage * stance.CounterReflectPercent / 100)
                : 0;
            plans.Add(new ParryTriggerPlan(stance, reflected, stance.CounterEffects));

            if (stance.ConsumeOnTrigger)
            {
                (consumedIndices ??= new List<int>()).Add(i);
            }
        }

        if (consumedIndices is not null)
        {
            // Remove from the back so earlier indices stay valid.
            for (var i = consumedIndices.Count - 1; i >= 0; i--)
            {
                _activeStances.RemoveAt(consumedIndices[i]);
            }
        }

        return plans;
    }

    /// <summary>
    /// Applies posture damage with a zero floor. <c>AppliedDelta</c> is the signed posture change
    /// (<c>NewPosture - currentPosture</c>, i.e. ≤ 0), matching the delta convention used by
    /// <c>PostureChangedEvent</c> / <see cref="InsightModificationResult"/>.
    /// <c>ShouldTriggerStaggerBreak</c> is true only when a living, non-stunned enemy with positive
    /// posture is reduced exactly to zero, preventing double breaks on stunned or dead enemies.
    /// </summary>
    public static (int NewPosture, int AppliedDelta, bool ShouldTriggerStaggerBreak) ApplyPostureDamage(
        int currentPosture,
        int amount,
        bool isStunned,
        bool isAlive)
    {
        var clampedCurrent = Math.Max(0, currentPosture);
        var clampedAmount = Math.Max(0, amount);
        var newPosture = Math.Max(0, clampedCurrent - clampedAmount);
        var appliedDelta = newPosture - clampedCurrent;
        var shouldTriggerStaggerBreak = isAlive && !isStunned && currentPosture > 0 && newPosture == 0;

        return (newPosture, appliedDelta, shouldTriggerStaggerBreak);
    }

    private static bool Matches(IntentStyle attackStyle, ParryStyle stanceStyle)
        => (attackStyle == IntentStyle.Hard && stanceStyle == ParryStyle.Soft)
            || (attackStyle == IntentStyle.Fast && stanceStyle == ParryStyle.Hard);
}
