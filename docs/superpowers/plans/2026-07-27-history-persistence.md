# 历史录制持久化 实现计划（子项目 B）

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 记住已保存脚本路径到 recent.json;启动全量加载历史(不默认选中);缺失文件提示并清理;可配置默认保存文件夹(初值 `%AppData%\AutoMouse\Scripts`);删除操作联动移除历史。

**Architecture:** 新建两个静态持久化类(`AppSettingsStore` 管 settings.json、`RecentScriptsStore` 管 recent.json),均位于固定应用数据根 `%AppData%\AutoMouse\`。`Operation` 加 `FilePath`。`MainViewModel` 加 `LoadRecent()`(由 `OnSourceInitialized` 调)、`ChooseSaveFolderCommand`;`Save` 记路径、`DeleteOperation` 联动。Store 的核心列表逻辑(`MergePath`)抽为纯方法便于单测,文件位置用 `internal AppDataRoot` 钩子让测试注入临时目录(复用已开的 `InternalsVisibleTo`)。

**Tech Stack:** WPF (.NET 10)、`System.Text.Json`、`System.Windows.Forms.FolderBrowserDialog`(csproj 加 `UseWindowsForms`)、CommunityToolkit.Mvvm、xUnit。

## Global Constraints

- **代码改动不 git commit**(用户约定「改但不提交」)。计划中无 commit 步骤。
- 应用数据根 `%AppData%\AutoMouse\` **固定**,不随用户改;用户改的是「默认保存文件夹」(存 settings.json)。
- Store 类遵循 `ScriptRepository` 风格(静态类、`System.Text.Json`、`WriteIndented` + `WhenWritingNull`)。
- 测试: Store 类用 TDD(纯逻辑 + 临时目录 IO);ViewModel 命令依赖 WPF,用 `dotnet build` + `dotnet test`(不回归) + 手动验收。
- 文件夹选择用 `System.Windows.Forms.FolderBrowserDialog`(**全限定**,避免与 `System.Windows` 冲突)。

## File Structure

- Create: `Persistence/RecentScriptsStore.cs`、`Persistence/AppSettingsStore.cs`(含 `AppSettings`)、`AutoMouse.Tests/RecentScriptsStoreTests.cs`、`AutoMouse.Tests/AppSettingsStoreTests.cs`
- Modify: `ViewModels/Operation.cs`(加 FilePath)、`ViewModels/MainViewModel.cs`(LoadRecent/Save/删除联动/ChooseSaveFolder)、`MainWindow.xaml.cs`(OnSourceInitialized 调 LoadRecent)、`MainWindow.xaml`(顶部加保存位置按钮)、`AutoMouse.csproj`(UseWindowsForms)

---

### Task 1: 持久化类 + Operation.FilePath(TDD)

**Files:**
- Create: `Persistence/RecentScriptsStore.cs`、`Persistence/AppSettingsStore.cs`、`AutoMouse.Tests/RecentScriptsStoreTests.cs`、`AutoMouse.Tests/AppSettingsStoreTests.cs`
- Modify: `ViewModels/Operation.cs`

**Interfaces:**
- Produces: `RecentScriptsStore.LoadPaths/AddPath/RemovePath/MergePath`、`AppSettingsStore.Load/Save/DefaultScriptsFolder`、`Operation.FilePath`(供 Task 2 使用)。

- [ ] **Step 1: 写 `RecentScriptsStore` 的失败测试**

创建 `AutoMouse.Tests/RecentScriptsStoreTests.cs`:
```csharp
using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class RecentScriptsStoreTests : IDisposable
{
    private readonly string _tempRoot;
    public RecentScriptsStoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AutoMouseTest_" + Guid.NewGuid().ToString("N"));
        RecentScriptsStore.AppDataRoot = _tempRoot;
    }
    public void Dispose() { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }

    [Fact]
    public void MergePath_Dedupes_And_Puts_First()
    {
        var current = new List<string> { "a", "b", "c" };
        Assert.Equal(new[] { "b", "a", "c" }, RecentScriptsStore.MergePath(current, "b"));
    }

    [Fact]
    public void MergePath_Caps_At_50()
    {
        var current = Enumerable.Range(0, 50).Select(i => "p" + i).ToList();
        var result = RecentScriptsStore.MergePath(current, "new");
        Assert.Equal(50, result.Count);
        Assert.Equal("new", result[0]);
    }

    [Fact]
    public void AddPath_Persists_And_Loads_MostRecentFirst()
    {
        RecentScriptsStore.AddPath("x.json");
        RecentScriptsStore.AddPath("y.json");
        Assert.Equal(new[] { "y.json", "x.json" }, RecentScriptsStore.LoadPaths());
    }

    [Fact]
    public void RemovePath_Removes_Entry()
    {
        RecentScriptsStore.AddPath("a.json");
        RecentScriptsStore.AddPath("b.json");
        RecentScriptsStore.RemovePath("a.json");
        Assert.Equal(new[] { "b.json" }, RecentScriptsStore.LoadPaths());
    }

    [Fact]
    public void LoadPaths_Empty_When_No_File() => Assert.Empty(RecentScriptsStore.LoadPaths());
}
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~RecentScriptsStoreTests" --nologo`
Expected: 编译失败(`RecentScriptsStore` 未定义)。

