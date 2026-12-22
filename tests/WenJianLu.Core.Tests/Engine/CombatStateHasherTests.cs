using WenJianLu.Core.Engine;
using WenJianLu.Core.Events;
using WenJianLu.Core.Rng;
using Xunit;

namespace WenJianLu.Core.Tests.Engine;

public sealed class CombatStateHasherTests
{
    private static CombatSnapshot Snapshot()
    {
        var engine = new CombatEngine();
        engine.StartCombat(99, Fixture.StarterDeck(), [Fixture.Dummy()]);
        return engine.GetSnapshot();
    }

    [Theory]
    [InlineData("map")]
    [InlineData("deck")]
    [InlineData("ai")]
    public void EveryRngStreamStateAffectsHash(string stream)
    {
        var state = Snapshot();
        var rng = new RngContext(99);
        var before = CombatStateHasher.ComputeHash(state, rng);
        (stream == "map" ? rng.MapRng : stream == "deck" ? rng.DeckRng : rng.AiRng).NextUInt64();
        Assert.NotEqual(before, CombatStateHasher.ComputeHash(state, rng));
    }

    [Theory]
    [InlineData("turn")]
    [InlineData("phase")]
    [InlineData("outcome")]
    [InlineData("hp")]
    [InlineData("maxhp")]
    [InlineData("block")]
    [InlineData("qi")]
    [InlineData("baseqi")]
    [InlineData("draw")]
    [InlineData("insight")]
    [InlineData("enemyhp")]
    [InlineData("enemyblock")]
    [InlineData("posture")]
    [InlineData("intentindex")]
    [InlineData("intent")]
    [InlineData("cardorder")]
    [InlineData("cardzone")]
    [InlineData("upgraded")]
    public void HashIncludesRuleStateAndOrderedCardZones(string field)
    {
        var state = Snapshot();
        var enemy = state.Enemies[0];
        var changed = field switch
        {
            "turn" => state with { TurnNumber = state.TurnNumber + 1 },
            "phase" => state with { Phase = CombatPhase.EnemyTurn },
            "outcome" => state with { Outcome = CombatOutcome.Victory },
            "hp" => state with { Player = state.Player with { Hp = 59 } },
            "maxhp" => state with { Player = state.Player with { MaxHp = 61 } },
            "block" => state with { Player = state.Player with { Block = 1 } },
            "qi" => state with { Player = state.Player with { CurrentQi = 2 } },
            "baseqi" => state with { Player = state.Player with { BaseQiPerTurn = 4 } },
            "draw" => state with { Player = state.Player with { CardsPerTurn = 4 } },
            "insight" => state with { Player = state.Player with { Insight = 1 } },
            "enemyhp" => state with { Enemies = [enemy with { Hp = 44 }] },
            "enemyblock" => state with { Enemies = [enemy with { Block = 1 }] },
            "posture" => state with { Enemies = [enemy with { Posture = 5 }] },
            "intentindex" => state with { Enemies = [enemy with { IntentLoopIndex = 1 }] },
            "intent" => state with { Enemies = [enemy with { CurrentIntent = new("other", "BUFF", 0, 5) }] },
            "cardorder" => state with { Hand = state.Hand.Reverse().ToArray() },
            "cardzone" => state with { Hand = [], Limbo = state.Hand },
            "upgraded" => state with { Hand = state.Hand.Select((c, i) => i == 0 ? c with { Upgraded = true } : c).ToArray() },
            _ => throw new InvalidOperationException(),
        };
        Assert.NotEqual(CombatStateHasher.ComputeHash(state, new RngContext(99)), CombatStateHasher.ComputeHash(changed, new RngContext(99)));
    }
}
