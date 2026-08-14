# Language Directory Inside the App Folder — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** External language packs are auto-detected from a `langs\` folder next to the exe instead of `%AppData%\AutoMouse\langs\`.

**Architecture:** `LocalizationService.LangDir` changes from an expression derived off `AppSettingsStore.AppDataRoot` to a settable static property defaulting to `AppContext.BaseDirectory\langs` (internal setter for test redirection only). Load/merge/fallback logic is untouched; only the directory moves. Tests redirect `LangDir` directly instead of `AppDataRoot`.

**Tech Stack:** WPF net10.0-windows, xUnit, existing codebase (no new dependencies).

## Global Constraints

- Settings (`settings.json`) and scripts stay in `%AppData%\AutoMouse` — language files only.
- Load order and rules unchanged: built-in embedded packs first, then `LangDir` scan; external pack with the same `culture` overrides the built-in; malformed files skipped.
- `ReloadExternal()` only reads `LangDir`; nothing in the runtime path writes to the exe folder.
- Code comments stay in Chinese (existing convention).
- All 227 existing tests must keep passing.
- `InternalsVisibleTo("AutoMouse.Tests")` is already set — tests can use `internal` members.
- Work happens on a new branch `feat/langdir` cut from `master`.
- Commit messages: English `type: subject` + Chinese body (existing convention).

---

## Task 1: LangDir → exe directory + test redirection

**Files:**
- Modify: `Localization/LocalizationService.cs:82-83` (the `LangDir` property)
- Modify: `Localization/LocalizationService.cs:8` (drop `using AutoMouse.Persistence;`)
- Test: `AutoMouse.Tests/LocalizationServiceTests.cs` (the `ExternalPackTests` class)

**Interfaces:**
- Consumes: nothing new.
- Produces: `internal static string LocalizationService.LangDir { get; set; }` — default `Path.Combine(AppContext.BaseDirectory, "langs")`. `ReloadExternal()`, `ImportLanguage()`, `ExportTemplate()` signatures unchanged.

- [ ] **Step 1: Create the branch**

```bash
git checkout -b feat/langdir master
```

- [ ] **Step 2: Update the tests (they redirect via LangDir now)**

In `AutoMouse.Tests/LocalizationServiceTests.cs`, replace the header of the `ExternalPackTests` class — the collection attribute, `TempLangDir()`, and `WritePackToLangs()` — with:

```csharp
/// <summary>xUnit serializes tests in the same collection. These tests redirect the shared static
/// LocalizationService.LangDir; running them concurrently corrupts each other's temp paths.
/// Pinning them to one collection removes the race without touching product code.</summary>
[Collection("LangDir")]
public class ExternalPackTests
{
    private static readonly string DefaultLangDir =
        Path.Combine(AppContext.BaseDirectory, "langs");

    private static string TempLangDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"am-lang-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        LocalizationService.LangDir = dir;   // internal setter; the dir IS the langs folder now
        return dir;
    }

    // Packs live directly in LangDir ({culture}.json); ReloadExternal scans LangDir\*.json.
    private static void WritePackToLangs(string langDir, string culture, string display, Dictionary<string, string> keys)
    {
        var pack = new LanguagePack { Culture = culture, DisplayName = display, Keys = keys };
        File.WriteAllText(Path.Combine(langDir, culture + ".json"),
            JsonSerializer.Serialize(pack));
    }
```

In every `finally` block of the class (4 occurrences), replace:

```csharp
            AppSettingsStore_AppDataRoot_Reset();
```

with:

```csharp
            LocalizationService.LangDir = DefaultLangDir;
```

In `ImportLanguage_Validates_And_Copies`, the copied-file assertion changes from the `langs` subfolder to the redirected dir itself:

```csharp
            Assert.True(File.Exists(Path.Combine(dir, "tlh.json")));
```

Delete the now-unused helper at the bottom of the class:

```csharp
    private static void AppSettingsStore_AppDataRoot_Reset()
        => AppSettingsStore.AppDataRoot =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoMouse");
```

And delete the now-unused `using AutoMouse.Persistence;` at the top of the file (line 5).

- [ ] **Step 3: Run tests to verify they fail**

Run: `dotnet test AutoMouse.sln --filter "FullyQualifiedName~ExternalPackTests"`
Expected: compile FAIL — `LocalizationService.LangDir` has no setter (`CS0200` property or indexer has no setter / assignment target).

