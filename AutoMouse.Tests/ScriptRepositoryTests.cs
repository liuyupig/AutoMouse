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

    [Fact]
    public void RoundTrip_Preserves_Rectangle_Fields()
    {
        var script = new MacroScript();
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0,
                                        width: 30, height: 40));
        script.Steps.Add(new ActionStep(ActionType.Drag, 1, 2, MouseButton.Left, null, 80, 90, 0,
                                        width: 10, height: 10, dragEndWidth: 20, dragEndHeight: 25));

        var rt = ScriptRepository.FromJson(ScriptRepository.ToJson(script));

        Assert.Equal(30, rt.Steps[0].Width);
        Assert.Equal(40, rt.Steps[0].Height);
        Assert.Equal(20, rt.Steps[1].DragEndWidth);
        Assert.Equal(25, rt.Steps[1].DragEndHeight);
    }

    [Fact]
    public void Legacy_Json_Without_Rect_Fields_Loads_As_Null_Point_Targets()
    {
        // Hand-written legacy script (no Width/Height) — must load without throwing, fields null.
        // Enums serialize numerically (ActionType.LeftClick=1, MouseButton.Left=0), matching real
        // legacy files produced by this codebase.
        const string legacy = @"{
          ""Name"": ""old"",
          ""LoopCount"": 1,
          ""SpeedMultiplier"": 1.0,
          ""Steps"": [
            { ""Type"": 1, ""X"": 5, ""Y"": 6, ""Button"": 0, ""DelayBeforeMs"": 0 }
          ]
        }";
        var script = ScriptRepository.FromJson(legacy);
        var s = Assert.Single(script.Steps);
        Assert.Null(s.Width);
        Assert.Null(s.Height);
        Assert.Equal(5, s.X);
    }

    [Fact]
    public void Json_Omits_Null_Rect_Fields()
    {
        var script = new MacroScript();
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 10));
        string json = ScriptRepository.ToJson(script);
        Assert.DoesNotContain("Width", json);
        Assert.DoesNotContain("DragEndWidth", json);
    }

    [Fact]
    public void RoundTrip_Preserves_DelayMaxMs_And_MoveMode()
    {
        var script = new MacroScript();
        script.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 100,
                                        delayMaxMs: 300, moveMode: MoveMode.Straight));
        var rt = ScriptRepository.FromJson(ScriptRepository.ToJson(script));
        Assert.Equal(300, rt.Steps[0].DelayMaxMs);
        Assert.Equal(MoveMode.Straight, rt.Steps[0].MoveMode);
    }

    [Fact]
    public void Legacy_Json_Without_DelayMaxMs_Or_MoveMode_Loads_As_Null()
    {
        // Hand-written legacy script (no DelayMaxMs/MoveMode) — must load null for both.
        const string legacy = @"{
          ""Name"": ""old"",
          ""LoopCount"": 1,
          ""SpeedMultiplier"": 1.0,
          ""Steps"": [
            { ""Type"": 1, ""X"": 10, ""Y"": 20, ""Button"": 0, ""DelayBeforeMs"": 100 }
          ]
        }";
        var script = ScriptRepository.FromJson(legacy);
        var s = Assert.Single(script.Steps);
        Assert.Null(s.DelayMaxMs);
        Assert.Null(s.MoveMode);
    }
}
