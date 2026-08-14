[中文](README.zh-CN.md) | English

---

# AutoMouse

A Windows mouse-automation tool: record a sequence of mouse actions and replay them on demand, with manual editing, looping, speed control, and global hotkeys.

## Requirements
- Windows 10/11
- .NET 10 SDK

## Build & Run
```bash
dotnet build AutoMouse.sln
dotnet run --project AutoMouse
```

## Tests
```bash
dotnet test AutoMouse.Tests
```

## Usage

The main window has two toolbars across the top: **Record/Edit** (record toggle, finish edit, clear, add wait, delete selected, move up/down, save/load) and **Play** (play, emergency stop, loop count, speed). Below is a step table where each action can be edited directly.

1. **F9** to start recording: left/right/middle clicks, double-clicks, drags, and scroll wheel are captured (**plain mouse movement is not recorded**). Press **F9** again to stop.
2. After stopping, an **adjust phase** opens: semi-transparent rectangles appear on top of the screen (one per anchor) with connectors between neighbors. **Drag a rectangle body to move it, drag a corner handle to resize** (other areas click through to the desktop). Click «✓ Finish Edit» to exit.
3. You can also edit coordinates, **Delay(ms)** and **Max delay** in the step table (they form a random range; playback picks uniformly in `[Delay, MaxDelay]`; if empty or `< Delay`, the fixed `Delay` is used); choose how the cursor reaches each step via the **Move** column — **Straight** (linear interpolation) or **Human** (jittered human-like curve, default). You can also add/remove steps, reorder, and insert waits.
4. On the **Play** toolbar set loop count and speed, then **F10** to play: the cursor travels to each landing point in the row's Move mode, landing at a random spot inside the target rectangle — so each loop lands slightly differently.
5. **F12** for emergency stop anytime (stops both playback and recording).
6. Save/load `.json` scripts (including rectangle targets). The **Save…** dialog's default filename is generated from the **non-wait step count** and the current time, e.g. `macro-5steps-20260725-1430.json`; older single-point scripts load compatibly.

## Default Hotkeys
| Key | Action |
|-----|--------|
| F9  | Record toggle |
| F10 | Play |
| F12 | Emergency stop |

## Language

The UI defaults to English and remembers your choice. Switch language from the dropdown in the title bar. To add a language, drop a language-pack `.json` (matching the built-in pack schema, with a `displayName`) into the `langs` folder next to `AutoMouse.exe` — it is detected and listed in the dropdown automatically on the next launch.

## Architecture
See `docs/superpowers/specs/2026-07-23-automouse-design.md`.
