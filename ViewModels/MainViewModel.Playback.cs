using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMouse.Core;
using CommunityToolkit.Mvvm.Input;

namespace AutoMouse.ViewModels;

/// <summary>播放/编辑：播放宏、紧急停止、完成编辑、选中节点、显示轨迹、播放页节点排序/删除。</summary>
public partial class MainViewModel
{
    /// <summary>Select a step from the flat play list, set its owning Operation, and pop the overlay
    /// showing that operation's anchors with the selected step highlighted. Play-page only: the Record
    /// page's DataGrid binds SelectedItem directly and never invokes this command.</summary>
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
        // 轨迹视图改为显式触发（ShowTrajectoryCommand / 📍），不再在选中节点时自动弹全屏 overlay。
    }

    [RelayCommand(CanExecute = nameof(CanPlay))]
    private async Task PlayAsync()
    {
        if (State != AppState.Idle && State != AppState.Editing) return;
        _overlays.Hide();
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
        _overlays.Hide();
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

    /// <summary>点击 🎬 操作卡片：选中该操作并弹出 overlay，用 HumanMousePath 预览播放路径。</summary>
    [RelayCommand(CanExecute = nameof(CanViewTrajectory))]
    private void ViewTrajectory(Operation? op)
    {
        if (op is null) return;
        SelectedOperation = op;
        // 轨迹预览改为显式触发（ShowTrajectoryCommand / 📍）；此处仅选中操作，避免全屏 overlay 遮挡主窗口。
    }
    private bool CanViewTrajectory(Operation? op) => op is not null && op.Steps.Count > 0;

    /// <summary>Explicitly open the overlay for the currently selected operation/step (Play-page property panel).</summary>
    [RelayCommand(CanExecute = nameof(CanShowTrajectory))]
    private void ShowTrajectory()
    {
        var op = SelectedOperation;
        if (op is null) return;
        if (_overlays.ShowEdit(op.Steps, RefreshEditedStep))
            _overlays.SetTrajectory(SelectedStep, PlaybackPath.Generate(op.Steps, _pathRng));
    }
    private bool CanShowTrajectory() => SelectedOperation is not null && SelectedOperation.Steps.Count > 0;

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
        _overlays.Redraw();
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
        _overlays.Redraw();
    }

    [RelayCommand]
    private void DeleteStep(ActionStep? step)
    {
        var steps = SelectedOperation?.Steps;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = $"已删除节点（剩余 {steps.Count} 步）";
        _overlays.Redraw();
    }
}
