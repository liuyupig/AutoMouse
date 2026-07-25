# AutoMouse UX 优化设计（双工具栏 + 随机延迟 + 移动模式）

- 日期：2026-07-25
- 状态：已与用户确认，待撰写实现计划
- 关联：`docs/superpowers/specs/2026-07-24-anchor-rect-humanplay-design.md`（锚点化重构，本文在其基础上做 UX/数据模型增强）

## 1. 目标

在锚点化重构完成后，优化日常使用体验：

1. **工具栏拆分**：把单一工具栏拆成两条——录制/编辑工具栏（左）与播放工具栏（右）。
2. **保存命名自动化**：保存对话框默认文件名按「点击数+时间」自动生成，免去每次手改。
3. **每步随机延迟**：节点间等待支持在 `[min, max]` 范围内随机，模拟人手节奏不均。
4. **每段移动模式可选**：每两个节点之间可选「直线」(平滑直线插值) 或「抖动」(现有人手曲线)。

## 2. 工具栏拆分

`MainWindow.xaml` 的 `ToolBarTray` 内放两个 `ToolBar`：

**录制/编辑工具栏（左）**：
- ● 录制 (F9) · ✓ 完成编辑 · [分隔] · 清空 · 加等待 · 删除选中 · ↑上移 · ↓下移 · [分隔] · 保存… · 加载…

**播放工具栏（右）**：
- ▶ 播放 (F10) · ■ 紧急停止 (F12) · [分隔] · 循环: [TextBox] · 倍速: [ComboBox]

`StatusBar` 与 `DataGrid` 不变。命令绑定全部沿用现有 `MainViewModel` 命令，仅重新分组布局。

## 3. 保存命名自动生成

`MainViewModel.Save`：默认 `FileName` 由录制内容生成：

```
macro-{非等待类步数}steps-{yyyyMMdd-HHmm}.json
```

例：`macro-5steps-20260725-1430.json`。「非等待类步数」= `Steps.Count(s => s.Type != ActionType.Wait)`（点击/滚轮/拖拽/移动都算实际操作；纯等待不计）。

实现：在 `Save` 内用 `DateTime.Now` 格式化拼接。用户仍可在 `SaveFileDialog` 改名。`SaveFileDialog.Filter` 不变。

## 4. 每步随机延迟（min/max）

### 4.1 数据模型

`ActionStep` 增加 **`DelayMaxMs?`**（`int?`，默认 null）。语义：
- `DelayBeforeMs` = **延迟下限 min**（沿用现有字段，原「固定延迟」语义）
- `DelayMaxMs` = **延迟上限 max**（新增）
- `DelayMaxMs` 为 null ⇒ `max = min` ⇒ 固定延迟（**旧脚本与旧行为完全兼容**）
- 约束：若 `DelayMaxMs < DelayBeforeMs`，播放时钳为 `max = min`（防负区间）。

构造函数再追加一个可选参数 `int? delayMaxMs = null`（12 参数 → 13 参数，旧调用点不受影响）。

### 4.2 播放

随机逻辑放 `MacroPlayer`（持有 `_rng`）。播放每步前的等待：
```
int min = max(0, step.DelayBeforeMs);
int max = step.DelayMaxMs is int mx && mx > min ? mx : min;
int raw = min == max ? min : _rng.Next(min, max + 1);   // [min, max] 闭区间
int wait = round(raw / speedMultiplier);
if (wait > 0) await Task.Delay(wait, ct);
```

`PlaybackTiming.ActualDelayMs` 保留（旧调用/测试仍用固定语义），新增逻辑由 `MacroPlayer` 内联（需随机，不适合放静态纯函数）。

### 4.3 UI

DataGrid 新增一列「延迟最大」(DelayMaxMs, TargetNullValue='')，紧跟现有「延迟(ms)」列。两列都可编辑。

## 5. 每段移动模式（直线/抖动）

### 5.1 数据模型

新增 enum（`Core/MoveMode.cs`）：
```csharp
public enum MoveMode { Straight, Human }
```

`ActionStep` 增加 **`MoveMode?`**（可空，默认 null）。语义：表示**「从本步到下一步」的移动方式**（挂在每步上；最后一步的 MoveMode 无意义，忽略）。
- null ⇒ 默认 `Human`（保持锚点化重构后的当前行为，**旧脚本兼容**）。
- 构造函数再追加 `MoveMode? moveMode = null`（13 参数 → 14 参数）。

### 5.2 直线路径生成

