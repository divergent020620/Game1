using WenJianLu.Core.Data;

namespace WenJianLu.Core.Deck;

/// <summary>
/// A runtime card instance in a combat. <see cref="RuntimeCounter"/> is mutable per-instance state
/// (for example, the number of turns a【活卵】has been held in hand); use <see cref="ToSnapshot"/> to
/// capture an immutable copy that is insulated from later counter changes.
/// </summary>
public sealed record CardInstance(int InstanceId, CardDefinition Definition, bool Upgraded = false)
{
    /// <summary>Turns-based runtime counter used by pollution cards such as【活卵】.</summary>
    public int RuntimeCounter { get; internal set; }

    public void IncrementRuntimeCounter() => RuntimeCounter++;

    public void ResetRuntimeCounter() => RuntimeCounter = 0;

    public CardInstanceSnapshot ToSnapshot() => new(InstanceId, Definition, Upgraded, RuntimeCounter);
}

/// <summary>Immutable value copy of a <see cref="CardInstance"/> for snapshots and UI consumption.</summary>
public sealed record CardInstanceSnapshot(int InstanceId, CardDefinition Definition, bool Upgraded, int RuntimeCounter);