- [ ] **Step 4: Change LangDir**

In `Localization/LocalizationService.cs`, replace lines 82-83:

```csharp
    public static string LangDir => Path.Combine(
        AppSettingsStore.AppDataRoot, "langs");
```

with:

```csharp
    /// <summary>外部语言包目录：exe 同级的 langs 文件夹(便携式——拷走整个软件目录即带走语言)。
    /// internal set 仅供测试重定向；运行路径只读不写。</summary>
    internal static string LangDir { get; set; } =
        Path.Combine(AppContext.BaseDirectory, "langs");
```

Also delete line 8 `using AutoMouse.Persistence;` (no longer referenced — verify nothing else in the file uses the `AutoMouse.Persistence` namespace; it doesn't, only `LangDir` did).

- [ ] **Step 5: Run the class tests to verify they pass**

Run: `dotnet test AutoMouse.sln --filter "FullyQualifiedName~ExternalPackTests"`
Expected: PASS (5 tests).

- [ ] **Step 6: Run the full suite**

Run: `dotnet test AutoMouse.sln`
Expected: PASS, 227 total, 0 failures.

- [ ] **Step 7: Commit**

```bash
git add Localization/LocalizationService.cs AutoMouse.Tests/LocalizationServiceTests.cs
git commit -m "feat(i18n): language packs load from langs\\ next to the exe

LangDir 从 AppDataRoot 派生改为可重定向 static 属性,默认
AppContext.BaseDirectory\\langs(便携式,拷目录即带走语言)。
测试改为直接重定向 LangDir,不再碰 AppSettingsStore.AppDataRoot;
加载/合并/覆盖/回退逻辑不变。"
```

---

## Task 2: README language-section update (en + zh)

**Files:**
- Modify: `README.md:44`
- Modify: `README.zh-CN.md:44`

**Interfaces:** none (docs only).

- [ ] **Step 1: Update `README.md` line 44**

Replace:

```markdown
The UI defaults to English and remembers your choice. Switch language from the dropdown in the title bar. To add a language, drop a language-pack `.json` (matching the built-in pack schema, with a `displayName`) into `%AppData%/AutoMouse/langs/` — it is detected and listed in the dropdown automatically on the next launch.
```

with:

```markdown
The UI defaults to English and remembers your choice. Switch language from the dropdown in the title bar. To add a language, drop a language-pack `.json` (matching the built-in pack schema, with a `displayName`) into the `langs` folder next to `AutoMouse.exe` — it is detected and listed in the dropdown automatically on the next launch.
```

- [ ] **Step 2: Update `README.zh-CN.md` line 44**

Replace:

```markdown
界面默认英文并记住你的选择。在标题栏的下拉框切换语言。要新增语言，把符合内置包格式（含 `displayName`）的语言包 `.json` 放进 `%AppData%/AutoMouse/langs/`，下次启动会自动检测并出现在下拉框里。
```

with:

```markdown
界面默认英文并记住你的选择。在标题栏的下拉框切换语言。要新增语言，把符合内置包格式（含 `displayName`）的语言包 `.json` 放进 `AutoMouse.exe` 旁边的 `langs` 文件夹，下次启动会自动检测并出现在下拉框里。
```

- [ ] **Step 3: Verify no stale mentions remain**

Run: `grep -rn "AppData.*langs" README.md README.zh-CN.md`
Expected: no output.

- [ ] **Step 4: Commit**

```bash
git add README.md README.zh-CN.md
git commit -m "docs(i18n): README points to langs\\ next to the exe

英/中 README 的「语言」一节同步：外部语言包目录改为 exe 同级
langs 文件夹,不再提 %AppData%/AutoMouse/langs/。"
```

---

## Self-Review Notes

- **Spec coverage:** LangDir property + Persistence decoupling (Task 1), test redirection (Task 1 Step 2), README en/zh (Task 2), Program-Files note is informational only (no code), out-of-scope items untouched. Spec says "No new test cases needed" — honored.
- **Placeholder scan:** none; every step has exact code or exact search/replace pairs.
- **Type consistency:** `LangDir` is `internal static string { get; set; }` in Task 1 Steps 2 and 4 — matches. `DefaultLangDir` used in every `finally` matches its declaration. Test count 5 in `ExternalPackTests` matches the current file (Loaded/Listed, Validates/Copies, Rejects, Export, Partial-fallback).
