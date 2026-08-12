using System.Globalization;
using System.Threading;
using System.Windows;
using AutoMouse.Localization;
using AutoMouse.Persistence;

namespace AutoMouse;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // i18n must initialize BEFORE any XAML renders so {loc:Localize} resolves correctly.
        var svc = LocalizationService.Instance;
        svc.Initialize();
        svc.ReloadExternal();
        var lang = AppSettingsStore.Load().Language;
        svc.SetCulture(lang);
        Thread.CurrentThread.CurrentUICulture = new CultureInfo(lang);
        CultureInfo.DefaultThreadCurrentUICulture = Thread.CurrentThread.CurrentUICulture;
        base.OnStartup(e);
    }
}
