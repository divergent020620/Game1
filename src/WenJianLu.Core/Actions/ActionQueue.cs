using System.Diagnostics.CodeAnalysis;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Actions;

/// <summary>Per-resolution deque and recursion fuse. Warning sink must bypass the event bus.</summary>
public sealed class ActionQueue
{
    public const int DefaultMaxTriggerDepth = 16;
    public const int DefaultMaxActionsPerResolution = 128;
    private readonly LinkedList<QueuedAction> _queue = new();
    private readonly Action<CombatEvent> _recordDirect;
    private readonly Func<long> _nextSeq;
    private readonly Func<int> _turnNumber;

    public ActionQueue(Action<CombatEvent> recordDirect, Func<long> nextSeq, Func<int> turnNumber,
        int maxTriggerDepth = DefaultMaxTriggerDepth, int maxActionsPerResolution = DefaultMaxActionsPerResolution)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxTriggerDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxActionsPerResolution);
        _recordDirect = recordDirect ?? throw new ArgumentNullException(nameof(recordDirect));
        _nextSeq = nextSeq ?? throw new ArgumentNullException(nameof(nextSeq));
        _turnNumber = turnNumber ?? throw new ArgumentNullException(nameof(turnNumber));
        MaxTriggerDepth = maxTriggerDepth;
        MaxActionsPerResolution = maxActionsPerResolution;
    }

    public int MaxTriggerDepth { get; }
    public int MaxActionsPerResolution { get; }
    public int ProcessedActions { get; private set; }
    public int Count => _queue.Count;
    public bool HasTripped { get; private set; }

    public void BeginResolution()
    {
        _queue.Clear();
        ProcessedActions = 0;
        HasTripped = false;
    }

    /// <summary>Drops every pending action without emitting a fuse warning (used when an outcome ends mid-resolution).</summary>
    public void Clear() => _queue.Clear();

    public bool EnqueueTail(QueuedAction action) => Enqueue(action, false);
    public bool EnqueueFront(QueuedAction action) => Enqueue(action, true);

    private bool Enqueue(QueuedAction action, bool front)
    {
        ArgumentNullException.ThrowIfNull(action);
        ArgumentNullException.ThrowIfNull(action.Action);
        ArgumentOutOfRangeException.ThrowIfNegative(action.TriggerDepth);
        if (HasTripped) return false;
        if (action.TriggerDepth > MaxTriggerDepth || ProcessedActions >= MaxActionsPerResolution)
        {
            Trip(action);
            return false;
        }
        if (front) _queue.AddFirst(action);
        else _queue.AddLast(action);
        return true;
    }

    public bool TryDequeue([NotNullWhen(true)] out QueuedAction? action)
    {
        action = null;
        if (HasTripped || _queue.First is null) return false;
        var next = _queue.First.Value;
        if (next.TriggerDepth > MaxTriggerDepth || ProcessedActions >= MaxActionsPerResolution)
        {
            Trip(next);
            return false;
        }
        _queue.RemoveFirst();
        ProcessedActions++;
        action = next;
        return true;
    }

    public void ClearDerivedActions()
    {
        var node = _queue.First;
        while (node is not null)
        {
            var next = node.Next;
            if (node.Value.TriggerDepth > 0) _queue.Remove(node);
            node = next;
        }
    }

    private void Trip(QueuedAction rejected)
    {
        HasTripped = true;
        ClearDerivedActions();
        _recordDirect(new TriggerDepthCapReachedEvent(_nextSeq(), _turnNumber(), rejected.TriggerDepth,
            MaxTriggerDepth, ProcessedActions, MaxActionsPerResolution, rejected.SourceAction));
    }
}
