using WenJianLu.Core.Data;

namespace WenJianLu.Core.Domain;

/// <summary>
/// Immutable projection of the 1 号独立绝学槽 for <c>CombatSnapshot</c> and the greybox UI.
/// </summary>
public sealed record UltimateSlotSnapshot(
    string? CardId,
    string? EffectiveName,
    int Cost,
    int CooldownRemaining,
    int MaxCooldown,
    bool IsReady,
    bool RequiresEnemyTarget);

/// <summary>
/// 1 号独立绝学槽：最多装备 1 张 <see cref="CardDefinition.CanSlotAsUltimate"/> 为 true 的绝学牌。
/// <para>
/// 绝学牌不进入抽牌堆与弃牌堆，由战斗引擎通过独立命令直接释放。每场战斗开局就绪
/// （<see cref="CooldownRemaining"/> 为 0），释放后进入 <see cref="MaxCooldown"/> 回合冷却；
/// 回合开始时递减 1，破招或三段连招可经 <see cref="ReduceCooldown"/> 额外减 1。
/// </para>
/// </summary>
public sealed class UltimateSlotModule
{
    public const int DefaultCooldownTurns = 2;

    public UltimateSlotModule(int maxCooldown = DefaultCooldownTurns)
    {
        if (maxCooldown < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCooldown), maxCooldown, "Max cooldown must be non-negative.");
        }

        MaxCooldown = maxCooldown;
    }

    public CardDefinition? SlottedUltimate { get; private set; }

    public int CooldownRemaining { get; private set; }

    public int MaxCooldown { get; }

    public bool HasUltimate => SlottedUltimate is not null;

    public bool IsReady => HasUltimate && CooldownRemaining == 0;

    /// <summary>
    /// Equips an ultimate card. Only cards flagged <see cref="CardDefinition.CanSlotAsUltimate"/>
    /// may enter the slot; a fresh equip always starts ready regardless of previous cooldown.
    /// </summary>
    public void Equip(CardDefinition ultimateCard)
    {
        ArgumentNullException.ThrowIfNull(ultimateCard);
        if (!ultimateCard.CanSlotAsUltimate)
        {
            throw new ArgumentException(
                $"Card '{ultimateCard.Id}' cannot be slotted as an ultimate (canSlotAsUltimate is false).",
                nameof(ultimateCard));
        }

        SlottedUltimate = ultimateCard;
        CooldownRemaining = 0;
    }

    /// <summary>Unequips the current ultimate and clears any remaining cooldown.</summary>
    public void Clear()
    {
        SlottedUltimate = null;
        CooldownRemaining = 0;
    }

    /// <summary>Called by the engine after a successful ultimate cast: enters the full cooldown.</summary>
    public void OnCast()
    {
        if (SlottedUltimate is null)
        {
            throw new InvalidOperationException("No ultimate card is slotted; cannot start cooldown.");
        }

        CooldownRemaining = MaxCooldown;
    }

    /// <summary>Called at the start of each turn: ticks the cooldown down by one (floor 0).</summary>
    public void OnTurnStart()
    {
        if (CooldownRemaining > 0)
        {
            CooldownRemaining--;
        }
    }

    /// <summary>
    /// Reduces the remaining cooldown by <paramref name="amount"/> (never below 0) and returns
    /// the amount actually removed. Non-positive amounts are ignored.
    /// </summary>
    public int ReduceCooldown(int amount)
    {
        if (amount <= 0 || CooldownRemaining == 0)
        {
            return 0;
        }

        var applied = Math.Min(CooldownRemaining, amount);
        CooldownRemaining -= applied;
        return applied;
    }

    public UltimateSlotSnapshot GetSnapshot()
    {
        var card = SlottedUltimate;
        return new UltimateSlotSnapshot(
            card?.Id,
            card?.NormalState.Name,
            card?.NormalState.Cost ?? 0,
            CooldownRemaining,
            MaxCooldown,
            IsReady,
            card is not null && RequiresEnemyTarget(card));
    }

    private static bool RequiresEnemyTarget(CardDefinition card)
        => EffectsRequireEnemyTarget(card.NormalState.Effects)
           || (card.AltState is not null && EffectsRequireEnemyTarget(card.AltState.Effects));

    private static bool EffectsRequireEnemyTarget(IReadOnlyList<CardEffectDefinition> effects)
    {
        foreach (var effect in effects)
        {
            if (string.Equals(effect.Target, "SINGLE_ENEMY", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (effect.Then is not null && EffectsRequireEnemyTarget(effect.Then))
            {
                return true;
            }

            if (effect.IfTrue is not null && EffectsRequireEnemyTarget(effect.IfTrue))
            {
                return true;
            }

            if (effect.IfFalse is not null && EffectsRequireEnemyTarget(effect.IfFalse))
            {
                return true;
            }

            if (effect.ParryCounterEffects is not null && EffectsRequireEnemyTarget(effect.ParryCounterEffects))
            {
                return true;
            }
        }

        return false;
    }
}
