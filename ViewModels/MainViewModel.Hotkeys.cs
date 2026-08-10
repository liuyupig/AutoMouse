using System;
using AutoMouse.Core;

namespace AutoMouse.ViewModels;

/// <summary>热键：F9 录制/暂停、F10 播放/停止、F12 紧急停止（WndProc 已在 UI 线程）。</summary>
public partial class MainViewModel
{
    public void AttachHotkeys(IntPtr hwnd)
    {
        _hotkeys.Attach(hwnd);
        _hotkeys.RegisterDefaults();
    }

    private void OnHotkey(HotkeyAction action)
    {
        // WndProc runs on the UI thread already.
        switch (action)
        {
            case HotkeyAction.RecordToggle:
                if (State == AppState.Idle) ToggleRecordCommand.Execute(null);
                else TogglePauseCommand.Execute(null);
                break;
            case HotkeyAction.Play:
                if (State == AppState.Playing) EmergencyStopCommand.Execute(null);
                else PlayCommand.Execute(null);
                break;
            case HotkeyAction.EmergencyStop: EmergencyStopCommand.Execute(null); break;
        }
    }
}
