using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using AutoMouse.Localization;
using Xunit;

namespace AutoMouse.Tests;

/// <summary>Verifies {loc:Localize} returns a binding that resolves the localized value and
/// hot-switches when SetCulture raises PropertyChanged("Item[]"). We build the binding and apply it
/// to a host DependencyObject via BindingOperations (mirroring what the XAML loader does), then
/// assert initial resolution + live update on switch — and that the same mechanism covers the
/// {loc:Localize key, Arg0={Binding}} MultiBinding path (op.nodeCount).
///
/// A custom DependencyObject (not FrameworkElement) needs no InputManager; we drive it on an
/// STA thread that owns a Dispatcher and pump frames so async binding updates land before asserts
/// (no need for xUnit.StaFact — xUnit v3 migration is out of scope).</summary>
public class LocalizeExtensionTests
{
    /// <summary>Minimal host: a DependencyObject owning a single string dependency property.
    /// BindingOperations.SetBinding attaches the LocalizeExtension binding here.</summary>
    private sealed class HostObject : DependencyObject
    {
        public static readonly DependencyProperty ValueProperty =
            DependencyProperty.Register(nameof(Value), typeof(string), typeof(HostObject),
                new PropertyMetadata(""));
        public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    }

    /// <summary>INPC source exposing a Count, to feed {loc:Localize op.nodeCount, Arg0={Binding Count}}.</summary>
    private sealed class CountSource : INotifyPropertyChanged
    {
        private int _count;
        public int Count { get => _count; set { _count = value; Pc(nameof(Count)); } }
        public event PropertyChangedEventHandler? PropertyChanged;
        private void Pc(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }

    /// <summary>Single-key binding resolves the built-in English value for the key.</summary>
    [Fact]
    public void Single_Key_Binding_Resolves_English_Value()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();
            var host = new HostObject();
            var binding = new LocalizeExtension("app.title").BuildBinding();
            BindingOperations.SetBinding(host, HostObject.ValueProperty, binding);
            DrainDispatcher();
            Assert.Equal("AutoMouse — Mouse Automation", host.Value);
        });
    }

    /// <summary>Core hot-switch proof: after SetCulture, the bound value updates to the new culture.
    /// This is what makes the whole UI switch live — the same binding WPF applies in XAML.</summary>
    [Fact]
    public void Single_Key_Binding_Hot_Switches_On_SetCulture()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();
            var host = new HostObject();
            BindingOperations.SetBinding(host, HostObject.ValueProperty,
                new LocalizeExtension("app.title").BuildBinding());
            DrainDispatcher();
            Assert.Contains("Mouse Automation", host.Value);

            LocalizationService.Instance.SetCulture("zh-CN");
            DrainDispatcher();
            Assert.Contains("鼠标自动化", host.Value);

            ResetCultureToEn();
        });
    }

    /// <summary>Arg-formatted keys (op.nodeCount) use an explicit MultiBinding + LocalizeConverter in
    /// XAML — a MarkupExtension CLR property cannot receive a {Binding}, so the arg path can't live
    /// inside {loc:Localize}. This is the exact XAML construct, applied via BindingOperations: the
    /// template (values[0], bound to the service indexer) formats with the bound count and reformats
    /// live when the language changes.</summary>
    [Fact]
    public void MultiBinding_Formats_And_Hot_Switches()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();
            var src = new CountSource { Count = 7 };
            var host = new HostObject();
            var multi = new MultiBinding { Converter = LocalizeConverter.Instance, ConverterParameter = "op.nodeCount" };
            multi.Bindings.Add(new Binding("[op.nodeCount]") { Source = LocalizationService.Instance });
            multi.Bindings.Add(new Binding(nameof(CountSource.Count)) { Source = src });
            BindingOperations.SetBinding(host, HostObject.ValueProperty, multi);
            DrainDispatcher();
            Assert.Equal("7 nodes", host.Value);

            LocalizationService.Instance.SetCulture("zh-CN");
            DrainDispatcher();
            Assert.Equal("7 个节点", host.Value);

            ResetCultureToEn();
        });
    }

    /// <summary>When the arg source changes, the converter reformats (stays in sync with the data,
    /// not just the language).</summary>
    [Fact]
    public void MultiBinding_Reformats_When_Source_Changes()
    {
        RunOnDispatcherThread(() =>
        {
            EnsureServiceInitialized();
            ResetCultureToEn();
            var src = new CountSource { Count = 3 };
            var host = new HostObject();
            var multi = new MultiBinding { Converter = LocalizeConverter.Instance, ConverterParameter = "op.nodeCount" };
            multi.Bindings.Add(new Binding("[op.nodeCount]") { Source = LocalizationService.Instance });
            multi.Bindings.Add(new Binding(nameof(CountSource.Count)) { Source = src });
            BindingOperations.SetBinding(host, HostObject.ValueProperty, multi);
            DrainDispatcher();
            Assert.Equal("3 nodes", host.Value);

            src.Count = 12;
            DrainDispatcher();
            Assert.Equal("12 nodes", host.Value);

            ResetCultureToEn();
        });
    }

    // ---------- helpers ----------

    private static void EnsureServiceInitialized() => LocalizationService.Instance.Initialize();

    /// <summary>Singleton carries culture across tests; bounce through zh-CN so the early-return guard
    /// in SetCulture does not skip when current is already en.</summary>
    private static void ResetCultureToEn()
    {
        if (LocalizationService.Instance.CurrentCulture == "en")
            LocalizationService.Instance.SetCulture("zh-CN");
        LocalizationService.Instance.SetCulture("en");
    }

    private static void RunOnDispatcherThread(Action body)
    {
        Exception? captured = null;
        var thread = new Thread(() =>
        {
            var d = Dispatcher.CurrentDispatcher;
            var frame = new DispatcherFrame();
            d.BeginInvoke(new Action(() =>
            {
                try { body(); }
                catch (Exception ex) { captured = ex; }
                finally { frame.Continue = false; }
            }), DispatcherPriority.Normal);
            Dispatcher.PushFrame(frame);
            DrainDispatcher();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (captured is not null) throw captured;
    }

    /// <summary>Drain pending DispatcherOperations so async binding updates run before asserts.</summary>
    private static void DrainDispatcher()
    {
        var d = Dispatcher.CurrentDispatcher;
        d.Invoke(new Action(() => { }), DispatcherPriority.Send);
        d.Invoke(new Action(() => { }), DispatcherPriority.ApplicationIdle);
    }
}
