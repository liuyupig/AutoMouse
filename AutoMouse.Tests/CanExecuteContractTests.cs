using AutoMouse.Core;
using AutoMouse.ViewModels;

namespace AutoMouse.Tests;

/// <summary>钉死所有带 CanExecute 的 [RelayCommand] 在每个 AppState 下的可用性。
/// 行=命令，列依次 Idle/Recording/Paused/Playing/Editing。任何漂移（如某命令漏认某状态）
/// 会让对应单元格变红。</summary>
public class CanExecuteContractTests
{
    private static readonly AppState[] States =
    {
        AppState.Idle, AppState.Recording, AppState.Paused, AppState.Playing, AppState.Editing
    };

    private static readonly Dictionary<string, bool[]> Contract = new()
    {
        ["TogglePause"]      = new[] { false, true,  true,  false, false },
        ["StopRecord"]       = new[] { false, true,  true,  false, false },
        ["ToggleRecord"]     = new[] { true,  false, false, false, false },
        ["Play"]             = new[] { true,  false, false, false, true  },
        ["FinishEdit"]       = new[] { false, false, false, false, true  },
        ["Clear"]            = new[] { true,  false, true,  false, true  },
        ["DeleteRecordStep"] = new[] { true,  false, true,  false, true  },
        ["MoveUpRecord"]     = new[] { true,  false, true,  false, true  },
        ["MoveDownRecord"]   = new[] { true,  false, true,  false, true  },
        ["Save"]             = new[] { true,  false, true,  false, true  },
        ["Load"]             = new[] { true,  false, false, false, true  },
        ["DeleteOperation"]  = new[] { true,  false, false, false, true  },
    };

    public static IEnumerable<object[]> Cases()
    {
        foreach (var (cmd, row) in Contract)
            for (int i = 0; i < States.Length; i++)
                yield return new object[] { cmd, States[i], row[i] };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Command_CanExecute_matches_contract(string cmd, AppState state, bool expected)
    {
        var (vm, recStep, _) = NewPopulatedVm();
        ReachState(vm, state);
        Assert.Equal(expected, CanExecute(vm, cmd, recStep));
    }

    // 非状态相关命令：在填充 fixture 下应恒可用，单独钉死。
    [Fact]
    public void ViewTrajectory_and_ShowTrajectory_always_enabled_when_populated()
    {
        var (vm, _, opA) = NewPopulatedVm();
        foreach (var s in States)
        {
            ReachState(vm, s);
            Assert.True(vm.ViewTrajectoryCommand.CanExecute(opA),  $"ViewTrajectory@{s}");
            Assert.True(vm.ShowTrajectoryCommand.CanExecute(null), $"ShowTrajectory@{s}");
        }
    }

    // --- 辅助 ---

    /// <summary>构造"满载"fixture：Operations 有 OpA(2步)且选中；RecordingOperation=OpB(1步)。</summary>
    private static (MainViewModel vm, ActionStep recStep, Operation opA) NewPopulatedVm()
    {
        var vm = new MainViewModel();
        var opA = new Operation { Name = "A" };
        opA.Steps.Add(new ActionStep(ActionType.LeftClick, 10, 20, MouseButton.Left, null, null, null, 0));
        opA.Steps.Add(new ActionStep(ActionType.LeftClick, 30, 40, MouseButton.Left, null, null, null, 0));
        vm.Operations.Add(opA);
        vm.SelectedOperation = opA;

        var opB = new Operation { Name = "rec" };
        var recStep = new ActionStep(ActionType.LeftClick, 1, 2, MouseButton.Left, null, null, null, 0);
        opB.Steps.Add(recStep);
        vm.RecordingOperation = opB;

        return (vm, recStep, opA);
    }

    private static bool CanExecute(MainViewModel vm, string cmd, ActionStep recStep) => cmd switch
    {
        "TogglePause"      => vm.TogglePauseCommand.CanExecute(null),
        "StopRecord"       => vm.StopRecordCommand.CanExecute(null),
        "ToggleRecord"     => vm.ToggleRecordCommand.CanExecute(null),
        "Play"             => vm.PlayCommand.CanExecute(null),
        "FinishEdit"       => vm.FinishEditCommand.CanExecute(null),
        "Clear"            => vm.ClearCommand.CanExecute(null),
        "DeleteRecordStep" => vm.DeleteRecordStepCommand.CanExecute(recStep),
        "MoveUpRecord"     => vm.MoveUpRecordCommand.CanExecute(recStep),
        "MoveDownRecord"   => vm.MoveDownRecordCommand.CanExecute(recStep),
        "Save"             => vm.SaveCommand.CanExecute(null),
        "Load"             => vm.LoadCommand.CanExecute(null),
        "DeleteOperation"  => vm.DeleteOperationCommand.CanExecute(null),
        _ => throw new ArgumentOutOfRangeException(nameof(cmd), cmd),
    };

    // 走合法路径置态（复用 Task 1 的护栏语义）。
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
