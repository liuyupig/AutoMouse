using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using AutoMouse.Core;
using AutoMouse.Overlay;
using AutoMouse.Persistence;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AutoMouse.ViewModels;

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly InputRecorder _recorder = new();
    private readonly MacroPlayer _player = new();
    private readonly HotkeyService _hotkeys = new();
    private CancellationTokenSource? _playCts;
    private OverlayWindow? _overlay;

    /// <summary>All operations (macros) currently loaded in the manager.</summary>
    public ObservableCollection<Operation> Operations { get; } = new();

    /// <summary>The operation being edited on the Record page / played on the Play page.</summary>
    [ObservableProperty] private Operation? _selectedOperation;

    [ObservableProperty] private AppState _state = AppState.Idle;
    [ObservableProperty] private int _loopCount = 1;
    [ObservableProperty] private double _speedMultiplier = 1.0;
    [ObservableProperty] private ActionStep? _selectedStep;
    [ObservableProperty] private int _currentStepIndex = -1;
    [ObservableProperty] private string _status = "空闲 (F9 录制 · F10 播放 · F12 紧急停止)";

    public MainViewModel()
    {
        _recorder.StepsUpdated += OnStepsUpdated;
        _hotkeys.Triggered += OnHotkey;
        Operations.CollectionChanged += (_, _) => RefreshCommands();
    }

    public void AttachHotkeys(IntPtr hwnd)
    {
        _hotkeys.Attach(hwnd);
        _hotkeys.RegisterDefaults();
    }

    private void OnHotkey(HotkeyAction action)
    {
        // WndProc runs on the UI thread already.
        switch (action)
        {
            case HotkeyAction.RecordToggle: ToggleRecordCommand.Execute(null); break;
            case HotkeyAction.Play: PlayCommand.Execute(null); break;
            case HotkeyAction.EmergencyStop: EmergencyStopCommand.Execute(null); break;
        }
    }

    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        var list = SelectedOperation?.Steps;
        if (list is null) return;
        list.Clear();
        foreach (var s in steps) list.Add(s);
        Status = State == AppState.Recording
            ? $"录制中 · 已捕获 {list.Count} 步"
            : $"已录制 {list.Count} 步";
    }

    partial void OnSelectedOperationChanged(Operation? value)
    {
        SelectedStep = null;
        RefreshCommands();
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Recording) StopRecord();
        else StartRecord();
    }
    private bool CanRecord() => State == AppState.Idle;

    private void StartRecord()
    {
        if (State != AppState.Idle) return;
        try
        {
            var op = new Operation { Name = "录制 " + DateTime.Now.ToString("MM-dd HH:mm") };
            Operations.Add(op);
            SelectedOperation = op;
            _recorder.Start();
            State = AppState.Recording;
            Status = "录制中…（只记点击/滚动/拖拽，再按 F9 停止）";
        }
        catch (Win32Exception ex)
        {
            Status = $"录制启动失败：{ex.Message}";
        }
    }

    private void StopRecord()
    {
        _recorder.Stop();
        var steps = SelectedOperation?.Steps;
        if (steps is null || steps.Count == 0)
        {
            State = AppState.Idle;
            Status = "未捕获任何点击/滚动";
            return;
        }
        if (ShowOverlay())
        {
            State = AppState.Editing;
            Status = $"已录制 {steps.Count} 步 · 拖拽矩形调整，完成后点「完成编辑」";
        }
        else
        {
            State = AppState.Idle;
            Status = $"已录制 {steps.Count} 步 · 调整层不可用，可在表格编辑";
        }
    }

    /// <summary>Create/show the overlay editor bound to the selected operation's steps.</summary>
    private bool ShowOverlay()
    {
        var steps = SelectedOperation?.Steps;
        if (steps is null) return false;
        try
        {
            _overlay ??= new OverlayWindow();
            _overlay.Bind(steps, RefreshEditedStep);
            if (!_overlay.IsVisible) _overlay.Show();
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Trace.WriteLine($"AutoMouse: overlay failed: {ex}");
            _overlay = null;
            return false;
        }
    }

    private void HideOverlay()
    {
        if (_overlay is { IsVisible: true }) _overlay.Hide();
    }

    // Nudge the DataGrid: ActionStep isn't INPC, so re-assign the edited step at index to force a row refresh.
    private void RefreshEditedStep(int index)
    {
        var steps = SelectedOperation?.Steps;
        if (steps is not null && index >= 0 && index < steps.Count) steps[index] = steps[index];
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        var steps = SelectedOperation?.Steps;
        if (State != AppState.Idle || steps is null || steps.Count == 0) return;

        var enabledSteps = steps.Where(s => s.IsEnabled).ToList();
        if (enabledSteps.Count == 0)
        {
            Status = "未勾选任何节点，请展开操作勾选要播放的步骤";
            return;
        }

        State = AppState.Playing;
        _playCts = new CancellationTokenSource();

        var script = new MacroScript
        {
            Steps = enabledSteps,
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };

        try
        {
            var progress = new Progress<PlaybackProgress>(p =>
            {
                CurrentStepIndex = p.StepIndex;
                Status = $"播放「{SelectedOperation?.Name}」· 第 {p.StepIndex + 1}/{p.TotalSteps} 步（循环 {p.LoopIndex + 1}）";
            });
            await _player.PlayAsync(script, _playCts.Token, progress);
            Status = "播放完成";
        }
        catch (OperationCanceledException)
        {
            Status = "已停止";
        }
        finally
        {
            State = AppState.Idle;
            CurrentStepIndex = -1;
        }
    }
    private bool CanPlay() => (State == AppState.Idle || State == AppState.Editing)
        && (SelectedOperation?.Steps.Count ?? 0) > 0;

    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void FinishEdit()
    {
        HideOverlay();
        State = AppState.Idle;
        Status = $"已完成编辑（{SelectedOperation?.Steps.Count ?? 0} 步）";
    }
    private bool IsEditing() => State == AppState.Editing;

    [RelayCommand]
    private void EmergencyStop()
    {
        _playCts?.Cancel();
        if (State == AppState.Recording) StopRecord();
        Status = "已紧急停止";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Clear()
    {
        var steps = SelectedOperation?.Steps;
        if (steps is null) return;
        steps.Clear();
        Status = "已清空当前操作";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddWait()
    {
        var steps = SelectedOperation?.Steps;
        if (steps is null) return;
        steps.Add(new ActionStep(ActionType.Wait, 0, 0, null, null, null, null, 500));
        Status = $"已添加等待步骤（共 {steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteSelected()
    {
        var steps = SelectedOperation?.Steps;
        if (SelectedStep is null || steps is null) return;
        steps.Remove(SelectedStep);
        Status = $"已删除（剩余 {steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveUp()
    {
        var steps = SelectedOperation?.Steps;
        if (SelectedStep is null || steps is null) return;
        int i = steps.IndexOf(SelectedStep);
        if (i <= 0) return;
        (steps[i - 1], steps[i]) = (steps[i], steps[i - 1]);
        SelectedStep = steps[i - 1];
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveDown()
    {
        var steps = SelectedOperation?.Steps;
        if (SelectedStep is null || steps is null) return;
        int i = steps.IndexOf(SelectedStep);
        if (i < 0 || i >= steps.Count - 1) return;
        (steps[i + 1], steps[i]) = (steps[i], steps[i + 1]);
        SelectedStep = steps[i + 1];
    }

    [RelayCommand(CanExecute = nameof(CanSaveOrLoad))]
    private void Save()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        var op = SelectedOperation;
        if (op is null) return;
        string defaultName = DefaultSaveFileName(op.Steps);
        var dlg = new SaveFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json", FileName = defaultName };
        if (dlg.ShowDialog() != true) return;
        op.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
        var script = new MacroScript
        {
            Name = op.Name,
            Steps = op.Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };
        ScriptRepository.Save(script, dlg.FileName);
        Status = $"已保存操作「{op.Name}」到 {dlg.FileName}";
    }

    private string DefaultSaveFileName(System.Collections.Generic.IReadOnlyList<ActionStep> steps)
    {
        int actionCount = steps.Count(s => s.Type != ActionType.Wait);
        string stamp = DateTime.Now.ToString("yyyyMMdd-HHmm");
        return $"macro-{actionCount}steps-{stamp}.json";
    }

    [RelayCommand(CanExecute = nameof(CanSaveOrLoad))]
    private void Load()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        var dlg = new OpenFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        var script = ScriptRepository.Load(dlg.FileName);
        var op = new Operation
        {
            Name = string.IsNullOrWhiteSpace(script.Name)
                ? Path.GetFileNameWithoutExtension(dlg.FileName)
                : script.Name
        };
        foreach (var s in script.Steps) op.Steps.Add(s);
        Operations.Add(op);
        SelectedOperation = op;
        LoopCount = script.LoopCount;
        SpeedMultiplier = script.SpeedMultiplier;
        Status = $"已加载操作「{op.Name}」（{op.Steps.Count} 步）";
    }

    private bool IsIdle() => State == AppState.Idle && SelectedOperation is not null;
    private bool HasSelection() => State == AppState.Idle && SelectedOperation is not null && SelectedStep is not null;
    private bool CanSaveOrLoad() => State == AppState.Idle || State == AppState.Editing;

    partial void OnStateChanged(AppState value) => RefreshCommands();
    partial void OnSelectedStepChanged(ActionStep? value) => RefreshCommands();
    partial void OnLoopCountChanged(int value) => RefreshCommands();
    private void RefreshCommands()
    {
        ToggleRecordCommand.NotifyCanExecuteChanged();
        PlayCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        DeleteSelectedCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        SaveCommand.NotifyCanExecuteChanged();
        LoadCommand.NotifyCanExecuteChanged();
        AddWaitCommand.NotifyCanExecuteChanged();
        FinishEditCommand.NotifyCanExecuteChanged();
    }

    public void Dispose()
    {
        _playCts?.Cancel();
        _recorder.Dispose();
        _hotkeys.Dispose();
        if (_overlay is not null)
        {
            _overlay.Close();
            _overlay = null;
        }
    }
}
