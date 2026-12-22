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
        string? onFastHitInjectCardId = null)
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
        int internalInjury = 0)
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
}
