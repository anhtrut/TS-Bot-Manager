using System.Diagnostics;
using System.Runtime.InteropServices;
using BotManager.Native;

namespace BotManager.Services;

/// <summary>
/// Hook chuột toàn cục siêu nhẹ (WH_MOUSE_LL) để phát hiện người dùng Click hoặc Shift+Click
/// trên cửa sổ gốc Alla AI (menu "Tất cả" hoặc cửa sổ "Setting Tự Động") rồi phát lại cho các tiến trình khác.
/// Không bao giờ thực hiện tác vụ nặng trong callback hook.
/// </summary>
public sealed class GlobalMouseHook : IDisposable
{
    private IntPtr _hookId = IntPtr.Zero;
    private readonly User32.LowLevelMouseProc _hookCallback;
    private volatile bool _suppressCapture;

    public bool IsRunning => _hookId != IntPtr.Zero;

    public bool SuppressCapture
    {
        get => _suppressCapture;
        set => _suppressCapture = value;
    }

    public event Action<Point, bool>? LeftButtonDown;
    public event Action<Point, bool>? LeftButtonUp;

    public GlobalMouseHook()
    {
        _hookCallback = HookProc;
    }

    public bool Start()
    {
        if (_hookId != IntPtr.Zero)
            return true;

        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = User32.GetModuleHandle(curModule?.ModuleName);
        _hookId = User32.SetWindowsHookEx(User32.WH_MOUSE_LL, _hookCallback, hMod, 0);
        return _hookId != IntPtr.Zero;
    }

    public void Stop()
    {
        if (_hookId != IntPtr.Zero)
        {
            User32.UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_suppressCapture)
        {
            uint msg = (uint)wParam.ToInt64();
            if (msg == User32.WM_LBUTTONDOWN || msg == User32.WM_LBUTTONUP)
            {
                var info = Marshal.PtrToStructure<User32.MSLLHOOKSTRUCT>(lParam);
                var pt = new Point(info.pt.X, info.pt.Y);
                bool shift = User32.IsShiftKeyDown();

                if (msg == User32.WM_LBUTTONDOWN)
                    LeftButtonDown?.Invoke(pt, shift);
                else
                    LeftButtonUp?.Invoke(pt, shift);
            }
        }

        return User32.CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        Stop();
    }
}
