using AutoMouse.Core;

namespace AutoMouse.Tests;

/// <summary>Verifies the stateful incremental <see cref="EventAggregator.Process"/> path produces
/// exactly what the batch <see cref="EventAggregator.Aggregate"/> path does (so switching the recorder
/// from full-rebuild to append/replace changes no captured output), and that double-clicks emit the
/// Append-then-ReplaceLast contract the VM relies on. Also pins DropPending behaviour.</summary>
public class EventAggregatorIncrementalTests
{
    private static readonly RawEvent Down = new(RawEventType.LeftDown, 100, 100, 0, 0);
    private static readonly RawEvent Up = new(RawEventType.LeftUp, 100, 100, 0, 0);

    /// <summary>Feed events one-by-one through Process, applying Append/ReplaceLast like the VM does.</summary>
    private static List<ActionStep> ApplyIncremental(params RawEvent[] events)
    {
        var agg = new EventAggregator();
        var list = new List<ActionStep>();
        foreach (var e in events)
        {
            var c = agg.Process(e);
            if (!c.HasValue) continue;
            if (c.Value.Kind == ChangeKind.Append) list.Add(c.Value.Step);
            else if (list.Count > 0) list[list.Count - 1] = c.Value.Step;
            else list.Add(c.Value.Step);
        }
        return list;
    }

    private static void AssertMatchesBatch(params RawEvent[] events)
        => Assert.Equal(EventAggregator.Aggregate(events), ApplyIncremental(events));

    [Fact] public void Empty_Matches_Batch() => AssertMatchesBatch();

    [Fact] public void SingleClick_Matches_Batch()
        => AssertMatchesBatch(Down with { TimestampMs = 10 }, Up with { TimestampMs = 50 });

    [Fact] public void DoubleClick_Matches_Batch()
        => AssertMatchesBatch(
            Down with { TimestampMs = 10 }, Up with { TimestampMs = 50 },
            Down with { TimestampMs = 100 }, Up with { TimestampMs = 140 });

    [Fact] public void TripleClick_Matches_Batch()
        => AssertMatchesBatch(
            Down with { TimestampMs = 10 }, Up with { TimestampMs = 50 },
            Down with { TimestampMs = 100 }, Up with { TimestampMs = 140 },
            Down with { TimestampMs = 200 }, Up with { TimestampMs = 240 });

    [Fact] public void Drag_Matches_Batch()
        => AssertMatchesBatch(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 5),
            new RawEvent(RawEventType.LeftUp, 200, 200, 0, 60));

    [Fact] public void Scroll_Matches_Batch()
        => AssertMatchesBatch(new RawEvent(RawEventType.Wheel, 50, 50, 120, 0));

    [Fact] public void Mixed_Sequence_Matches_Batch()
        => AssertMatchesBatch(
            new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0),
            new RawEvent(RawEventType.LeftUp, 10, 10, 0, 30),
            new RawEvent(RawEventType.Wheel, 40, 40, -120, 200),
            new RawEvent(RawEventType.RightDown, 300, 300, 0, 500),
            new RawEvent(RawEventType.RightUp, 305, 300, 0, 530),
            new RawEvent(RawEventType.LeftDown, 500, 500, 0, 900),
            new RawEvent(RawEventType.LeftUp, 800, 800, 0, 960));

    /// <summary>A double-click must emit Append(LeftClick) then ReplaceLast(DoubleClick) — the exact
    /// sequence the VM applies to keep its list coherent without ever rebuilding it.</summary>
    [Fact]
    public void DoubleClick_Emits_Append_Then_ReplaceLast()
    {
        var agg = new EventAggregator();
        agg.Process(Down with { TimestampMs = 10 });
        var first = agg.Process(Up with { TimestampMs = 50 });
        agg.Process(Down with { TimestampMs = 100 });
        var second = agg.Process(Up with { TimestampMs = 140 });

        Assert.True(first.HasValue);
        Assert.Equal(ChangeKind.Append, first!.Value.Kind);
        Assert.Equal(ActionType.LeftClick, first.Value.Step.Type);

        Assert.True(second.HasValue);
        Assert.Equal(ChangeKind.ReplaceLast, second!.Value.Kind);
        Assert.Equal(ActionType.DoubleClick, second.Value.Step.Type);
    }

    /// <summary>DropPending (called on pause) must clear an in-progress press so a stray up arriving
    /// after resume can't resolve into a phantom click/drag.</summary>
    [Fact]
    public void DropPending_Prevents_Stale_Down_Resolving()
    {
        var agg = new EventAggregator();
        agg.Process(new RawEvent(RawEventType.LeftDown, 10, 10, 0, 0)); // in-progress press
        agg.DropPending(); // simulate the pause draining mid-press
        var after = agg.Process(new RawEvent(RawEventType.LeftUp, 10, 10, 0, 50));
        Assert.False(after.HasValue);
    }
}
