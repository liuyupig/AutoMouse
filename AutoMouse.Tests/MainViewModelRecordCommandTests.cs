using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

public class MainViewModelRecordCommandTests
{
    private static MainViewModel NewVm() => new();

    [Fact]
    public void TogglePause_Recording_To_Paused_And_Back()
    {
        var vm = NewVm();
        vm.State = AppState.Recording;

        Assert.True(vm.TogglePauseCommand.CanExecute(null));
        vm.TogglePauseCommand.Execute(null);
        Assert.Equal(AppState.Paused, vm.State);

        vm.TogglePauseCommand.Execute(null);
        Assert.Equal(AppState.Recording, vm.State);
    }

    [Fact]
    public void TogglePause_Cannot_Execute_When_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Idle;
        Assert.False(vm.TogglePauseCommand.CanExecute(null));
    }

    [Fact]
    public void Stop_From_Paused_Goes_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Recording; // 走合法路径到达 Paused（Idle→Recording→Paused）
        vm.State = AppState.Paused;

        Assert.True(vm.StopRecordCommand.CanExecute(null));
        vm.StopRecordCommand.Execute(null);
        Assert.Equal(AppState.Idle, vm.State);
    }

    [Fact]
    public void Stop_Cannot_Execute_When_Idle()
    {
        var vm = NewVm();
        vm.State = AppState.Idle;
        Assert.False(vm.StopRecordCommand.CanExecute(null));
    }

    [Fact]
    public void EmergencyStop_From_Paused_Stops_Recording()
    {
        var vm = NewVm();
        vm.State = AppState.Recording; // 走合法路径到达 Paused（Idle→Recording→Paused）
        vm.State = AppState.Paused;

        vm.EmergencyStopCommand.Execute(null);

        Assert.Equal(AppState.Idle, vm.State);
    }
}
