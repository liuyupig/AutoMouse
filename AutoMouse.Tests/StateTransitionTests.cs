using System;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

/// <summary>钉死 AppState 的合法转移表：合法不抛、自转移允许、非法抛 InvalidOperationException。
/// 护栏挂在 MainViewModel.OnStateChanging（自动生成的 [ObservableProperty] 钩子）。</summary>
public class StateTransitionTests
{
    // 合法转移不得抛异常；到达 from 走合法路径，再执行一次 (from→to)。
    [Theory]
    [InlineData(AppState.Idle,      AppState.Recording)]
    [InlineData(AppState.Idle,      AppState.Playing)]
    [InlineData(AppState.Recording, AppState.Paused)]
    [InlineData(AppState.Recording, AppState.Editing)]
    [InlineData(AppState.Recording, AppState.Idle)]
    [InlineData(AppState.Paused,    AppState.Recording)]
    [InlineData(AppState.Paused,    AppState.Editing)]
    [InlineData(AppState.Paused,    AppState.Idle)]
    [InlineData(AppState.Playing,   AppState.Idle)]
    [InlineData(AppState.Editing,   AppState.Idle)]
    public void Legal_transition_does_not_throw(AppState from, AppState to)
    {
        var vm = new MainViewModel();
        ReachState(vm, from);
        vm.State = to;
        Assert.Equal(to, vm.State);
    }

    [Fact]
    public void Self_transition_is_allowed()
    {
        var vm = new MainViewModel();
        vm.State = AppState.Idle; // Idle→Idle 自转移，不得抛
        Assert.Equal(AppState.Idle, vm.State);
    }

    [Theory]
    [InlineData(AppState.Idle,       AppState.Editing)]   // 不能从空闲直接跳到编辑
    [InlineData(AppState.Idle,       AppState.Paused)]    // 不能凭空进入暂停
    [InlineData(AppState.Editing,    AppState.Playing)]   // 编辑态不能直接播放（Play 先回 Idle）
    [InlineData(AppState.Playing,    AppState.Recording)] // 播放中不能开始录制
    public void Illegal_transition_throws(AppState from, AppState to)
    {
        var vm = new MainViewModel();
        ReachState(vm, from);
        Assert.Throws<InvalidOperationException>(() => vm.State = to);
        Assert.Equal(from, vm.State); // 抛异常后状态不变
    }

    // 走合法路径把 vm 置于目标状态。Idle 从任意态可达（X→Idle 全合法），故先回 Idle 再前进。
    private static void ReachState(MainViewModel vm, AppState target)
    {
        if (vm.State != AppState.Idle) vm.State = AppState.Idle;
        switch (target)
        {
            case AppState.Idle: return;
            case AppState.Recording: vm.State = AppState.Recording; return;
            case AppState.Playing:   vm.State = AppState.Playing; return;
            case AppState.Editing:   vm.State = AppState.Recording; vm.State = AppState.Editing; return;
            case AppState.Paused:    vm.State = AppState.Recording; vm.State = AppState.Paused; return;
        }
    }
}
