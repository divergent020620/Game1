using System.Collections.ObjectModel;

namespace WenJianLu.Core.Data;

public sealed class EnemyCatalog
{
    public EnemyCatalog(IReadOnlyDictionary<string, EnemyDefinition> enemiesById)
    {
        ArgumentNullException.ThrowIfNull(enemiesById);
        EnemiesById = new ReadOnlyDictionary<string, EnemyDefinition>(
            new Dictionary<string, EnemyDefinition>(enemiesById, StringComparer.Ordinal));
    }

    public IReadOnlyDictionary<string, EnemyDefinition> EnemiesById { get; }
}

public sealed class EnemyPhaseDefinition
{
    public EnemyPhaseDefinition(
        string phaseId,
        double? nextPhaseThresholdHpRatio,
        EnemyLoopActionDefinition? transitionAction,
        IReadOnlyList<EnemyLoopActionDefinition> loopActions)
    {
        PhaseId = phaseId ?? throw new ArgumentNullException(nameof(phaseId));
        NextPhaseThresholdHpRatio = nextPhaseThresholdHpRatio;
        TransitionAction = transitionAction;
        ArgumentNullException.ThrowIfNull(loopActions);
        LoopActions = Array.AsReadOnly(loopActions.ToArray());
    }

    public string PhaseId { get; }

    public double? NextPhaseThresholdHpRatio { get; }

    public EnemyLoopActionDefinition? TransitionAction { get; }

    public IReadOnlyList<EnemyLoopActionDefinition> LoopActions { get; }
}

public sealed class EnemyDefinition
{
    public EnemyDefinition(
        string id,
        int act,
        string role,
        int baseMaxHp,
        int baseMaxPosture,
        string normalName,
        string corruptedName,
        IReadOnlyList<EnemyLoopActionDefinition> loopActions,
        int? corruptedMaxPosture = null,
        int baseBoneArmor = 0,
        int onStaggerBreakSelfDamage = 0,
        string? onFastHitInjectCardId = null,
        IReadOnlyList<EnemyPhaseDefinition>? phases = null,
        string? specialPassiveId = null,
        int startBlock = 0,
        int baseThorns = 0)
    {
        Id = id ?? throw new ArgumentNullException(nameof(id));
        Act = act;
        Role = role ?? throw new ArgumentNullException(nameof(role));
        BaseMaxHp = baseMaxHp;
        BaseMaxPosture = baseMaxPosture;
        NormalName = normalName ?? throw new ArgumentNullException(nameof(normalName));
        CorruptedName = corruptedName ?? throw new ArgumentNullException(nameof(corruptedName));
        ArgumentNullException.ThrowIfNull(loopActions);
        LoopActions = Array.AsReadOnly(loopActions.ToArray());
        CorruptedMaxPosture = corruptedMaxPosture;
        BaseBoneArmor = baseBoneArmor;
        OnStaggerBreakSelfDamage = onStaggerBreakSelfDamage;
        OnFastHitInjectCardId = onFastHitInjectCardId;
        Phases = phases is null ? null : Array.AsReadOnly(phases.ToArray());
        SpecialPassiveId = specialPassiveId;
        StartBlock = startBlock;
        BaseThorns = baseThorns;
    }

    public string Id { get; }

    public int Act { get; }

    public string Role { get; }

    public int BaseMaxHp { get; }

    public int BaseMaxPosture { get; }

    public string NormalName { get; }

    public string CorruptedName { get; }

    public IReadOnlyList<EnemyLoopActionDefinition> LoopActions { get; }

    /// <summary>Posture cap in the corrupted tier; null falls back to <see cref="BaseMaxPosture"/>.</summary>
    public int? CorruptedMaxPosture { get; }

    /// <summary>Uncanny bone armor pool that absorbs ordinary external damage.</summary>
    public int BaseBoneArmor { get; }

    /// <summary>Piercing self-damage dealt when this enemy's posture is broken (骨刺自爆).</summary>
    public int OnStaggerBreakSelfDamage { get; }

    /// <summary>When set, each FAST hit injects one copy of this pollution card into the discard pile.</summary>
    public string? OnFastHitInjectCardId { get; }