- [ ] **Step 3: 实现 `RecentScriptsStore`**

创建 `Persistence/RecentScriptsStore.cs`:
```csharp
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMouse.Persistence;

/// <summary>Stores the list of recently saved script paths (most-recent first, deduped, capped).</summary>
public static class RecentScriptsStore
{
    private const int MaxEntries = 50;

    internal static string AppDataRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");

    private static string FilePath => Path.Combine(AppDataRoot, "recent.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static List<string> LoadPaths()
    {
        if (!File.Exists(FilePath)) return new List<string>();
        try { return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new List<string>(); }
    }

    public static void AddPath(string path)
    {
        Directory.CreateDirectory(AppDataRoot);
        SaveAll(MergePath(LoadPaths(), path));
    }

    public static void RemovePath(string path)
    {
        var current = LoadPaths();
        if (current.RemoveAll(p => p == path) > 0) SaveAll(current);
    }

    public static void SaveAll(List<string> paths) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(paths, Options));

    /// <summary>Pure: dedupe (case-insensitive), move-to-front, cap at MaxEntries.</summary>
    internal static List<string> MergePath(List<string> current, string path)
    {
        var list = new List<string>(
            current.Where(p => !string.Equals(p, path, StringComparison.OrdinalIgnoreCase))) { path };
        return list.Count > MaxEntries ? list.Take(MaxEntries).ToList() : list;
    }
}
```

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~RecentScriptsStoreTests" --nologo`
Expected: 5 通过。

- [ ] **Step 5: 写 `AppSettingsStore` 的失败测试**

创建 `AutoMouse.Tests/AppSettingsStoreTests.cs`:
```csharp
using AutoMouse.Persistence;
using Xunit;

namespace AutoMouse.Tests;

public class AppSettingsStoreTests : IDisposable
{
    private readonly string _tempRoot;
    public AppSettingsStoreTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "AutoMouseTest_" + Guid.NewGuid().ToString("N"));
        AppSettingsStore.AppDataRoot = _tempRoot;
    }
    public void Dispose() { if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, true); }

    [Fact]
    public void Load_Creates_Default_When_Absent()
    {
        var s = AppSettingsStore.Load();
        Assert.Equal(AppSettingsStore.DefaultScriptsFolder, s.DefaultSaveFolder);
        Assert.True(File.Exists(Path.Combine(_tempRoot, "settings.json")));
    }

    [Fact]
    public void Save_Load_RoundTrip()
    {
        AppSettingsStore.Save(new AppSettings { DefaultSaveFolder = @"D:\MyScripts" });
        Assert.Equal(@"D:\MyScripts", AppSettingsStore.Load().DefaultSaveFolder);
    }
}
```

- [ ] **Step 6: 运行测试确认失败**

