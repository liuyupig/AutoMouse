using System.Windows;
using System.Windows.Interop;
using AutoMouse.ViewModels;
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
}
