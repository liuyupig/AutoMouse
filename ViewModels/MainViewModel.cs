using System.Collections.ObjectModel;
using System.Threading;
using AutoMouse.Core;
using AutoMouse.Localization;
using AutoMouse.Overlay;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AutoMouse.ViewModels;

/// <summary>主 ViewModel（核心）：持有 recorder/player/hotkeys/overlays 与共享状态，集中式 AppState 状态机。
/// 录制/播放/持久化/热键/overlay 的命令分别拆到同名 partial 文件，overlay 细节由 <see cref="OverlayManager"/> 承担。</summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly InputRecorder _recorder = new();
    private readonly MacroPlayer _player = new();
    private readonly HotkeyService _hotkeys = new();
    private CancellationTokenSource? _playCts;
    private readonly OverlayManager _overlays = new();
    private readonly Random _pathRng = new();

    /// <summary>All operations (macros) currently loaded in the manager.</summary>
    public ObservableCollection<Operation> Operations { get; } = new();

    /// <summary>The operation being edited on the Record page / played on the Play page.</summary>
    [ObservableProperty] private Operation? _selectedOperation;
    /// <summary>The operation currently/last recorded — shown on the Record page, isolated from the Play page's Operations.</summary>
    [ObservableProperty] private Operation? _recordingOperation;

    [ObservableProperty] private AppState _state = AppState.Idle;
    [ObservableProperty] private int _loopCount = 1;
    [ObservableProperty] private double _speedMultiplier = 1.0;
    [ObservableProperty] private ActionStep? _selectedStep;
    [ObservableProperty] private int _currentStepIndex = -1;
    [ObservableProperty] private string _status = Loc.T("status.idle");

    public MainViewModel()
    {
        _recorder.StepsChanged += OnStepsChanged;
        _hotkeys.Triggered += OnHotkey;
        Operations.CollectionChanged += (_, _) => RefreshCommands();
    }

    partial void OnSelectedOperationChanged(Operation? value)
    {
        SelectedStep = null;
        RefreshCommands();
    }
    partial void OnRecordingOperationChanged(Operation? value) => RefreshCommands();

    /// <summary>合法的 AppState 转移（有向边）。自转移（X→X）一律允许。非法转移在赋值前抛
    /// InvalidOperationException——所有 State 赋值（命令、热键、测试 fixture）都自动过这张表。</summary>
    private static readonly HashSet<(AppState From, AppState To)> LegalStateTransitions = new()
    {
        (AppState.Idle,      AppState.Recording),
        (AppState.Idle,      AppState.Playing),
        (AppState.Recording, AppState.Paused),
        (AppState.Recording, AppState.Editing),
        (AppState.Recording, AppState.Idle),
        (AppState.Paused,    AppState.Recording),
        (AppState.Paused,    AppState.Editing),
        (AppState.Paused,    AppState.Idle),
        (AppState.Playing,   AppState.Idle),
        (AppState.Editing,   AppState.Idle),
    };

    partial void OnStateChanging(AppState value)
    {
        if (value != _state && !LegalStateTransitions.Contains((_state, value)))
            throw new InvalidOperationException($"非法 AppState 转移：{_state} → {value}");
    }

    partial void OnStateChanged(AppState value) => RefreshCommands();
    partial void OnSelectedStepChanged(ActionStep? value) => RefreshCommands();
    partial void OnLoopCountChanged(int value) => RefreshCommands();
    private void RefreshCommands()
    {
        ToggleRecordCommand.NotifyCanExecuteChanged();
        TogglePauseCommand.NotifyCanExecuteChanged();
        StopRecordCommand.NotifyCanExecuteChanged();
        PlayCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        LoadCommand.NotifyCanExecuteChanged();
        FinishEditCommand.NotifyCanExecuteChanged();
        DeleteOperationCommand.NotifyCanExecuteChanged();
        DeleteRecordStepCommand.NotifyCanExecuteChanged();
        MoveUpRecordCommand.NotifyCanExecuteChanged();
        MoveDownRecordCommand.NotifyCanExecuteChanged();
        ViewTrajectoryCommand.NotifyCanExecuteChanged();
        ShowTrajectoryCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _playCts?.Cancel();
        _recorder.Dispose();
        _hotkeys.Dispose();
        _overlays.Dispose();
    }
}
