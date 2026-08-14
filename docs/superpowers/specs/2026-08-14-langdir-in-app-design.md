# Language Directory Inside the App Folder — Design

**Date:** 2026-08-14
**Status:** Approved

## Goal

External language packs are auto-detected from a `langs\` folder **next to the exe** instead of `%AppData%\AutoMouse\langs\`. Everything else (settings location, load order, merge/fallback rules, hot-switch) is unchanged.

## Motivation

The app is used portably (folder copy / `dotnet run`). Keeping custom language packs beside the executable makes the folder self-contained: copy the folder, carry your languages with it. No import UI is needed — drop a JSON into `langs\` and restart.

## Design

### LangDir

`LocalizationService.LangDir` becomes a settable static property:

```csharp
internal static string LangDir { get; set; } =
    Path.Combine(AppContext.BaseDirectory, "langs");
```

- `AppContext.BaseDirectory` is the exe directory; reliable under normal and single-file publish.
- `internal set` exists solely for test isolation (`InternalsVisibleTo("AutoMouse.Tests")` is already in place).
- `LocalizationService` no longer depends on `AutoMouse.Persistence` for this path.

### Everything downstream unchanged

`ReloadExternal()`, `ImportLanguage()`, `ExportTemplate()` keep their logic; only the directory `LangDir` points to moves:

- `ReloadExternal()` — reads `langs\*.json`; malformed files are skipped; external pack with the same `culture` overrides the built-in pack.
- `ImportLanguage()` — copies into `langs\{culture}.json` (code-level use only; UI was removed).
- `ExportTemplate()` — writes to a user-chosen path; unaffected.

### Program Files note

Installed under `Program Files`, reads from `langs\` still work (all users have read access). Writes (`ImportLanguage`) would require elevation, but the import UI no longer exists, so no runtime path writes to the exe folder. `settings.json` stays in `%AppData%\AutoMouse`, which is always user-writable.

## Testing

`ExternalPackTests` redirect via the new setter instead of `AppSettingsStore.AppDataRoot`:

```csharp
LocalizationService.LangDir = tempDir;
try { ... }
finally { LocalizationService.LangDir = Path.Combine(AppContext.BaseDirectory, "langs"); }
```

The AppData-reset helpers those tests currently use go away. No new test cases needed — existing ones (external load/listed, import validates/copies, import rejects invalid, export template) cover the behavior; only the redirect mechanism changes.

## Docs

`README.md` and `README.zh-CN.md`: update the Language section — packs live in a `langs` folder next to the executable (not `%AppData%/AutoMouse/langs/`).

## Out of Scope

- Settings/scripts stay in `%AppData%\AutoMouse` (user chose language-files-only).
- No import/export UI restoration.
- No migration of existing `%AppData%\AutoMouse\langs\` packs (feature shipped days ago; nothing to migrate in practice).
