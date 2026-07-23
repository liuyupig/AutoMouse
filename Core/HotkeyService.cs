using System.Windows.Interop;
using AutoMouse.Win32;

namespace AutoMouse.Core;

public enum HotkeyAction { RecordToggle, Play, EmergencyStop }

public sealed class HotkeyService : IDisposable
{
    private IntPtr _hwnd;
    private HwndSource? _source;
    private readonly Dictionary<int, HotkeyAction> _map = new();

    public event Action<HotkeyAction>? Triggered;

    public void Attach(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    public void RegisterDefaults()
    {
        Register(1, 0, Win32Constants.VK_F9, HotkeyAction.RecordToggle);
        Register(2, 0, Win32Constants.VK_F10, HotkeyAction.Play);
        Register(3, 0, Win32Constants.VK_F12, HotkeyAction.EmergencyStop);
    }

    private void Register(int id, uint modifiers, uint key, HotkeyAction action)
    {
        _map[id] = action;
        NativeMethods.RegisterHotKey(_hwnd, id, modifiers, key);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Constants.WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_map.TryGetValue(id, out var action))
                Triggered?.Invoke(action);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var id in _map.Keys)
            NativeMethods.UnregisterHotKey(_hwnd, id);
        _map.Clear();
        _source?.RemoveHook(WndProc);
        _source = null;
    }
}
