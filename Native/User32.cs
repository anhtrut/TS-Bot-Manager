using System.Runtime.InteropServices;

namespace BotManager.Native;

/// <summary>
/// Tích hợp P/Invoke cho user32.dll, dwmapi.dll và kernel32.dll sử dụng tối ưu .NET 8 LibraryImport.
/// </summary>
public static partial class User32
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    public const int WH_MOUSE_LL = 14;
    public const int VK_SHIFT = 0x10;
    public const int VK_LSHIFT = 0xA0;
    public const int MK_SHIFT = 0x0004;
    public const uint GA_ROOT = 2;

    public const uint INPUT_MOUSE = 0;
    public const uint INPUT_KEYBOARD = 1;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint KEYEVENTF_KEYUP = 0x0002;

    #region Window Messages & Constants

    public const uint WM_CLOSE = 0x0010;
    public const uint WM_SETTEXT = 0x000C;
    public const uint WM_GETTEXT = 0x000D;
    public const uint WM_GETTEXTLENGTH = 0x000E;
    public const uint WM_COMMAND = 0x0111;

    public const int IDOK = 1;
    public const int IDCANCEL = 2;
    public const int IDYES = 6;
    public const int IDNO = 7;
    public const int EN_CHANGE = 0x0300;
    public const int CBN_EDITCHANGE = 5;
    public const int DLG_FILENAME_COMBO_ID = 1148; // 0x047C (cmb13)
    public const int DLG_FILENAME_EDIT_ID = 1152;  // 0x0480 (edt1)

    public const uint BM_GETCHECK = 0x00F0;
    public const uint BM_CLICK = 0x00F5;

    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_CHAR = 0x0102;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSKEYUP = 0x0105;

    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_LBUTTONDBLCLK = 0x0203;
    public const uint WM_RBUTTONDOWN = 0x0204;
    public const uint WM_RBUTTONUP = 0x0205;
    public const uint WM_RBUTTONDBLCLK = 0x0206;
    public const uint WM_MBUTTONDOWN = 0x0207;
    public const uint WM_MBUTTONUP = 0x0208;
    public const uint WM_MBUTTONDBLCLK = 0x0209;
    public const uint WM_MOUSEWHEEL = 0x020A;

    public const int MK_LBUTTON = 0x0001;
    public const int MK_RBUTTON = 0x0002;
    public const int MK_MBUTTON = 0x0010;

    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_SHOW = 5;
    public const int SW_MINIMIZE = 6;
    public const int SW_RESTORE = 9;

    public const uint GW_HWNDPREV = 3;
    public const uint GW_OWNER = 4;

    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const uint LWA_ALPHA = 0x00000002;
    public const uint RDW_INVALIDATE = 0x0001;
    public const uint RDW_ALLCHILDREN = 0x0080;
    public const uint RDW_FRAME = 0x0400;

    public static readonly IntPtr HWND_TOP = IntPtr.Zero;
    public static readonly IntPtr HWND_BOTTOM = new(1);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;

    public const uint CWP_SKIPINVISIBLE = 0x0001;
    public const uint CWP_SKIPDISABLED = 0x0002;
    public const uint CWP_SKIPTRANSPARENT = 0x0004;

    public const uint MAPVK_VK_TO_VSC = 0;
    public const uint DWMWA_CLOAKED = 14;
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    #endregion

    #region Structs

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public uint type;
        public INPUTUNION u;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct INPUTUNION
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
        [FieldOffset(0)] public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }

    #endregion

    #region User32 P/Invoke

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", SetLastError = true)]
    public static partial IntPtr SendMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr SendMessageText(IntPtr hWnd, uint msg, IntPtr wParam, string lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", SetLastError = true)]
    public static unsafe partial IntPtr SendMessageBuffer(IntPtr hWnd, uint msg, IntPtr wParam, char* lParam);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool MoveWindow(IntPtr hWnd, int x, int y, int nWidth, int nHeight, [MarshalAs(UnmanagedType.Bool)] bool bRepaint);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [LibraryImport("user32.dll")]
    public static partial IntPtr ChildWindowFromPointEx(IntPtr hwndParent, POINT pt, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowEnabled(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsZoomed(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetParent(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    public static partial IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    public static partial IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    [LibraryImport("user32.dll")]
    public static partial int GetDlgCtrlID(IntPtr hwndCtl);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetDlgItem(IntPtr hDlg, int nIDDlgItem);

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int StrCmpLogicalW(string psz1, string psz2);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool BringWindowToTop(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW", SetLastError = true)]
    public static partial int GetWindowTextLength(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW", SetLastError = true)]
    public static unsafe partial int GetWindowText(IntPtr hWnd, char* lpString, int nMaxCount);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", SetLastError = true)]
    public static unsafe partial int GetClassName(IntPtr hWnd, char* lpClassName, int nMaxCount);

    [LibraryImport("user32.dll", SetLastError = true)]
    public static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [LibraryImport("user32.dll", EntryPoint = "MapVirtualKeyW")]
    public static partial uint MapVirtualKey(uint uCode, uint uMapType);

    [DllImport("user32.dll", EntryPoint = "VkKeyScanW", CharSet = CharSet.Unicode)]
    public static extern short VkKeyScan(char ch);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT lpPoint);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    public static partial IntPtr WindowFromPoint(POINT point);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    public static partial short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWindowsHookEx(IntPtr hhk);

    [LibraryImport("user32.dll")]
    public static partial IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetModuleHandle(string? lpModuleName);

    [LibraryImport("kernel32.dll")]
    public static partial uint GetCurrentThreadId();

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetKeyboardState(byte[] lpKeyState);

    [DllImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    #endregion

    #region DwmApi & Kernel32 Helpers

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmGetWindowAttribute(IntPtr hwnd, uint dwAttribute, out int pvAttribute, int cbAttribute);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial IntPtr OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(IntPtr hObject);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, char* lpExeName, ref uint lpdwSize);

    #endregion

    #region Helper Methods

    public static unsafe string ReadWindowText(IntPtr hWnd)
    {
        int length = GetWindowTextLength(hWnd);
        if (length <= 0)
            return string.Empty;

        int bufferSize = length + 1;
        if (bufferSize <= 512)
        {
            char* buffer = stackalloc char[bufferSize];
            int copied = GetWindowText(hWnd, buffer, bufferSize);
            return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
        }

        char[] rented = new char[bufferSize];
        fixed (char* ptr = rented)
        {
            int copied = GetWindowText(hWnd, ptr, bufferSize);
            return copied > 0 ? new string(ptr, 0, copied) : string.Empty;
        }
    }

    /// <summary>
    /// Đọc nội dung văn bản của control (như ô Edit) xuyên tiến trình thông qua WM_GETTEXT.
    /// (GetWindowTextW không đọc được buffer động của Edit control thuộc tiến trình khác).
    /// </summary>
    public static unsafe string ReadControlTextCrossProcess(IntPtr hWnd)
    {
        int len = (int)SendMessage(hWnd, WM_GETTEXTLENGTH, IntPtr.Zero, IntPtr.Zero);
        if (len <= 0)
            return string.Empty;

        int bufferSize = Math.Min(len + 1, 2048);
        char* buffer = stackalloc char[bufferSize];
        int copied = (int)SendMessageBuffer(hWnd, WM_GETTEXT, (IntPtr)bufferSize, buffer);
        return copied > 0 ? new string(buffer, 0, Math.Min(copied, bufferSize - 1)) : string.Empty;
    }

    public static unsafe string ReadClassName(IntPtr hWnd)
    {
        char* buffer = stackalloc char[256];
        int copied = GetClassName(hWnd, buffer, 256);
        return copied > 0 ? new string(buffer, 0, copied) : string.Empty;
    }

    public static unsafe string? TryGetProcessExePath(uint processId)
    {
        IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (hProcess == IntPtr.Zero)
            return null;

        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            if (QueryFullProcessImageName(hProcess, 0, buffer, ref size) && size > 0)
            {
                return new string(buffer, 0, (int)size);
            }
            return null;
        }
        finally
        {
            CloseHandle(hProcess);
        }
    }

    public static bool IsWindowCloaked(IntPtr hWnd)
    {
        int hr = DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out int cloaked, sizeof(int));
        return hr == 0 && cloaked != 0;
    }

    public static IntPtr MakeLParam(int low, int high)
    {
        return (IntPtr)(((high & 0xFFFF) << 16) | (low & 0xFFFF));
    }

    public static IntPtr MakeWParam(int low, int high)
    {
        return (IntPtr)(((high & 0xFFFF) << 16) | (low & 0xFFFF));
    }

    public static IntPtr MakeKeyLParam(Keys key, bool isKeyUp)
    {
        uint vk = (uint)(key & Keys.KeyCode);
        uint scanCode = MapVirtualKey(vk, MAPVK_VK_TO_VSC);
        uint lParam = 1u | (scanCode << 16);

        if (IsExtendedKey(key))
            lParam |= 1u << 24;

        if (isKeyUp)
            lParam |= (1u << 30) | (1u << 31);

        return (IntPtr)unchecked((int)lParam);
    }

    public static bool IsShiftKeyDown()
    {
        return (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0
            || (GetAsyncKeyState(VK_LSHIFT) & 0x8000) != 0;
    }

    /// <summary>
    /// Gửi thao tác Click chuột trái (có thể giữ kèm phím Shift phần cứng qua SendInput) tại tọa độ màn hình.
    /// Đảm bảo WPF Keyboard.Modifiers & ModifierKeys.Shift nhận diện chính xác 100%.
    /// </summary>
    public static async Task SendHardwareClickAsync(int screenX, int screenY, bool holdShift, CancellationToken ct)
    {
        int cbSize = Marshal.SizeOf<INPUT>();
        ushort shiftScan = (ushort)MapVirtualKey((uint)VK_LSHIFT, MAPVK_VK_TO_VSC);

        if (holdShift)
        {
            var shiftDown = new[]
            {
                new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new INPUTUNION
                    {
                        ki = new KEYBDINPUT
                        {
                            wVk = (ushort)VK_LSHIFT,
                            wScan = shiftScan,
                            dwFlags = 0
                        }
                    }
                }
            };
            SendInput(1, shiftDown, cbSize);
            await Task.Delay(25, ct);
        }

        try
        {
            SetCursorPos(screenX, screenY);
            await Task.Delay(20, ct);

            var mouseDown = new[]
            {
                new INPUT
                {
                    type = INPUT_MOUSE,
                    u = new INPUTUNION
                    {
                        mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN }
                    }
                }
            };
            var mouseUp = new[]
            {
                new INPUT
                {
                    type = INPUT_MOUSE,
                    u = new INPUTUNION
                    {
                        mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP }
                    }
                }
            };

            SendInput(1, mouseDown, cbSize);
            await Task.Delay(30, ct);
            SendInput(1, mouseUp, cbSize);
            await Task.Delay(25, ct);
        }
        finally
        {
            if (holdShift)
            {
                var shiftUp = new[]
                {
                    new INPUT
                    {
                        type = INPUT_KEYBOARD,
                        u = new INPUTUNION
                        {
                            ki = new KEYBDINPUT
                            {
                                wVk = (ushort)VK_LSHIFT,
                                wScan = shiftScan,
                                dwFlags = KEYEVENTF_KEYUP
                            }
                        }
                    }
                };
                SendInput(1, shiftUp, cbSize);
            }
        }
    }

    public static bool HasTopMostStyle(IntPtr hWnd)
    {
        if (!IsWindow(hWnd))
            return false;

        long ex = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
        return (ex & WS_EX_TOPMOST) != 0;
    }

    /// <summary>
    /// Kiểm tra xem candidateAbove có đang nằm đè phía trên referenceHwnd trong Z-Order (hoặc bị dính WS_EX_TOPMOST) hay không.
    /// </summary>
    public static bool IsWindowAbove(IntPtr candidateAbove, IntPtr referenceHwnd)
    {
        if (!IsWindow(candidateAbove) || !IsWindow(referenceHwnd) || candidateAbove == referenceHwnd)
            return false;

        if (HasTopMostStyle(candidateAbove))
            return true;

        IntPtr cur = GetWindow(referenceHwnd, GW_HWNDPREV);
        int guard = 0;
        while (cur != IntPtr.Zero && guard++ < 600)
        {
            if (cur == candidateAbove)
                return true;
            cur = GetWindow(cur, GW_HWNDPREV);
        }

        return false;
    }

    /// <summary>
    /// Đặt cửa sổ targetHwnd nằm nghiêm ngặt phía dưới aboveHwnd (Bot Manager) mà KHÔNG kích hoạt/cướp focus.
    /// Tự động gỡ bỏ cờ WS_EX_TOPMOST nếu targetHwnd bị dính TopMost trước đó.
    /// </summary>
    public static void PlaceWindowBelow(IntPtr targetHwnd, IntPtr aboveHwnd)
    {
        if (!IsWindow(targetHwnd))
            return;

        // Luôn gỡ bỏ cờ WS_EX_TOPMOST nếu có để tiến trình Alla AI không bao giờ đè cứng lên ứng dụng khác hay Bot Manager
        if (HasTopMostStyle(targetHwnd))
        {
            SetWindowPos(targetHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        if (IsIconic(targetHwnd))
            return;

        if (aboveHwnd != IntPtr.Zero && IsWindow(aboveHwnd) && targetHwnd != aboveHwnd && !HasTopMostStyle(aboveHwnd))
        {
            SetWindowPos(targetHwnd, aboveHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    /// <summary>
    /// Khôi phục cửa sổ bị thu nhỏ (minimized) ở chế độ KHÔNG cướp focus (SW_SHOWNOACTIVATE) và đảm bảo không dính WS_EX_TOPMOST.
    /// Giữ nguyên trật tự chồng cửa sổ mặc định của Windows, không ép Z-Order để tránh lỗi trên VPS.
    /// </summary>
    public static void RestoreWindowSilentlyBelow(IntPtr targetHwnd, IntPtr _ = default)
    {
        if (!IsWindow(targetHwnd))
            return;

        if (HasTopMostStyle(targetHwnd))
            SetWindowPos(targetHwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        if (IsIconic(targetHwnd))
            ShowWindow(targetHwnd, SW_SHOWNOACTIVATE);
    }

    /// <summary>
    /// Đưa cửa sổ mục tiêu lên mặt trước tạm thời (KHÔNG dùng HWND_TOPMOST để tránh đè cứng lên ứng dụng khác).
    /// </summary>
    public static void BringWindowToForegroundForce(IntPtr hwnd, bool pulseTopMost = false)
    {
        if (!IsWindow(hwnd))
            return;

        if (IsIconic(hwnd))
            ShowWindow(hwnd, SW_RESTORE);
        else
            ShowWindow(hwnd, SW_SHOW);

        IntPtr fgHwnd = GetForegroundWindow();
        uint curTid = GetCurrentThreadId();
        uint fgTid = fgHwnd != IntPtr.Zero ? GetWindowThreadProcessId(fgHwnd, out _) : 0;
        uint targetTid = GetWindowThreadProcessId(hwnd, out _);

        bool attachedFg = fgTid != 0 && fgTid != curTid && AttachThreadInput(curTid, fgTid, true);
        bool attachedTarget = targetTid != 0 && targetTid != curTid && AttachThreadInput(curTid, targetTid, true);

        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attachedTarget)
                AttachThreadInput(curTid, targetTid, false);
            if (attachedFg)
                AttachThreadInput(curTid, fgTid, false);
        }
    }

    /// <summary>
    /// Gửi thao tác Double-Click chuột trái chuẩn Windows bằng SendInput tại tọa độ màn hình (screenX, screenY),
    /// sau đó tự động trả con trỏ chuột về đúng vị trí cũ ngay lập tức.
    /// Đảm bảo WPF DataGrid / ListView nhận chính xác MouseDoubleClick (ClickCount = 2).
    /// </summary>
    public static async Task<bool> SendHardwareDoubleClickAsync(int screenX, int screenY, CancellationToken ct)
    {
        int cbSize = Marshal.SizeOf<INPUT>();
        bool hasOrigPos = GetCursorPos(out var origPos);

        var leftDown = new[]
        {
            new INPUT
            {
                type = INPUT_MOUSE,
                u = new INPUTUNION
                {
                    mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTDOWN }
                }
            }
        };

        var leftUp = new[]
        {
            new INPUT
            {
                type = INPUT_MOUSE,
                u = new INPUTUNION
                {
                    mi = new MOUSEINPUT { dwFlags = MOUSEEVENTF_LEFTUP }
                }
            }
        };

        try
        {
            SetCursorPos(screenX, screenY);
            await Task.Delay(30, ct);

            // Click 1
            uint s1 = SendInput(1, leftDown, cbSize);
            await Task.Delay(25, ct);
            uint s2 = SendInput(1, leftUp, cbSize);
            await Task.Delay(45, ct);

            // Đảm bảo tọa độ chuột giữ nguyên đúng điểm trước Click 2 để luôn nằm trong bán kính DoubleClick
            SetCursorPos(screenX, screenY);

            // Click 2 (trong vòng < 100ms -> Windows & WPF luôn tính ClickCount = 2!)
            uint s3 = SendInput(1, leftDown, cbSize);
            await Task.Delay(25, ct);
            uint s4 = SendInput(1, leftUp, cbSize);
            await Task.Delay(35, ct);

            return s1 > 0 && s2 > 0 && s3 > 0 && s4 > 0;
        }
        finally
        {
            if (hasOrigPos)
                SetCursorPos(origPos.X, origPos.Y);
        }
    }

    private static bool IsExtendedKey(Keys key)
    {
        Keys code = key & Keys.KeyCode;
        return code is Keys.Insert or Keys.Delete or Keys.Home or Keys.End
            or Keys.PageUp or Keys.PageDown
            or Keys.Left or Keys.Up or Keys.Right or Keys.Down
            or Keys.RControlKey or Keys.RMenu
            or Keys.NumLock or Keys.Divide or Keys.PrintScreen;
    }

    #endregion
}
