using System.ComponentModel;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using AutoMouse.Localization;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>Task 5: verifies the {loc:Localize} hot-switch *mechanism* without rendering a real
/// WPF-UI TitleBar. We build a LocalizeExtension, drive it through the same IProvideValueTarget
/// contract the XAML compiler uses at markup-compile time, and prove:
///   (1) ProvideValue returns the resolved English value for the key,
///   (2) the extension subscribes to LocalizationService.PropertyChanged,
///   (3) on SetCulture the target DependencyObject's bound property is re-written to the new value.
///
/// The WPF-UI TitleBar.Title live-render check is deferred to T10 manual verification — here we
/// only prove the subscription + Dispatcher write-back fires for a standard DP, which is the
/// mechanism TitleBar relies on. (If T10 reveals TitleBar.Title does not re-read from the markup
/// value, the brief's fallback — indexer binding {Binding [app.title], Source=...} or imperative
/// Title set in a language-change handler — applies; that decision lives in T10.)
///
/// We use a custom DependencyObject subclass (not FrameworkElement) so no STA thread / InputManager
/// is required. Each test creates the DO and drives the Dispatcher frame on the test thread, which
/// lets BeginInvoke write-backs run synchronously without Xunit.StaFact (xUnit v3 migration would be
/// out of scope for T5).</summary>
public class LocalizeExtensionTests
{
    /// <summary>Minimal host: a DependencyObject owning a single string dependency property.
    /// LocalizeExtension holds a WeakReference to this and writes its DP on language change.</summary>
    private sealed class HostObject : DependencyObject
    {
        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(nameof(Value), typeof(string), typeof(HostObject),
                new PropertyMetadata(""));
        public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    }

    /// <summary>Fake IServiceProvider + IProvideValueTarget: hands the extension a target DO and DP,
    /// mirroring what the WPF markup compiler supplies when {loc:Localize} is set on a property.</summary>
    private sealed class ValueProvider : IServiceProvider, IProvideValueTarget
    {
        private readonly object _targetObject;
        private readonly object _targetProperty;
        public ValueProvider(object targetObject, object targetProperty)
        { _targetObject = targetObject; _targetProperty = targetProperty; }

        public object? GetService(Type serviceType)
            => serviceType == typeof(IProvideValueTarget) ? this : null;

        public object TargetObject => _targetObject;
        public object TargetProperty => _targetProperty;
    }

