using System.Collections.Concurrent;

using Corathing.Contracts.Live;

namespace Corathing.Contracts.Utils.Tests;

public class LiveDataTests
{
    private static readonly LivePointInfo[] Points =
    [
        new("cpu", "CPU", Unit: "%"),
        new("ok", "OK", LiveValueKind.Boolean),
    ];

    [Fact]
    public void Hub_starts_on_first_subscriber_and_stops_after_last()
    {
        int starts = 0, stops = 0;
        var hub = new LiveDataHub(() => starts++, () => stops++);
        hub.SetPoints(Points);

        var a = hub.Subscribe("cpu", _ => { });
        var b = hub.Subscribe(null, _ => { });
        Assert.Equal((1, 0), (starts, stops));
        Assert.True(hub.IsActive);

        a.Dispose();
        a.Dispose(); // 두 번 해제해도 한 번만 센다
        Assert.Equal(0, stops);
        b.Dispose();
        Assert.Equal((1, 1), (starts, stops));
        Assert.False(hub.IsActive);
    }

    [Fact]
    public void Hub_applies_a_batch_before_notifying_and_filters_by_point()
    {
        var hub = new LiveDataHub();
        hub.SetPoints(Points);
        var cpuUpdates = new List<string>();
        LiveValue? okSeenDuringCpu = null;
        hub.Subscribe("cpu", u =>
        {
            cpuUpdates.Add(u.PointId);
            okSeenDuringCpu = hub.GetLatest("ok");
        });

        hub.Publish(
        [
            new LivePointUpdate("cpu", LiveValue.FromNumber(12)),
            new LivePointUpdate("ok", LiveValue.FromBoolean(true)),
            new LivePointUpdate("unknown", LiveValue.FromNumber(1)),
        ]);

        Assert.Equal(["cpu"], cpuUpdates);
        Assert.True(okSeenDuringCpu?.Boolean);
        Assert.Null(hub.GetLatest("unknown"));
    }

    [Fact]
    public void Hub_replays_latest_values_to_new_subscribers_and_keeps_history()
    {
        var hub = new LiveDataHub(historyCapacity: 2);
        hub.SetPoints(Points);
        hub.Publish("cpu", LiveValue.FromNumber(1));
        hub.Publish("cpu", LiveValue.FromNumber(2));
        hub.Publish("cpu", LiveValue.FromNumber(3));

        var received = new List<double?>();
        hub.Subscribe(null, u => received.Add(u.Value.Number));

        Assert.Equal([3.0], received);
        Assert.Equal([2.0, 3.0], hub.GetHistory("cpu").Select(v => v.Number));

        hub.HistoryCapacity = 1;
        Assert.Equal([3.0], hub.GetHistory("cpu").Select(v => v.Number));
    }

    [Fact]
    public void Hub_does_not_deliver_values_published_on_start_twice_or_replay_stale_ones()
    {
        LiveDataHub? hub = null;
        hub = new LiveDataHub(() => hub!.Publish("cpu", LiveValue.FromNumber(2)), () => { });
        hub.SetPoints(Points);
        hub.Publish("cpu", LiveValue.FromNumber(1));
        hub.Publish("ok", LiveValue.FromBoolean(true));

        var received = new List<(string, string)>();
        hub.Subscribe(null, u => received.Add((u.PointId, u.Value.ToString())));

        // 시작하며 낸 cpu=2 한 번, 그대로인 ok 는 다시 보내 줌. 옛 cpu=1 은 오지 않는다.
        Assert.Equal(2, received.Count);
        Assert.Single(received, r => r.Item1 == "cpu");
        Assert.Equal(2, hub.GetLatest("cpu")!.Number);
        Assert.Single(received, r => r.Item1 == "ok");
    }

    [Fact]
    public void Hub_drops_values_of_removed_points_and_reports_point_changes()
    {
        var hub = new LiveDataHub();
        var changes = 0;
        hub.PointsChanged += (_, _) => changes++;
        hub.SetPoints(Points);
        hub.SetPoints(Points); // 같으면 알리지 않음
        hub.Publish("ok", LiveValue.FromBoolean(false));

        hub.SetPoints([Points[0]]);

        Assert.Equal(2, changes);
        Assert.Null(hub.GetLatest("ok"));
        Assert.Throws<ArgumentException>(() => hub.SetPoints([Points[0], Points[0]]));
    }

