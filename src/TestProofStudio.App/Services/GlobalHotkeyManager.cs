using System.Windows.Input;
using System.Windows.Interop;

namespace TestProofStudio.App.Services;

public sealed class GlobalHotkeyManager : IDisposable
{
    public const int CaptureHotkeyId = 9001;
    public const int PassHotkeyId = 9002;
    public const int FailHotkeyId = 9003;
    public const int BlockedHotkeyId = 9004;

    private HwndSource? _source;
    private IntPtr _hwnd;
    private readonly List<int> _registeredIds = [];

    public event Action? CaptureTriggered;
    public event Action? PassTriggered;
    public event Action? FailTriggered;
    public event Action? BlockedTriggered;

    public bool Initialize(IntPtr hwnd, string modifiersText, string keyText)
    {
        Dispose();
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        if (_source is null)
        {
            return false;
        }

        _source.AddHook(WndProc);

        var ok = RegisterParsedHotkey(CaptureHotkeyId, modifiersText, keyText);
        // Optional quick verdict hotkeys (Ctrl+Shift+1/2/3)
        _ = TryRegister(PassHotkeyId, Win32Interop.HotkeyModifiers.Control | Win32Interop.HotkeyModifiers.Shift | Win32Interop.HotkeyModifiers.NoRepeat, Key.D1);
        _ = TryRegister(FailHotkeyId, Win32Interop.HotkeyModifiers.Control | Win32Interop.HotkeyModifiers.Shift | Win32Interop.HotkeyModifiers.NoRepeat, Key.D2);
        _ = TryRegister(BlockedHotkeyId, Win32Interop.HotkeyModifiers.Control | Win32Interop.HotkeyModifiers.Shift | Win32Interop.HotkeyModifiers.NoRepeat, Key.D3);
        return ok;
    }

    public bool RebindCaptureHotkey(string modifiersText, string keyText)
    {
        if (_hwnd == IntPtr.Zero) return false;
        if (_registeredIds.Remove(CaptureHotkeyId))
        {
            Win32Interop.UnregisterHotKey(_hwnd, CaptureHotkeyId);
        }
        return RegisterParsedHotkey(CaptureHotkeyId, modifiersText, keyText);
    }

    private bool RegisterParsedHotkey(int id, string modifiersText, string keyText)
    {
        var mods = Win32Interop.HotkeyModifiers.NoRepeat;
        foreach (var token in modifiersText.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || token.Equals("Control", StringComparison.OrdinalIgnoreCase))
                mods |= Win32Interop.HotkeyModifiers.Control;
            else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                mods |= Win32Interop.HotkeyModifiers.Shift;
            else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                mods |= Win32Interop.HotkeyModifiers.Alt;
        }

        if (!Enum.TryParse<Key>(keyText, ignoreCase: true, out var key))
        {
            key = Key.S;
        }

        return TryRegister(id, mods, key);
    }

    private bool TryRegister(int id, Win32Interop.HotkeyModifiers mods, Key key)
    {
        var vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (Win32Interop.RegisterHotKey(_hwnd, id, (uint)mods, vk))
        {
            _registeredIds.Add(id);
            return true;
        }
        return false;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY)
        {
            var id = wParam.ToInt32();
            switch (id)
            {
                case CaptureHotkeyId:
                    CaptureTriggered?.Invoke();
                    handled = true;
                    break;
                case PassHotkeyId:
                    PassTriggered?.Invoke();
                    handled = true;
                    break;
                case FailHotkeyId:
                    FailTriggered?.Invoke();
                    handled = true;
                    break;
                case BlockedHotkeyId:
                    BlockedTriggered?.Invoke();
                    handled = true;
                    break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            foreach (var id in _registeredIds)
            {
                Win32Interop.UnregisterHotKey(_hwnd, id);
            }
            _registeredIds.Clear();
        }

        _source?.RemoveHook(WndProc);
        _source = null;
        _hwnd = IntPtr.Zero;
    }
}
