using WenJianLu.Core.Data;
using WenJianLu.Core.Events;

namespace WenJianLu.Core.Domain;

/// <summary>Immutable projection of one equipped kungfu slot for <c>CombatSnapshot</c> and the greybox UI.</summary>
public sealed record KungFuSlotSnapshot(
    string KungFuId,
    string EffectiveName,
    int Level,
    int BreakthroughProgress,
    int BreakthroughTarget,
    bool IsSubSlot,
    bool IsAltStateActive,
    int EffectiveScalePercent);

/// <summary>Mutable per-combat runtime state of one equipped kungfu (主修 or 辅修).</summary>
public sealed class KungFuRuntimeState
{
    public KungFuRuntimeState(
        KungFuDefinition definition,
        int level = 1,
        int breakthroughProgress = 0,
        bool isSubSlot = false)
    {
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        if (level < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "Kungfu level must be at least 1.");
        }

        if (breakthroughProgress < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(breakthroughProgress), breakthroughProgress, "Breakthrough progress must be non-negative.");
        }

        Level = level;
        BreakthroughProgress = breakthroughProgress;
        IsSubSlot = isSubSlot;
    }

    public KungFuDefinition Definition { get; }

    public int Level { get; internal set; }

    public int BreakthroughProgress { get; internal set; }

    public bool IsSubSlot { get; }

    /// <summary>Occurrences required for the 2 重 breakthrough, read from tier 2's breakthrough condition (0 when absent).</summary>
    public int BreakthroughTarget => GetTier(2)?.Breakthrough?.TargetCount ?? 0;

    /// <summary>Event name that advances the 2 重 breakthrough, read from tier 2's breakthrough condition (null when absent).</summary>
    public string? BreakthroughEventName => GetTier(2)?.Breakthrough?.Event;

    /// <summary>True while the kungfu is below 2 重 and declares a positive breakthrough target.</summary>
    public bool CanBreakthrough => Level < 2 && BreakthroughTarget > 0;

    internal KungFuTierDefinition? GetTier(int level)
    {
        foreach (var tier in Definition.Normal.Tiers)
        {
            if (tier.Level == level)
            {
                return tier;
            }
        }

        return null;
    }
}

/// <summary>Outcome of a <see cref="KungFuManager.RespecKungFu"/> call.</summary>
public sealed record RespecResult(
    string RemovedKungFuId,
    int OldInsight,
    int NewInsight,
    RespecTraitDefinition? InheritedTrait);

/// <summary>
/// 丹田内功管理：维护主修 / 辅修槽位、主副修衰减倍率、窥真双态解析、临阵突破两阶段协议
///（<see cref="RecordAndDetectReadyBreakthroughs"/> 检测 → <see cref="CommitBreakthrough"/> 提交）、
/// EventBus 自动计数绑定，以及散功重修与永久底蕴继承。
/// </summary>
public sealed class KungFuManager
{
    public const string YanhuoKungFuId = "kf_yanhuo";
    public const string BehaviorAwakenPurify = "AWAKEN_PURIFY";

    public const string EventComboFinished = "ON_THREE_STAGE_COMBO";
    public const string EventFinisherSameTurn = "ON_FINISHER_PLAYED_SAME_TURN";
    public const string EventParryTriggered = "ON_PARRY_TRIGGERED";
    public const string EventDebtAppliedTotal = "ON_DEBT_APPLIED_TOTAL";
    public const string EventEliteOrBossPollutionBurned = "ON_ELITE_OR_BOSS_POLLUTION_BURNED";

    public const int MainSlotScalePercent = 100;
    public const int DefaultSubSlotScalePercent = 50;

    private readonly List<RespecTraitDefinition> _permanentTraits = new();
    private readonly IReadOnlyList<RespecTraitDefinition> _permanentTraitsView;

    public KungFuManager()
    {
        _permanentTraitsView = _permanentTraits.AsReadOnly();
    }

    public KungFuRuntimeState? MainSlot { get; private set; }

    public KungFuRuntimeState? SubSlot { get; private set; }

    public IReadOnlyList<RespecTraitDefinition> PermanentTraits => _permanentTraitsView;

