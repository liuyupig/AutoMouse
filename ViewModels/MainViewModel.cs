using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using AutoMouse.Core;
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

    public ObservableCollection<ActionStep> Steps { get; } = new();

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
        Steps.CollectionChanged += (_, _) => RefreshCommands();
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
        Steps.Clear();
        foreach (var s in steps) Steps.Add(s);
        Status = State == AppState.Recording
            ? $"录制中 · 已捕获 {Steps.Count} 步"
            : $"已录制 {Steps.Count} 步";
    }

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Recording) StopRecord();
        else StartRecord();
    }
    private bool CanRecord() => State != AppState.Playing;

    private void StartRecord()
    {
        if (State != AppState.Idle) return;
        try
        {
            Steps.Clear();
            _recorder.Start();
            State = AppState.Recording;
            Status = "录制中…（移动/点击/滚动都会被记录，再按 F9 停止）";
        }
        catch (Win32Exception ex)
        {
            Status = $"录制启动失败：{ex.Message}";
        }
    }

    private void StopRecord()
    {
        _recorder.Stop();
        State = AppState.Idle;
        Status = $"已录制 {Steps.Count} 步";
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State != AppState.Idle || Steps.Count == 0) return;
        State = AppState.Playing;
        _playCts = new CancellationTokenSource();

        var script = new MacroScript
        {
            Steps = Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };

        try
        {
            var progress = new Progress<PlaybackProgress>(p =>
            {
                CurrentStepIndex = p.StepIndex;
                Status = $"播放中 · 第 {p.StepIndex + 1}/{p.TotalSteps} 步（循环 {p.LoopIndex + 1}）";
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
    private bool CanPlay() => State == AppState.Idle && Steps.Count > 0;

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
        Steps.Clear();
        Status = "已清空";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void AddWait()
    {
        Steps.Add(new ActionStep(ActionType.Wait, 0, 0, null, null, null, null, 500));
        Status = $"已添加等待步骤（共 {Steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void DeleteSelected()
    {
        if (SelectedStep is null) return;
        Steps.Remove(SelectedStep);
        Status = $"已删除（剩余 {Steps.Count} 步）";
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveUp()
    {
        if (SelectedStep is null) return;
        int i = Steps.IndexOf(SelectedStep);
        if (i <= 0) return;
        (Steps[i - 1], Steps[i]) = (Steps[i], Steps[i - 1]);
        SelectedStep = Steps[i - 1];
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void MoveDown()
    {
        if (SelectedStep is null) return;
        int i = Steps.IndexOf(SelectedStep);
        if (i < 0 || i >= Steps.Count - 1) return;
        (Steps[i + 1], Steps[i]) = (Steps[i], Steps[i + 1]);
        SelectedStep = Steps[i + 1];
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Save()
    {
        var dlg = new SaveFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json", FileName = "macro.json" };
        if (dlg.ShowDialog() != true) return;
        var script = new MacroScript
        {
            Name = Path.GetFileNameWithoutExtension(dlg.FileName),
            Steps = Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };
        ScriptRepository.Save(script, dlg.FileName);
        Status = $"已保存到 {dlg.FileName}";
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void Load()
    {
        var dlg = new OpenFileDialog { Filter = "AutoMouse 脚本 (*.json)|*.json" };
        if (dlg.ShowDialog() != true) return;
        var script = ScriptRepository.Load(dlg.FileName);
        Steps.Clear();
        foreach (var s in script.Steps) Steps.Add(s);
        LoopCount = script.LoopCount;
        SpeedMultiplier = script.SpeedMultiplier;
        Status = $"已加载 {Steps.Count} 步";
    }

    private bool IsIdle() => State == AppState.Idle;
    private bool HasSelection() => State == AppState.Idle && SelectedStep is not null;

    // Refresh command availability when state/selection changes.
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
    }

    public void Dispose()
    {
        _playCts?.Cancel();
        _recorder.Dispose();
        _hotkeys.Dispose();
    }
}
