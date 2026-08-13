using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AutoMouse.Core;
using AutoMouse.Localization;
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
        var owner = OwnerOf(step);
        if (owner is null) return;
        SelectedOperation = owner;
        SelectedStep = step;
        // 点节点行：弹全屏 overlay 显示该操作真实路径，并高亮所点节点（恢复节点选中即预览的行为）。
        if (_overlays.ShowEdit(owner.Steps, RefreshEditedStep))
            _overlays.SetTrajectory(step, PlaybackPath.Generate(owner.Steps, _pathRng));
    }

    /// <summary>在 Operations 里按引用找到 step 所属的 operation（找不到返回 null）。
    /// SelectStep 和属性面板 LostFocus 自动保存共用：属性面板绑定的是全局 SelectedStep，而
    /// SelectedOperation 可能是另一个操作（用户点了别的卡片），所以落盘必须存 step 真正所属的 op。
    /// 用 ReferenceEquals：两个操作可能含值相等的 step，只有引用匹配才算"它的"。</summary>
    internal Operation? OwnerOf(ActionStep step)
    {
        foreach (var op in Operations)
            for (int i = 0; i < op.Steps.Count; i++)
                if (ReferenceEquals(op.Steps[i], step)) return op;
        return null;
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
            Status = Loc.T("status.noStepsChecked");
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
                Status = Loc.T("status.playing", SelectedOperation?.Name, p.StepIndex + 1, p.TotalSteps, p.LoopIndex + 1);
            });
            await _player.PlayAsync(script, _playCts.Token, progress);
            Status = Loc.T("status.playDone");
        }
        catch (OperationCanceledException)
        {
            Status = Loc.T("status.stopped");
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
        Status = Loc.T("status.editDone", SelectedOperation?.Steps.Count ?? 0);
    }
    private bool IsEditing() => State == AppState.Editing;

    [RelayCommand]
    private void EmergencyStop()
    {
        _playCts?.Cancel();
        if (State == AppState.Recording || State == AppState.Paused) StopRecordCore();
        Status = Loc.T("status.emergencyStopped");
    }

    /// <summary>点击 🎬 操作卡片：选中该操作并弹出全屏 overlay，预览该操作的真实播放路径（Human/Straight
    /// 逐段拼接，不高亮单个节点——整条路径视角）。节点行点击走 SelectStep，仅选中不弹屏（避免每点
    /// 一个节点都全屏遮挡主窗口）；显式单节点高亮预览用 ShowTrajectoryCommand（📍）。</summary>
    [RelayCommand(CanExecute = nameof(CanViewTrajectory))]
    private void ViewTrajectory(Operation? op)
    {
        if (op is null) return;
        SelectedOperation = op;
        if (_overlays.ShowEdit(op.Steps, RefreshEditedStep))
            _overlays.SetTrajectory(null, PlaybackPath.Generate(op.Steps, _pathRng));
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

    /// <summary>播放页 steps 顺序/内容变化后（↑/↓ 排序、删除）：立刻重画连接线 + 真实路径。
    /// HighlightStep 的 setter 恒触发 Redraw（连接线按新顺序），SetTrajectory 重算并更新 _liveTrace
    ///（真实路径按新顺序）——单靠 Redraw 只刷新连接线，旧的真实路径折线会残留。</summary>
    private void RefreshPlayTrajectory()
    {
        var steps = SelectedOperation?.Steps;
        if (steps is null) return;
        _overlays.SetTrajectory(SelectedStep, PlaybackPath.Generate(steps, _pathRng));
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
        RefreshPlayTrajectory();
        AutoSaveEditedOperation(SelectedOperation); // 排序后写回该操作文件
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
        RefreshPlayTrajectory();
        AutoSaveEditedOperation(SelectedOperation); // 排序后写回该操作文件
    }

    [RelayCommand]
    private void DeleteStep(ActionStep? step)
    {
        var steps = SelectedOperation?.Steps;
        if (step is null || steps is null) return;
        steps.Remove(step);
        if (ReferenceEquals(SelectedStep, step)) SelectedStep = null;
        Status = Loc.T("status.deletedNode", steps.Count);
        RefreshPlayTrajectory();
        // 已存档的操作：AutoSave 会把状态覆盖为「已自动保存」；未存档则保留上面的删除提示。
        AutoSaveEditedOperation(SelectedOperation);
    }
}
