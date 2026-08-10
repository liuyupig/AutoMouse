using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

/// <summary>步骤 3（解耦 overlay）后：SelectStep 与 ViewTrajectory 只设选中态，
/// 不再自动弹全屏 overlay。轨迹预览改为显式的 ShowTrajectoryCommand（📍）。</summary>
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
    public void ViewTrajectory_Selects_Operation_Without_Popping_Overlay()
    {
        var vm = new MainViewModel();
        var op = new Operation { Name = "op" };
        op.Steps.Add(new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0));
        vm.Operations.Add(op);

        // ViewTrajectoryCommand 绑定在 🎬 操作卡片点击上；步骤 3 后它仅选中，不弹 overlay。
        vm.ViewTrajectoryCommand.Execute(op);

        Assert.Same(op, vm.SelectedOperation);
    }
}