Run: `dotnet test --filter "FullyQualifiedName~AppSettingsStoreTests" --nologo`
Expected: 编译失败(`AppSettingsStore` 未定义)。

- [ ] **Step 7: 实现 `AppSettingsStore`**

创建 `Persistence/AppSettingsStore.cs`:
```csharp
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AutoMouse.Persistence;

public sealed class AppSettings
{
    public string DefaultSaveFolder { get; set; } = "";
}

/// <summary>Persists app settings (default save folder) at a fixed app-data location.</summary>
public static class AppSettingsStore
{
    internal static string AppDataRoot { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");

    private static string FilePath => Path.Combine(AppDataRoot, "settings.json");

    internal static string DefaultScriptsFolder => Path.Combine(AppDataRoot, "Scripts");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static AppSettings Load()
    {
        Directory.CreateDirectory(AppDataRoot);
        if (!File.Exists(FilePath)) { var def = new AppSettings { DefaultSaveFolder = DefaultScriptsFolder }; Save(def); return def; }
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
            if (s is null || string.IsNullOrWhiteSpace(s.DefaultSaveFolder))
                return new AppSettings { DefaultSaveFolder = DefaultScriptsFolder };
            return s;
        }
        catch { return new AppSettings { DefaultSaveFolder = DefaultScriptsFolder }; }
    }

    public static void Save(AppSettings settings) =>
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, Options));
}
```

- [ ] **Step 8: 运行测试确认通过**

Run: `dotnet test --filter "FullyQualifiedName~AppSettingsStoreTests" --nologo`
Expected: 2 通过。

- [ ] **Step 9: `Operation` 加 `FilePath`**

把 `ViewModels/Operation.cs` 的：
```csharp
    [ObservableProperty] private string _name = "Untitled";

    public ObservableCollection<ActionStep> Steps { get; } = new();
```
改为：
```csharp
    [ObservableProperty] private string _name = "Untitled";

    /// <summary>Last saved file path (in-memory only; not persisted into the script json). Set on Save, on Load-recent.</summary>
    public string? FilePath { get; set; }

    public ObservableCollection<ActionStep> Steps { get; } = new();
```

- [ ] **Step 10: 全量构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94(87 + 7 新)。

---

### Task 2: ViewModel 集成(LoadRecent / Save 记路径 / 删除联动 / ChooseSaveFolder)

**Files:**
- Modify: `ViewModels/MainViewModel.cs`(Save、DeleteOperation、新增 LoadRecent/ChooseSaveFolder)、`AutoMouse.csproj`(UseWindowsForms)

**Interfaces:**
- Consumes: Task 1 的 `RecentScriptsStore`、`AppSettingsStore`、`Operation.FilePath`、`ScriptRepository.Load`。
- Produces: `MainViewModel.LoadRecent()`(供 Task 3 的 `OnSourceInitialized` 调)、`ChooseSaveFolderCommand`。

- [ ] **Step 1: `Save` 记路径 + 用默认保存文件夹**

把 `MainViewModel.cs:292-311` 的整个 `Save` 方法：
```csharp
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
```
改为：
```csharp
    [RelayCommand(CanExecute = nameof(CanSaveOrLoad))]
    private void Save()
    {
        if (State == AppState.Editing) { HideOverlay(); State = AppState.Idle; }
        var op = SelectedOperation;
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
```

- [ ] **Step 2: 新增 `LoadRecent()`(不默认选中)**

在 `Load` 方法之后(约 `:339`)插入：
```csharp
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
```

- [ ] **Step 3: 新增 `ChooseSaveFolderCommand`**

在 `ShowTrajectory` 命令之后(约 `:355`)插入：
```csharp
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
```

- [ ] **Step 4: `DeleteOperation` 加联动**

把 `MainViewModel.cs` 中(A 子项目加的)`DeleteOperation` 的：
```csharp
        int index = Operations.IndexOf(op);
        Operations.Remove(op);
```
改为：
```csharp
        if (op.FilePath is not null) RecentScriptsStore.RemovePath(op.FilePath);
        int index = Operations.IndexOf(op);
        Operations.Remove(op);
```

