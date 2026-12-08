using System.Windows;
using System.Windows.Automation;
using BotManager.Native;

namespace BotManager.Services;

public sealed record UiaButtonMatch(
    AutomationElement Element,
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    bool IsEnabled,
    bool IsOffscreen,
    Rect BoundingRect,
    bool SupportsInvoke,
    bool SupportsToggle);

/// <summary>
/// Hỗ trợ Windows UI Automation (UIA) để tìm và kích hoạt trực tiếp các nút trong ứng dụng WPF (như AllaBotCS.exe)
/// mà Win32 EnumChildWindows không nhìn thấy do WPF chỉ dùng 1 HWND duy nhất.
/// </summary>
public static class UiAutomationHelper
{
    public static List<UiaButtonMatch> ScanWindowButtons(IntPtr windowHwnd)
    {
        var results = new List<UiaButtonMatch>();
        if (!User32.IsWindow(windowHwnd))
            return results;

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return results;

            var btnCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            AutomationElementCollection found = root.FindAll(TreeScope.Descendants, btnCond);

            foreach (AutomationElement el in found)
            {
                try
                {
                    string displayName = ExtractDisplayName(el);
                    string normalized = ProcessWindowScanner.NormalizeControlText(displayName);
                    string autoId = el.Current.AutomationId ?? string.Empty;
                    bool isEnabled = el.Current.IsEnabled;
                    bool isOffscreen = el.Current.IsOffscreen;
                    Rect rect = el.Current.BoundingRectangle;
                    bool supportsInvoke = el.TryGetCurrentPattern(InvokePattern.Pattern, out _);
                    bool supportsToggle = el.TryGetCurrentPattern(TogglePattern.Pattern, out _);

                    results.Add(new UiaButtonMatch(
                        el,
                        displayName,
                        normalized,
                        autoId,
                        isEnabled,
                        isOffscreen,
                        rect,
                        supportsInvoke,
                        supportsToggle));
                }
                catch
                {
                    // Bỏ qua phần tử vừa bị thay đổi trên UI đích
                }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"UIA ScanWindowButtons(0x{windowHwnd.ToInt64():X8}) lỗi: {ex.Message}");
        }

