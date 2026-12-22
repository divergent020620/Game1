using WenJianLu.Core.Data;

namespace WenJianLu.Core.Deck;

/// <summary>
/// A runtime card instance in a combat. <see cref="RuntimeCounter"/> is mutable per-instance state
/// (for example, the number of turns a【活卵】has been held in hand); <see cref="TurnCostOverride"/>
/// holds per-turn temporary cost overrides such as Boss QingFeng's【平账】aura.
/// </summary>
public sealed record CardInstance(int InstanceId, CardDefinition Definition, bool Upgraded = false)
{
    /// <summary>Turns-based runtime counter used by pollution cards such as【活卵】.</summary>
    public int RuntimeCounter { get; internal set; }

    /// <summary>Optional temporary cost override for the current turn (cleared at end of turn).</summary>
    public int? TurnCostOverride { get; internal set; }

    public void IncrementRuntimeCounter() => RuntimeCounter++;

    public void ResetRuntimeCounter() => RuntimeCounter = 0;

    public CardInstanceSnapshot ToSnapshot() => new(InstanceId, Definition, Upgraded, RuntimeCounter, TurnCostOverride);
}

/// <summary>Immutable value copy of a <see cref="CardInstance"/> for snapshots and UI consumption.</summary>
public sealed record CardInstanceSnapshot(
    int InstanceId,
    CardDefinition Definition,
    bool Upgraded,
    int RuntimeCounter,
    int? TurnCostOverride = null);
