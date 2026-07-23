using AutoMouse.Core;
using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class ScriptRepositoryTests
{
    private static MacroScript Sample()
    {
        var script = new MacroScript { Name = "demo", LoopCount = 3, SpeedMultiplier = 2.0 };
        script.Steps.Add(new ActionStep(ActionType.MouseMove, 10, 20, null, null, null, null, 0));
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100));
        script.Steps.Add(new ActionStep(ActionType.Drag, 5, 5, MouseButton.Left, null, 80, 90, 250));
        script.Steps.Add(new ActionStep(ActionType.Scroll, 50, 50, null, 120, null, null, 0));
        return script;
    }

    [Fact]
    public void RoundTrip_Preserves_All_Fields()
    {
        var original = Sample();
        var roundTripped = ScriptRepository.FromJson(ScriptRepository.ToJson(original));

        Assert.Equal(original.Name, roundTripped.Name);
        Assert.Equal(original.LoopCount, roundTripped.LoopCount);
        Assert.Equal(original.SpeedMultiplier, roundTripped.SpeedMultiplier);
        Assert.Equal(original.Steps.Count, roundTripped.Steps.Count);
        Assert.Equal(original.Steps, roundTripped.Steps); // record value equality
    }

    [Fact]
    public void Json_Omits_Null_Optional_Fields()
    {
        var script = new MacroScript();
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 10));
        string json = ScriptRepository.ToJson(script);
        Assert.DoesNotContain("ScrollDelta", json);
        Assert.DoesNotContain("DragEndX", json);
    }
}