    public IReadOnlyList<string> PermanentTraitIds => _permanentTraits.Select(t => t.TraitId).ToArray();

    /// <summary>Meridian 02_chong T2 breakthrough threshold reduction percentage (0..80).</summary>
    public int BreakthroughThresholdReductionPercent { get; set; }

    /// <summary>Meridian 02_chong T3 permanent respec trait cap (defaults to unrestricted for standalone tests).</summary>
    public int MaxRespecTraits { get; set; } = int.MaxValue;

    public int GetEffectiveBreakthroughTarget(KungFuRuntimeState slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        int raw = slot.BreakthroughTarget;
        if (raw <= 0) return 0;
        int reduction = Math.Clamp(BreakthroughThresholdReductionPercent, 0, 80);
        if (reduction == 0) return raw;
        return Math.Max(1, (int)Math.Ceiling(raw * (100 - reduction) / 100.0));
    }

    // ---- 装备与槽位操作 ----

    public void EquipMain(KungFuDefinition def, int initialLevel = 1, int initialProgress = 0)
    {
        ArgumentNullException.ThrowIfNull(def);

        if (SubSlot is not null && string.Equals(SubSlot.Definition.Id, def.Id, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Kungfu '{def.Id}' is already equipped in the sub slot and cannot also be equipped as the main kungfu.",
                nameof(def));
        }

        MainSlot = new KungFuRuntimeState(def, initialLevel, initialProgress, isSubSlot: false);
    }

    public void EquipSub(KungFuDefinition def, int initialLevel = 1, int initialProgress = 0)
    {
        ArgumentNullException.ThrowIfNull(def);

        if (MainSlot is not null && string.Equals(MainSlot.Definition.Id, def.Id, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                $"Kungfu '{def.Id}' is already equipped as the main kungfu and cannot also be equipped in the sub slot.",
                nameof(def));
        }

        SubSlot = new KungFuRuntimeState(def, initialLevel, initialProgress, isSubSlot: true);
    }

    public void AddPermanentTrait(RespecTraitDefinition trait)
    {
        ArgumentNullException.ThrowIfNull(trait);

        foreach (var existing in _permanentTraits)
        {
            if (string.Equals(existing.TraitId, trait.TraitId, StringComparison.Ordinal))
            {
                return;
            }
        }

        _permanentTraits.Add(trait);
    }

