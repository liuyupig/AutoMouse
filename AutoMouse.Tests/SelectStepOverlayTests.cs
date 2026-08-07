using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

public class SelectStepOverlayTests
{
    // Guards owner-lookup + selection state. Does NOT assert overlay suppression:
    // ShowOverlayFor swallows the OverlayWindow ctor exception, so popping the
    // overlay is not black-box observable here.
    [Fact]
    public void SelectStep_Locates_Owner_And_Sets_Selection()
    {
        // Regression guard: previously SelectStep called ShowOverlay() -> new OverlayWindow(),
        // which throws off a UI thread. Selecting a node must NOT auto-open the overlay.
        var vm = new MainViewModel();
        var op = new Operation { Name = "op" };
        var step = new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 0);
        op.Steps.Add(step);
        vm.Operations.Add(op);

        vm.SelectStepCommand.Execute(step);

        Assert.Same(op, vm.SelectedOperation);
        Assert.Same(step, vm.SelectedStep);
    }
}