- [ ] **Step 5: csproj 加 `UseWindowsForms`**

把 `AutoMouse.csproj` 的：
```xml
    <UseWPF>true</UseWPF>
```
改为：
```xml
    <UseWPF>true</UseWPF>
    <UseWindowsForms>true</UseWindowsForms>
```

- [ ] **Step 6: 构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94。

---

### Task 3: UI 接线(启动加载入口 + 保存位置按钮)

**Files:**
- Modify: `MainWindow.xaml.cs`(OnSourceInitialized)、`MainWindow.xaml`(顶部按钮)

**Interfaces:**
- Consumes: Task 2 的 `LoadRecent()`、`ChooseSaveFolderCommand`。

- [ ] **Step 1: `OnSourceInitialized` 调 `LoadRecent`**

把 `MainWindow.xaml.cs:18-23` 的：
```csharp
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.AttachHotkeys(hwnd);
    }
```
改为：
```csharp
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.AttachHotkeys(hwnd);
        _vm.LoadRecent();
    }
```

- [ ] **Step 2: 顶部加「保存位置」按钮**

把 `MainWindow.xaml` 播放页顶部(A 已加「删除操作」后)的：
```xml
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="🗑 删除操作" Command="{Binding DeleteOperationCommand}" Margin="20,0,0,0"/>
                        </StackPanel>
```
改为：
```xml
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Danger" Content="🗑 删除操作" Command="{Binding DeleteOperationCommand}" Margin="20,0,0,0"/>
                            <ui:Button Style="{StaticResource ToolbarButton}" Appearance="Secondary" Content="📁 保存位置" Command="{Binding ChooseSaveFolderCommand}"/>
                        </StackPanel>
```

- [ ] **Step 3: 构建 + 测试**

Run: `dotnet build` → Expected: 0 错误。
Run: `dotnet test --nologo` → Expected: 失败 0，通过 94。

- [ ] **Step 4: 手动验收(完整流程)**

运行应用,核对：
1. 之前保存过的脚本 → 启动后**自动出现在播放页列表**(不自动选中)。
2. 保存一个新脚本 → 关闭 → 重启 → 它在列表里;recent 去重、最近在前。
3. 手动删除某脚本文件 → 重启 → 弹 MessageBox 列出缺失文件 → 该路径从历史移除(再重启不提示)。
4. 点「📁 保存位置」→ 选文件夹 → 之后保存默认打开到该文件夹;重启仍记住。
5. 播放页「🗑 删除操作」→ 列表移除 + 下次启动不再加载(磁盘文件保留)。
6. 现有 94 个单元测试保持通过。

---

## Self-Review

**1. Spec 覆盖：**
- 记住路径(recent,去重/最近在前/上限50) → Task 1 Store + Task 2 Save ✓
- 启动全量加载(不选中) → Task 2 LoadRecent + Task 3 OnSourceInitialized ✓
- 缺失提示+清理 → Task 2 LoadRecent(missing 列表 + MessageBox + RemovePath) ✓
- 默认保存文件夹(可改、记住、初值 Scripts) → Task 1 AppSettingsStore + Task 2 Save/ChooseSaveFolder ✓
- 删除联动 → Task 2 DeleteOperation ✓
- 不动 Overlay/录制器/节点 UI → Global Constraints ✓

**2. Placeholder scan：** 无 TBD/TODO;Store 测试与实现一一对应;ViewModel/XAML 步骤含完整代码与命令。✓

**3. 类型/名称一致性：** `RecentScriptsStore`(LoadPaths/AddPath/RemovePath/MergePath/AppDataRoot)、`AppSettingsStore`(Load/Save/DefaultScriptsFolder/AppDataRoot)、`AppSettings.DefaultSaveFolder`、`Operation.FilePath`、`LoadRecent()`、`ChooseSaveFolderCommand` 在 Task 1→2→3 间一致;`System.Windows.Forms.FolderBrowserDialog/DialogResult` 全限定;测试用 `InternalsVisibleTo` 访问 `internal AppDataRoot`(已存在 csproj:14)。✓