    public bool HasTrait(string traitId)
    {
        if (string.IsNullOrEmpty(traitId))
        {
            return false;
        }

        foreach (var existing in _permanentTraits)
        {
            if (string.Equals(existing.TraitId, traitId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // ---- 主副修衰减 ----

    public int GetScalePercent(KungFuRuntimeState slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        if (!slot.IsSubSlot)
        {
            return MainSlotScalePercent;
        }

        return slot.Definition.SubSlotModifier?.ScalePercent ?? DefaultSubSlotScalePercent;
    }

    public int ScaleValue(int rawValue, int scalePercent)
    {
        if (rawValue > 0 && scalePercent < 100)
        {
            long scaled = (long)rawValue * scalePercent / 100;
            return (int)Math.Max(1L, scaled);
        }

        return rawValue;
    }

    // ---- 双态与触发器查询 ----

    public bool IsAltStateActive(KungFuRuntimeState slot, InsightService insight)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(insight);

        if (slot.Definition.AltState is null)
        {
            return false;
        }

        if (insight.IsCorruptedTier)
        {
            return true;
        }

        return insight.PermanentPurifyAwakened
            && string.Equals(slot.Definition.CorruptionBehavior, BehaviorAwakenPurify, StringComparison.OrdinalIgnoreCase);
    }

    public string GetEffectiveName(KungFuRuntimeState slot, InsightService insight)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(insight);

        return IsAltStateActive(slot, insight)
            ? slot.Definition.AltState!.Name
            : slot.Definition.Normal.Name;
    }

    public IReadOnlyList<KungFuTriggerDefinition> GetActiveTriggers(
        KungFuRuntimeState slot,
        InsightService insight,
        string eventName)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(insight);

        if (string.IsNullOrEmpty(eventName))
        {
            return Array.Empty<KungFuTriggerDefinition>();
        }

        var results = new List<KungFuTriggerDefinition>();
        if (IsAltStateActive(slot, insight))
        {
            CollectMatchingTriggers(slot.Definition.AltState!.Triggers, eventName, results);
            return results.AsReadOnly();
        }

        var tier = slot.GetTier(slot.Level);
        if (tier is not null)
        {
            CollectMatchingTriggers(tier.Triggers, eventName, results);
        }

        return results.AsReadOnly();
    }

    public IReadOnlyList<KungFuEffectDefinition> GetActiveRespecTraitEffects(string eventName)
    {
        if (string.IsNullOrEmpty(eventName))
        {
            return Array.Empty<KungFuEffectDefinition>();
        }

        var results = new List<KungFuEffectDefinition>();
        foreach (var trait in _permanentTraits)
        {
            foreach (var effect in trait.Effects)
            {
                if (effect.Event is not null
                    && string.Equals(effect.Event, eventName, StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(effect);
                }
            }
        }

        return results.AsReadOnly();
    }

    // ---- 《人间烟火经》凡心永久定锚 ----

    public bool CheckAndApplyYanhuoPermanentPurify(InsightService insight)
    {
        ArgumentNullException.ThrowIfNull(insight);

        bool hasYanhuo = (MainSlot is not null && string.Equals(MainSlot.Definition.Id, YanhuoKungFuId, StringComparison.Ordinal))
            || (SubSlot is not null && string.Equals(SubSlot.Definition.Id, YanhuoKungFuId, StringComparison.Ordinal));

        if (hasYanhuo && insight.CurrentInsight >= insight.Threshold)
        {
            insight.PermanentPurifyAwakened = true;
            return true;
        }

        return false;
    }

    // ---- 临阵突破两阶段协议 ----

    /// <summary>
    /// Advances breakthrough progress for every equipped slot whose 2 重 breakthrough event matches
    /// <paramref name="breakthroughEventName"/> and returns the slots that have reached their target.
    /// Level is intentionally left unchanged; the caller queues <c>MidCombatBreakthroughAction</c>
    /// and later calls <see cref="CommitBreakthrough"/>.
    /// </summary>
    public IReadOnlyList<KungFuRuntimeState> RecordAndDetectReadyBreakthroughs(
        string breakthroughEventName,
        int increment = 1)
    {
        if (increment < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(increment), increment, "Breakthrough increment must be non-negative.");
        }

        if (string.IsNullOrEmpty(breakthroughEventName))
        {
            return Array.Empty<KungFuRuntimeState>();
        }

        var ready = new List<KungFuRuntimeState>();
        ConsiderSlot(MainSlot, breakthroughEventName, increment, ready);
        ConsiderSlot(SubSlot, breakthroughEventName, increment, ready);
        return ready.AsReadOnly();
    }

    /// <summary>
    /// Second phase of the breakthrough protocol: upgrades a slot from 1 重 to 2 重.
    /// Returns true only when the level actually changed; already-2-重 slots are idempotent and return false.
    /// </summary>
    public bool CommitBreakthrough(KungFuRuntimeState slot)
    {
        ArgumentNullException.ThrowIfNull(slot);

        if (slot.Level >= 2)
        {
            return false;
        }

        slot.Level = 2;
        return true;
    }

    /// <summary>
    /// Subscribes breakthrough auto-counting to the combat event bus. Disposing the returned handle
    /// removes every subscription created by this call.
    /// </summary>
    public IDisposable BindToEventBus(
        CombatEventBus bus,
        Action<KungFuRuntimeState> onBreakthroughReady,
        bool isEliteOrBossEncounter = true)
    {
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentNullException.ThrowIfNull(onBreakthroughReady);

        var finishersByTurn = new Dictionary<int, int>();
        var subscriptions = new List<IDisposable>(4);

        void Trigger(string eventName, int increment)
        {
            foreach (var slot in RecordAndDetectReadyBreakthroughs(eventName, increment))
            {
                onBreakthroughReady(slot);
            }
        }

        subscriptions.Add(bus.Subscribe<ComboStateChangedEvent>(evt =>
        {
            if (evt.CurrentStage != ComboStage.Finished)
            {
                return;
            }

            finishersByTurn.TryGetValue(evt.TurnNumber, out int finishersThisTurn);
            finishersThisTurn++;
            finishersByTurn[evt.TurnNumber] = finishersThisTurn;

            Trigger(EventComboFinished, 1);

            // "同回合收势" counts how many finishers have landed this turn; it only starts
            // contributing once the second finisher of the turn arrives.
            if (finishersThisTurn >= 2)
            {
                Trigger(EventFinisherSameTurn, finishersThisTurn);
            }
        }));

        subscriptions.Add(bus.Subscribe<ParryTriggeredEvent>(_ => Trigger(EventParryTriggered, 1)));

        subscriptions.Add(bus.Subscribe<DebtAccruedEvent>(evt =>
        {
            if (evt.Delta > 0)
            {
                Trigger(EventDebtAppliedTotal, evt.Delta);
            }
        }));

        if (isEliteOrBossEncounter)
        {
            subscriptions.Add(bus.Subscribe<PollutionBurnedEvent>(
                _ => Trigger(EventEliteOrBossPollutionBurned, 1)));
        }

        return new CompositeSubscription(subscriptions);
    }

    // ---- 散功重修 ----

    public RespecResult RespecKungFu(bool isSubSlot, ref int currentInsight, int insightReduction = 15)
    {
        var slot = isSubSlot ? SubSlot : MainSlot;
        if (slot is null)
        {
            throw new InvalidOperationException(
                isSubSlot ? "Cannot respec: the sub kungfu slot is empty." : "Cannot respec: the main kungfu slot is empty.");
        }

        string removedId = slot.Definition.Id;
        if (isSubSlot)
        {
            SubSlot = null;
        }
        else
        {
            MainSlot = null;
        }

        int oldInsight = currentInsight;
        int reduction = Math.Max(0, insightReduction);
        currentInsight = Math.Max(0, currentInsight - reduction);

        RespecTraitDefinition? inherited = null;
        if (slot.Level >= slot.Definition.RespecInheritance.MinLevelRequired
            && (_permanentTraits.Count < MaxRespecTraits || HasTrait(slot.Definition.RespecInheritance.TraitId)))
        {
            inherited = slot.Definition.RespecInheritance;
            AddPermanentTrait(inherited);
        }

        return new RespecResult(removedId, oldInsight, currentInsight, inherited);
    }

    // ---- 快照投影 ----

    public KungFuSlotSnapshot? GetSlotSnapshot(bool isSubSlot, InsightService insight)
    {
        ArgumentNullException.ThrowIfNull(insight);

        var slot = isSubSlot ? SubSlot : MainSlot;
        if (slot is null)
        {
            return null;
        }

        return new KungFuSlotSnapshot(
            slot.Definition.Id,
            GetEffectiveName(slot, insight),
            slot.Level,
            slot.BreakthroughProgress,
            GetEffectiveBreakthroughTarget(slot),
            slot.IsSubSlot,
            IsAltStateActive(slot, insight),
            GetScalePercent(slot));
    }

    private void ConsiderSlot(
        KungFuRuntimeState? slot,
        string eventName,
        int increment,
        List<KungFuRuntimeState> ready)
    {
        if (slot is null || !slot.CanBreakthrough)
        {
            return;
        }

        if (!string.Equals(slot.BreakthroughEventName, eventName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        slot.BreakthroughProgress += increment;
        if (slot.BreakthroughProgress >= GetEffectiveBreakthroughTarget(slot))
        {
            ready.Add(slot);
        }
    }

    private static void CollectMatchingTriggers(
        IReadOnlyList<KungFuTriggerDefinition> triggers,
        string eventName,
        List<KungFuTriggerDefinition> results)
    {
        foreach (var trigger in triggers)
        {
            if (string.Equals(trigger.Event, eventName, StringComparison.OrdinalIgnoreCase))
            {
                results.Add(trigger);
            }
        }
    }

    private sealed class CompositeSubscription : IDisposable
    {
        private readonly List<IDisposable> _subscriptions;
        private bool _disposed;

        public CompositeSubscription(List<IDisposable> subscriptions)
        {
            _subscriptions = subscriptions;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var subscription in _subscriptions)
            {
                subscription.Dispose();
            }

            _subscriptions.Clear();
        }
    }
}