        return results;
    }

    public static UiaButtonMatch? FindBestButton(IntPtr windowHwnd, string targetButtonText, out List<string> discoveredNames)
    {
        string targetNorm = ProcessWindowScanner.NormalizeControlText(targetButtonText);
        var allButtons = ScanWindowButtons(windowHwnd);

        discoveredNames = allButtons
            .Where(b => !string.IsNullOrWhiteSpace(b.NormalizedName))
            .Select(b => b.NormalizedName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrEmpty(targetNorm) || allButtons.Count == 0)
            return null;

        // Ưu tiên 1: khớp chính xác tên nút đang hiện & đang bật (IsEnabled)
        var exactVisible = allButtons.FirstOrDefault(b =>
            !b.IsOffscreen && b.IsEnabled &&
            string.Equals(b.NormalizedName, targetNorm, StringComparison.OrdinalIgnoreCase));
        if (exactVisible is not null)
            return exactVisible;

        // Ưu tiên 2: khớp chính xác tên nút (kể cả khi cửa sổ bị che/offscreen)
        var exactAny = allButtons.FirstOrDefault(b =>
            string.Equals(b.NormalizedName, targetNorm, StringComparison.OrdinalIgnoreCase));
        if (exactAny is not null)
            return exactAny;

        // Ưu tiên 3: chứa từ khóa (nhưng không dùng cho nút ngắn như "Tải" để tránh khớp nhầm "Tải lại")
        if (targetNorm.Length >= 4)
        {
            var containsMatch = allButtons.FirstOrDefault(b =>
                b.IsEnabled && b.NormalizedName.Contains(targetNorm, StringComparison.OrdinalIgnoreCase));
            if (containsMatch is not null)
                return containsMatch;
        }

        return null;
    }

    /// <summary>
    /// Kích hoạt nút WPF bằng UIA InvokePattern (ngầm, không chiếm chuột/focus) hoặc gửi tọa độ click tới HWND chính.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> ActivateButtonAsync(
        IntPtr windowHwnd,
        UiaButtonMatch button,
        ControlClickMethod clickMethod,
        bool fireAndForgetForModalDialog,
        CancellationToken ct)
    {
        if (!button.IsEnabled)
            return (false, "UIA", $"Nút '{button.DisplayName}' đang bị khóa (IsEnabled=False) trên cửa sổ đích.");

        if (clickMethod == ControlClickMethod.UiAutomationInvoke)
        {
            if (button.Element.TryGetCurrentPattern(InvokePattern.Pattern, out object? patternObj)
                && patternObj is InvokePattern invokePattern)
            {
                if (fireAndForgetForModalDialog)
                {
                    // Nút "Tải" mở hộp thoại modal OpenFileDialog -> chạy trên thread riêng để không bị chặn chờ dialog đóng
                    _ = Task.Run(() =>
                    {
                        try { invokePattern.Invoke(); }
                        catch (Exception ex) { DebugLogger.Debug($"UIA Invoke (modal) kết thúc với ngoại lệ nhẹ: {ex.Message}"); }
                    });
                    await Task.Delay(40, ct);
                    return (true, "UIA InvokePattern (async)", null);
                }

                var invokeTask = Task.Run(() => invokePattern.Invoke(), ct);
                var completed = await Task.WhenAny(invokeTask, Task.Delay(3500, ct));
                if (completed == invokeTask)
                {
                    await invokeTask; // ném lại exception nếu có
                    return (true, "UIA InvokePattern", null);
                }

                return (true, "UIA InvokePattern (đã gửi, cửa sổ đích đang xử lý)", null);
            }

            if (button.Element.TryGetCurrentPattern(TogglePattern.Pattern, out object? toggleObj)
                && toggleObj is TogglePattern togglePattern)
            {
                await Task.Run(() => togglePattern.Toggle(), ct);
                return (true, "UIA TogglePattern", null);
            }
        }

        // Fallback: gửi click tọa độ client (PostMessage WM_LBUTTONDOWN/UP) vào tâm của BoundingRectangle nút WPF
        Rect rect = button.BoundingRect;
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
            return (false, "PostMessage", $"Nút '{button.DisplayName}' không hỗ trợ InvokePattern và không có tọa độ hiển thị (cửa sổ đang thu nhỏ?).");

        int screenX = (int)(rect.Left + rect.Width / 2.0);
        int screenY = (int)(rect.Top + rect.Height / 2.0);
        var pt = new User32.POINT { X = screenX, Y = screenY };
        if (!User32.ScreenToClient(windowHwnd, ref pt))
            return (false, "PostMessage", "Không thể quy đổi tọa độ nút sang tọa độ client.");

        IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
        User32.PostMessage(windowHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
        bool down = User32.PostMessage(windowHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
        await Task.Delay(35, ct);
        bool up = User32.PostMessage(windowHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);

        if (down && up)
            return (true, $"PostMessage Mouse @ Client({pt.X},{pt.Y})", null);

        return (false, "PostMessage", "PostMessage click thất bại (có thể thiếu quyền Administrator/UIPI).");
    }

    /// <summary>
    /// Tìm và kích hoạt một TabItem / RadioButton / Button (vd: tab "Đặc biệt" hoặc sub-tab "Đội Hình Hỗ Trợ") bằng UI Automation.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> SelectTabOrClickAsync(
        IntPtr windowHwnd,
        string targetText,
        CancellationToken ct)
    {
        if (!User32.IsWindow(windowHwnd))
            return (false, "UIA", "Cửa sổ không còn tồn tại.");

        string targetNorm = ProcessWindowScanner.NormalizeControlText(targetText);

        var (matchedEl, matchedName, matchedType, discovered) = await Task.Run(() =>
        {
            var names = new List<string>();
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return ((AutomationElement?)null, string.Empty, string.Empty, names);

            var cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

            AutomationElementCollection found = root.FindAll(TreeScope.Descendants, cond);
            AutomationElement? exactMatch = null;
            string exactName = string.Empty;
            string exactType = string.Empty;

            AutomationElement? containsMatch = null;
            string containsName = string.Empty;
            string containsType = string.Empty;

            foreach (AutomationElement el in found)
            {
                try
                {
                    string display = ExtractDisplayName(el);
                    string norm = ProcessWindowScanner.NormalizeControlText(display);
                    if (string.IsNullOrWhiteSpace(norm))
                        continue;

                    string typeName = el.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                    names.Add($"{typeName}:'{norm}'");

                    if (string.Equals(norm, targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        exactMatch = el;
                        exactName = display;
                        exactType = typeName;
                        break;
                    }

                    if (containsMatch is null
                        && targetNorm.Length >= 4
                        && norm.Contains(targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        containsMatch = el;
                        containsName = display;
                        containsType = typeName;
                    }
                }
                catch
                {
                    // Bỏ qua phần tử vừa đổi trạng thái
                }
            }

            if (exactMatch is not null)
                return (exactMatch, exactName, exactType, names);

            return (containsMatch, containsName, containsType, names);
        }, ct);

        if (matchedEl is null)
        {
            string sample = string.Join(", ", discovered.Distinct().Take(15));
            return (false, "UIA", $"Không tìm thấy tab/nút '{targetText}'. Tìm thấy: [{sample}]");
        }

        // Ưu tiên SelectionItemPattern (chuẩn WPF TabItem & RadioButton)
        if (matchedEl.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj)
            && selObj is SelectionItemPattern selPattern)
        {
            await Task.Run(() => selPattern.Select(), ct);
            return (true, $"UIA {matchedType} SelectionItemPattern.Select ('{matchedName}')", null);
        }

        // Dự phòng InvokePattern (Button)
        if (matchedEl.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj)
            && invObj is InvokePattern invPattern)
        {
            await Task.Run(() => invPattern.Invoke(), ct);
            return (true, $"UIA {matchedType} InvokePattern.Invoke ('{matchedName}')", null);
        }

        // Dự phòng TogglePattern
        if (matchedEl.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj)
            && togObj is TogglePattern togPattern)
        {
            await Task.Run(() => togPattern.Toggle(), ct);
            return (true, $"UIA {matchedType} TogglePattern.Toggle ('{matchedName}')", null);
        }

        // Dự phòng click tọa độ client từ BoundingRectangle
        Rect rect = matchedEl.Current.BoundingRectangle;
        if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0)
        {
            int screenX = (int)(rect.Left + rect.Width / 2.0);
            int screenY = (int)(rect.Top + rect.Height / 2.0);
            var pt = new User32.POINT { X = screenX, Y = screenY };
            if (User32.ScreenToClient(windowHwnd, ref pt))
            {
                IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
                User32.PostMessage(windowHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
                bool down = User32.PostMessage(windowHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
                await Task.Delay(35, ct);
                bool up = User32.PostMessage(windowHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
                if (down && up)
                    return (true, $"PostMessage Mouse @ Client({pt.X},{pt.Y}) ('{matchedName}')", null);
            }
        }

        return (false, "UIA", $"Tìm thấy '{matchedName}' ({matchedType}) nhưng không thể kích hoạt.");
    }

    /// <summary>
    /// Điền đường dẫn file và bấm Open trên hộp thoại #32770 bằng UI Automation (ValuePattern + InvokePattern).
    /// </summary>
    public static (bool Filled, bool ClickedOpen, string Detail) TryFillAndOpenDialogViaUia(IntPtr dlgHwnd, string fullFilePath)
    {
        try
        {
            AutomationElement? dlg = AutomationElement.FromHandle(dlgHwnd);
            if (dlg is null)
                return (false, false, "AutomationElement.FromHandle trả về null.");

            // Tìm ô Edit "File name:" (AutomationId 1148 hoặc 1152)
            AutomationElement? editEl =
                dlg.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "1148")))
                ?? dlg.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "1152")));

            bool filled = false;
            if (editEl is not null && editEl.TryGetCurrentPattern(ValuePattern.Pattern, out object? valObj) && valObj is ValuePattern vp)
            {
                vp.SetValue(fullFilePath);
                filled = true;
            }

            // Tìm nút Open/Mở (AutomationId "1")
            AutomationElement? openBtn =
                dlg.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "1")));

            bool clicked = false;
            if (filled && openBtn is not null && openBtn.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj) && invObj is InvokePattern ip)
            {
                _ = Task.Run(() =>
                {
                    try { ip.Invoke(); } catch { }
                });
                clicked = true;
            }

            return (filled, clicked, $"UIA Edit1148/1152={filled}, OpenBtn1={clicked}");
        }
        catch (Exception ex)
        {
            return (false, false, $"UIA dialog exception: {ex.Message}");
        }
    }

    private static string ExtractDisplayName(AutomationElement element)
    {
        string direct = element.Current.Name ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(direct))
            return direct;

        try
        {
            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            var textNodes = element.FindAll(TreeScope.Descendants, textCond);
            var parts = new List<string>();
            foreach (AutomationElement t in textNodes)
            {
                string s = t.Current.Name ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(s))
                    parts.Add(s.Trim());
            }
            return string.Join(" ", parts);
        }
        catch
        {
            return string.Empty;
        }
    }
}
