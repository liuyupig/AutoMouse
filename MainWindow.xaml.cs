using System.Windows;
using System.Windows.Interop;
using AutoMouse.Localization;
using AutoMouse.ViewModels;
using Microsoft.Win32;
using Wpf.Ui.Controls;

namespace AutoMouse;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _vm = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _vm;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        _vm.AttachHotkeys(hwnd);
        _vm.LoadRecent();
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.Dispose();
        base.OnClosed(e);
    }

    // Esc → close the full-screen trajectory overlay, back to the main window.
    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        // During recording the overlay shows the live trajectory; Esc must not close it (F9 stops).
        if (e.Key == System.Windows.Input.Key.Escape && _vm.State != AppState.Recording)
            _vm.HideTrajectoryOverlay();
        base.OnPreviewKeyDown(e);
    }

    // Flat step row click → select that step (sets SelectedStep and its owning Operation).
    private void StepRow_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Core.ActionStep step)
            _vm.SelectStepCommand.Execute(step);
        e.Handled = true; // stop bubbling so the Operation-card click doesn't also fire
    }

    // 🎬 operation header click → preview its playback trajectory in the overlay.
    private void OperationCard_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Operation op)
            _vm.ViewTrajectoryCommand.Execute(op);
    }

    // 属性面板编辑（X/Y/宽/高/延迟/运动…）离开字段时，把改动自动写回该 step 所属操作的文件。
    // DataContext 是面板当前显示的 ActionStep；用 OwnerOf 找它真正所属的 operation（可能与
    // SelectedOperation 不同——用户点了别的操作卡片时，属性面板的 step 未必属于当前选中操作）。
    private void StepProps_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Core.ActionStep step)
            _vm.AutoSaveEditedOperation(_vm.OwnerOf(step));
    }

    // Switching tabs (e.g. Play → Record) counts as a focus change: hide the overlay.
    // SelectionChanged bubbles up from inner Selectors (ComboBox in the property panel, DataGrid on
    // the record page) — ignore those so changing a dropdown doesn't accidentally toggle the overlay.
    private void TabControl_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (sender is not System.Windows.Controls.TabControl tc) return;
        if (e.Source is not System.Windows.Controls.TabControl) return;
        if (tc.SelectedIndex == 0) _vm.ShowRecordingOverlay(); // Record tab: show current recording
        else _vm.HideTrajectoryOverlay();                      // other tabs: hide
    }

    // 导入语言包：文件对话框选 .json → VM 校验+复制+合并，下拉框刷新。
    private void ImportLanguage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = Loc.T("dialog.importLangFilter") };
        if (dlg.ShowDialog() == true)
            _vm.ImportLanguageFrom(dlg.FileName);
    }

    // 导出翻译模板：英文 key 全部留空，翻译者填值后导入即可成为新语言。
    private void ExportTemplate_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = Loc.T("dialog.importLangFilter"),
            FileName = "my-language.json",
        };
        if (dlg.ShowDialog() == true)
            _vm.ExportTemplateTo(dlg.FileName);
    }
}