    /// <summary>Optional multi-phase Boss AI definitions (Sprint 4).</summary>
    public IReadOnlyList<EnemyPhaseDefinition>? Phases { get; }

    /// <summary>Optional Act 1+ enemy/boss passive hook identifier.</summary>
    public string? SpecialPassiveId { get; }

    /// <summary>Optional opening block granted when combat begins.</summary>
    public int StartBlock { get; }

    /// <summary>Optional permanent thorns reflected whenever hit by a player attack.</summary>
    public int BaseThorns { get; }
}

public sealed class EnemyLoopActionDefinition
{
    public EnemyLoopActionDefinition(
        int step,
        EnemyIntentDefinition normal,
        EnemyIntentDefinition? corrupted)
    {
        Step = step;
        Normal = normal ?? throw new ArgumentNullException(nameof(normal));
        Corrupted = corrupted;
    }

    public int Step { get; }

    public EnemyIntentDefinition Normal { get; }

    public EnemyIntentDefinition? Corrupted { get; }
}

public sealed class EnemyIntentDefinition
{
    public EnemyIntentDefinition(
        string name,
        string style,
        int damage,
        int block,
        int hits = 1,
        bool pierce = false,
        string? injectCardId = null,
        int injectCount = 0,
        string? injectZone = null,
        int internalInjury = 0,
        int selfStrength = 0,
        bool cleanseDebuffs = false,
        bool resetPosture = false,
        int thorns = 0,
        string? enableAura = null,
        int playerWeakTurns = 0,
        int playerDrawDelta = 0,
        int playerInsightDelta = 0,
        int randomHandCostMod = 0,
        int allyStrengthBuff = 0,
        int allyBlockBuff = 0,
        bool immuneComboBonus = false,
        bool halveSelfInternalInjury = false,
        bool discardRandomHandOnHit = false,
        bool onNotStaggeredInjectWhisper = false)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Style = style ?? throw new ArgumentNullException(nameof(style));
        Damage = damage;
        Block = block;
        Hits = hits;
        Pierce = pierce;
        InjectCardId = injectCardId;
        InjectCount = injectCount;
        InjectZone = injectZone;
        InternalInjury = internalInjury;
        SelfStrength = selfStrength;
        CleanseDebuffs = cleanseDebuffs;
        ResetPosture = resetPosture;
        Thorns = thorns;
        EnableAura = enableAura;
        PlayerWeakTurns = playerWeakTurns;
        PlayerDrawDelta = playerDrawDelta;
        PlayerInsightDelta = playerInsightDelta;
        RandomHandCostMod = randomHandCostMod;
        AllyStrengthBuff = allyStrengthBuff;
        AllyBlockBuff = allyBlockBuff;
        ImmuneComboBonus = immuneComboBonus;
        HalveSelfInternalInjury = halveSelfInternalInjury;
        DiscardRandomHandOnHit = discardRandomHandOnHit;
        OnNotStaggeredInjectWhisper = onNotStaggeredInjectWhisper;
    }

    public string Name { get; }

    public string Style { get; }

    public int Damage { get; }

    public int Block { get; }

    /// <summary>Number of hits for a multi-hit intent (damage × hits).</summary>
    public int Hits { get; }

    /// <summary>Piercing damage bypasses the player's block.</summary>
    public bool Pierce { get; }

    public string? InjectCardId { get; }

    public int InjectCount { get; }

    public string? InjectZone { get; }

    /// <summary>Internal injury stacks applied on hit.</summary>
    public int InternalInjury { get; }

    public int SelfStrength { get; }

    public bool CleanseDebuffs { get; }

    public bool ResetPosture { get; }

    public int Thorns { get; }

    public string? EnableAura { get; }

    public int PlayerWeakTurns { get; }

    public int PlayerDrawDelta { get; }

    public int PlayerInsightDelta { get; }

    public int RandomHandCostMod { get; }

    public int AllyStrengthBuff { get; }

    public int AllyBlockBuff { get; }

    public bool ImmuneComboBonus { get; }

    public bool HalveSelfInternalInjury { get; }

    public bool DiscardRandomHandOnHit { get; }

    public bool OnNotStaggeredInjectWhisper { get; }
}