新增 `Core/StraightPath.cs`（纯函数，对称 `HumanMousePath`）：
```csharp
public static List<IntPoint> Generate(IntPoint from, IntPoint to, Random rng)
```
- `distance = |to - from|`；`< 1` 返回空。
- `N = clamp(round(distance/8), 6, 60)`（与 HumanMousePath 一致的采样密度）。
- 航点 = 沿直线均匀插值 `lerp(from, to, i/(N+1))`，**无侧向偏移**。
- 返回 `[from, …内部…, to]`，首尾精确。
- 注入 `Random` 仅为签名对称（直线无随机），实际不使用。

### 5.3 播放

`MacroPlayer.WalkPathAsync` 改为按 step 的 MoveMode 选路径：
- `Human`（或 null）→ `HumanMousePath.Generate`
- `Straight` → `StraightPath.Generate`

注意：`WalkPathAsync` 当前签名是 `WalkPathAsync(IntPoint to, ct)`，不知道当前 step。需把 MoveMode 传入（参数 `MoveMode mode`）。调用处（`MoveToLandingAsync`/`PlayDragAsync`）从 step 取 MoveMode 传下。拖拽的「起点→终点」段也用该 step 的 MoveMode。

### 5.4 UI

DataGrid 新增一列「移动」(MoveMode)，用 `DataGridComboBoxColumn`：选项 `直线(Straight) / 抖动(Human)`，默认空（=抖动）。绑定 `{Binding MoveMode, ...}`，TargetNullValue 处理 null。

## 6. 向后兼容

- `DelayMaxMs` / `MoveMode` 均可空；旧 `.json` 加载为 null。
- null `DelayMaxMs` → 固定延迟；null `MoveMode` → Human 抖动。
- `ActionStep` 构造函数两次扩展均加可选参数，旧 8/12 参数调用点与既有测试不受影响。

## 7. 错误处理

- `DelayMaxMs < DelayBeforeMs`：播放钳 `max=min`（不抛异常）。
- `MoveMode` 为未定义枚举值：`System.Text.Json` 反序列化时若 JSON 含未知枚举，默认抛异常——但本设计只写 Straight/Human，旧脚本不含此字段，安全。若需更稳，`MacroPlayer` 用 `step.MoveMode ?? MoveMode.Human` 兜底。
- 保存命名生成不抛异常（纯字符串拼接）。

## 8. 测试策略（xUnit）

- **StraightPathTests**（新）：端点精确、航点在直线上（侧向偏移=0）、数量随距离、distance<1 返回空。
- **MacroPlayerTests**（扩展，FakeExecutor）：
  - 直线模式 step：产生的 Move 航点共线（无侧向偏移）。
  - 抖动模式 step：航点有侧向偏移（沿用现有断言）。
  - 随机延迟：`DelayMaxMs` 设 100–300，多轮播放的 step 间等待……（FakeExecutor 不记录等待时长；改为对随机延迟逻辑抽纯函数单测，见下）。
  - min==max（DelayMaxMs null）→ 固定，确定性。
- **DelayRangeTests**（新，纯函数）：把 `MacroPlayer` 内联的随机延迟逻辑抽成 `static int PlaybackTiming.RandomDelayMs(ActionStep step, Random rng)` 纯函数单测：min==max 返回 min；min<max 返回 [min,max] 闭区间内；max<min 钳为 min。`MacroPlayer` 调用它 + 除以倍速。
- **ScriptRepositoryTests**（扩展）：`DelayMaxMs` 与 `MoveMode` 往返；旧 JSON（无两字段）加载为 null。
- **CoreModelsTests**（扩展）：新字段默认 null，record 相等包含新字段。

## 9. 文件清单

新增：
- `Core/MoveMode.cs`
- `Core/StraightPath.cs`
- 对应测试：`StraightPathTests.cs`、`DelayRangeTests.cs`

修改：
- `Core/ActionStep.cs`（+DelayMaxMs?, +MoveMode?，构造函数两次扩展）
- `Core/PlaybackTiming.cs`（+RandomDelayMs 纯函数）
- `Core/MacroPlayer.cs`（随机延迟；WalkPathAsync 按 MoveMode 选路径）
- `MainWindow.xaml`（双工具栏；DataGrid 加「延迟最大」「移动」两列）
- 测试扩展：`MacroPlayerTests.cs`、`ScriptRepositoryTests.cs`、`CoreModelsTests.cs`
- `ViewModels/MainViewModel.cs`（Save 默认文件名生成）

## 10. 非目标（YAGNI）

- 不做全局移动模式开关（已定为每段可选）。
- 不做「直线=瞬移」（直线为平滑插值轨迹）。
- 不做全局随机延迟范围（已定为每步 min/max）。
- 不做保存命名的脚本名输入框（已定为自动生成点击数+时间）。
- 不改 overlay（本次纯主窗口 + 数据模型 + 播放）。
