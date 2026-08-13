using System.Collections.Generic;
using System.Linq;
using AutoMouse.Localization;
using AutoMouse.Persistence;

namespace AutoMouse.ViewModels;

/// <summary>语言切换：把内置语言包 + %AppData%/AutoMouse/langs/ 下自动检测到的外部语言包
/// 暴露给标题栏下拉框。CurrentCulture 双向绑定——切换即落盘 AppSettings.Language，SetCulture
/// raise "Item[]" 会让全部 {loc:Localize} 绑定即时刷新。导入/导出 UI 已移除：要新增语言，
/// 直接把符合 LanguagePack schema 的 .json 放进 langs/，下次启动 ReloadExternal 自动列出。</summary>
public partial class MainViewModel
{
    /// <summary>下拉框数据源：把 service 的元组列表投影成可被 WPF 绑定的 record。</summary>
    public IReadOnlyList<CultureOption> AvailableCultures
        => LocalizationService.Instance.AvailableCultures
            .Select(c => new CultureOption(c.Culture, c.DisplayName))
            .ToList();

    /// <summary>当前语言。ComboBox SelectedValue 双向绑定：用户选择 → SetCulture + 落盘 + 通知。
    /// 读回 SetCulture 后的实际 culture（未知 culture 会回退 en），避免把无效值写进设置。</summary>
    public string CurrentCulture
    {
        get => LocalizationService.Instance.CurrentCulture;
        set
        {
            var previous = LocalizationService.Instance.CurrentCulture;
            LocalizationService.Instance.SetCulture(value);
            var actual = LocalizationService.Instance.CurrentCulture;
            if (actual == previous) return;
            var settings = AppSettingsStore.Load();
            settings.Language = actual;
            AppSettingsStore.Save(settings);
            OnPropertyChanged(nameof(CurrentCulture));
        }
    }
}
