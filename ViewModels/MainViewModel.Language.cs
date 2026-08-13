using System.Collections.Generic;
using System.IO;
using System.Linq;
using AutoMouse.Localization;
using AutoMouse.Persistence;

namespace AutoMouse.ViewModels;

/// <summary>语言切换：暴露可用语言与当前语言给播放页下拉框，处理导入/导出语言包。
/// CurrentCulture 双向绑定下拉框——切换即落盘 AppSettings.Language，SetCulture raise "Item[]"
/// 会让全部 {loc:Localize} 绑定即时刷新。</summary>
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

    /// <summary>导入语言包：校验 + 复制到 langs/ + 合并。刷新下拉框并提示结果。</summary>
    internal void ImportLanguageFrom(string path)
    {
        if (LocalizationService.Instance.ImportLanguage(path))
            Status = Loc.T("status.langImported", Path.GetFileNameWithoutExtension(path));
        else
            Status = Loc.T("status.langImportFail");
        OnPropertyChanged(nameof(AvailableCultures));
    }

    /// <summary>导出英文 key 空值模板到指定路径，供翻译。</summary>
    internal void ExportTemplateTo(string path)
    {
        LocalizationService.Instance.ExportTemplate(path);
        Status = Loc.T("status.langExported", path);
    }
}
