namespace HexIDE.Tests.IDE;

public class EventBusTests
{
    private sealed class TestEvent : IEvent;

    [Fact]
    public void PublishCallsTheLastSubscriberFirst()
    {
        var bus = new EventBus();
        var calls = new List<int>();
        using var first = bus.Subscribe<TestEvent>(_ => calls.Add(1));
        using var second = bus.Subscribe<TestEvent>(_ => calls.Add(2));
        using var third = bus.Subscribe<TestEvent>(_ => calls.Add(3));

        bus.Publish(new TestEvent());

        calls.Should().Equal(3, 2, 1);
    }

    [Fact]
    public void DisposingAnEarlierSubscriberSkipsItWithoutRepeatingTheCurrentSubscriber()
    {
        var bus = new EventBus();
        var calls = new List<string>();
        using var first = bus.Subscribe<TestEvent>(_ => calls.Add("A"));
        using var second = bus.Subscribe<TestEvent>(_ =>
        {
            calls.Add("B");
            first.Dispose();
        });

        bus.Publish(new TestEvent());

        calls.Should().Equal("B");
    }

    [Fact]
    public void ASubscriberCanDisposeItselfWithoutInterruptingPublication()
    {
        var bus = new EventBus();
        var calls = new List<string>();
        using var first = bus.Subscribe<TestEvent>(_ => calls.Add("other"));
        IDisposable? self = null;
        self = bus.Subscribe<TestEvent>(_ =>
        {
            calls.Add("self");
            self!.Dispose();
            self.Dispose();
        });

        bus.Publish(new TestEvent());
        bus.Publish(new TestEvent());

        calls.Should().Equal("self", "other", "other");
    }

    [Fact]
    public void ASubscriberAddedDuringPublicationStartsWithTheNextPublication()
    {
        var bus = new EventBus();
        var calls = new List<string>();
        IDisposable? added = null;
        using var original = bus.Subscribe<TestEvent>(_ =>
        {
            calls.Add("original");
            added ??= bus.Subscribe<TestEvent>(_ => calls.Add("added"));
        });

        bus.Publish(new TestEvent());
        calls.Should().Equal("original");

        bus.Publish(new TestEvent());
        calls.Should().Equal("original", "added", "original");
        added?.Dispose();
    }

    [Fact]
    public void AThrowingSubscriberDoesNotInterruptPublication()
    {
        var bus = new EventBus();
        var calls = new List<string>();
        using var first = bus.Subscribe<TestEvent>(_ => calls.Add("first"));
        using var throwing = bus.Subscribe<TestEvent>(_ =>
        {
            calls.Add("throwing");
            throw new InvalidOperationException();
        });
        using var last = bus.Subscribe<TestEvent>(_ => calls.Add("last"));

        bus.Publish(new TestEvent());

        calls.Should().Equal("last", "throwing", "first");
    }

    [Fact]
    public async Task AnotherThreadCanChangeSubscriptionsWhileAHandlerRuns()
    {
        var bus = new EventBus();
        var cancellationToken = TestContext.Current.CancellationToken;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        using var original = bus.Subscribe<TestEvent>(_ =>
        {
            entered.SetResult();
            release.Wait(cancellationToken);
        });

        var publication = Task.Run(() => bus.Publish(new TestEvent()), cancellationToken);
        var timeout = TimeSpan.FromSeconds(10);
        try
        {
            await entered.Task.WaitAsync(timeout, cancellationToken);
            var update = Task.Run(() =>
            {
                using var added = bus.Subscribe<TestEvent>(_ => { });
            }, cancellationToken);
            await update.WaitAsync(timeout, cancellationToken);
        }
        finally
        {
            release.Set();
            await publication;
        }
    }

    [Fact]
    public async Task StressConcurrentSubscribeDisposeAndPublish()
    {
        const int subscriberThreads = 4;
        const int iterations = 5000;
        var bus = new EventBus();
        var @event = new TestEvent();
        var calls = 0;
        var cancellationToken = TestContext.Current.CancellationToken;
        using var start = new Barrier(subscriberThreads + 1);

        var workers = new List<Task>();
        for (var thread = 0; thread < subscriberThreads; thread++)
        {
            workers.Add(Task.Factory.StartNew(() =>
            {
                start.SignalAndWait(cancellationToken);
                for (var iteration = 0; iteration < iterations; iteration++)
                {
                    using var subscription = bus.Subscribe<TestEvent>(_ => Interlocked.Increment(ref calls));
                }
            }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));
        }
        workers.Add(Task.Factory.StartNew(() =>
        {
            start.SignalAndWait(cancellationToken);
            for (var iteration = 0; iteration < iterations; iteration++)
                bus.Publish(@event);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default));

        Func<Task> run = () => Task.WhenAll(workers);
        await run.Should().NotThrowAsync();

        var callsBeforePublish = calls;
        bus.Publish(@event);
        calls.Should().Be(callsBeforePublish);
    }
}
