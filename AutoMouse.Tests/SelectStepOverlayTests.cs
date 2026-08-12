using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

/// <summary>播放页选中即预览：点节点行（SelectStep）或 🎬 操作卡片（ViewTrajectory）都弹全屏
/// overlay 显示该操作真实路径——SelectStep 额外高亮所点节点，ViewTrajectory 只看整条路径。
/// 单节点高亮预览也可由 ShowTrajectoryCommand（📍）显式重开（overlay 被 Esc 关闭后）。
/// 注：全屏 overlay 需 STA/UI 线程，xUnit 无法触达，此处仅验证选中态 + 命令在非 STA 下不抛
///（OverlayManager 安全吞掉窗口创建失败）。</summary>
public class SelectStepOverlayTests
{
    [Fact]
    public void SelectStep_Locates_Owner_And_Sets_Selection()
    {
        var vm = new MainViewModel();
        var op = new Operation { Name = "op" };
        var step = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 0);
        op.Steps.Add(step);
        vm.Operations.Add(op);

        vm.SelectStepCommand.Execute(step);

        Assert.Same(op, vm.SelectedOperation);
        Assert.Same(step, vm.SelectedStep);
    }

    [Fact]
    public void ViewTrajectory_Selects_Operation_And_Attempts_Path_Preview()
    {
        var vm = new MainViewModel();
        var op = new Operation { Name = "op" };
        op.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0));
        vm.Operations.Add(op);

        // ViewTrajectoryCommand 绑定在 🎬 操作卡片点击上：选中操作并尝试弹全屏轨迹 overlay。
        // 非 STA 测试环境下 overlay 创建被 OverlayManager 安全吞掉，故仅断言选中态。
        vm.ViewTrajectoryCommand.Execute(op);

        Assert.Same(op, vm.SelectedOperation);
    }
}
