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
            case HotkeyAction.RecordToggle:
                if (State == AppState.Idle) ToggleRecordCommand.Execute(null);
                else TogglePauseCommand.Execute(null);
                break;
            case HotkeyAction.Play:
                if (State == AppState.Playing) EmergencyStopCommand.Execute(null);
                else PlayCommand.Execute(null);
                break;
            case HotkeyAction.EmergencyStop: EmergencyStopCommand.Execute(null); break;
        }
    }

    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        var list = RecordingOperation?.Steps;
        if (list is null) return;
        _overlay?.SuspendRedraw(); // batch: avoid per-Add Redraw storms while rebuilding the list
        list.Clear();
        foreach (var s in steps) list.Add(s);
        _overlay?.ResumeRedraw();
        Status = State switch
        {
            AppState.Recording => $"录制中 · 已捕获 {list.Count} 步",
            AppState.Paused => $"已暂停录制 · 已捕获 {list.Count} 步（再按继续 / F9）",
            _ => $"已录制 {list.Count} 步",
        };
    }

    partial void OnSelectedOperationChanged(Operation? value)
    {
        SelectedStep = null;
        RefreshCommands();
    }
    partial void OnRecordingOperationChanged(Operation? value) => RefreshCommands();

    /// <summary>Select a step from the flat play list and set its owning Operation. Does NOT pop the
    /// overlay — trajectory view is opt-in via ShowTrajectoryCommand (avoids full-screen occlusion).</summary>
    [RelayCommand]
    private void SelectStep(ActionStep? step)
    {
        if (step is null) return;
        Operation? owner = null;
        foreach (var op in Operations)
        {
            bool found = false;
            for (int i = 0; i < op.Steps.Count; i++)
                if (ReferenceEquals(op.Steps[i], step)) { found = true; break; }
            if (found) { owner = op; break; }
        }
        if (owner is null) return;
        SelectedOperation = owner;
        SelectedStep = step;
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void TogglePause()
    {
        if (State == AppState.Recording)
        {
            _recorder.Pause();
            State = AppState.Paused;
            Status = "已暂停录制（再按继续 / F9）";
        }
        else if (State == AppState.Paused)
        {
            _recorder.Resume();
            State = AppState.Recording;
            Status = "录制中…（再按暂停 / F9）";
        }
    }
    private bool CanPause() => State == AppState.Recording || State == AppState.Paused;

    [RelayCommand(CanExecute = nameof(CanStopRecord))]
    private void StopRecord()
    {
        if (State == AppState.Paused) _recorder.Resume(); // ensure final snapshot flushes
        StopRecordCore();
    }
    private bool CanStopRecord() => State == AppState.Recording || State == AppState.Paused;

    [RelayCommand(CanExecute = nameof(CanRecord))]
    private void ToggleRecord()
    {
        if (State == AppState.Idle) StartRecord();
    }
    private bool CanRecord() => State == AppState.Idle;

    private void StartRecord()
    {
        if (State != AppState.Idle) return;
        try
        {
            var op = new Operation { Name = "录制 " + DateTime.Now.ToString("MM-dd HH:mm") };
            RecordingOperation = op;        // Record page shows only this; added to Operations on Stop
            SelectedOperation = op;          // so ShowOverlay binds the right collection during recording
            _recorder.Start();
            State = AppState.Recording;     // set before ShowRecordingOverlay: empty-steps overlay must show during recording
            ShowRecordingOverlay();          // show anchors + connectors (no handles) as you record
            Status = "录制中…（再按 F9 停止）";
        }
        catch (Win32Exception ex)
        {
            Status = $"录制启动失败：{ex.Message}";
        }
    }

    private void StopRecordCore()
    {
        _recorder.Stop();
        var op = RecordingOperation;
        var steps = op?.Steps;
        if (steps is null || steps.Count == 0)
        {
            State = AppState.Idle;
            Status = "未捕获任何点击/滚动";
            return;
        }
        if (op is not null && !Operations.Contains(op)) Operations.Add(op); // publish to the Play page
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
        if (_overlay is not null) _overlay.DrawHandles = true; // editing/playback: draw handles
        return ShowOverlayFor(SelectedOperation);
    }

    private bool ShowOverlayFor(Operation? op)
    {
        var steps = op?.Steps;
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

    /// <summary>Show the recording overlay (anchors + connectors) for the Record page. During
    /// recording the overlay stays visible even before the first click (anchors appear live);
    /// otherwise, when there's no current recording, hide any overlay left over from the Play page.</summary>
    public void ShowRecordingOverlay()
    {
        bool empty = RecordingOperation is null || RecordingOperation.Steps.Count == 0;
        if (empty && State != AppState.Recording)
        {
            HideOverlay();
            return;
        }
        if (_overlay is not null)
        {
            _overlay.DrawHandles = false;   // recording: skip handles for faster redraw
            _overlay.HighlightStep = null;  // drop any Play-page selection ring
        }
        _overlay?.SetTrajectory(Array.Empty<IntPoint>()); // clear any Play-page trajectory
        ShowOverlayFor(RecordingOperation);
    }

    private void HideOverlay()
    {
        if (_overlay is { IsVisible: true }) _overlay.Hide();
    }

    /// <summary>Force the overlay to redraw (e.g. after reordering steps, so connector lines update).</summary>
    private void RefreshOverlay()
    {
        if (_overlay is { IsVisible: true })
            _overlay.HighlightStep = _overlay.HighlightStep; // setter always calls Redraw
    }

    /// <summary>Hide the trajectory overlay when the user presses Esc on the main window.</summary>
    public void HideTrajectoryOverlay() => HideOverlay();

    /// <summary>True when the overlay window itself is active (e.g. user clicked an anchor to drag it). Used to keep it open across focus changes.</summary>
    public bool IsOverlayActive() => _overlay is { IsActive: true };

    // Nudge the DataGrid: ActionStep isn't INPC, so re-assign the edited step at index to force a row refresh.
    private void RefreshEditedStep(int index)
    {
        var steps = SelectedOperation?.Steps;
        if (steps is not null && index >= 0 && index < steps.Count) steps[index] = steps[index];
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State != AppState.Idle && State != AppState.Editing) return;
        HideOverlay();
        if (State == AppState.Editing) State = AppState.Idle;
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
        if (State == AppState.Recording || State == AppState.Paused) StopRecordCore();
        Status = "已紧急停止";
    }

    [RelayCommand(CanExecute = nameof(CanClearRecord))]
    private void Clear()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        RecordingOperation = null; // discard current recording; saved ops in Operations keep their steps
        Status = "已清空当前录制";
    }

    [RelayCommand(CanExecute = nameof(CanDeleteRecordStep))]
    private void DeleteRecordStep(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        step ??= SelectedStep;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = $"已删除节点（剩余 {steps.Count} 步）";
        RefreshOverlay();
    }

    // Play-page per-node row buttons — mirror the Record page's ↑/↓/✕, operating directly on the
    // passed step inside the selected operation (no reliance on a separate selection gesture).
    [RelayCommand]
    private void MoveUpStep(ActionStep? step)
    {
        var steps = SelectedOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i <= 0) return;
        (steps[i - 1], steps[i]) = (steps[i], steps[i - 1]);
        SelectedStep = steps[i - 1];
        RefreshOverlay();
    }

    [RelayCommand]
    private void MoveDownStep(ActionStep? step)
    {
        var steps = SelectedOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i < 0 || i >= steps.Count - 1) return;
        (steps[i + 1], steps[i]) = (steps[i], steps[i + 1]);
        SelectedStep = steps[i + 1];
        RefreshOverlay();
    }

    [RelayCommand]
    private void DeleteStep(ActionStep? step)
    {
        var steps = SelectedOperation?.Steps;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = $"已删除节点（剩余 {steps.Count} 步）";
        RefreshOverlay();
    }

    [RelayCommand]
    private void MoveUpRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i <= 0) return;
        (steps[i - 1], steps[i]) = (steps[i], steps[i - 1]);
        RefreshOverlay();
    }

    [RelayCommand]
    private void MoveDownRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i < 0 || i >= steps.Count - 1) return;
        (steps[i + 1], steps[i]) = (steps[i], steps[i + 1]);
        RefreshOverlay();
    }

    [RelayCommand(CanExecute = nameof(CanSaveRecord))]
    private void Save()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        var op = RecordingOperation;
        if (op is null) return;
        var settings = AppSettingsStore.Load();
        var dlg = new SaveFileDialog
        {
            Filter = "AutoMouse 脚本 (*.json)|*.json",
            FileName = op.FilePath is not null ? Path.GetFileName(op.FilePath) : DefaultSaveFileName(op.Steps),
            InitialDirectory = Directory.Exists(settings.DefaultSaveFolder) ? settings.DefaultSaveFolder : "",
        };
        if (dlg.ShowDialog() != true) return;
        op.Name = Path.GetFileNameWithoutExtension(dlg.FileName);
        op.FilePath = dlg.FileName;
        var script = new MacroScript
        {
            Name = op.Name,
            Steps = op.Steps.ToList(),
            LoopCount = LoopCount,
            SpeedMultiplier = SpeedMultiplier,
        };
        ScriptRepository.Save(script, dlg.FileName);
        RecentScriptsStore.AddPath(dlg.FileName);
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

    [RelayCommand(CanExecute = nameof(CanDeleteOperation))]
    private void DeleteOperation()
    {
        HideOverlay(); // hide full-screen trajectory so the confirm box is visible and no stale path remains
        var op = SelectedOperation;
        if (op is null) return;
        var result = MessageBox.Show($"确定删除操作「{op.Name}」？", "确认删除",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;
        if (op.FilePath is not null) RecentScriptsStore.RemovePath(op.FilePath);
        int index = Operations.IndexOf(op);
        Operations.Remove(op);
        SelectedOperation = Operations.Count == 0
            ? null
            : index < Operations.Count ? Operations[index] : Operations[^1];
        Status = $"已删除操作「{op.Name}」";
    }
    private bool CanDeleteOperation() => State == AppState.Idle && SelectedOperation is not null;

    /// <summary>点击 🎬 操作卡片：选中该操作并弹出 overlay，用 HumanMousePath 预览播放路径。</summary>
    [RelayCommand(CanExecute = nameof(CanViewTrajectory))]
    private void ViewTrajectory(Operation? op)
    {
        if (op is null) return;
        SelectedOperation = op;
        if (ShowOverlay() && _overlay is not null)
            _overlay.SetTrajectory(PlaybackPath.Generate(op.Steps, _pathRng));
    }
    private bool CanViewTrajectory(Operation? op) => op is not null && op.Steps.Count > 0;

    /// <summary>Explicitly open the overlay for the currently selected operation/step (Play-page property panel).</summary>
    [RelayCommand(CanExecute = nameof(CanShowTrajectory))]
    private void ShowTrajectory()
    {
        var op = SelectedOperation;
        if (op is null) return;
        if (ShowOverlay() && _overlay is not null)
        {
            _overlay.HighlightStep = SelectedStep;
            _overlay.SetTrajectory(PlaybackPath.Generate(op.Steps, _pathRng));
        }
    }
    private bool CanShowTrajectory() => SelectedOperation is not null && SelectedOperation.Steps.Count > 0;

    /// <summary>On startup, load all recently saved scripts into Operations. Missing files are reported and pruned. Does not auto-select.</summary>
    public void LoadRecent()
    {
        var paths = RecentScriptsStore.LoadPaths();
        var missing = new List<string>();
        foreach (var path in paths)
        {
            if (!File.Exists(path)) { missing.Add(path); continue; }
            try
            {
                var script = ScriptRepository.Load(path);
                var op = new Operation
                {
                    Name = string.IsNullOrWhiteSpace(script.Name) ? Path.GetFileNameWithoutExtension(path) : script.Name,
                    FilePath = path,
                };
                foreach (var s in script.Steps) op.Steps.Add(s);
                Operations.Add(op);
            }
            catch { missing.Add(path); }
        }
        foreach (var m in missing) RecentScriptsStore.RemovePath(m);
        if (missing.Count > 0)
            MessageBox.Show("以下脚本文件缺失，已从历史移除：\n" + string.Join("\n", missing.Select(Path.GetFileName)),
                "部分脚本缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    [RelayCommand]
    private void ChooseSaveFolder()
    {
        var settings = AppSettingsStore.Load();
        using var dlg = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "选择脚本默认保存文件夹",
            SelectedPath = Directory.Exists(settings.DefaultSaveFolder) ? settings.DefaultSaveFolder : "",
        };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        settings.DefaultSaveFolder = dlg.SelectedPath;
        AppSettingsStore.Save(settings);
        Status = $"默认保存位置已设为：{dlg.SelectedPath}";
    }

    private bool CanSaveOrLoad() => State == AppState.Idle || State == AppState.Editing;
    private bool CanClearRecord() => (State == AppState.Idle || State == AppState.Editing) && RecordingOperation is not null;
    private bool CanSaveRecord() => (State == AppState.Idle || State == AppState.Editing) && RecordingOperation is not null;
    private bool CanDeleteRecordStep(ActionStep? step)
    {
        step ??= SelectedStep;
        return RecordingOperation is not null && step is not null && (State == AppState.Idle || State == AppState.Editing);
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
        ViewTrajectoryCommand.NotifyCanExecuteChanged();
        ShowTrajectoryCommand.NotifyCanExecuteChanged();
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
