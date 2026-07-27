# 历史录制持久化 设计（子项目 B）

- 日期: 2026-07-27
- 系列: A→B→C 三子项目中的 **B**（历史持久化）。A=按钮重组(已完成)、C=录制实时轨迹。
- 范围: 记住已保存脚本路径、启动全量加载历史、文件缺失提示、可配置默认保存文件夹
- 关联文件: 新建 `Persistence/AppSettingsStore.cs`、`Persistence/RecentScriptsStore.cs`;改 `ViewModels/Operation.cs`、`ViewModels/MainViewModel.cs`、`MainWindow.xaml(.cs)`、`AutoMouse.csproj`

## 背景

当前持久化是 greenfield: `ScriptRepository` 是无状态静态类(JSON),**不记路径、无 settings、无启动加载**;`App.xaml.cs` 为空,启动后 `Operations` 永远为空(`MainViewModel` ctor 不碰存储)。用户需要: 启动看到之前所有录制、记住每个文件路径、缺失文件提示、并能自定义默认保存位置。

## 目标

1. **记住路径**: 每次保存把脚本路径记入 `recent.json`(去重、最近在前、上限 50)。
2. **启动全量加载**: 启动时遍历 recent 路径,反序列化进 `Operations`(复用播放页列表,不默认选中)。
3. **缺失提示**: 加载时文件不存在的路径,MessageBox 列出提示并从 recent 清理。
4. **默认保存文件夹**: 可配置的默认保存目录(初值 `%AppData%\AutoMouse\Scripts`),Save 对话框默认打开到此;目录可改、改了记住。
5. **删除联动**: 播放页「删除操作」时同步从 recent 移除该路径。

## 设计

### 1. 数据模型
- `Operation` 新增 `public string? FilePath { get; set; }`(普通属性,不写进脚本 json,避免循环引用)。保存时记、启动加载时设。

### 2. 应用数据根目录(固定)
- 固定为 `%AppData%\AutoMouse\`(`Environment.GetFolderPath(SpecialFolder.ApplicationData)` + `\AutoMouse`)。**不随用户更改**。存放 `settings.json` 与 `recent.json`。首次访问时确保目录存在(`Directory.CreateDirectory`)。

### 3. `AppSettingsStore`(新建,静态类)
- 文件: `%AppData%\AutoMouse\settings.json`。
- POCO `AppSettings { public string DefaultSaveFolder { get; set; } }`。
- 默认值(文件不存在时): `%AppData%\AutoMouse\Scripts`。
- 方法: `AppSettings Load()`(不存在则返回含默认值的新实例并落盘)、`void Save(AppSettings)`。

### 4. `RecentScriptsStore`(新建,静态类)
- 文件: `%AppData%\AutoMouse\recent.json`。
- 内容: `List<string>` 路径(最近在前)。
- 方法:
  - `List<string> LoadPaths()`(不存在/空 → 空列表)。
  - `void AddPath(string path)`: 去重后插到最前,裁剪到 **50**,落盘。
  - `void RemovePath(string path)`: 移除,落盘。
  - `void SaveAll(List<string>)`: 内部落盘辅助。

### 5. Save 流程(改 `Save` 命令)
- 读 `AppSettingsStore.Load().DefaultSaveFolder` 作为 `SaveFileDialog.InitialDirectory`(确保目录存在)。
- 若 `op.FilePath` 已有值,`FileName` 默认填它的文件名(便于覆盖同名)。
- 保存后: `op.FilePath = dlg.FileName`; `RecentScriptsStore.AddPath(dlg.FileName)`。

### 6. 启动加载(新增 `LoadRecent`,**不默认选中**)
- 由 `MainWindow.OnSourceInitialized` 在 `AttachHotkeys` 之后调用 `_vm.LoadRecent()`(窗口已显示,MessageBox 时机正常)。
- `LoadRecent()`: 读 `RecentScriptsStore.LoadPaths()`;遍历:
  - 文件**存在** → `ScriptRepository.Load(path)` → 新 `Operation`(Name 取脚本名/文件名,`FilePath = path`)加入 `Operations`。
  - 文件**不存在** → 加入缺失列表。
- 缺失列表非空 → `MessageBox.Show`(列出各文件名,"部分脚本文件缺失,已从历史移除") → 对每个缺失路径 `RecentScriptsStore.RemovePath`。
- **不设置** `SelectedOperation`(保持 null,用户手动选)。

### 7. 删除联动(改 A 的 `DeleteOperation`)
- 删除时若 `op.FilePath != null` → `RecentScriptsStore.RemovePath(op.FilePath)`(下次启动不再加载;磁盘文件保留,可手动「加载」)。

### 8. 更改默认保存文件夹(新增入口)
- 播放页顶部加 `📁 保存位置` 按钮 → 新 `ChooseSaveFolderCommand`。
- 命令逻辑: 弹 `System.Windows.Forms.FolderBrowserDialog`(SelectedPath 设为当前 DefaultSaveFolder);确认后 `AppSettingsStore.Save(new AppSettings { DefaultSaveFolder = 选中路径 })`;Status 提示新位置。
- 技术点: WPF 无原生文件夹对话框,用 `FolderBrowserDialog`;csproj 加 `<UseWindowsForms>true</UseWindowsForms>`(`AutoMouse.csproj`)。

### 9. 作用范围
- 新建: `Persistence/AppSettingsStore.cs`、`Persistence/RecentScriptsStore.cs`。
- 改: `ViewModels/Operation.cs`(FilePath)、`ViewModels/MainViewModel.cs`(LoadRecent、Save 记路径、DeleteOperation 联动、ChooseSaveFolderCommand)、`MainWindow.xaml.cs`(OnSourceInitialized 调 LoadRecent)、`MainWindow.xaml`(顶部加保存位置按钮)、`AutoMouse.csproj`(UseWindowsForms)。
- **不动**: Overlay 渲染、`InputRecorder`、节点 UI、录制页布局。

## 验收标准

- 保存一个脚本 → 关闭 app → 重新启动 → 该脚本自动出现在播放页列表(不自动选中)。
- 保存多个 → recent 按最近在前、去重;超过 50 条截断。
- 手动删除某个脚本文件后重启 → 启动弹 MessageBox 列出缺失文件名 → 该路径从 recent 移除(再重启不再提示)。
- 点「📁 保存位置」→ 选新文件夹 → 之后保存默认打开到新文件夹;重启仍记住新位置。
- 播放页「删除操作」→ 该 Operation 移除且下次启动不再加载(磁盘文件保留)。
- 现有 87 个单元测试保持通过。