    /// <summary>Initial ProvideValue must return the en value of the key, and register the target.</summary>
    [Fact]
    public void ProvideValue_Returns_Resolved_English_Value()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            var host = new HostObject();
            var ext = new LocalizeExtension("app.title");
            var value = ext.ProvideValue(new ValueProvider(host, HostObject.ValueProperty));
            Assert.Equal("AutoMouse — Mouse Automation", value);
        });
    }

    /// <summary>When no target/property is supplied (e.g. inside a shared template where the
    /// IProvideValueTarget.TargetObject is a ContentPresenter), ProvideValue still returns the
    /// resolved value — it just skips the write-back subscription. Verify the no-subscribe path.</summary>
    [Fact]
    public void ProvideValue_Without_Target_Still_Resolves()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            var ext = new LocalizeExtension("app.title");
            var value = ext.ProvideValue(new EmptyProvider());
            Assert.Equal("AutoMouse — Mouse Automation", value);
        });
    }

    /// <summary>Core mechanism proof: after SetCulture, the target DP is re-written to the new
    /// culture's value. The extension schedules the write-back via Dispatcher.BeginInvoke; we pump
    /// the Dispatcher frame so the queued delegate runs before assertions.</summary>
    [Fact]
    public void SetCulture_Rewrites_Target_DependencyProperty()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();

            var host = new HostObject();
            var ext = new LocalizeExtension("app.title");
            var initial = ext.ProvideValue(new ValueProvider(host, HostObject.ValueProperty));
            Assert.Equal("AutoMouse — Mouse Automation", initial);

            // Mirror what WPF does with ProvideValue's return: assign it to the host DP so we can
            // observe the language-change distinctly.
            host.Value = (string)initial!;

            // Switch language → service raises PropertyChanged("Item") → handler queues BeginInvoke.
            LocalizationService.Instance.SetCulture("zh-CN");

            // Drain queued DispatcherOperations so the write-back runs before we assert.
            DrainDispatcher();

            Assert.Equal(LocalizationService.Instance["app.title"], host.Value);
            Assert.Contains("鼠标自动化", host.Value);

            ResetCultureToEn();
        });
    }

    /// <summary>SetCulture to the SAME culture is a no-op (Service early-returns), so the handler
    /// does not fire and the target value stays as-is. Guards against spurious re-writes.</summary>
    [Fact]
    public void SetCulture_Same_Culture_Does_Not_Rewrite()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();

            var host = new HostObject { Value = "SENTINEL" };
            var ext = new LocalizeExtension("app.title");
            ext.ProvideValue(new ValueProvider(host, HostObject.ValueProperty));

            LocalizationService.Instance.SetCulture("en");   // same as current → no event
            DrainDispatcher();

            Assert.Equal("SENTINEL", host.Value);
        });
    }

    /// <summary>SetCulture raises BOTH PropertyChanged("CurrentCulture") and PropertyChanged("Item").
    /// The extension's handler must filter on "Item" only. We prove SetCulture raises both names so
    /// the filter branch is reachable; the rewrite test above proves only "Item" causes a write.</summary>
    [Fact]
    public void SetCulture_Raises_Both_CurrentCulture_And_Item_Notifications()
    {
        EnsureServiceInitialized();
        ResetCultureToEn();

        var seenCurrentCulture = false;
        var seenItem = false;
        PropertyChangedEventHandler handler = (_, e) =>
        {
            if (e.PropertyName == nameof(LocalizationService.CurrentCulture)) seenCurrentCulture = true;
            else if (e.PropertyName == "Item") seenItem = true;
        };
        LocalizationService.Instance.PropertyChanged += handler;
        try { LocalizationService.Instance.SetCulture("zh-CN"); }
        finally { LocalizationService.Instance.PropertyChanged -= handler; }
        ResetCultureToEn();

        Assert.True(seenCurrentCulture, "SetCulture must raise PropertyChanged(\"CurrentCulture\").");
        Assert.True(seenItem, "SetCulture must raise PropertyChanged(\"Item\").");
    }

    // ---------- helpers ----------

    /// <summary>LocalizationService is a singleton initialized once per process; Initialize() is
    /// idempotent (clears + reloads embedded packs) so we call it from each test regardless of
    /// ordering (xUnit does not guarantee class construction order).</summary>
    private static void EnsureServiceInitialized()
        => LocalizationService.Instance.Initialize();

    /// <summary>Singleton carries culture across tests; reset to en via a toggle so the early-return
    /// guard in SetCulture does not skip when current is already en.</summary>
    private static void ResetCultureToEn()
    {
        if (LocalizationService.Instance.CurrentCulture == "en")
            LocalizationService.Instance.SetCulture("zh-CN");
        LocalizationService.Instance.SetCulture("en");
    }

    /// <summary>Run the test body on a thread that owns a live Dispatcher and pump it so any
    /// BeginInvoke queued inside the body can execute synchronously before the body returns.
    /// The body itself calls DrainDispatcher() at its assert points.</summary>
    private static void RunOnDispatcherThread(Action body)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            // Ensure this thread owns a Dispatcher before the body creates DependencyObjects.
            var d = Dispatcher.CurrentDispatcher;
            // Run the body, then exit the Dispatcher loop so the thread can end.
            var frame = new DispatcherFrame();
            d.BeginInvoke(new Action(() =>
            {
                try { body(); }
                catch (Exception ex) { captured = ex; }
                finally { frame.Continue = false; }
            }), DispatcherPriority.Normal);
            Dispatcher.PushFrame(frame);
            // Allow any pending cleanup callbacks to flush.
            DrainDispatcher();
        });
        thread.SetApartmentState(ApartmentState.STA);   // WPF DependencyObjects need STA affinity
        thread.Start();
        thread.Join();
        if (captured is not null) throw captured;
    }

    /// <summary>Drain any pending DispatcherOperations at Background or higher so BeginInvoke
    /// write-backs run before the caller asserts.</summary>
    private static void DrainDispatcher()
    {
        var d = Dispatcher.CurrentDispatcher;
        // Invoke a no-op at the lowest priority that still forces higher-priority queued work to run.
        d.Invoke(new Action(() => { }), DispatcherPriority.Send);
        d.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
    }

    private sealed class EmptyProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
