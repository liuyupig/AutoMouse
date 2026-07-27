# 播放页节点时间线改造 实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把播放页左侧的 step 列表从堆叠卡片改造成「圆点 + 竖线」的垂直时间线，并为选中节点补上持久的蓝色圆环高亮。

**Architecture:** 重写 `MainWindow.xaml` 中的 `FlatStepRowTemplate` 为两列 `Grid`（左轨道=竖线+圆点，右=文字）；竖线采用「进入式」——组内首个 step 不画上方竖线，靠 `ItemsControl.AlternationIndex==0` 判断，无需新增 Converter。选中态复用页面已注册的 `ReferenceEqualsConverter`（`RefEqConverter`）做 `step == SelectedStep` 比较，叠加蓝色圆环 + 行背景。禁用态用 `IsEnabled` 的 `DataTrigger` 让圆点变灰、整行半透明。

**Tech Stack:** WPF (.NET 10, `net10.0-windows`)、WPF-UI (`FluentWindow`)、XAML、CommunityToolkit.Mvvm。

## Global Constraints

- 仅修改 `MainWindow.xaml`；**不改** `ViewModels/`、`Core/`、`Overlay/`、录制页、数据模型。
- 不新增 C# 代码或 Converter；选中态复用 `MainWindow.xaml:18` 已注册的 `RefEqConverter`。
- 画笔沿用现有 `DynamicResource`（`SystemAccentColorLight1Brush`、`ControlFillColorDefaultBrush`、`ControlElevationBorderBrush`）。
- 选中/高亮色固定：圆环描边 `#2F7DF6`、行背景 `#1F2F7DF6`（≈12% 不透明度）。
- 测试策略：每个任务须 `dotnet build` 通过 + `dotnet test` 全绿（不破坏现有套件）+ 手动视觉验收。纯声明式 XAML，无新增可单元测试逻辑。

## File Structure

- Modify: `MainWindow.xaml`
  - `FlatStepRowTemplate`（当前第 41-78 行）— 整体重写为时间线单元。
  - Operation 模板内的 Steps `ItemsControl`（当前第 243-244 行）— 加 `AlternationCount="{Binding Steps.Count}"`。
- 不创建新文件。

---

### Task 1: 时间线骨架（竖线 + 圆点 + 文字，首项无上方竖线）

**Files:**
- Modify: `MainWindow.xaml:41-78`（替换整个 `FlatStepRowTemplate`）
- Modify: `MainWindow.xaml:243-244`（Steps `ItemsControl` 加 `AlternationCount`）

**Interfaces:**
- Consumes: `core:ActionStep`（`Type`/`X`/`Y`/`Detail` 属性，已存在）；页面已注册 `RefEqConverter`、`ui:FluentWindow` 命名空间。
- Produces: 新的 `FlatStepRowTemplate` 结构（两列 Grid + 轨道），供 Task 2/3 在其 `Border.Style.Triggers` 与圆点处追加触发器。

- [ ] **Step 1: 用下方模板整体替换 `MainWindow.xaml:41-78` 的 `FlatStepRowTemplate`**

```xml
<!-- 垂直时间线单元：左轨道(竖线+圆点) + 右文字。点击选中(StepRow_Click)。 -->
<DataTemplate x:Key="FlatStepRowTemplate" DataType="{x:Type core:ActionStep}">
    <Border CornerRadius="4" Padding="10,6" Margin="0,0,0,2"
            Background="{DynamicResource ControlFillColorDefaultBrush}"
            MouseLeftButtonUp="StepRow_Click" Cursor="Hand">
        <Border.Style>
            <Style TargetType="Border">
                <Setter Property="BorderBrush" Value="Transparent"/>
                <Setter Property="BorderThickness" Value="1"/>
                <Style.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                        <Setter Property="BorderBrush" Value="{DynamicResource SystemAccentColorLight1Brush}"/>
                    </Trigger>
                </Style.Triggers>
            </Style>
        </Border.Style>
        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="28"/>
                <ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>

            <!-- 轨道：竖线(进入式,首项隐藏) + 圆点 -->
            <Grid Grid.Column="0">
                <Rectangle Width="2" HorizontalAlignment="Center" VerticalAlignment="Stretch"
                           Fill="{DynamicResource ControlElevationBorderBrush}">
                    <Rectangle.Style>
                        <Style TargetType="Rectangle">
                            <Setter Property="Visibility" Value="Visible"/>
                            <Style.Triggers>
                                <DataTrigger Binding="{Binding (ItemsControl.AlternationIndex), RelativeSource={RelativeSource AncestorType=ContentPresenter}}" Value="0">
                                    <Setter Property="Visibility" Value="Collapsed"/>
                                </DataTrigger>
                            </Style.Triggers>
                        </Style>
                    </Rectangle.Style>
                </Rectangle>
                <Ellipse Width="10" Height="10" Fill="{DynamicResource SystemAccentColorLight1Brush}"
                         HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Grid>

            <!-- 文字：类型 + (X,Y) + 详情 -->
            <StackPanel Grid.Column="1" Orientation="Horizontal" VerticalAlignment="Center" Margin="8,0,0,0">
                <TextBlock Text="{Binding Type}" FontWeight="SemiBold" MinWidth="84" VerticalAlignment="Center"/>
                <TextBlock VerticalAlignment="Center" Opacity="0.65" Margin="6,0,0,0">
                    <TextBlock.Text>
                        <MultiBinding StringFormat="({0}, {1})">
                            <Binding Path="X"/>
                            <Binding Path="Y"/>
                        </MultiBinding>
                    </TextBlock.Text>
                </TextBlock>
                <TextBlock Text="{Binding Detail}" Opacity="0.65" Margin="14,0,0,0" VerticalAlignment="Center"/>
            </StackPanel>
        </Grid>
    </Border>
</DataTemplate>
```