    [Fact]
    public void Hub_survives_a_failing_subscriber()
    {
        var hub = new LiveDataHub();
        hub.SetPoints(Points);
        var reached = false;
        hub.Subscribe("cpu", _ => throw new InvalidOperationException("boom"));
        hub.Subscribe("cpu", _ => reached = true);

        hub.Publish("cpu", LiveValue.FromNumber(1));

        Assert.True(reached);
    }

    [Fact]
    public void Hub_posts_publishes_from_other_threads_to_the_subscribing_context()
    {
        var context = new QueueSynchronizationContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            var hub = new LiveDataHub();
            hub.SetPoints(Points);
            var threads = new List<int>();
            hub.Subscribe("cpu", _ => threads.Add(Environment.CurrentManagedThreadId));

            var worker = new Thread(() => hub.Publish("cpu", LiveValue.FromNumber(5)));
            worker.Start();
            worker.Join();
            Assert.Empty(threads);              // 아직 넘겨지지 않음
            Assert.Null(hub.GetLatest("cpu"));  // 상태도 넘겨진 뒤에 바뀜

            context.RunPending();
            Assert.Equal([Environment.CurrentManagedThreadId], threads);
            Assert.Equal(5, hub.GetLatest("cpu")?.Number);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [Fact]
    public void Shutdown_disconnects_everyone_and_stops()
    {
        var stops = 0;
        var hub = new LiveDataHub(onStop: () => stops++);
        hub.SetPoints(Points);
        var calls = 0;
        var subscription = hub.Subscribe(null, _ => calls++);

        hub.Shutdown();
        hub.Publish("cpu", LiveValue.FromNumber(1));
        subscription.Dispose();

        Assert.Equal(1, stops);
        Assert.Equal(0, calls);
        Assert.False(hub.IsActive);
    }

    [Theory]
    [InlineData("42", LiveValueKind.Number)]
    [InlineData(" 3.5 ", LiveValueKind.Number)]
    [InlineData("true", LiveValueKind.Boolean)]
    [InlineData("hello", LiveValueKind.Text)]
    [InlineData("NaN", LiveValueKind.Text)]
    public void LiveValue_parse_detects_kind(string text, LiveValueKind kind)
    {
        Assert.Equal(kind, LiveValue.Parse(text).Kind);
    }

    [Theory]
    [InlineData(41.6, "%", null, "42%")]
    [InlineData(1536, "B", null, "1.5 KB")]
    [InlineData(150.0 * 1024 * 1024, "B", null, "150 MB")]
    [InlineData(2048, "B/s", null, "2.0 KB/s")]
    [InlineData(120.4, "ms", null, "120 ms")]
    [InlineData(3.14159, null, null, "3.14")]
    [InlineData(3.14159, "°C", 1, "3.1 °C")]
    [InlineData(7, null, null, "7")]
    public void Formatter_shortens_by_unit(double number, string? unit, int? decimals, string expected)
    {
        Assert.Equal(expected, LiveValueFormatter.Format(LiveValue.FromNumber(number), unit, decimals));
    }

    [Fact]
    public void Formatter_handles_missing_failed_text_and_boolean_values()
    {
        Assert.Equal("-", LiveValueFormatter.Format(null));
        Assert.Equal("!", LiveValueFormatter.Format(LiveValue.Failed("x")));
        Assert.Equal("OK", LiveValueFormatter.Format(LiveValue.FromBoolean(true)));
        Assert.Equal("FAIL", LiveValueFormatter.Format(LiveValue.FromBoolean(false)));
        Assert.Equal("running", LiveValueFormatter.Format(LiveValue.FromText("running"), "%"));
    }

    [Fact]
    public void History_keeps_latest_values_in_order()
    {
        var history = new LiveHistory<double>(3);
        history.Add(1);
        history.Add(2);
        Assert.Equal([1, 2], history.ToArray());

        history.Add(3);
        history.Add(4);
        Assert.Equal([2, 3, 4], history.ToArray());

        history.Resize(2);
        Assert.Equal([3, 4], history.ToArray());

        history.Resize(4);
        history.Add(5);
        Assert.Equal([3, 4, 5], history.ToArray());

        history.Clear();
        Assert.Empty(history.ToArray());
    }

    private sealed class QueueSynchronizationContext : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback, object?)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Enqueue((d, state));

        public void RunPending()
        {
            while (_queue.TryDequeue(out var item))
                item.Item1(item.Item2);
        }
    }
}
