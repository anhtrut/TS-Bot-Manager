using System.Diagnostics;
using System.Text.RegularExpressions;
using BotManager.Models;
using BotManager.Native;

namespace BotManager.Services;

/// <summary>
/// Quét tất cả cửa sổ đang hiển thị trên hệ thống và ánh xạ sang tiến trình .exe tương ứng.
/// </summary>
public sealed partial class ProcessWindowScanner
{
    [GeneratedRegex(@"\d+", RegexOptions.Compiled)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\s+", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceRegex();

    /// <summary>
    /// Quét toàn bộ control con (Button, CheckBox, Edit...) bên trong một cửa sổ.
    /// </summary>
    public static List<ChildControlInfo> ScanChildControls(IntPtr parentHwnd, bool includeHidden = false)
    {
        var list = new List<ChildControlInfo>();
        if (!User32.IsWindow(parentHwnd))
            return list;

        User32.EnumChildWindows(parentHwnd, (childHwnd, lParam) =>
        {
            bool isVisible = User32.IsWindowVisible(childHwnd);
            if (!includeHidden && !isVisible)
                return true;

            if (!User32.GetWindowRect(childHwnd, out var rect) || rect.Width <= 0 || rect.Height <= 0)
                return true;

            var pt = new User32.POINT { X = rect.Left, Y = rect.Top };
            User32.ScreenToClient(parentHwnd, ref pt);

            string className = User32.ReadClassName(childHwnd);
            string text = User32.ReadWindowText(childHwnd);
            var kind = ClassifyControlKind(className);

            list.Add(new ChildControlInfo
            {
                Hwnd = childHwnd,
                Text = text,
                NormalizedText = NormalizeControlText(text),
                ClassName = className,
                Kind = kind,
                RelX = pt.X,
                RelY = pt.Y,
                Width = rect.Width,
                Height = rect.Height,
                IsVisible = isVisible,
                IsEnabled = User32.IsWindowEnabled(childHwnd)
            });

            return true;
        }, IntPtr.Zero);

        list.Sort((a, b) =>
        {
            int rowCmp = (a.RelY / 12).CompareTo(b.RelY / 12);
            return rowCmp != 0 ? rowCmp : a.RelX.CompareTo(b.RelX);
        });

        return list;
    }

    public static string NormalizeControlText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Loại bỏ các ký tự icon/emoji/ký hiệu trang trí (vd: ⚔, 🎁, 🔑, ▶, Segoe MDL2 PUA \uE000-\uF8FF) ở đầu/cuối
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (char ch in text)
        {
            if (ch is '\uFE0F' or '\u200D' or '[' or ']')
                continue;

            // Bỏ qua surrogate pairs (emoji 4-byte như 🎁, 🔑, 🔍) và vùng Private Use Area (icon font)
            if (char.IsSurrogate(ch) || (ch >= '\uE000' && ch <= '\uF8FF'))
                continue;

            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat is System.Globalization.UnicodeCategory.OtherSymbol)
                continue;

            sb.Append(ch);
        }