- [ ] **Step 2: 给 Operation 内的 Steps `ItemsControl` 加 `AlternationCount`**

把 `MainWindow.xaml:243-244` 的：
```xml
<ItemsControl ItemsSource="{Binding Steps}"
              ItemTemplate="{StaticResource FlatStepRowTemplate}"/>
```
改为：
```xml
<ItemsControl ItemsSource="{Binding Steps}"
              AlternationCount="{Binding Steps.Count}"
              ItemTemplate="{StaticResource FlatStepRowTemplate}"/>
```
（DataContext 为 `Operation`，`Steps.Count` 可绑定；使 `AlternationIndex` 取 0..Count-1，仅首个为 0。）

- [ ] **Step 3: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED，无 XAML 解析错误。

- [ ] **Step 4: 回归测试**

Run: `dotnet test`
Expected: 全部通过（未触及任何被测逻辑）。

- [ ] **Step 5: 手动视觉验收**

运行应用（`dotnet run`），切到「▶ 播放」页，加载含多个 step 的脚本。核对：
- 每个 step 显示为「圆点 + 竖线 + 类型/坐标/详情」。
- Operation 内**首个** step 上方无竖线；其余 step 圆点上方有竖线连向上一节点。
- 不同 Operation（🎬）之间不连线。
- 鼠标悬停行有边框高亮（沿用原 hover）。

- [ ] **Step 6: Commit**

```bash
git add MainWindow.xaml
git commit -m "feat(ui): play-page step list as vertical timeline (dot + connector)"
```

---

### Task 2: 蓝色圆环 + 选中行高亮（补持久选中态）

**Files:**
- Modify: `MainWindow.xaml`（Task 1 产出的 `FlatStepRowTemplate` 内：圆点处 + `Border.Style.Triggers`）

**Interfaces:**
- Consumes: `MainViewModel.SelectedStep`（窗口 DataContext 上）；`RefEqConverter`。
- Produces: 选中节点显示蓝色圆环 + 行背景持续高亮（非仅 hover）。

- [ ] **Step 1: 把圆点改为「圆环 + 圆点」组合**

在 Task 1 模板中，定位轨道 `Grid` 内的圆点：
```xml
<Ellipse Width="10" Height="10" Fill="{DynamicResource SystemAccentColorLight1Brush}"
         HorizontalAlignment="Center" VerticalAlignment="Center"/>
```
替换为：
```xml
<Grid HorizontalAlignment="Center" VerticalAlignment="Center" Width="18" Height="18">
    <!-- 选中圆环（默认隐藏，step==SelectedStep 时显示） -->
    <Ellipse Width="18" Height="18" Stroke="#2F7DF6" StrokeThickness="2" Fill="Transparent">
        <Ellipse.Style>
            <Style TargetType="Ellipse">
                <Setter Property="Visibility" Value="Collapsed"/>
                <Style.Triggers>
                    <DataTrigger Value="True">
                        <DataTrigger.Binding>
                            <MultiBinding Converter="{StaticResource RefEqConverter}">
                                <Binding/>
                                <Binding Path="DataContext.SelectedStep" RelativeSource="{RelativeSource AncestorType=ui:FluentWindow}"/>
                            </MultiBinding>
                        </DataTrigger.Binding>
                        <Setter Property="Visibility" Value="Visible"/>
                    </DataTrigger>
                </Style.Triggers>
            </Style>
        </Ellipse.Style>
    </Ellipse>
    <!-- 圆点本体 -->
    <Ellipse Width="10" Height="10" Fill="{DynamicResource SystemAccentColorLight1Brush}"/>
</Grid>
```

- [ ] **Step 2: 给 `Border.Style.Triggers` 追加选中触发器**

在 `Border.Style` 的 `<Style.Triggers>` 内、`IsMouseOver` Trigger **之后**追加：
```xml
<!-- 选中：行背景 + 边框持续高亮 -->
<DataTrigger Value="True">
    <DataTrigger.Binding>
        <MultiBinding Converter="{StaticResource RefEqConverter}">
            <Binding/>
            <Binding Path="DataContext.SelectedStep" RelativeSource="{RelativeSource AncestorType=ui:FluentWindow}"/>
        </MultiBinding>
    </DataTrigger.Binding>
    <Setter Property="Background" Value="#1F2F7DF6"/>
    <Setter Property="BorderBrush" Value="#2F7DF6"/>
</DataTrigger>
```

