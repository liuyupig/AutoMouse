using System;
using System.IO;
using AutoMouse.Core;
using AutoMouse.Persistence;
using AutoMouse.ViewModels;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>overlay 拖拽改锚点 / 播放页排序删除 后"松手即自动写回文件"的契约。
/// 直接测 AutoSaveEditedOperation（overlay 的 RefreshEditedStep 与播放页 ↑/↓/✕ 命令共用此核心），
/// 依赖 AutoMouse.csproj 的 InternalsVisibleTo("AutoMouse.Tests")。</summary>
public class AutoSaveTests
{
    private static string TempPath() => Path.Combine(Path.GetTempPath(), $"am-{Guid.NewGuid():N}.json");

    /// <summary>报告的 bug：overlay 拖角手柄改锚点大小后，新尺寸必须写回该操作的文件。</summary>
    [Fact]
    public void Resize_Writes_New_AnchorSize_To_File()
    {
        var path = TempPath();
        try
        {
            // 原始存档：1 步 10x10
            var orig = new MacroScript { Name = "op", LoopCount = 5, SpeedMultiplier = 2.0 };
            orig.Steps.Add(new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0, width: 10, height: 10));
            ScriptRepository.Save(orig, path);

            var vm = new MainViewModel();
            var step = new ActionStep(ActionType.LeftClick, 100, 200, MouseButton.Left, null, null, null, 0, width: 10, height: 10);
            var op = new Operation { Name = "op", FilePath = path };
            op.Steps.Add(step);
            vm.Operations.Add(op);
            vm.SelectedOperation = op;

            // 模拟 overlay 拖角手柄改大小（OverlayWindow.OnMouseMove 直接改 step.Width/Height），然后松手落盘。
            step.Width = 99; step.Height = 88;
            vm.AutoSaveEditedOperation(op);

            var rt = ScriptRepository.Load(path);
            var s = Assert.Single(rt.Steps);
            Assert.Equal(99, s.Width);
            Assert.Equal(88, s.Height);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    /// <summary>编辑锚点不该顺手覆盖循环数/倍速——它们是全局设置，可能反映的是别的操作。
    /// read-modify-write：保留原文件里的值。</summary>
    [Fact]
    public void AutoSave_Preserves_LoopCount_And_Speed_From_File()
    {
        var path = TempPath();
        try
        {
            ScriptRepository.Save(new MacroScript { Name = "op", LoopCount = 7, SpeedMultiplier = 4.0 }, path);
            var vm = new MainViewModel { LoopCount = 1, SpeedMultiplier = 1.0 }; // 全局默认，与文件里的值不同
            var op = new Operation { Name = "op", FilePath = path };
            op.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0));
            vm.SelectedOperation = op;

            vm.AutoSaveEditedOperation(op);

            var rt = ScriptRepository.Load(path);
            Assert.Equal(7, rt.LoopCount);        // 保留文件原值，未被全局 1 覆盖
            Assert.Equal(4.0, rt.SpeedMultiplier); // 保留文件原值，未被全局 1.0 覆盖
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    /// <summary>播放页 ✕ 删节点（同一根因的另一条编辑路径）也必须自动落盘。</summary>
    [Fact]
    public void DeleteStep_On_Saved_Operation_Persists_To_File()
    {
        var path = TempPath();
        try
        {
            var orig = new MacroScript { Name = "op", LoopCount = 3 };
            orig.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 10, MouseButton.Left, null, null, null, 0));
            orig.Steps.Add(new ActionStep(ActionType.LeftClick, 20, 20, MouseButton.Left, null, null, null, 0));
            ScriptRepository.Save(orig, path);

            var vm = new MainViewModel();
            var s0 = new ActionStep(ActionType.LeftClick, 10, 10, MouseButton.Left, null, null, null, 0);
            var s1 = new ActionStep(ActionType.LeftClick, 20, 20, MouseButton.Left, null, null, null, 0);
            var op = new Operation { Name = "op", FilePath = path };
            op.Steps.Add(s0); op.Steps.Add(s1);
            vm.Operations.Add(op);
            vm.SelectedOperation = op;

            vm.DeleteStepCommand.Execute(s0); // 播放页 ✕ → 应自动落盘

            Assert.Single(op.Steps);          // 内存里删了
            var rt = ScriptRepository.Load(path);
            Assert.Single(rt.Steps);          // 文件里也删了
            Assert.Equal(20, rt.Steps[0].X);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }

    /// <summary>从没存过的操作没有 FilePath —— 不写文件、不抛。</summary>
    [Fact]
    public void AutoSave_Skips_Quietly_When_No_FilePath()
    {
        var vm = new MainViewModel();
        var op = new Operation { Name = "unsaved" }; // FilePath = null
        op.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0));
        vm.SelectedOperation = op;

        vm.AutoSaveEditedOperation(op); // no-op：不该抛异常
    }

    /// <summary>OwnerOf 按引用定位 step 所属操作——两个操作可能含值相等的 step，只有引用匹配才算。
    /// 属性面板 LostFocus 自动保存靠它把改动落到正确的文件。</summary>
    [Fact]
    public void OwnerOf_Locates_Owning_Operation_By_Reference()
    {
        var vm = new MainViewModel();
        var opA = new Operation { Name = "A" };
        var sA = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
        opA.Steps.Add(sA);
        vm.Operations.Add(opA);
        var opB = new Operation { Name = "B" };
        opB.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0)); // 与 sA 值相等
        vm.Operations.Add(opB);

        Assert.Same(opA, vm.OwnerOf(sA));      // 引用匹配，即使 opB 有值相等的 step
        Assert.Null(vm.OwnerOf(new ActionStep(ActionType.LeftClick, 9, 9, MouseButton.Left, null, null, null, 0))); // 不在任何操作中
    }
}