        return MultiSpaceRegex().Replace(sb.ToString(), " ").Trim();
    }

    private static ControlKind ClassifyControlKind(string className)
    {
        if (className.Contains("BUTTON", StringComparison.OrdinalIgnoreCase))
            return ControlKind.Button;
        if (className.Contains("EDIT", StringComparison.OrdinalIgnoreCase))
            return ControlKind.Edit;
        if (className.Contains("COMBOBOX", StringComparison.OrdinalIgnoreCase))
            return ControlKind.ComboBox;
        if (className.Contains("TABCONTROL", StringComparison.OrdinalIgnoreCase))
            return ControlKind.TabControl;
        return ControlKind.Other;
    }

    /// <summary>
    /// Quét toàn bộ tiến trình có cửa sổ hiển thị (bỏ qua cửa sổ ẩn/cloaked của UWP và cửa sổ chính hiện tại).
    /// </summary>
    public List<WindowInfo> ScanVisibleWindows(bool includeCurrentProcess = false)
    {
        uint selfPid = (uint)Environment.ProcessId;
        var results = new List<WindowInfo>();
        var processNameCache = new Dictionary<uint, (string Name, string? ExePath)>();

        User32.EnumWindows((hwnd, lParam) =>
        {
            if (!User32.IsWindowVisible(hwnd))
                return true;

            if (User32.IsWindowCloaked(hwnd))
                return true;

            string title = User32.ReadWindowText(hwnd);
            if (string.IsNullOrWhiteSpace(title))
                return true;

            User32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0 || (!includeCurrentProcess && pid == selfPid))
                return true;

            if (!User32.GetWindowRect(hwnd, out var rect))
                return true;

            // Bỏ qua các cửa sổ kích thước 0x0 (trừ trường hợp đang minimized)
            bool isMinimized = User32.IsIconic(hwnd);
            if (!isMinimized && (rect.Width <= 0 || rect.Height <= 0))
                return true;

            if (!processNameCache.TryGetValue(pid, out var procInfo))
            {
                procInfo = ResolveProcessInfo(pid);
                processNameCache[pid] = procInfo;
            }

            results.Add(new WindowInfo
            {
                Hwnd = hwnd,
                ProcessId = pid,
                ProcessName = procInfo.Name,
                ExePath = procInfo.ExePath,
                Title = title,
                X = rect.Left,
                Y = rect.Top,
                Width = rect.Width,
                Height = rect.Height
            });

            return true;
        }, IntPtr.Zero);

        results.Sort(CompareWindowsNaturally);
        return results;
    }

    /// <summary>
    /// Kiểm tra cửa sổ có thực sự thuộc ứng dụng Alla AI / AllaBot hay không (tránh nhầm Antigravity.exe hoặc trình duyệt có tiêu đề chứa chữ Alla).
    /// </summary>
    public static bool IsAllaAiWindow(WindowInfo win)
    {
        return win.ProcessName.StartsWith("Alla", StringComparison.OrdinalIgnoreCase)
            || win.ProcessName.Contains("AllaBot", StringComparison.OrdinalIgnoreCase)
            || win.ProcessName.Contains("AllaAi", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Tìm nhanh các cửa sổ thuộc tiến trình Alla AI / AllaBot.
    /// </summary>
    public List<WindowInfo> ScanAllaAiWindows()
    {
        return ScanVisibleWindows()
            .Where(IsAllaAiWindow)
            .ToList();
    }

    private static (string Name, string? ExePath) ResolveProcessInfo(uint pid)
    {
        string? exePath = User32.TryGetProcessExePath(pid);
        if (!string.IsNullOrEmpty(exePath))
        {
            return (Path.GetFileName(exePath), exePath);
        }

        try
        {
            using var proc = Process.GetProcessById((int)pid);
            string name = proc.ProcessName;
            if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name += ".exe";
            return (name, null);
        }
        catch
        {
            return ($"PID_{pid}.exe", null);
        }
    }

    public static int CompareWindowsNaturally(WindowInfo a, WindowInfo b)
    {
        var keyA = BuildSortKey(a.Hwnd, a.Title);
        var keyB = BuildSortKey(b.Hwnd, b.Title);

        int cmp = keyA.HasNumberFlag.CompareTo(keyB.HasNumberFlag);
        if (cmp != 0) return cmp;

        int minCount = Math.Min(keyA.Numbers.Count, keyB.Numbers.Count);
        for (int i = 0; i < minCount; i++)
        {
            cmp = keyA.Numbers[i].CompareTo(keyB.Numbers[i]);
            if (cmp != 0) return cmp;
        }

        cmp = keyA.Numbers.Count.CompareTo(keyB.Numbers.Count);
        if (cmp != 0) return cmp;

        cmp = string.Compare(keyA.LowerTitle, keyB.LowerTitle, StringComparison.Ordinal);
        if (cmp != 0) return cmp;

        return a.Hwnd.ToInt64().CompareTo(b.Hwnd.ToInt64());
    }

    private static (int HasNumberFlag, List<int> Numbers, string LowerTitle) BuildSortKey(IntPtr hwnd, string title)
    {
        string lower = title.ToLowerInvariant();
        int idx = lower.IndexOf("alla ai", StringComparison.Ordinal);
        string searchPart = idx >= 0 ? title[(idx + "alla ai".Length)..] : title;

        var numbers = ExtractNumbers(searchPart);
        if (numbers.Count == 0)
            numbers = ExtractNumbers(title);

        return (numbers.Count > 0 ? 0 : 1, numbers, lower);
    }

    private static List<int> ExtractNumbers(string input)
    {
        var list = new List<int>();
        foreach (Match m in NumberRegex().Matches(input))
        {
            if (int.TryParse(m.Value, out int val))
                list.Add(val);
        }
        return list;
    }
}
