using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using AutoMouse.Core;
using AutoMouse.Persistence;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace AutoMouse.ViewModels;

/// <summary>持久化：保存/加载脚本、删除操作、启动加载最近脚本、默认保存目录。</summary>
public partial class MainViewModel
{
    [RelayCommand(CanExecute = nameof(CanSaveRecord))]
    private void Save()
    {
        if (State == AppState.Paused) FinalizeRecordingForSave(); // stop + publish to Play page + idle (skips Editing)
        if (State == AppState.Editing) { _overlays.Hide(); State = AppState.Idle; }
        var op = RecordingOperation;
        if (op is null) return;
        if (op.Steps.Count == 0) { Status = "未捕获任何点击/滚动，无需保存"; return; }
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

    /// <summary>松手即自动落盘：overlay 拖拽改锚点(大小/位置)、或播放页 ↑/↓/✕ 改步骤后，若该操作已存过
    /// (有 FilePath)，立刻把整脚本写回它的文件，无弹窗。read-modify-write：先读回原文件的
    /// LoopCount/SpeedMultiplier（它们是全局设置，可能与该操作当初存的值不同），只替换 Steps，避免编辑 A
    /// 操作时用 B 操作的全局值覆盖。从没存过的操作无 FilePath，静默跳过（需先手动存一次建立文件）。</summary>
    internal void AutoSaveEditedOperation(Operation? op)
    {
        if (op is null || op.FilePath is null) return;
        try
        {
            MacroScript script;
            if (File.Exists(op.FilePath))
            {
                script = ScriptRepository.Load(op.FilePath);
                script.Name = op.Name;
                script.Steps = op.Steps.ToList();
            }
            else
            {
                script = new MacroScript
                {
                    Name = op.Name,
                    Steps = op.Steps.ToList(),
                    LoopCount = LoopCount,
                    SpeedMultiplier = SpeedMultiplier,
                };
            }
            ScriptRepository.Save(script, op.FilePath);
            Status = $"已自动保存「{op.Name}」";
        }
        catch (Exception ex)
        {
            Status = $"自动保存失败：{ex.Message}";
        }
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
        if (State == AppState.Editing) { _overlays.Hide(); State = AppState.Idle; }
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
        _overlays.Hide(); // hide full-screen trajectory so the confirm box is visible and no stale path remains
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
    private bool CanDeleteOperation() => (State == AppState.Idle || State == AppState.Editing) && SelectedOperation is not null;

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
    private bool CanSaveRecord() => (State == AppState.Idle || State == AppState.Editing || State == AppState.Paused) && RecordingOperation is not null;
}