- [ ] **Step 3: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED。

- [ ] **Step 4: 回归测试**

Run: `dotnet test`
Expected: 全部通过。

- [ ] **Step 5: 手动视觉验收**

运行应用，「▶ 播放」页加载脚本。核对：
- 点击某 step：其圆点外围出现**蓝色圆环**，且整行背景变为淡蓝、边框变蓝，**持续**不消失（移开鼠标仍在）。
- 点击另一个 step：圆环与高亮**随之移动**到新节点，原节点恢复普通态。
- 选中态与 hover 态可叠加（选中行再悬停仍正常）。

- [ ] **Step 6: Commit**

```bash
git add MainWindow.xaml
git commit -m "feat(ui): persistent blue selection ring on play-page step nodes"
```

---

### Task 3: 禁用节点视觉（圆点变灰 + 整行半透明）

> 设计取舍说明：用户原述「连线变虚线」，但 WPF 中动态高度的虚线竖线（`Rectangle` 拉伸填充）无法可靠描成虚线。本任务以「圆点变灰 + 整行半透明」表达禁用，视觉上同样清晰区分被跳过的节点。若后续坚持虚线，可改用固定行高 + `Line`/`Path` 的 `StrokeDashArray` 方案迭代。

**Files:**
- Modify: `MainWindow.xaml`（Task 2 产出的 `FlatStepRowTemplate` 内：圆点本体 + `Border.Style.Triggers`）

**Interfaces:**
- Consumes: `ActionStep.IsEnabled`（`bool`，运行时由属性面板「启用播放」勾选控制）。
- Produces: `IsEnabled=false` 的节点圆点变灰、整行半透明。

- [ ] **Step 1: 把圆点本体改为带 Style（默认强调色，禁用时灰）**

定位 Task 2 中「圆点本体」：
```xml
<Ellipse Width="10" Height="10" Fill="{DynamicResource SystemAccentColorLight1Brush}"/>
```
替换为：
```xml
<Ellipse Width="10" Height="10">
    <Ellipse.Style>
        <Style TargetType="Ellipse">
            <Setter Property="Fill" Value="{DynamicResource SystemAccentColorLight1Brush}"/>
            <Style.Triggers>
                <DataTrigger Binding="{Binding IsEnabled}" Value="False">
                    <Setter Property="Fill" Value="#9AA0A6"/>
                </DataTrigger>
            </Style.Triggers>
        </Style>
    </Ellipse.Style>
</Ellipse>
```

- [ ] **Step 2: 给 `Border.Style.Triggers` 追加禁用触发器**

在选中 `DataTrigger` **之后**追加：
```xml
<!-- 禁用：整行半透明，表示该节点不参与播放 -->
<DataTrigger Binding="{Binding IsEnabled}" Value="False">
    <Setter Property="Opacity" Value="0.5"/>
</DataTrigger>
```

- [ ] **Step 3: 构建验证**

Run: `dotnet build`
Expected: BUILD SUCCEEDED。

- [ ] **Step 4: 回归测试**

Run: `dotnet test`
Expected: 全部通过。

- [ ] **Step 5: 手动视觉验收**

运行应用，「▶ 播放」页加载脚本。核对：
- 在右侧属性面板取消勾选某节点的「启用播放(勾选后才参与循环)」→ 左侧列表中该节点圆点变灰、整行变淡。
- 重新勾选 → 恢复正常强调色与不透明度。
- 禁用态与选中态可共存（禁用的节点仍可被点击选中，圆环正常显示）。

- [ ] **Step 6: Commit**

```bash
git add MainWindow.xaml
git commit -m "feat(ui): dimmed style for disabled play-page step nodes"
```

---

## Self-Review

**1. Spec coverage:**
- 节点用线连接 → Task 1（竖线 + `AlternationCount`）✓
- 节点用点表示 → Task 1（`Ellipse` 圆点）✓
- 点击节点蓝色圆环 + 持久选中 → Task 2（圆环 + 行背景 `DataTrigger`）✓
- 禁用节点视觉 → Task 3 ✓
- 跨 Operation 不连线 → Task 1 验收点覆盖（竖线仅在每个 Operation 的 Steps `ItemsControl` 内）✓
- 仅改 `MainWindow.xaml`、不动 ViewModel/Overlay/录制页 → Global Constraints + 各 Task Files ✓

**2. Placeholder scan:** 无 TBD/TODO；每个代码步均含完整可粘贴 XAML；命令含预期输出。✓

**3. Type/名称一致性:** `FlatStepRowTemplate`、`RefEqConverter`、`SelectedStep`、`IsEnabled`、`ItemsControl.AlternationIndex`、`ui:FluentWindow` 在各 Task 间一致，且均来自现有代码（已验证 `MainWindow.xaml:18,224-232`）。✓
