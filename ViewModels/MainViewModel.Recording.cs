using System.Collections.Generic;
using System.ComponentModel;
using AutoMouse.Core;
using CommunityToolkit.Mvvm.Input;

namespace AutoMouse.ViewModels;

/// <summary>录制：开始/暂停/停止录制、清空、删除节点、录制页节点排序，以及录制回调刷新。</summary>
public partial class MainViewModel
{
    private void OnStepsUpdated(IReadOnlyList<ActionStep> steps)
    {
        var list = RecordingOperation?.Steps;
        if (list is null) return;
        _overlays.SuspendRedraw(); // batch: avoid per-Add Redraw storms while rebuilding the list
        list.Clear();
        foreach (var s in steps) list.Add(s);
        _overlays.ResumeRedraw();
        Status = State switch
        {
            AppState.Recording => $"录制中 · 已捕获 {list.Count} 步",
            AppState.Paused => $"已暂停录制 · 已捕获 {list.Count} 步（再按继续 / F9）",
            _ => $"已录制 {list.Count} 步",
        };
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
        if (_overlays.ShowEdit(SelectedOperation?.Steps, RefreshEditedStep))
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

    [RelayCommand(CanExecute = nameof(CanClearRecord))]
    private void Clear()
    {
        if (State == AppState.Editing) { _overlays.Hide(); State = AppState.Idle; }
        RecordingOperation = null; // discard current recording; saved ops in Operations keep their steps
        Status = "已清空当前录制";
    }
    private bool CanClearRecord() => (State == AppState.Idle || State == AppState.Editing) && RecordingOperation is not null;

    [RelayCommand(CanExecute = nameof(CanDeleteRecordStep))]
    private void DeleteRecordStep(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        step ??= SelectedStep;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = $"已删除节点（剩余 {steps.Count} 步）";
        _overlays.Redraw();
    }
    private bool CanDeleteRecordStep(ActionStep? step)
    {
        step ??= SelectedStep;
        return RecordingOperation is not null && step is not null && (State == AppState.Idle || State == AppState.Editing);
    }

    [RelayCommand]
    private void MoveUpRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i <= 0) return;
        (steps[i - 1], steps[i]) = (steps[i], steps[i - 1]);
        _overlays.Redraw();
    }

    [RelayCommand]
    private void MoveDownRecord(ActionStep? step)
    {
        var steps = RecordingOperation?.Steps;
        if (step is null || steps is null) return;
        int i = steps.IndexOf(step);
        if (i < 0 || i >= steps.Count - 1) return;
        (steps[i + 1], steps[i]) = (steps[i], steps[i + 1]);
        _overlays.Redraw();
    }
}
