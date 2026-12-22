using WenJianLu.Core.Events;
using Xunit;

namespace WenJianLu.Core.Tests.Events;

public sealed class CombatEventBusTests
{
    private static DamageDealtEvent NewDamageEvent(long sequence = 1) =>
        new(sequence, 1, "player", "enemy_0", 6, 0, 6, 24, 0);

    private static BlockGainedEvent NewBlockEvent(long sequence = 2) =>
        new(sequence, 1, "player", 5, 5);

    [Fact]
    public void GlobalSubscribers_ReceiveEventsInRegistrationOrder()
    {
        var bus = new CombatEventBus();
        var order = new List<string>();

        using var first = bus.Subscribe(_ => order.Add("first"));
        using var second = bus.Subscribe(_ => order.Add("second"));
        using var third = bus.Subscribe(_ => order.Add("third"));

        bus.Publish(NewDamageEvent());

        Assert.Equal(new[] { "first", "second", "third" }, order);
    }

    [Fact]
    public void GenericSubscription_ReceivesOnlyTargetEventType()
    {
        var bus = new CombatEventBus();
        var received = new List<DamageDealtEvent>();

        using var subscription = bus.Subscribe<DamageDealtEvent>(received.Add);

        bus.Publish(NewBlockEvent());
        var damage = NewDamageEvent();
        bus.Publish(damage);
        bus.Publish(NewBlockEvent());

        Assert.Single(received);
        Assert.Same(damage, received[0]);
    }

    [Fact]
    public void Dispose_UnsubscribesFromFuturePublishes()
    {
        var bus = new CombatEventBus();
        int count = 0;

        var subscription = bus.Subscribe(_ => count++);
        bus.Publish(NewDamageEvent());
        subscription.Dispose();
        bus.Publish(NewDamageEvent());

        Assert.Equal(1, count);
    }

    [Fact]
    public void DisposeInsideHandler_SkipsSelfAndOtherDisposedSubscribersForCurrentPublish()
    {
        var bus = new CombatEventBus();
        var order = new List<string>();
        IDisposable? self = null;
        IDisposable? later = null;

        self = bus.Subscribe(_ =>
        {
            order.Add("first");
            self!.Dispose();
            later!.Dispose();
        });
        later = bus.Subscribe(_ => order.Add("second"));
        using var last = bus.Subscribe(_ => order.Add("third"));

        var exception = Record.Exception(() => bus.Publish(NewDamageEvent()));
        Assert.Null(exception);
        Assert.Equal(new[] { "first", "third" }, order);

        order.Clear();
        bus.Publish(NewDamageEvent());
        Assert.Equal(new[] { "third" }, order);
    }

    [Fact]
    public void Clear_RemovesAllSubscriptions_AndRepeatedDisposeIsIdempotent()
    {
        var bus = new CombatEventBus();
        int count = 0;

        var first = bus.Subscribe(_ => count++);
        var second = bus.Subscribe<DamageDealtEvent>(_ => count++);

        bus.Clear();
        bus.Publish(NewDamageEvent());
        Assert.Equal(0, count);

        var exception = Record.Exception(() =>
        {
            first.Dispose();
            first.Dispose();
            second.Dispose();
            second.Dispose();
        });
        Assert.Null(exception);
    }

    [Fact]
    public void EventSequenceGenerator_StartsAtOne_AndIncreasesMonotonically()
    {
        var generator = new EventSequenceGenerator();

        Assert.Equal(0, generator.Current);
        Assert.Equal(1, generator.Next());
        Assert.Equal(2, generator.Next());
        Assert.Equal(3, generator.Next());
        Assert.Equal(3, generator.Current);
    }
}
