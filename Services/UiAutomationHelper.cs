using System.Windows;
using System.Windows.Automation;
using BotManager.Models;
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

public sealed record UiaMenuItemMatch(
    AutomationElement Element,
    IntPtr PopupHwnd,
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    Rect BoundingRect,
    int Index);

public sealed record SettingMirrorAction(
    string ControlTypeName,
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    int OrdinalIndex,
    bool IsShiftClick,
    ToggleState? DesiredToggleState);

public sealed record CapturedSettingControl(
    AutomationElement Element,
    string ControlTypeName,
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    int OrdinalIndex);

public sealed record UiaTeamTabMatch(
    AutomationElement Element,
    string DisplayName,
    string NormalizedName,
    double Left,
    int Index);

public enum SettingCheckState
{
    UncheckedNormal,  // Trống: Tắt (Click thường)
    CheckedNormal,    // Tick xanh dương: Bật (Click thường)
    CheckedShift,     // Tick đỏ: Bật (Shift + Click áp dụng toàn đội)
    UncheckedShift    // Viền đỏ: Tắt (Shift + Click áp dụng toàn đội)
}

public sealed record UiaSettingCheckBoxInfo(
    AutomationElement Element,
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    int OrdinalIndex,
    bool IsChecked,
    Rect Bounds);

public sealed record SettingSyncItemSpec(
    string DisplayName,
    string NormalizedName,
    string AutomationId,
    int OrdinalIndex,
    SettingCheckState TargetState);

public sealed record SettingVerifyResult(
    bool OpenedSetting,
    int TotalExpected,
    int MatchedCount,
    int AppliedChanges,
    List<string> MismatchedNames,
    string? Error,
    int AccountsSynced = 1);

public sealed record HpSpValues(
    string? BuyHp,
    string? BuySp,
    string? ThresholdHp,
    string? ThresholdSp);

public sealed record HpSpSyncSpec(
    string? NewBuyHp,
    string? NewBuySp,
    string? NewThresholdHp,
    string? NewThresholdSp)
{
    public bool HasAnyChange =>
        NewBuyHp is not null || NewBuySp is not null || NewThresholdHp is not null || NewThresholdSp is not null;
}

public sealed record ScriptSpotSpec(
    int SpotNumber,           // 1, 2, 3
    bool ApplyThisSpot,
    string FilterLv,
    string SelectedSpotText,
    string ScriptName,
    string MapId,
    string TrainPoint,
    string SafeSpot,
    string MonsterUid,
    bool AutoSwitchEnabled,
    string AutoSwitchSlotText,
    string AutoSwitchLevel);

public sealed record ScriptTrainSyncSpec(
    ScriptSpotSpec Spot1,
    ScriptSpotSpec Spot2,
    ScriptSpotSpec Spot3,
    int RunModeIndex,         // 0 = Chủ party, 1 = Đơn 5 TV, 2 = Đơn Slot
    string SingleSlotNumber,  // "1".."5"
    bool WarpXa,
    bool WarpCong,
    bool DungIm,
    bool ChongToCao,
    bool LapKenh,
    bool ClickSaveScript,
    bool ClickSaveConfig,
    bool ClickRunTrain);

public sealed record ScriptTrainSnapshot(
    bool LoadedOk,
    string? Error,
    List<string> AvailableSpotItems,
    List<string> AvailableSwitchSlotItems,
    ScriptSpotSpec Spot1,
    int RunModeIndex,
    string SingleSlotNumber,
    bool WarpXa,
    bool WarpCong,
    bool DungIm,
    bool ChongToCao,
    bool LapKenh);

public sealed record ScriptTrainVerifyResult(
    bool Ok,
    int MatchedChecks,
    int TotalChecks,
    List<string> Mismatches,
    string? Error);

public sealed record UiaTienIchNode(
    string DisplayName,
    string NormalizedName,
    List<UiaTienIchNode> Children);

public sealed record TienIchActionSpec(
    string? ParentNormalizedName,
    string TargetNormalizedName,
    string FullDisplayLabel);

public sealed record TienIchWindowResult(
    bool Ok,
    int AccountsSucceeded,
    int AccountsSkipped,
    int AccountsTotal,
    string? Error);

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
        var exactAny = allButtons
            .Where(b => string.Equals(b.NormalizedName, targetNorm, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(b => b.IsEnabled)
            .FirstOrDefault();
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
                    // Nút mở hộp thoại modal (vd: "Tải" OpenFileDialog, "[ Setting Tự Động ]", menu popup) -> chạy trên thread riêng để không chặn
                    _ = Task.Run(() =>
                    {
                        try { invokePattern.Invoke(); }
                        catch (Exception ex) { DebugLogger.Debug($"UIA Invoke (modal) kết thúc với ngoại lệ nhẹ: {ex.Message}"); }
                    });
                    await Task.Delay(40, ct);
                    return (true, "UIA InvokePattern (async)", null);
                }

                User32.GetWindowThreadProcessId(windowHwnd, out uint btnPid);
                try
                {
                    int autoClicks = await RunWithAutoConfirmAsync(invokePattern.Invoke, btnPid, ct);
                    return (true, $"UIA InvokePattern (+{autoClicks} hộp thoại)", null);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    return (false, "UIA InvokePattern", ex.Message);
                }
            }

            if (button.Element.TryGetCurrentPattern(TogglePattern.Pattern, out object? toggleObj)
                && toggleObj is TogglePattern togglePattern)
            {
                User32.GetWindowThreadProcessId(windowHwnd, out uint togglePid);
                await RunWithAutoConfirmAsync(togglePattern.Toggle, togglePid, ct, initialWaitMs: 180);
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
        {
            if (!fireAndForgetForModalDialog)
            {
                User32.GetWindowThreadProcessId(windowHwnd, out uint postPid);
                if (postPid != 0)
                    await TryAutoConfirmDialogsAsync(postPid, initialWaitMs: 1200, ct);
            }
            return (true, $"PostMessage Mouse @ Client({pt.X},{pt.Y})", null);
        }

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

    #region Hỗ trợ Menu "Tất cả" & Cửa sổ "Setting Tự Động" (v1.0.4)

    public static List<IntPtr> FindVisibleTopLevelWindowsByPid(uint pid)
    {
        var list = new List<IntPtr>();
        User32.EnumWindows((hwnd, _) =>
        {
            if (!User32.IsWindowVisible(hwnd))
                return true;

            User32.GetWindowThreadProcessId(hwnd, out uint winPid);
            if (winPid == pid)
                list.Add(hwnd);

            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>
    /// Quét toàn bộ MenuItem đang mở trên tất cả cửa sổ popup / ContextMenu thuộc cùng ProcessId.
    /// </summary>
    public static List<UiaMenuItemMatch> ScanProcessMenuItems(uint pid, IntPtr mainHwnd)
    {
        var results = new List<UiaMenuItemMatch>();
        var hwnds = FindVisibleTopLevelWindowsByPid(pid);

        // Ưu tiên các cửa sổ popup (PopupRoot ContextMenu của WPF) khác mainHwnd trước
        var orderedHwnds = hwnds
            .OrderBy(h => h == mainHwnd ? 1 : 0)
            .ToList();

        var menuItemCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem);

        foreach (IntPtr hwnd in orderedHwnds)
        {
            try
            {
                // Hộp chọn tệp #32770 có MenuItem nội bộ, không thuộc ContextMenu thao tác.
                if (string.Equals(User32.ReadClassName(hwnd), "#32770", StringComparison.OrdinalIgnoreCase))
                    continue;

                AutomationElement? root = AutomationElement.FromHandle(hwnd);
                if (root is null)
                    continue;

                AutomationElementCollection found = root.FindAll(TreeScope.Descendants, menuItemCond);
                if (found.Count == 0)
                    continue;

                int idx = 0;
                foreach (AutomationElement el in found)
                {
                    try
                    {
                        // UIA cũng trả về mục System trong thanh tiêu đề khi ContextMenu chưa mở.
                        // Không dùng các mục trên TitleBar/MenuBar làm dấu hiệu menu thao tác đã sẵn sàng.
                        bool isWindowMenu = false;
                        AutomationElement? ancestor = TreeWalker.ControlViewWalker.GetParent(el);
                        for (int depth = 0; ancestor is not null && depth < 12; depth++)
                        {
                            var type = ancestor.Current.ControlType;
                            if (type == ControlType.TitleBar || type == ControlType.MenuBar)
                            {
                                isWindowMenu = true;
                                break;
                            }
                            if (type == ControlType.Window)
                                break;
                            ancestor = TreeWalker.ControlViewWalker.GetParent(ancestor);
                        }
                        if (isWindowMenu || el.Current.IsOffscreen)
                            continue;

                        string display = ExtractDisplayName(el);
                        string norm = ProcessWindowScanner.NormalizeControlText(display);
                        if (string.IsNullOrWhiteSpace(norm))
                            continue;

                        Rect rect = el.Current.BoundingRectangle;
                        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
                            continue;

                        string autoId = el.Current.AutomationId ?? string.Empty;
                        results.Add(new UiaMenuItemMatch(el, hwnd, display, norm, autoId, rect, idx++));
                    }
                    catch
                    {
                        // Bỏ qua item vừa bị đóng
                    }
                }

                // Nếu tìm thấy menu trong popup của PID thì dừng ngay (không trộn menu khác trên mainHwnd)
                if (results.Count > 0 && hwnd != mainHwnd)
                    break;
            }
            catch
            {
                // Bỏ qua cửa sổ không thể truy vấn UIA
            }
        }

        return results;
    }

    /// <summary>
    /// Mở nút "Tất cả" trên một cửa sổ Alla AI và chờ danh sách MenuItem của ContextMenu hiện ra.
    /// </summary>
    public static Task<(List<UiaMenuItemMatch> Items, string? Error)> OpenAllMenuAndScanItemsAsync(
        IntPtr targetHwnd,
        uint targetPid,
        bool bringToFrontFirst,
        CancellationToken ct)
    {
        return OpenButtonMenuAndScanItemsAsync(targetHwnd, targetPid, "Tất cả", bringToFrontFirst, ct);
    }

    /// <summary>
    /// Mở nút menu thả xuống bất kỳ (như "Tất cả" hoặc "Flow") trên cửa sổ Alla AI và chờ danh sách MenuItem hiện ra.
    /// </summary>
    public static async Task<(List<UiaMenuItemMatch> Items, string? Error)> OpenButtonMenuAndScanItemsAsync(
        IntPtr targetHwnd,
        uint targetPid,
        string buttonText,
        bool bringToFrontFirst,
        CancellationToken ct)
    {
        if (!User32.IsWindow(targetHwnd))
            return ([], "Cửa sổ tiến trình không còn tồn tại.");

        if (!User32.IsWindowEnabled(targetHwnd))
            return ([], "Cửa sổ tiến trình đang bị hộp thoại khác chặn.");

        if (User32.IsIconic(targetHwnd))
        {
            User32.RestoreWindowSilentlyBelow(targetHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        if (bringToFrontFirst)
        {
            BringWindowForeground(targetHwnd);
            await Task.Delay(80, ct);
        }

        var existingItems = await Task.Run(() => ScanProcessMenuItems(targetPid, targetHwnd), ct);
        if (existingItems.Count > 0)
            await DismissOpenMenuPopupAsync(targetHwnd, targetPid, existingItems, ct);

        var btn = await Task.Run(() => FindBestButton(targetHwnd, buttonText, out _), ct);
        if (btn is null)
            return ([], $"Không tìm thấy nút '{buttonText}' trên cửa sổ Alla AI.");

        // Kết thúc hộp xác nhận còn sót trước khi mở menu của tiến trình kế tiếp.
        await TryAutoConfirmDialogsAsync(targetPid, initialWaitMs: 100, ct);
        btn = await Task.Run(() => FindBestButton(targetHwnd, buttonText, out _), ct);
        if (btn is null)
            return ([], $"Không tìm thấy nút '{buttonText}' sau khi đóng hộp thoại.");

        await ActivateButtonAsync(targetHwnd, btn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: true, ct);

        var items = await WaitForMenuItemsAsync(targetPid, targetHwnd, timeoutMs: 1800, ct);
        if (items.Count > 0)
            return (items, null);

        // Lần 2: Thử lại ở chế độ nền (CHỈ đưa lên trước nếu bringToFrontFirst == true; tuyệt đối không đè lên ứng dụng khác khi chạy ngầm!)
        if (bringToFrontFirst)
        {
            BringWindowForeground(targetHwnd);
            await Task.Delay(90, ct);
        }

        await DismissOpenMenuPopupAsync(targetHwnd, targetPid, items, ct);
        btn = await Task.Run(() => FindBestButton(targetHwnd, buttonText, out _), ct);
        if (btn is not null)
        {
            await ActivateButtonAsync(targetHwnd, btn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: true, ct);
            items = await WaitForMenuItemsAsync(targetPid, targetHwnd, timeoutMs: 1800, ct);
            if (items.Count > 0)
                return (items, null);

            await DismissOpenMenuPopupAsync(targetHwnd, targetPid, items, ct);
            btn = await Task.Run(() => FindBestButton(targetHwnd, buttonText, out _), ct);
            if (btn is null)
                return ([], $"Không tìm thấy nút '{buttonText}' khi thử lại.");
            await ActivateButtonAsync(targetHwnd, btn, ControlClickMethod.MouseMessages, fireAndForgetForModalDialog: true, ct);
            items = await WaitForMenuItemsAsync(targetPid, targetHwnd, timeoutMs: 1800, ct);
            if (items.Count > 0)
                return (items, null);
        }

        return ([], $"Đã bấm nút '{buttonText}' nhưng không thấy hộp thoại menu xuất hiện.");
    }

    /// <summary>
    /// Mở menu bất kỳ (như "Tất cả" hoặc "Flow") trên một tiến trình Alla AI và kích hoạt đúng mục theo tên.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> ExecuteButtonMenuItemAsync(
        IntPtr targetHwnd,
        uint targetPid,
        string menuButtonText,
        string menuItemText,
        CancellationToken ct)
    {
        try
        {
            var (items, openErr) = await OpenButtonMenuAndScanItemsAsync(targetHwnd, targetPid, menuButtonText, bringToFrontFirst: false, ct);
            if (items.Count == 0)
                return (false, menuButtonText, openErr ?? $"Không mở được menu '{menuButtonText}'.");

            string targetNorm = ProcessWindowScanner.NormalizeControlText(menuItemText);
            var match = FindMenuItemByNormalizedText(items, targetNorm);

            if (match is null)
            {
                await DismissOpenMenuPopupAsync(targetHwnd, targetPid, items, ct);
                string sample = string.Join(", ", items.Take(8).Select(x => $"'{x.NormalizedName}'"));
                return (false, menuButtonText, $"Không tìm thấy mục '{menuItemText}' trong menu '{menuButtonText}' (thấy: {sample}).");
            }

            return await ActivateMenuItemAsync(match, ct, targetPid);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (false, menuButtonText, $"PID {targetPid}: {ex.Message}");
        }
    }

    /// <summary>
    /// Đóng menu popup đang mở trên tiến trình mẫu sau khi quét danh sách mục cho cửa sổ giả lập.
    /// </summary>
    public static async Task DismissOpenMenuPopupAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<UiaMenuItemMatch>? scannedItems,
        CancellationToken ct)
    {
        try
        {
            scannedItems ??= await Task.Run(() => ScanProcessMenuItems(pid, mainHwnd), ct);
            bool dismissedPopup = false;
            if (scannedItems is not null)
            {
                foreach (IntPtr popup in scannedItems.Select(i => i.PopupHwnd).Distinct())
                {
                    if (popup != IntPtr.Zero && popup != mainHwnd && User32.IsWindow(popup))
                    {
                        User32.PostMessage(popup, User32.WM_KEYDOWN, (IntPtr)(int)Keys.Escape, User32.MakeKeyLParam(Keys.Escape, false));
                        User32.PostMessage(popup, User32.WM_KEYUP, (IntPtr)(int)Keys.Escape, User32.MakeKeyLParam(Keys.Escape, true));
                        dismissedPopup = true;
                    }
                }
            }

            if (!dismissedPopup && scannedItems is { Count: > 0 } && User32.IsWindow(mainHwnd))
            {
                User32.PostMessage(mainHwnd, User32.WM_KEYDOWN, (IntPtr)(int)Keys.Escape, User32.MakeKeyLParam(Keys.Escape, false));
                User32.PostMessage(mainHwnd, User32.WM_KEYUP, (IntPtr)(int)Keys.Escape, User32.MakeKeyLParam(Keys.Escape, true));
            }

            await Task.Delay(40, ct);
        }
        catch { }
    }

    /// <summary>
    /// Mở menu "Flow" trên một tiến trình Alla AI và kích hoạt đúng mục Flow theo tên.
    /// </summary>
    public static Task<(bool Ok, string MethodUsed, string? Error)> ExecuteFlowMenuItemAsync(
        IntPtr targetHwnd,
        uint targetPid,
        string flowItemText,
        CancellationToken ct) =>
        ExecuteButtonMenuItemAsync(targetHwnd, targetPid, "Flow", flowItemText, ct);

    private static async Task<List<UiaMenuItemMatch>> WaitForMenuItemsAsync(uint pid, IntPtr mainHwnd, int timeoutMs, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var items = await Task.Run(() => ScanProcessMenuItems(pid, mainHwnd), ct);
            if (items.Count > 0)
                return items;

            await Task.Delay(35, ct);
        }

        return [];
    }

    public static UiaMenuItemMatch? FindMatchingMenuItem(IReadOnlyList<UiaMenuItemMatch> items, UiaMenuItemMatch masterItem)
    {
        if (items.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(masterItem.AutomationId))
        {
            var byId = items.FirstOrDefault(x => string.Equals(x.AutomationId, masterItem.AutomationId, StringComparison.OrdinalIgnoreCase));
            if (byId is not null)
                return byId;
        }

        var exact = items.FirstOrDefault(x => string.Equals(x.NormalizedName, masterItem.NormalizedName, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact;

        if (masterItem.NormalizedName.Length >= 5)
        {
            var contains = items.FirstOrDefault(x =>
                x.NormalizedName.Contains(masterItem.NormalizedName, StringComparison.OrdinalIgnoreCase)
                || masterItem.NormalizedName.Contains(x.NormalizedName, StringComparison.OrdinalIgnoreCase));
            if (contains is not null)
                return contains;
        }

        if (masterItem.Index >= 0 && masterItem.Index < items.Count)
            return items[masterItem.Index];

        return null;
    }

    public static async Task<(bool Ok, string MethodUsed, string? Error)> ActivateMenuItemAsync(
        UiaMenuItemMatch item,
        CancellationToken ct,
        uint targetPidForAutoYes = 0)
    {
        uint pidToCheck = targetPidForAutoYes;
        if (pidToCheck == 0 && User32.IsWindow(item.PopupHwnd))
            User32.GetWindowThreadProcessId(item.PopupHwnd, out pidToCheck);

        try
        {
            if (!item.Element.Current.IsEnabled)
                return (false, "UIA MenuItem", $"Mục '{item.NormalizedName}' đang bị khóa.");

            if (item.Element.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj)
                && invObj is InvokePattern invokePattern)
            {
                int autoConfirmed = await RunWithAutoConfirmAsync(invokePattern.Invoke, pidToCheck, ct);
                string suffix = autoConfirmed > 0 ? $" + tự bấm {autoConfirmed} hộp thoại" : string.Empty;
                return (true, $"UIA MenuItem Invoke ('{item.NormalizedName}'{suffix})", null);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // Kết quả Invoke có thể chưa rõ. Không gửi lại thao tác mua bằng tọa độ.
            return (false, "UIA MenuItem", $"Không hoàn tất '{item.NormalizedName}': {ex.Message}");
        }

        // Fallback click vào tọa độ BoundingRectangle của MenuItem
        Rect rect = item.BoundingRect;
        if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0)
        {
            int sx = (int)(rect.Left + rect.Width / 2.0);
            int sy = (int)(rect.Top + rect.Height / 2.0);
            var pt = new User32.POINT { X = sx, Y = sy };
            if (User32.IsWindow(item.PopupHwnd) && User32.ScreenToClient(item.PopupHwnd, ref pt))
            {
                IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
                User32.PostMessage(item.PopupHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
                bool down = User32.PostMessage(item.PopupHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
                await Task.Delay(35, ct);
                bool up = User32.PostMessage(item.PopupHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
                if (down && up)
                {
                    if (pidToCheck != 0)
                        await TryAutoConfirmDialogsAsync(pidToCheck, initialWaitMs: 1200, ct);
                    return (true, $"PostMessage MenuItem @ ({pt.X},{pt.Y})", null);
                }
            }

            return (false, "PostMessage MenuItem", "Không gửi được click tới cửa sổ menu.");
        }

        return (false, "UIA", $"Không thể kích hoạt dòng menu '{item.NormalizedName}'.");
    }

    #region Tự động bấm Yes / OK cho mọi hộp thoại xác nhận & thông báo (chạy ngầm không chiếm chuột)

    private enum DialogAutoClickKind
    {
        None,
        Yes,
        Ok
    }

    private static Task StartAutomationAction(Action action)
    {
        var task = Task.Run(action);
        _ = task.ContinueWith(t => DebugLogger.Debug($"UIA action: {t.Exception!.GetBaseException().Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return task;
    }

    // Invoke/Toggle có thể chờ đến khi hộp modal đóng. Theo dõi hộp thoại trên luồng khác
    // trong lúc chờ, đồng thời truyền lỗi thực thi về nơi gọi.
    private static async Task<int> RunWithAutoConfirmAsync(Action action, uint pid, CancellationToken ct, int initialWaitMs = 1200)
    {
        ct.ThrowIfCancellationRequested();
        var task = StartAutomationAction(action);
        await Task.WhenAny(task, Task.Delay(100, ct));
        ct.ThrowIfCancellationRequested();
        if (task.IsFaulted)
            await task;

        int clicked = await TryAutoConfirmDialogsAsync(pid, task.IsCompleted ? initialWaitMs : Math.Max(2000, initialWaitMs), ct);
        await task.WaitAsync(TimeSpan.FromSeconds(2), ct);
        return clicked;
    }

    /// <summary>
    /// Theo dõi và tự động bấm Yes (ưu tiên) và/hoặc OK cho các hộp thoại MessageBox (#32770) hoặc popup xác nhận/thông báo
    /// phát sinh trên tiến trình targetPid (vd: "Xác nhận mở thêm thùng" -> Yes -> "Mở rộng thành công" -> OK).
    /// Gia hạn thời gian chờ sau mỗi lần xác nhận để nhận cả thông báo tiếp theo trả về từ server.
    /// Tuyệt đối bỏ qua OpenFileDialog/SaveFileDialog (chứa 1148/1152 hoặc Edit/ListView).
    /// </summary>
    public static async Task<int> TryAutoConfirmDialogsAsync(
        uint targetPid,
        int initialWaitMs,
        CancellationToken ct,
        int followUpWaitAfterYesMs = 3500)
    {
        if (targetPid == 0)
            return 0;

        int totalClicked = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long deadlineMs = Math.Max(100, initialWaitMs);
        const int maxDurationMs = 15000;
        var clickedButtons = new HashSet<string>(StringComparer.Ordinal);
        bool hasPendingDialog = false;

        while (sw.ElapsedMilliseconds < Math.Min(deadlineMs, maxDurationMs))
        {
            ct.ThrowIfCancellationRequested();

            var scan = await Task.Run(() =>
            {
                var kind = ClickAnyConfirmOrOkDialogOnce(targetPid, clickedButtons, out bool pending);
                return (Kind: kind, Pending: pending);
            }, ct)
                .WaitAsync(TimeSpan.FromSeconds(2), ct);
            DialogAutoClickKind clicked = scan.Kind;
            hasPendingDialog = scan.Pending;
            if (clicked != DialogAutoClickKind.None)
            {
                totalClicked++;
                // OK cũng có thể là xác nhận mua. Không rút ngắn thời gian chờ thông báo kế tiếp.
                deadlineMs = Math.Max(deadlineMs, sw.ElapsedMilliseconds + Math.Max(3500, followUpWaitAfterYesMs));
                await Task.Delay(120, ct);
            }
            else
            {
                await Task.Delay(35, ct);
            }
        }

        if (hasPendingDialog)
            throw new TimeoutException($"PID {targetPid}: Hộp thoại xác nhận chưa đóng sau thời gian chờ.");

        return totalClicked;
    }

    /// <summary>
    /// Dọn nhanh mọi hộp thoại Yes/OK đang mở sẵn trên tiến trình (tránh kẹt hộp thoại OK trả về trễ trước khi chuyển tab/lệnh kế tiếp).
    /// </summary>
    public static int SweepExistingConfirmOrOkDialogs(uint targetPid)
    {
        if (targetPid == 0)
            return 0;

        int cleared = 0;
        var clickedButtons = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 4; i++)
        {
            var kind = ClickAnyConfirmOrOkDialogOnce(targetPid, clickedButtons, out _);
            if (kind == DialogAutoClickKind.None)
                break;

            cleared++;
            Thread.Sleep(70);
        }

        return cleared;
    }

    private static DialogAutoClickKind ClickAnyConfirmOrOkDialogOnce(uint targetPid, HashSet<string> clickedButtons, out bool hasPendingDialog)
    {
        hasPendingDialog = false;
        var hwnds = FindVisibleTopLevelWindowsByPid(targetPid);
        if (hwnds.Count == 0)
            return DialogAutoClickKind.None;

        // Lượt 1: Hộp thoại MessageBox Win32 chuẩn (#32770) — cực nhanh, chạy ngầm 100% không chiếm chuột
        foreach (IntPtr hwnd in hwnds)
        {
            try
            {
                string cls = User32.ReadClassName(hwnd);
                if (!string.Equals(cls, "#32770", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Bỏ qua tuyệt đối OpenFileDialog / SaveFileDialog (nút Tải Config Bank)
                if (User32.GetDlgItem(hwnd, User32.DLG_FILENAME_COMBO_ID) != IntPtr.Zero
                    || User32.GetDlgItem(hwnd, User32.DLG_FILENAME_EDIT_ID) != IntPtr.Zero)
                {
                    continue;
                }

                // Kiểm tra các control con: MessageBox chuẩn chỉ có Button & Static, KHÔNG có Edit/ListView/ComboBox/DirectUIHWND
                bool hasComplexControl = false;
                var childButtons = new List<(IntPtr Hwnd, int CtrlId, string Text)>();
                var messageParts = new List<string>();

                User32.EnumChildWindows(hwnd, (childHwnd, _) =>
                {
                    string childCls = User32.ReadClassName(childHwnd);
                    if (string.Equals(childCls, "DirectUIHWND", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "SysListView32", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "SysTreeView32", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "Edit", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "ComboBox", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "ComboBoxEx32", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(childCls, "ListBox", StringComparison.OrdinalIgnoreCase))
                    {
                        hasComplexControl = true;
                        return false;
                    }

                    if (string.Equals(childCls, "Button", StringComparison.OrdinalIgnoreCase)
                        && User32.IsWindowVisible(childHwnd)
                        && User32.IsWindowEnabled(childHwnd))
                    {
                        int id = User32.GetDlgCtrlID(childHwnd);
                        string txt = CleanDialogButtonText(User32.ReadWindowText(childHwnd));
                        childButtons.Add((childHwnd, id, txt));
                    }
                    else if (string.Equals(childCls, "Static", StringComparison.OrdinalIgnoreCase))
                    {
                        messageParts.Add(User32.ReadWindowText(childHwnd));
                    }

                    return true;
                }, IntPtr.Zero);

                if (hasComplexControl || childButtons.Count == 0 || childButtons.Count > 4)
                    continue;

                string title = User32.ReadWindowText(hwnd);

                // Ưu tiên 1: Nút Yes (IDYES = 6 hoặc chữ Yes / Có / Đồng ý)
                var yesBtn = childButtons.FirstOrDefault(b => b.CtrlId == User32.IDYES)
                          != default
                    ? childButtons.First(b => b.CtrlId == User32.IDYES)
                    : childButtons.FirstOrDefault(b => IsYesButtonText(b.Text));

                if (yesBtn.Hwnd != IntPtr.Zero)
                {
                    hasPendingDialog = true;
                    string key = $"{hwnd}/{yesBtn.Hwnd}/{title}/{string.Join("|", messageParts)}";
                    if (clickedButtons.Contains(key) || !TriggerWin32DialogButton(hwnd, yesBtn.Hwnd, yesBtn.CtrlId))
                        continue;
                    clickedButtons.Add(key);
                    DebugLogger.Info($"[Auto-Yes] PID={targetPid} ('{title}'): Tự động bấm '{yesBtn.Text}' (ID={yesBtn.CtrlId}).");
                    return DialogAutoClickKind.Yes;
                }

                // Ưu tiên 2: Nút OK (IDOK = 1 hoặc chữ OK)
                var okBtn = childButtons.FirstOrDefault(b => b.CtrlId == User32.IDOK)
                         != default
                    ? childButtons.First(b => b.CtrlId == User32.IDOK)
                    : childButtons.FirstOrDefault(b => IsOkButtonText(b.Text));

                if (okBtn.Hwnd != IntPtr.Zero)
                {
                    hasPendingDialog = true;
                    string key = $"{hwnd}/{okBtn.Hwnd}/{title}/{string.Join("|", messageParts)}";
                    if (clickedButtons.Contains(key) || !TriggerWin32DialogButton(hwnd, okBtn.Hwnd, okBtn.CtrlId))
                        continue;
                    clickedButtons.Add(key);
                    DebugLogger.Info($"[Auto-OK] PID={targetPid} ('{title}'): Tự động bấm '{okBtn.Text}' (ID={okBtn.CtrlId}).");
                    return DialogAutoClickKind.Ok;
                }
            }
            catch { }
        }

        // Lượt 2: Dự phòng hộp thoại xác nhận/thông báo WPF tùy biến nhỏ (có Owner, không chứa ô nhập liệu, chỉ 1-3 nút)
        foreach (IntPtr hwnd in hwnds)
        {
            try
            {
                string cls = User32.ReadClassName(hwnd);
                if (string.Equals(cls, "#32770", StringComparison.OrdinalIgnoreCase))
                    continue;

                // Chỉ kiểm tra cửa sổ con có Owner (modal/popup thuộc tiến trình) và kích thước nhỏ gọn
                if (User32.GetWindow(hwnd, User32.GW_OWNER) == IntPtr.Zero)
                    continue;

                if (!User32.GetWindowRect(hwnd, out var rect))
                    continue;

                if (rect.Width < 140 || rect.Height < 70 || rect.Width > 1000 || rect.Height > 700)
                    continue;

                string title = User32.ReadWindowText(hwnd);
                AutomationElement? root = AutomationElement.FromHandle(hwnd);
                if (root is null)
                    continue;

                IntPtr owner = User32.GetWindow(hwnd, User32.GW_OWNER);
                bool isModal = !User32.IsWindowEnabled(owner)
                    || (root.TryGetCurrentPattern(WindowPattern.Pattern, out object? windowObj)
                        && windowObj is WindowPattern wp && wp.Current.IsModal);
                if (!isModal)
                    continue;

                // Bỏ qua nếu hộp thoại có ô nhập liệu/chọn lựa (không phải hộp thoại xác nhận/thông báo đơn thuần)
                var inputCond = new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Tree));
                if (root.FindFirst(TreeScope.Descendants, inputCond) is not null)
                    continue;

                var btnCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                var buttons = root.FindAll(TreeScope.Descendants, btnCond);
                if (buttons.Count == 0 || buttons.Count > 4)
                    continue;

                AutomationElement? wpfYes = null;
                AutomationElement? wpfOk = null;
                string wpfYesText = string.Empty;
                string wpfOkText = string.Empty;

                foreach (AutomationElement b in buttons)
                {
                    try
                    {
                        if (!b.Current.IsEnabled || b.Current.IsOffscreen)
                            continue;

                        string txt = CleanDialogButtonText(ExtractDisplayName(b));
                        if (wpfYes is null && IsYesButtonText(txt))
                        {
                            wpfYes = b;
                            wpfYesText = txt;
                        }
                        else if (wpfOk is null && IsOkButtonText(txt))
                        {
                            wpfOk = b;
                            wpfOkText = txt;
                        }
                    }
                    catch { }
                }

                if (wpfYes is not null && wpfYes.TryGetCurrentPattern(InvokePattern.Pattern, out object? yObj) && yObj is InvokePattern yIp)
                {
                    hasPendingDialog = true;
                    string key = string.Join(",", wpfYes.GetRuntimeId());
                    if (!clickedButtons.Add(key))
                        continue;
                    _ = StartAutomationAction(yIp.Invoke);
                    DebugLogger.Info($"[Auto-Yes WPF] PID={targetPid} ('{title}'): Tự động bấm '{wpfYesText}'.");
                    return DialogAutoClickKind.Yes;
                }

                if (wpfOk is not null && wpfOk.TryGetCurrentPattern(InvokePattern.Pattern, out object? oObj) && oObj is InvokePattern oIp)
                {
                    hasPendingDialog = true;
                    string key = string.Join(",", wpfOk.GetRuntimeId());
                    if (!clickedButtons.Add(key))
                        continue;
                    _ = StartAutomationAction(oIp.Invoke);
                    DebugLogger.Info($"[Auto-OK WPF] PID={targetPid} ('{title}'): Tự động bấm '{wpfOkText}'.");
                    return DialogAutoClickKind.Ok;
                }
            }
            catch { }
        }

        return DialogAutoClickKind.None;
    }

    private static bool TriggerWin32DialogButton(IntPtr dlgHwnd, IntPtr btnHwnd, int ctrlId)
    {
        // Chỉ gửi một lệnh, tránh mua hai lần khi handler chưa đóng hộp thoại ngay.
        return ctrlId != 0
            ? User32.PostMessage(dlgHwnd, User32.WM_COMMAND, User32.MakeWParam(ctrlId, 0), btnHwnd)
            : User32.PostMessage(btnHwnd, User32.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
    }

    private static string CleanDialogButtonText(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        return ProcessWindowScanner.NormalizeControlText(raw.Replace("&", string.Empty)).Trim();
    }

    private static bool IsYesButtonText(string cleaned)
    {
        return string.Equals(cleaned, "Yes", StringComparison.OrdinalIgnoreCase)
            || string.Equals(cleaned, "Có", StringComparison.OrdinalIgnoreCase)
            || string.Equals(cleaned, "Đồng ý", StringComparison.OrdinalIgnoreCase)
            || string.Equals(cleaned, "Xác nhận", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsOkButtonText(string cleaned)
    {
        return string.Equals(cleaned, "OK", StringComparison.OrdinalIgnoreCase);
    }

    #endregion

    /// <summary>
    /// Mở cửa sổ/panel "[ Cài đặt ]" (hoặc bản cũ "[ Setting Tự Động ]") trên tiến trình Alla AI (tự mở "Menu & Party" nếu đang thu gọn).
    /// Tự động nhận diện cả 2 trường hợp: Window riêng thuộc cùng PID hoặc overlay nằm bên trong MainWindow.
    /// </summary>
    public static async Task<(IntPtr SettingHwnd, bool IsSeparateWindow, string? Error)> OpenSettingAutoWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return (IntPtr.Zero, false, "Cửa sổ tiến trình không còn tồn tại.");

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        // 1. Kiểm tra xem cửa sổ Cài đặt đã mở sẵn chưa
        var existing = await Task.Run(() => FindExistingSettingUi(pid, mainHwnd), ct);
        if (existing.SettingHwnd != IntPtr.Zero)
            return (existing.SettingHwnd, existing.IsSeparateWindow, null);

        var beforeHwnds = FindVisibleTopLevelWindowsByPid(pid).ToHashSet();

        static UiaButtonMatch? FindSettingsButton(IntPtr hwnd) =>
            FindBestButton(hwnd, "Cài đặt", out _)
            ?? FindBestButton(hwnd, "Setting Tự Động", out _);

        // 2. Tìm nút "[ Cài đặt ]" (NormalizeControlText bỏ dấu [ ] -> "Cài đặt"; dự phòng bản cũ "Setting Tự Động")
        var btn = await Task.Run(() => FindSettingsButton(mainHwnd), ct);

        // Nếu đang thu gọn thanh bên trái -> tự bấm "Menu & Party" giống cơ chế nút Tải
        if (btn is null)
        {
            var menuPartyBtn = await Task.Run(() => FindBestButton(mainHwnd, "Menu & Party", out _), ct);
            if (menuPartyBtn is not null)
            {
                DebugLogger.Info($"PID={pid}: Không thấy nút 'Cài đặt' (chế độ thu gọn) -> tự bấm '{menuPartyBtn.DisplayName}'...");
                var (mOk, _, _) = await ActivateButtonAsync(mainHwnd, menuPartyBtn, ControlClickMethod.UiAutomationInvoke, false, ct);
                if (!mOk)
                    await ActivateButtonAsync(mainHwnd, menuPartyBtn, ControlClickMethod.MouseMessages, false, ct);

                await Task.Delay(420, ct);
                btn = await Task.Run(() => FindSettingsButton(mainHwnd), ct);
            }
            else
            {
                var (tabOk, tabMethod, _) = await SelectTabOrClickAsync(mainHwnd, "Menu & Party", ct);
                if (tabOk)
                {
                    DebugLogger.Info($"PID={pid}: Đã mở rộng 'Menu & Party' qua {tabMethod}, chờ hiện nút 'Cài đặt'...");
                    await Task.Delay(420, ct);
                    btn = await Task.Run(() => FindSettingsButton(mainHwnd), ct);
                }
            }
        }

        if (btn is null)
            return (IntPtr.Zero, false, "Không tìm thấy nút '[ Cài đặt ]' trên cửa sổ Alla AI.");

        // 3. Bấm nút "[ Cài đặt ]" (async fire-and-forget đề phòng ShowDialog modal)
        var (ok, _, err) = await ActivateButtonAsync(mainHwnd, btn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: true, ct);
        if (!ok)
        {
            (ok, _, err) = await ActivateButtonAsync(mainHwnd, btn, ControlClickMethod.MouseMessages, fireAndForgetForModalDialog: true, ct);
            if (!ok)
                return (IntPtr.Zero, false, err ?? "Không thể bấm nút '[ Cài đặt ]'.");
        }

        // 4. Chờ cửa sổ mới hoặc panel Cài đặt hiện ra
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 2500)
        {
            ct.ThrowIfCancellationRequested();

            // Ưu tiên phát hiện top-level Window mới của cùng PID
            var nowHwnds = FindVisibleTopLevelWindowsByPid(pid);
            foreach (IntPtr h in nowHwnds)
            {
                if (!beforeHwnds.Contains(h) && h != mainHwnd)
                {
                    if (User32.GetWindowRect(h, out var r) && r.Width >= 250 && r.Height >= 180)
                        return (h, true, null);
                }
            }

            // Kiểm tra panel overlay ngay bên trong mainHwnd
            var detected = await Task.Run(() => FindExistingSettingUi(pid, mainHwnd), ct);
            if (detected.SettingHwnd != IntPtr.Zero)
                return (detected.SettingHwnd, detected.IsSeparateWindow, null);

            await Task.Delay(120, ct);
        }

        return (IntPtr.Zero, false, "Đã bấm '[ Cài đặt ]' nhưng không phát hiện thấy cửa sổ Cài đặt.");
    }

    private static (IntPtr SettingHwnd, bool IsSeparateWindow) FindExistingSettingUi(uint pid, IntPtr mainHwnd)
    {
        var hwnds = FindVisibleTopLevelWindowsByPid(pid);

        // Kiểm tra các cửa sổ phụ trước
        foreach (IntPtr h in hwnds)
        {
            if (h == mainHwnd)
                continue;

            string title = ProcessWindowScanner.NormalizeControlText(User32.ReadWindowText(h));
            if (title.Contains("Cài đặt", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Cai dat", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Setting Tự Động", StringComparison.OrdinalIgnoreCase)
                || title.Contains("Setting tu dong", StringComparison.OrdinalIgnoreCase))
            {
                return (h, true);
            }

            if (User32.GetWindowRect(h, out var r) && r.Width >= 300 && r.Height >= 220 && ContainsSettingAutoSignature(h))
                return (h, true);
        }

        // Kiểm tra xem có phải overlay ngay bên trong mainHwnd không
        if (ContainsSettingAutoSignature(mainHwnd))
            return (mainHwnd, false);

        return (IntPtr.Zero, false);
    }

    private static bool ContainsSettingAutoSignature(IntPtr hwnd)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(hwnd);
            if (root is null)
                return false;

            var checkCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox);
            var checks = root.FindAll(TreeScope.Descendants, checkCond);
            foreach (AutomationElement cb in checks)
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(cb));
                    if (norm.Contains("Tự nhận EXP offline", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("Tự động vận tiêu", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("Tự login lại nếu dis", StringComparison.OrdinalIgnoreCase))
                    {
                        return !cb.Current.IsOffscreen || !cb.Current.BoundingRectangle.IsEmpty;
                    }
                }
                catch { }
            }
        }
        catch { }

        return false;
    }

    public static bool IsSettingUiStillOpen(uint pid, IntPtr settingHwnd, IntPtr mainHwnd, bool isSeparateWindow)
    {
        if (isSeparateWindow)
            return User32.IsWindow(settingHwnd) && User32.IsWindowVisible(settingHwnd);

        if (!User32.IsWindow(mainHwnd) || !User32.IsWindowVisible(mainHwnd))
            return false;

        return ContainsSettingAutoSignature(mainHwnd);
    }

    /// <summary>
    /// Chụp đúng control tương tác (CheckBox / Button / RadioButton / TabItem) tại tọa độ click trên cửa sổ Setting Tự Động Master.
    /// </summary>
    public static CapturedSettingControl? CaptureSettingControlAtPoint(uint pid, IntPtr settingHwnd, System.Drawing.Point screenPt)
    {
        try
        {
            AutomationElement? hit = null;

            // Cách 1: AutomationElement.FromPoint rồi leo lên cha tối đa 5 cấp
            try
            {
                AutomationElement? raw = AutomationElement.FromPoint(new System.Windows.Point(screenPt.X, screenPt.Y));
                AutomationElement? cur = raw;
                for (int depth = 0; depth < 6 && cur is not null; depth++)
                {
                    int elPid = cur.Current.ProcessId;
                    if (elPid != (int)pid)
                        break;

                    var ct = cur.Current.ControlType;
                    if (ct == ControlType.CheckBox || ct == ControlType.Button || ct == ControlType.RadioButton || ct == ControlType.TabItem)
                    {
                        hit = cur;
                        break;
                    }

                    cur = TreeWalker.ControlViewWalker.GetParent(cur);
                }
            }
            catch
            {
                // Fallback sang quét theo BoundingRectangle bên dưới
            }

            AutomationElement? root = AutomationElement.FromHandle(settingHwnd);
            if (root is null)
                return null;

            var interactiveCond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

            var allInteractive = root.FindAll(TreeScope.Descendants, interactiveCond);

            // Cách 2 (fallback nếu FromPoint trượt do lớp khung/border đè): tìm phần tử có BoundingRect nhỏ nhất chứa screenPt
            if (hit is null)
            {
                double bestArea = double.MaxValue;
                var wp = new System.Windows.Point(screenPt.X, screenPt.Y);
                foreach (AutomationElement el in allInteractive)
                {
                    try
                    {
                        Rect r = el.Current.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                            continue;

                        if (r.Contains(wp))
                        {
                            double area = r.Width * r.Height;
                            if (area < bestArea)
                            {
                                bestArea = area;
                                hit = el;
                            }
                        }
                    }
                    catch { }
                }
            }

            if (hit is null)
                return null;

            string typeName = hit.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
            string displayName = ExtractDisplayName(hit);
            string normalizedName = ProcessWindowScanner.NormalizeControlText(displayName);
            string autoId = hit.Current.AutomationId ?? string.Empty;

            if (string.IsNullOrWhiteSpace(normalizedName) && string.IsNullOrWhiteSpace(autoId))
                return null;

            // Tính OrdinalIndex trong danh sách các phần tử cùng ControlType và cùng NormalizedName trên settingHwnd
            int ordinal = 0;
            int foundIdx = 0;
            Rect hitRect = hit.Current.BoundingRectangle;
            foreach (AutomationElement el in allInteractive)
            {
                try
                {
                    string elType = el.Current.ControlType.ProgrammaticName.Replace("ControlType.", "");
                    if (!string.Equals(elType, typeName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string elNorm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(el));
                    if (!string.Equals(elNorm, normalizedName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (Automation.Compare(el, hit))
                    {
                        foundIdx = ordinal;
                        break;
                    }

                    Rect r = el.Current.BoundingRectangle;
                    if (!hitRect.IsEmpty && !r.IsEmpty && Math.Abs(r.Left - hitRect.Left) < 3 && Math.Abs(r.Top - hitRect.Top) < 3)
                    {
                        foundIdx = ordinal;
                        break;
                    }

                    ordinal++;
                }
                catch { }
            }

            return new CapturedSettingControl(hit, typeName, displayName, normalizedName, autoId, foundIdx);
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"CaptureSettingControlAtPoint lỗi: {ex.Message}");
            return null;
        }
    }

    public static ToggleState? TryReadToggleState(AutomationElement? element)
    {
        if (element is null)
            return null;

        try
        {
            if (element.TryGetCurrentPattern(TogglePattern.Pattern, out object? obj) && obj is TogglePattern tp)
                return tp.Current.ToggleState;
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Áp dụng hành động Click hoặc Shift+Click đã ghi nhận từ Master sang một cửa sổ Setting Tự Động đích.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> ApplySettingActionAsync(
        IntPtr targetSettingHwnd,
        SettingMirrorAction action,
        CancellationToken ct)
    {
        if (!User32.IsWindow(targetSettingHwnd))
            return (false, "UIA", "Cửa sổ Setting Tự Động đích đã đóng.");

        var targetEl = await Task.Run(() => FindMatchingSettingControl(targetSettingHwnd, action), ct);
        if (targetEl is null)
            return (false, "UIA", $"Không tìm thấy {action.ControlTypeName} '{action.NormalizedName}' trên cửa sổ Setting Tự Động đích.");

        // 1. Nếu là SHIFT + CLICK -> chạy NGẦM 100% không chiếm chuột, không đổi foreground:
        //    Gắn AttachThreadInput + SetKeyboardState(VK_SHIFT | VK_LSHIFT) để WPF Keyboard.Modifiers nhận Shift,
        //    sau đó gửi PostMessage(WM_LBUTTONDOWN/UP với MK_SHIFT) vào tọa độ client (hoặc UIA Pattern dự phòng).
        if (action.IsShiftClick)
        {
            var result = await Task.Run(() => ExecuteBackgroundShiftClick(targetSettingHwnd, targetEl, action), ct);
            User32.GetWindowThreadProcessId(targetSettingHwnd, out uint shiftPid);
            if (result.Ok)
                await TryAutoConfirmDialogsAsync(shiftPid, 180, ct);
            return result;
        }

        // 2. Click thường (chạy ngầm qua UI Automation, không chiếm chuột/focus)
        if (string.Equals(action.ControlTypeName, "CheckBox", StringComparison.OrdinalIgnoreCase))
        {
            if (targetEl.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj) && togObj is TogglePattern tp)
            {
                ToggleState current = tp.Current.ToggleState;
                if (action.DesiredToggleState.HasValue && current == action.DesiredToggleState.Value)
                    return (true, $"UIA CheckBox đã khớp ({current})", null);

                User32.GetWindowThreadProcessId(targetSettingHwnd, out uint togglePid);
                await RunWithAutoConfirmAsync(tp.Toggle, togglePid, ct, initialWaitMs: 180);
                return (true, $"UIA TogglePattern ({current} -> {tp.Current.ToggleState})", null);
            }
        }
        else if (string.Equals(action.ControlTypeName, "TabItem", StringComparison.OrdinalIgnoreCase)
              || string.Equals(action.ControlTypeName, "RadioButton", StringComparison.OrdinalIgnoreCase))
        {
            if (targetEl.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj) && selObj is SelectionItemPattern sp)
            {
                await Task.Run(() => sp.Select(), ct);
                return (true, "UIA SelectionItemPattern", null);
            }
        }

        if (targetEl.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj) && invObj is InvokePattern ip)
        {
            User32.GetWindowThreadProcessId(targetSettingHwnd, out uint settingPid);
            await RunWithAutoConfirmAsync(ip.Invoke, settingPid, ct);
            return (true, "UIA InvokePattern", null);
        }

        // Fallback PostMessage click tọa độ client
        Rect fbRect = targetEl.Current.BoundingRectangle;
        if (!fbRect.IsEmpty && fbRect.Width > 0 && fbRect.Height > 0)
        {
            int sx = string.Equals(action.ControlTypeName, "CheckBox", StringComparison.OrdinalIgnoreCase)
                ? (int)(fbRect.Left + Math.Min(12.0, fbRect.Width / 2.0))
                : (int)(fbRect.Left + fbRect.Width / 2.0);
            int sy = (int)(fbRect.Top + fbRect.Height / 2.0);
            var pt = new User32.POINT { X = sx, Y = sy };
            if (User32.ScreenToClient(targetSettingHwnd, ref pt))
            {
                IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
                User32.PostMessage(targetSettingHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
                bool down = User32.PostMessage(targetSettingHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
                await Task.Delay(30, ct);
                bool up = User32.PostMessage(targetSettingHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
                if (down && up)
                {
                    User32.GetWindowThreadProcessId(targetSettingHwnd, out uint postPid);
                    await TryAutoConfirmDialogsAsync(postPid, 180, ct);
                    return (true, $"PostMessage @ Client({pt.X},{pt.Y})", null);
                }
            }
        }

        return (false, "UIA", $"Không thể kích hoạt {action.ControlTypeName} '{action.NormalizedName}'.");
    }

    /// <summary>
    /// Thực thi Shift+Click hoàn toàn chạy ngầm (KHÔNG di chuyển chuột thật, KHÔNG chiếm chuột, KHÔNG giật cửa sổ foreground).
    /// Chạy trọn vẹn trên 1 worker thread để giữ nguyên ThreadId cho AttachThreadInput + SetKeyboardState.
    /// </summary>
    private static (bool Ok, string MethodUsed, string? Error) ExecuteBackgroundShiftClick(
        IntPtr targetSettingHwnd,
        AutomationElement targetEl,
        SettingMirrorAction action)
    {
        if (!User32.IsWindow(targetSettingHwnd))
            return (false, "Background Shift+Click", "Cửa sổ Setting Tự Động đích đã đóng.");

        try
        {
            if (targetEl.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object? scObj) && scObj is ScrollItemPattern scrollPattern)
            {
                scrollPattern.ScrollIntoView();
                Thread.Sleep(30);
            }
        }
        catch { }

        // Bảo đảm worker thread hiện tại đã có Win32 message queue để AttachThreadInput hoạt động
        User32.PeekMessage(out _, IntPtr.Zero, 0, 0, 0);

        uint curTid = User32.GetCurrentThreadId();
        uint targetTid = User32.GetWindowThreadProcessId(targetSettingHwnd, out _);
        bool attached = targetTid != 0 && curTid != targetTid && User32.AttachThreadInput(curTid, targetTid, true);

        byte[] origKeys = new byte[256];
        bool savedKeys = User32.GetKeyboardState(origKeys);
        IntPtr shiftDownLParam = User32.MakeKeyLParam(Keys.ShiftKey, isKeyUp: false);
        IntPtr shiftUpLParam = User32.MakeKeyLParam(Keys.ShiftKey, isKeyUp: true);

        try
        {
            byte[] modKeys = new byte[256];
            if (savedKeys)
                Array.Copy(origKeys, modKeys, 256);

            // Bật bit 0x80 (Key Down) cho cả VK_SHIFT và VK_LSHIFT trong keyboard state của thread đích
            modKeys[User32.VK_SHIFT] |= 0x80;
            modKeys[User32.VK_LSHIFT] |= 0x80;
            User32.SetKeyboardState(modKeys);

            User32.PostMessage(targetSettingHwnd, User32.WM_KEYDOWN, (IntPtr)User32.VK_SHIFT, shiftDownLParam);
            Thread.Sleep(20);

            // Ưu tiên 1: Gửi PostMessage chuột trái kèm cờ MK_SHIFT vào đúng tọa độ client (kích hoạt cả PreviewMouseLeftButtonDown lẫn Click)
            Rect rect = targetEl.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0)
            {
                int sx = string.Equals(action.ControlTypeName, "CheckBox", StringComparison.OrdinalIgnoreCase)
                    ? (int)(rect.Left + Math.Min(12.0, rect.Width / 2.0))
                    : (int)(rect.Left + rect.Width / 2.0);
                int sy = (int)(rect.Top + rect.Height / 2.0);
                var pt = new User32.POINT { X = sx, Y = sy };

                if (User32.ScreenToClient(targetSettingHwnd, ref pt))
                {
                    IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
                    User32.PostMessage(targetSettingHwnd, User32.WM_MOUSEMOVE, (IntPtr)User32.MK_SHIFT, lParam);
                    bool down = User32.PostMessage(targetSettingHwnd, User32.WM_LBUTTONDOWN, (IntPtr)(User32.MK_LBUTTON | User32.MK_SHIFT), lParam);
                    Thread.Sleep(35);
                    bool up = User32.PostMessage(targetSettingHwnd, User32.WM_LBUTTONUP, (IntPtr)User32.MK_SHIFT, lParam);
                    // Giữ trạng thái Shift thêm một nhịp ngắn để UI thread đích xử lý xong handler Click/Checked
                    Thread.Sleep(55);

                    if (down && up)
                        return (true, $"Background Shift+Click @ Client({pt.X},{pt.Y}) [Attach={attached}]", null);
                }
            }

            // Ưu tiên 2 (dự phòng khi không lấy được tọa độ client): gọi trực tiếp UIA Pattern trong lúc thread đích đang giữ Shift
            if (string.Equals(action.ControlTypeName, "CheckBox", StringComparison.OrdinalIgnoreCase)
                && targetEl.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj)
                && togObj is TogglePattern tp)
            {
                tp.Toggle();
                Thread.Sleep(40);
                return (true, $"Background UIA Shift+Toggle [Attach={attached}]", null);
            }

            if (targetEl.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj)
                && invObj is InvokePattern ip)
            {
                ip.Invoke();
                Thread.Sleep(40);
                return (true, $"Background UIA Shift+Invoke [Attach={attached}]", null);
            }

            return (false, "Background Shift+Click", $"Không thể gửi Shift+Click ngầm tới '{action.NormalizedName}'.");
        }
        catch (Exception ex)
        {
            return (false, "Background Shift+Click", ex.Message);
        }
        finally
        {
            User32.PostMessage(targetSettingHwnd, User32.WM_KEYUP, (IntPtr)User32.VK_SHIFT, shiftUpLParam);
            if (savedKeys)
            {
                // Bảo đảm không để dính bit Shift ảo nếu trước đó Shift không được nhấn
                if (!User32.IsShiftKeyDown())
                {
                    origKeys[User32.VK_SHIFT] &= 0x7F;
                    origKeys[User32.VK_LSHIFT] &= 0x7F;
                }
                User32.SetKeyboardState(origKeys);
            }

            if (attached)
                User32.AttachThreadInput(curTid, targetTid, false);
        }
    }

    private static AutomationElement? FindMatchingSettingControl(IntPtr settingHwnd, SettingMirrorAction action)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(settingHwnd);
            if (root is null)
                return null;

            ControlType ct = action.ControlTypeName switch
            {
                "CheckBox" => ControlType.CheckBox,
                "RadioButton" => ControlType.RadioButton,
                "TabItem" => ControlType.TabItem,
                _ => ControlType.Button
            };

            var found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ct));
            var exactList = new List<AutomationElement>();
            AutomationElement? containsFallback = null;

            foreach (AutomationElement el in found)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(action.AutomationId))
                    {
                        string id = el.Current.AutomationId ?? string.Empty;
                        if (string.Equals(id, action.AutomationId, StringComparison.OrdinalIgnoreCase))
                            return el;
                    }

                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(el));
                    if (string.Equals(norm, action.NormalizedName, StringComparison.OrdinalIgnoreCase))
                    {
                        exactList.Add(el);
                    }
                    else if (containsFallback is null
                        && action.NormalizedName.Length >= 6
                        && (norm.Contains(action.NormalizedName, StringComparison.OrdinalIgnoreCase)
                            || action.NormalizedName.Contains(norm, StringComparison.OrdinalIgnoreCase)))
                    {
                        containsFallback = el;
                    }
                }
                catch { }
            }

            if (exactList.Count > 0)
            {
                int idx = Math.Clamp(action.OrdinalIndex, 0, exactList.Count - 1);
                return exactList[idx];
            }

            return containsFallback;
        }
        catch
        {
            return null;
        }
    }

    public static async Task CloseSettingWindowAsync(IntPtr settingHwnd, bool isSeparateWindow, CancellationToken ct)
    {
        if (!User32.IsWindow(settingHwnd))
            return;

        var closeBtn = await Task.Run(() => FindBestButton(settingHwnd, "Đóng", out _), ct);
        if (closeBtn is not null)
        {
            await ActivateButtonAsync(settingHwnd, closeBtn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: true, ct);
            return;
        }

        if (isSeparateWindow)
            User32.PostMessage(settingHwnd, User32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    public static void BringWindowForeground(IntPtr hwnd)
    {
        if (!User32.IsWindow(hwnd))
            return;

        if (User32.IsIconic(hwnd))
            User32.ShowWindow(hwnd, User32.SW_RESTORE);

        User32.BringWindowToTop(hwnd);
        User32.SetForegroundWindow(hwnd);
    }

    #endregion

    #region Hỗ trợ Tab Shop & Quét các Tab Đội hình (v1.0.6)

    private static readonly string[] NonTeamTopTabNames =
    [
        "Script Train và Quest",
        "Premium",
        "Đặc biệt",
        "Event"
    ];

    private static bool IsNonTeamTopTab(string normalizedName)
    {
        foreach (string fixedName in NonTeamTopTabNames)
        {
            if (string.Equals(normalizedName, fixedName, StringComparison.OrdinalIgnoreCase)
                || normalizedName.Contains(fixedName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Tìm tất cả các Tab đội hình (tên nhân vật thay đổi theo từng tiến trình, nằm cùng hàng bên trái các tab
    /// 'Script Train và Quest' / 'Đặc biệt' / 'Event') theo thứ tự từ trái sang phải.
    /// </summary>
    public static List<UiaTeamTabMatch> FindTeamMemberTabs(IntPtr windowHwnd)
    {
        var results = new List<UiaTeamTabMatch>();
        if (!User32.IsWindow(windowHwnd))
            return results;

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return results;

            var tabCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            AutomationElementCollection allTabs = root.FindAll(TreeScope.Descendants, tabCond);

            // 1. Tìm tab mốc cố định trên cùng ('Đặc biệt', 'Script Train và Quest' hoặc 'Event')
            AutomationElement? anchorTab = null;
            Rect anchorRect = Rect.Empty;
            foreach (AutomationElement tab in allTabs)
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(tab));
                    if (IsNonTeamTopTab(norm))
                    {
                        anchorTab = tab;
                        anchorRect = tab.Current.BoundingRectangle;
                        break;
                    }
                }
                catch { }
            }

            var candidates = new List<(AutomationElement El, string Display, string Norm, Rect Bounds)>();

            // Cách A: Lấy trực tiếp các TabItem anh em cùng Parent TabControl với tab mốc
            if (anchorTab is not null)
            {
                try
                {
                    AutomationElement? parent = TreeWalker.ControlViewWalker.GetParent(anchorTab);
                    if (parent is not null)
                    {
                        var siblings = parent.FindAll(TreeScope.Children, tabCond);
                        foreach (AutomationElement sib in siblings)
                        {
                            try
                            {
                                string disp = ExtractDisplayName(sib);
                                string norm = ProcessWindowScanner.NormalizeControlText(disp);
                                if (IsNonTeamTopTab(norm))
                                    continue;

                                Rect r = sib.Current.BoundingRectangle;
                                // Bỏ qua tab chức năng nằm bên phải anchor hoặc tab ẩn rỗng
                                if (!anchorRect.IsEmpty && !r.IsEmpty && r.Left >= anchorRect.Left - 2)
                                    continue;

                                candidates.Add((sib, disp, norm, r));
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            // Cách B (dự phòng nếu cấu trúc Parent khác): lấy mọi TabItem nằm cùng hàng dọc (±10px) và bên trái tab mốc
            if (candidates.Count == 0 && !anchorRect.IsEmpty)
            {
                foreach (AutomationElement tab in allTabs)
                {
                    try
                    {
                        string disp = ExtractDisplayName(tab);
                        string norm = ProcessWindowScanner.NormalizeControlText(disp);
                        if (IsNonTeamTopTab(norm))
                            continue;

                        Rect r = tab.Current.BoundingRectangle;
                        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                            continue;

                        if (Math.Abs(r.Top - anchorRect.Top) <= 10 && r.Left < anchorRect.Left - 2)
                        {
                            candidates.Add((tab, disp, norm, r));
                        }
                    }
                    catch { }
                }
            }

            // Sắp xếp theo thứ tự từ trái sang phải
            candidates.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));

            for (int i = 0; i < candidates.Count; i++)
            {
                var c = candidates[i];
                string label = string.IsNullOrWhiteSpace(c.Norm) ? $"Đội viên {i + 1}" : c.Norm;
                results.Add(new UiaTeamTabMatch(c.El, c.Display, label, c.Bounds.Left, i));
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"UIA FindTeamMemberTabs(0x{windowHwnd.ToInt64():X8}) lỗi: {ex.Message}");
        }

        return results;
    }

    /// <summary>
    /// Chọn một TabItem cụ thể (như Tab đội hình) hoàn toàn chạy ngầm qua UIA SelectionItemPattern (không chiếm chuột).
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> SelectTabElementAsync(
        IntPtr windowHwnd,
        AutomationElement tabElement,
        string tabLabel,
        CancellationToken ct)
    {
        try
        {
            if (tabElement.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj)
                && selObj is SelectionItemPattern selPattern)
            {
                await Task.Run(() => selPattern.Select(), ct);
                return (true, $"UIA SelectionItemPattern.Select ('{tabLabel}')", null);
            }

            if (tabElement.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj)
                && invObj is InvokePattern invPattern)
            {
                await Task.Run(() => invPattern.Invoke(), ct);
                return (true, $"UIA InvokePattern.Invoke ('{tabLabel}')", null);
            }

            // Fallback PostMessage click tọa độ client (bấm lệch trái một chút để không bấm nhầm nút cờ bên phải tab!)
            Rect rect = tabElement.Current.BoundingRectangle;
            if (!rect.IsEmpty && rect.Width > 0 && rect.Height > 0)
            {
                int sx = (int)(rect.Left + Math.Min(28.0, rect.Width * 0.35));
                int sy = (int)(rect.Top + rect.Height / 2.0);
                var pt = new User32.POINT { X = sx, Y = sy };
                if (User32.ScreenToClient(windowHwnd, ref pt))
                {
                    IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
                    User32.PostMessage(windowHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
                    bool down = User32.PostMessage(windowHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
                    await Task.Delay(30, ct);
                    bool up = User32.PostMessage(windowHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
                    if (down && up)
                        return (true, $"PostMessage Tab @ Client({pt.X},{pt.Y}) ('{tabLabel}')", null);
                }
            }

            return (false, "UIA", $"Không thể chọn tab '{tabLabel}'.");
        }
        catch (Exception ex)
        {
            return (false, "UIA", $"Lỗi chọn tab '{tabLabel}': {ex.Message}");
        }
    }

    public enum CheckBoxEnsureStatus
    {
        NotFound,
        AlreadyChecked,
        NewlyChecked,
        Failed
    }

    /// <summary>
    /// Tìm hộp kiểm (CheckBox) theo tên trên cửa sổ WPF; nếu chưa được tick thì tick chọn chạy ngầm (KHÔNG chiếm chuột).
    /// </summary>
    public static async Task<(CheckBoxEnsureStatus Status, string Detail)> EnsureCheckBoxCheckedAsync(
        IntPtr windowHwnd,
        string checkBoxText,
        CancellationToken ct)
    {
        string targetNorm = ProcessWindowScanner.NormalizeControlText(checkBoxText);

        var cbEl = await Task.Run(() => FindCheckBoxByName(windowHwnd, targetNorm), ct);
        if (cbEl is null)
            return (CheckBoxEnsureStatus.NotFound, $"Không thấy CheckBox '{checkBoxText}'.");

        try
        {
            if (cbEl.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj)
                && togObj is TogglePattern tp)
            {
                if (tp.Current.ToggleState == ToggleState.On)
                    return (CheckBoxEnsureStatus.AlreadyChecked, "Đã được tick sẵn (ToggleState=On).");

                await Task.Run(() => tp.Toggle(), ct);
                await Task.Delay(60, ct);

                if (tp.Current.ToggleState == ToggleState.On)
                    return (CheckBoxEnsureStatus.NewlyChecked, "Đã tick chọn thành công (UIA TogglePattern).");

                // Nếu vẫn chưa thành On (trường hợp Indeterminate hoặc handler cần click) -> dự phòng PostMessage click ô tick
                if (await TryPostClickCheckBoxAsync(windowHwnd, cbEl, ct))
                {
                    await Task.Delay(60, ct);
                    if (tp.Current.ToggleState == ToggleState.On)
                        return (CheckBoxEnsureStatus.NewlyChecked, "Đã tick chọn thành công (PostMessage dự phòng).");
                }

                return (CheckBoxEnsureStatus.Failed, $"Đã gửi Toggle nhưng trạng thái vẫn là {tp.Current.ToggleState}.");
            }

            // Fallback nếu không có TogglePattern: gửi PostMessage click ô vuông bên trái
            if (await TryPostClickCheckBoxAsync(windowHwnd, cbEl, ct))
                return (CheckBoxEnsureStatus.NewlyChecked, "Đã gửi click ngầm (PostMessage).");

            return (CheckBoxEnsureStatus.Failed, "CheckBox không hỗ trợ TogglePattern và không lấy được tọa độ.");
        }
        catch (Exception ex)
        {
            return (CheckBoxEnsureStatus.Failed, $"Lỗi xử lý CheckBox '{checkBoxText}': {ex.Message}");
        }
    }

    private static AutomationElement? FindCheckBoxByName(IntPtr windowHwnd, string targetNorm)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return null;

            var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox);
            var found = root.FindAll(TreeScope.Descendants, cond);

            AutomationElement? fallback = null;
            foreach (AutomationElement el in found)
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(el));
                    if (string.IsNullOrWhiteSpace(norm))
                        continue;

                    if (string.Equals(norm, targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!el.Current.IsOffscreen)
                            return el;
                        fallback ??= el;
                    }
                    else if (fallback is null && targetNorm.Length >= 6
                        && norm.Contains(targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        if (!el.Current.IsOffscreen)
                            fallback = el;
                    }
                }
                catch { }
            }

            return fallback;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<bool> TryPostClickCheckBoxAsync(IntPtr windowHwnd, AutomationElement cbEl, CancellationToken ct)
    {
        Rect rect = cbEl.Current.BoundingRectangle;
        if (rect.IsEmpty || rect.Width <= 0 || rect.Height <= 0)
            return false;

        int sx = (int)(rect.Left + Math.Min(10.0, rect.Width / 2.0));
        int sy = (int)(rect.Top + rect.Height / 2.0);
        var pt = new User32.POINT { X = sx, Y = sy };
        if (!User32.ScreenToClient(windowHwnd, ref pt))
            return false;

        IntPtr lParam = User32.MakeLParam(pt.X, pt.Y);
        User32.PostMessage(windowHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
        bool down = User32.PostMessage(windowHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
        await Task.Delay(30, ct);
        bool up = User32.PostMessage(windowHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
        return down && up;
    }

    #endregion

    #region Cửa sổ giả lập tổng Setting Tự Động & Đồng bộ xác minh (v1.0.7-test)

    /// <summary>
    /// Quét toàn bộ CheckBox trong cửa sổ Setting Tự Động (kèm trạng thái hiện tại, OrdinalIndex và tọa độ để phân nhóm).
    /// </summary>
    public static List<UiaSettingCheckBoxInfo> ScanSettingCheckBoxes(IntPtr settingHwnd)
    {
        var results = new List<UiaSettingCheckBoxInfo>();
        if (!User32.IsWindow(settingHwnd))
            return results;

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(settingHwnd);
            if (root is null)
                return results;

            var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox);
            var found = root.FindAll(TreeScope.Descendants, cond);
            var nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (AutomationElement el in found)
            {
                try
                {
                    string display = ExtractDisplayName(el);
                    string norm = ProcessWindowScanner.NormalizeControlText(display);
                    string autoId = el.Current.AutomationId ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(norm) && string.IsNullOrWhiteSpace(autoId))
                        continue;

                    // Loại bỏ các CheckBox của cửa sổ chính Alla AI nếu Setting Tự Động là overlay nằm trong MainWindow
                    if (IsMainWindowNonSettingCheckBox(norm))
                        continue;

                    bool isChecked = TryReadToggleState(el) == ToggleState.On;
                    Rect bounds = el.Current.BoundingRectangle;

                    nameCounts.TryGetValue(norm, out int ordinal);
                    nameCounts[norm] = ordinal + 1;

                    results.Add(new UiaSettingCheckBoxInfo(el, display, norm, autoId, ordinal, isChecked, bounds));
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"ScanSettingCheckBoxes(0x{settingHwnd.ToInt64():X8}) lỗi: {ex.Message}");
        }

        return results;
    }

    private static bool IsMainWindowNonSettingCheckBox(string norm)
    {
        return norm.Equals("Low Ram", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Gmail", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tạo Char", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Auto mem", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Chọn kênh", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự động chạy trốn", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự đổi safe", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự điền", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Train", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Xe", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Chế độ AI", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("AIv2", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự động rút thẻ", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự động rút tướng", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự động mua Triệu gọi 60k", StringComparison.OrdinalIgnoreCase)
            || norm.Equals("Tự động mua Vé Dị Giới", StringComparison.OrdinalIgnoreCase);
    }

    private static UiaSettingCheckBoxInfo? MatchSettingCheckBox(
        IReadOnlyList<UiaSettingCheckBoxInfo> liveBoxes,
        SettingSyncItemSpec spec)
    {
        if (!string.IsNullOrWhiteSpace(spec.AutomationId))
        {
            var byId = liveBoxes.FirstOrDefault(b =>
                string.Equals(b.AutomationId, spec.AutomationId, StringComparison.OrdinalIgnoreCase));
            if (byId is not null)
                return byId;
        }

        var exactMatches = liveBoxes
            .Where(b => string.Equals(b.NormalizedName, spec.NormalizedName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (exactMatches.Count > 0)
        {
            int idx = Math.Clamp(spec.OrdinalIndex, 0, exactMatches.Count - 1);
            return exactMatches[idx];
        }

        if (spec.NormalizedName.Length >= 6)
        {
            var contains = liveBoxes.FirstOrDefault(b =>
                b.NormalizedName.Contains(spec.NormalizedName, StringComparison.OrdinalIgnoreCase)
                || spec.NormalizedName.Contains(b.NormalizedName, StringComparison.OrdinalIgnoreCase));
            if (contains is not null)
                return contains;
        }

        return null;
    }

    /// <summary>
    /// Đọc 4 ô nhập HP/SP (Số lượng HP, Số lượng SP, Ngưỡng HP %, Ngưỡng SP %) trong cửa sổ Setting Tự Động.
    /// </summary>
    public static HpSpValues ReadHpSpValues(IntPtr settingHwnd)
    {
        var (buyHpEl, buySpEl, threshHpEl, threshSpEl) = FindHpSpEditElements(settingHwnd);
        return new HpSpValues(
            TryReadEditValue(buyHpEl),
            TryReadEditValue(buySpEl),
            TryReadEditValue(threshHpEl),
            TryReadEditValue(threshSpEl));
    }

    private static (AutomationElement? BuyHp, AutomationElement? BuySp, AutomationElement? ThreshHp, AutomationElement? ThreshSp) FindHpSpEditElements(IntPtr settingHwnd)
    {
        if (!User32.IsWindow(settingHwnd))
            return (null, null, null, null);

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(settingHwnd);
            if (root is null)
                return (null, null, null, null);

            // 1. Tìm mốc nút "Mua ngay" và nhãn "Số lượng HP" / "Ngưỡng ăn"
            Rect muaNgayRect = Rect.Empty;
            Rect qtyLabelRect = Rect.Empty;
            Rect threshLabelRect = Rect.Empty;

            var btnCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            foreach (AutomationElement b in root.FindAll(TreeScope.Descendants, btnCond))
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(b));
                    if (string.Equals(norm, "Mua ngay", StringComparison.OrdinalIgnoreCase))
                    {
                        muaNgayRect = b.Current.BoundingRectangle;
                        break;
                    }
                }
                catch { }
            }

            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            foreach (AutomationElement t in root.FindAll(TreeScope.Descendants, textCond))
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(t));
                    if (qtyLabelRect.IsEmpty && norm.Contains("Số lượng HP", StringComparison.OrdinalIgnoreCase))
                        qtyLabelRect = t.Current.BoundingRectangle;
                    else if (threshLabelRect.IsEmpty && (norm.Contains("Ngưỡng ăn", StringComparison.OrdinalIgnoreCase) || norm.Contains("hồi tới", StringComparison.OrdinalIgnoreCase)))
                        threshLabelRect = t.Current.BoundingRectangle;
                }
                catch { }
            }

            // 2. Lấy toàn bộ các ô Edit có tọa độ hiển thị hợp lệ
            var editCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit);
            var edits = new List<(AutomationElement El, Rect Bounds)>();
            foreach (AutomationElement ed in root.FindAll(TreeScope.Descendants, editCond))
            {
                try
                {
                    Rect r = ed.Current.BoundingRectangle;
                    if (!r.IsEmpty && r.Width > 10 && r.Height > 10)
                        edits.Add((ed, r));
                }
                catch { }
            }

            if (edits.Count == 0)
                return (null, null, null, null);

            // Hàng 1: Số lượng HP / SP (cùng hàng dọc với nút "Mua ngay" hoặc nhãn "Số lượng HP", và nằm bên trái "Mua ngay")
            List<(AutomationElement El, Rect Bounds)> row1 = [];
            if (!muaNgayRect.IsEmpty)
            {
                double midY = muaNgayRect.Top + muaNgayRect.Height / 2.0;
                row1 = edits
                    .Where(e => Math.Abs((e.Bounds.Top + e.Bounds.Height / 2.0) - midY) <= 18
                             && e.Bounds.Left < muaNgayRect.Left
                             && (qtyLabelRect.IsEmpty || e.Bounds.Left >= qtyLabelRect.Left + 20))
                    .OrderBy(e => e.Bounds.Left)
                    .ToList();
            }
            else if (!qtyLabelRect.IsEmpty)
            {
                double midY = qtyLabelRect.Top + qtyLabelRect.Height / 2.0;
                row1 = edits
                    .Where(e => Math.Abs((e.Bounds.Top + e.Bounds.Height / 2.0) - midY) <= 18
                             && e.Bounds.Left >= qtyLabelRect.Right - 10)
                    .OrderBy(e => e.Bounds.Left)
                    .ToList();
            }

            // Hàng 2: Ngưỡng ăn / hồi tới (%)
            List<(AutomationElement El, Rect Bounds)> row2 = [];
            if (!threshLabelRect.IsEmpty)
            {
                double midY = threshLabelRect.Top + threshLabelRect.Height / 2.0;
                row2 = edits
                    .Where(e => Math.Abs((e.Bounds.Top + e.Bounds.Height / 2.0) - midY) <= 18
                             && e.Bounds.Left >= threshLabelRect.Left + 20)
                    .OrderBy(e => e.Bounds.Left)
                    .ToList();
            }

            // Fallback cho Hàng 2 theo cột của Hàng 1 (ngay bên dưới 2 ô Hàng 1)
            if (row2.Count < 2 && row1.Count >= 2)
            {
                double minLeft = row1[0].Bounds.Left - 25;
                double maxLeft = row1[1].Bounds.Right + 25;
                double minTop = row1[0].Bounds.Bottom + 10;
                double maxTop = row1[0].Bounds.Bottom + 90;

                row2 = edits
                    .Where(e => e.Bounds.Left >= minLeft && e.Bounds.Right <= maxLeft
                             && e.Bounds.Top >= minTop && e.Bounds.Top <= maxTop)
                    .OrderBy(e => e.Bounds.Left)
                    .ToList();
            }

            AutomationElement? buyHp = row1.Count >= 1 ? row1[0].El : null;
            AutomationElement? buySp = row1.Count >= 2 ? row1[1].El : null;
            AutomationElement? threshHp = row2.Count >= 1 ? row2[0].El : null;
            AutomationElement? threshSp = row2.Count >= 2 ? row2[1].El : null;

            return (buyHp, buySp, threshHp, threshSp);
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"FindHpSpEditElements lỗi: {ex.Message}");
            return (null, null, null, null);
        }
    }

    private static string? TryReadEditValue(AutomationElement? editEl)
    {
        if (editEl is null)
            return null;

        try
        {
            if (editEl.TryGetCurrentPattern(ValuePattern.Pattern, out object? obj) && obj is ValuePattern vp)
                return vp.Current.Value?.Trim();
        }
        catch { }

        return null;
    }

    private static bool TrySetEditValue(AutomationElement? editEl, string newValue)
    {
        if (editEl is null)
            return false;

        try
        {
            if (editEl.TryGetCurrentPattern(ValuePattern.Pattern, out object? obj) && obj is ValuePattern vp)
            {
                vp.SetValue(newValue);
                return true;
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"TrySetEditValue('{newValue}') lỗi: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// Thực thi Lưu Nhanh (F2) trên 1 tiến trình: ưu tiên bấm nút "Lưu Nhanh (F2)", nếu không thấy (thu gọn) gửi phím F2 ngầm.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> QuickSaveF2WindowAsync(
        IntPtr mainHwnd,
        uint pid,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return (false, "F2", "Cửa sổ không còn tồn tại.");

        var btn = await Task.Run(() =>
            FindBestButton(mainHwnd, "Lưu Nhanh (F2)", out _)
            ?? FindBestButton(mainHwnd, "Lưu Nhanh", out _), ct);

        if (btn is not null && btn.IsEnabled)
        {
            var (ok, method, _) = await ActivateButtonAsync(
                mainHwnd,
                btn,
                ControlClickMethod.UiAutomationInvoke,
                fireAndForgetForModalDialog: false,
                ct);
            if (ok)
                return (true, $"Nút '{btn.DisplayName}' ({method})", null);
        }

        // Dự phòng gửi phím F2 trực tiếp bằng PostMessage
        IntPtr vkF2 = (IntPtr)(int)Keys.F2;
        bool down = User32.PostMessage(mainHwnd, User32.WM_KEYDOWN, vkF2, User32.MakeKeyLParam(Keys.F2, isKeyUp: false));
        await Task.Delay(35, ct);
        bool up = User32.PostMessage(mainHwnd, User32.WM_KEYUP, vkF2, User32.MakeKeyLParam(Keys.F2, isKeyUp: true));

        if (down && up)
        {
            await TryAutoConfirmDialogsAsync(pid, 1200, ct);
            return (true, "Phím F2 (WM_KEYDOWN/UP)", null);
        }

        return (false, "F2", "Không bấm được nút Lưu Nhanh và gửi phím F2 thất bại.");
    }

    /// <summary>
    /// Đồng bộ toàn bộ trạng thái CheckBox tiêu chuẩn + giá trị HP/SP (nếu người dùng có thay đổi)
    /// lên một tiến trình Alla AI (có thể lặp qua tất cả tài khoản phụ trong team nếu syncSubAccounts = true),
    /// sau đó QUÉT LẠI & SO SÁNH xác minh từng ô (tự retry 1 lần nếu có ô bị lệch).
    /// </summary>
    public static async Task<SettingVerifyResult> SyncAndVerifySettingOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<SettingSyncItemSpec> standardSpecs,
        HpSpSyncSpec? hpSpSpec,
        bool syncSubAccounts,
        bool closeAfterSync,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return new SettingVerifyResult(false, standardSpecs.Count, 0, 0, [], "Cửa sổ tiến trình không còn tồn tại.", 0);

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        // Nếu người dùng chọn đồng bộ cả tài khoản phụ -> duyệt toàn bộ các tab thành viên trong team
        if (syncSubAccounts)
        {
            // Đóng sẵn Setting Tự Động nếu đang mở để chuyển tab thành viên mượt mà
            var existingBefore = await Task.Run(() => FindExistingSettingUi(pid, mainHwnd), ct);
            if (existingBefore.SettingHwnd != IntPtr.Zero)
            {
                await CloseSettingWindowAsync(existingBefore.SettingHwnd, existingBefore.IsSeparateWindow, ct);
                await Task.Delay(140, ct);
            }

            var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
            if (teamTabs.Count > 1)
            {
                int sumExpected = 0;
                int sumMatched = 0;
                int sumApplied = 0;
                int syncedAccs = 0;
                var allMismatches = new List<string>();

                for (int t = 0; t < teamTabs.Count; t++)
                {
                    ct.ThrowIfCancellationRequested();
                    var tab = teamTabs[t];
                    var (selOk, _, selErr) = await SelectTabElementAsync(mainHwnd, tab.Element, tab.NormalizedName, ct);
                    if (!selOk)
                    {
                        allMismatches.Add($"[{tab.NormalizedName}: không chuyển được tab - {selErr}]");
                        continue;
                    }

                    await Task.Delay(150, ct);

                    // Luôn đóng Setting sau mỗi tài khoản phụ để tài khoản kế tiếp mở sạch dữ liệu mới (trừ tài khoản cuối nếu !closeAfterSync)
                    bool shouldClose = closeAfterSync || (t < teamTabs.Count - 1);
                    var subRes = await SyncSingleAccountSettingAsync(mainHwnd, pid, standardSpecs, hpSpSpec, shouldClose, ct);

                    if (!subRes.OpenedSetting || !string.IsNullOrEmpty(subRes.Error))
                    {
                        allMismatches.Add($"[{tab.NormalizedName}: {subRes.Error}]");
                    }
                    else
                    {
                        syncedAccs++;
                        sumExpected += subRes.TotalExpected;
                        sumMatched += subRes.MatchedCount;
                        sumApplied += subRes.AppliedChanges;
                        foreach (string m in subRes.MismatchedNames)
                            allMismatches.Add($"[{tab.NormalizedName}] {m}");
                    }

                    if (t < teamTabs.Count - 1)
                        await Task.Delay(120, ct);
                }

                // Trả lại tab đầu tiên (đội trưởng) sau khi xong tất cả tài khoản phụ
                try
                {
                    await SelectTabElementAsync(mainHwnd, teamTabs[0].Element, teamTabs[0].NormalizedName, CancellationToken.None);
                }
                catch { }

                return new SettingVerifyResult(
                    syncedAccs > 0,
                    sumExpected,
                    sumMatched,
                    sumApplied,
                    allMismatches,
                    syncedAccs == 0 ? "Không đồng bộ được tài khoản nào trong team." : null,
                    syncedAccs);
            }
        }

        // Chế độ mặc định (hoặc chỉ có 1 tab): đồng bộ trên tài khoản hiện tại
        return await SyncSingleAccountSettingAsync(mainHwnd, pid, standardSpecs, hpSpSpec, closeAfterSync, ct);
    }

    private static async Task<SettingVerifyResult> SyncSingleAccountSettingAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<SettingSyncItemSpec> standardSpecs,
        HpSpSyncSpec? hpSpSpec,
        bool closeAfterSync,
        CancellationToken ct)
    {
        var (settingHwnd, isSeparate, openErr) = await OpenSettingAutoWindowAsync(mainHwnd, pid, ct);
        if (settingHwnd == IntPtr.Zero)
        {
            return new SettingVerifyResult(false, standardSpecs.Count, 0, 0, [], openErr ?? "Không mở được Setting Tự Động.", 0);
        }

        try
        {
            await Task.Delay(150, ct);
            var liveBoxes = await Task.Run(() => ScanSettingCheckBoxes(settingHwnd), ct);
            if (liveBoxes.Count == 0)
            {
                return new SettingVerifyResult(true, standardSpecs.Count, 0, 0, [], "Không quét được danh sách CheckBox trong cửa sổ Setting Tự Động.", 0);
            }

            int appliedChanges = 0;

            // Lượt 1: Áp dụng toàn bộ CheckBox tiêu chuẩn (Click thường / Shift+Click ngầm)
            foreach (var spec in standardSpecs)
            {
                ct.ThrowIfCancellationRequested();
                var match = MatchSettingCheckBox(liveBoxes, spec);
                if (match is null)
                    continue;

                bool changed = await ApplySingleStandardCheckBoxAsync(settingHwnd, match, spec, ct);
                if (changed)
                    appliedChanges++;
            }

            // Áp dụng các ô HP/SP nếu người dùng có thay đổi giá trị
            if (hpSpSpec is not null && hpSpSpec.HasAnyChange)
            {
                appliedChanges += await Task.Run(() => ApplyHpSpChanges(settingHwnd, hpSpSpec), ct);
            }

            // Chờ UI WPF cập nhật hoàn toàn rồi QUÉT LẠI ĐỂ SO SÁNH XÁC MINH
            await Task.Delay(200, ct);
            var verifyBoxes = await Task.Run(() => ScanSettingCheckBoxes(settingHwnd), ct);
            var retryNeeded = new List<(UiaSettingCheckBoxInfo Live, SettingSyncItemSpec Spec)>();

            foreach (var spec in standardSpecs)
            {
                var match = MatchSettingCheckBox(verifyBoxes, spec);
                if (match is null)
                    continue;

                bool expectedOn = spec.TargetState is SettingCheckState.CheckedNormal or SettingCheckState.CheckedShift;
                if (match.IsChecked != expectedOn)
                    retryNeeded.Add((match, spec));
            }

            // Nếu có ô nào chưa khớp sau lượt 1 -> tự động bấm lại 1 lần nữa rồi xác minh lần cuối
            if (retryNeeded.Count > 0)
            {
                DebugLogger.Warn($"[Setting Verify] PID={pid}: Phát hiện {retryNeeded.Count} ô chưa khớp tiêu chuẩn -> Tự động thử đồng bộ lại...");
                foreach (var (live, spec) in retryNeeded)
                {
                    ct.ThrowIfCancellationRequested();
                    await ApplySingleStandardCheckBoxAsync(settingHwnd, live, spec, ct);
                    appliedChanges++;
                }

                await Task.Delay(200, ct);
                verifyBoxes = await Task.Run(() => ScanSettingCheckBoxes(settingHwnd), ct);
            }

            // Tổng hợp kết quả so sánh cuối cùng (CheckBox + HP/SP đã thay đổi)
            int totalFound = 0;
            int matched = 0;
            var mismatched = new List<string>();

            foreach (var spec in standardSpecs)
            {
                var match = MatchSettingCheckBox(verifyBoxes, spec);
                if (match is null)
                    continue;

                totalFound++;
                bool expectedOn = spec.TargetState is SettingCheckState.CheckedNormal or SettingCheckState.CheckedShift;
                if (match.IsChecked == expectedOn)
                {
                    matched++;
                }
                else
                {
                    mismatched.Add($"{spec.NormalizedName} (Cần={(expectedOn ? "Bật" : "Tắt")}, Thực tế={(match.IsChecked ? "Bật" : "Tắt")})");
                }
            }

            if (hpSpSpec is not null && hpSpSpec.HasAnyChange)
            {
                var verifyHpSp = await Task.Run(() => ReadHpSpValues(settingHwnd), ct);
                VerifySingleHpSpField("SL mua HP", hpSpSpec.NewBuyHp, verifyHpSp.BuyHp, ref totalFound, ref matched, mismatched);
                VerifySingleHpSpField("SL mua SP", hpSpSpec.NewBuySp, verifyHpSp.BuySp, ref totalFound, ref matched, mismatched);
                VerifySingleHpSpField("Ngưỡng HP", hpSpSpec.NewThresholdHp, verifyHpSp.ThresholdHp, ref totalFound, ref matched, mismatched);
                VerifySingleHpSpField("Ngưỡng SP", hpSpSpec.NewThresholdSp, verifyHpSp.ThresholdSp, ref totalFound, ref matched, mismatched);
            }

            return new SettingVerifyResult(true, totalFound, matched, appliedChanges, mismatched, null, 1);
        }
        finally
        {
            if (closeAfterSync)
            {
                try
                {
                    await CloseSettingWindowAsync(settingHwnd, isSeparate, CancellationToken.None);
                }
                catch { }
            }
        }
    }

    private static int ApplyHpSpChanges(IntPtr settingHwnd, HpSpSyncSpec spec)
    {
        int changed = 0;
        var (buyHpEl, buySpEl, threshHpEl, threshSpEl) = FindHpSpEditElements(settingHwnd);

        if (spec.NewBuyHp is not null && TrySetEditValue(buyHpEl, spec.NewBuyHp))
            changed++;
        if (spec.NewBuySp is not null && TrySetEditValue(buySpEl, spec.NewBuySp))
            changed++;
        if (spec.NewThresholdHp is not null && TrySetEditValue(threshHpEl, spec.NewThresholdHp))
            changed++;
        if (spec.NewThresholdSp is not null && TrySetEditValue(threshSpEl, spec.NewThresholdSp))
            changed++;

        return changed;
    }

    private static void VerifySingleHpSpField(
        string label,
        string? expectedVal,
        string? actualVal,
        ref int totalFound,
        ref int matched,
        List<string> mismatched)
    {
        if (expectedVal is null)
            return;

        totalFound++;
        if (string.Equals(expectedVal.Trim(), actualVal?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            matched++;
        }
        else
        {
            mismatched.Add($"{label} (Cần='{expectedVal}', Thực tế='{actualVal ?? "?"}')");
        }
    }

    private static async Task<bool> ApplySingleStandardCheckBoxAsync(
        IntPtr settingHwnd,
        UiaSettingCheckBoxInfo liveBox,
        SettingSyncItemSpec spec,
        CancellationToken ct)
    {
        bool currentOn = TryReadToggleState(liveBox.Element) == ToggleState.On;
        bool expectedOn = spec.TargetState is SettingCheckState.CheckedNormal or SettingCheckState.CheckedShift;

        // Đồng bộ trực tiếp bằng UIA Toggle / PostMessage chạy ngầm (không dùng Shift+Click đỏ nữa)
        if (currentOn == expectedOn)
            return false;

        await ToggleCheckBoxBackgroundAsync(settingHwnd, liveBox.Element, expectedOn, ct);
        return true;
    }

    private static async Task ToggleCheckBoxBackgroundAsync(
        IntPtr settingHwnd,
        AutomationElement cbEl,
        bool desiredOn,
        CancellationToken ct)
    {
        try
        {
            if (cbEl.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj)
                && togObj is TogglePattern tp)
            {
                bool cur = tp.Current.ToggleState == ToggleState.On;
                if (cur != desiredOn)
                {
                    User32.GetWindowThreadProcessId(settingHwnd, out uint pid);
                    await RunWithAutoConfirmAsync(tp.Toggle, pid, ct, initialWaitMs: 180);
                    await Task.Delay(45, ct);
                }

                if ((tp.Current.ToggleState == ToggleState.On) == desiredOn)
                    return;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            // Không gửi lại Toggle nếu handler đang đợi hộp thoại hoặc đã báo lỗi.
            DebugLogger.Warn($"Toggle CheckBox: {ex.Message}");
            throw;
        }

        if (await TryPostClickCheckBoxAsync(settingHwnd, cbEl, ct))
        {
            User32.GetWindowThreadProcessId(settingHwnd, out uint pid);
            await TryAutoConfirmDialogsAsync(pid, 180, ct);
        }
        await Task.Delay(45, ct);
    }

    #endregion

    #region Khu vực "Script Train" (trong tab "Script Train và Quest") — Đọc mẫu & Đồng bộ xác minh

    /// <summary>
    /// Chuyển cửa sổ Alla AI vào đúng tab "Script Train và Quest" -> sub-tab "Script Train"
    /// (không can thiệp Tạo Script Train, Auto Quest, Định nghĩa).
    /// </summary>
    public static async Task<(bool Ok, string? Error)> NavigateToScriptTrainSubTabAsync(IntPtr mainHwnd, CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return (false, "Cửa sổ tiến trình không còn tồn tại.");

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        var (topOk, _, topErr) = await SelectTabOrClickAsync(mainHwnd, "Script Train và Quest", ct);
        if (!topOk)
            return (false, topErr ?? "Không tìm thấy tab 'Script Train và Quest'.");

        await Task.Delay(180, ct);

        // Chọn chính xác sub-tab "Script Train" (không trùng "Tạo Script Train")
        var (subOk, _, subErr) = await SelectTabOrClickAsync(mainHwnd, "Script Train", ct);
        if (!subOk)
            return (false, subErr ?? "Không tìm thấy sub-tab 'Script Train'.");

        await Task.Delay(160, ct);
        return (true, null);
    }

    private sealed record SpotRegionElements(
        AutomationElement? FilterLvEdit,
        AutomationElement? SpotCombo,
        AutomationElement? ScriptNameEdit,
        AutomationElement? MapEdit,
        AutomationElement? TrainPointEdit,
        AutomationElement? SafeSpotEdit,
        AutomationElement? MonsterUidEdit,
        AutomationElement? SaveScriptBtn,
        AutomationElement? AutoSwitchCheckBox,
        AutomationElement? AutoSwitchSlotCombo,
        AutomationElement? AutoSwitchLevelEdit);

    /// <summary>
    /// Đọc trạng thái hiện tại của khu vực Script Train + danh sách bãi quái từ tiến trình mẫu.
    /// Nếu optionalFilterLv có giá trị, sẽ tạm điền vào ô Lọc Lv bãi quái (±5) để thu hẹp danh sách bãi cần lấy.
    /// </summary>
    public static async Task<ScriptTrainSnapshot> ReadScriptTrainSnapshotAsync(
        IntPtr mainHwnd,
        string? optionalFilterLv,
        CancellationToken ct)
    {
        var defaultSpot1 = new ScriptSpotSpec(1, true, "", "", "", "", "", "", "", false, "Slot 1 (Chủ PT)", "30");
        var (navOk, navErr) = await NavigateToScriptTrainSubTabAsync(mainHwnd, ct);
        if (!navOk)
            return new ScriptTrainSnapshot(false, navErr, [], [], defaultSpot1, 0, "1", false, false, true, false, false);

        return await Task.Run(() =>
        {
            try
            {
                AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
                if (root is null)
                    return new ScriptTrainSnapshot(false, "Không truy cập được UIA root.", [], [], defaultSpot1, 0, "1", false, false, true, false, false);

                var region1 = LocateSpotRegionElements(root, spotNumber: 1);

                if (!string.IsNullOrWhiteSpace(optionalFilterLv) && region1.FilterLvEdit is not null)
                {
                    TrySetEditValue(region1.FilterLvEdit, optionalFilterLv.Trim());
                    Thread.Sleep(150);
                }

                var spotItems = ReadComboBoxItems(region1.SpotCombo, out string selectedSpot);
                var switchSlotItems = ReadComboBoxItems(region1.AutoSwitchSlotCombo, out string selectedSwitchSlot);

                var spot1 = new ScriptSpotSpec(
                    1,
                    true,
                    TryReadEditValue(region1.FilterLvEdit) ?? string.Empty,
                    selectedSpot,
                    TryReadEditValue(region1.ScriptNameEdit) ?? string.Empty,
                    TryReadEditValue(region1.MapEdit) ?? string.Empty,
                    TryReadEditValue(region1.TrainPointEdit) ?? string.Empty,
                    TryReadEditValue(region1.SafeSpotEdit) ?? string.Empty,
                    TryReadEditValue(region1.MonsterUidEdit) ?? string.Empty,
                    TryReadToggleState(region1.AutoSwitchCheckBox) == ToggleState.On,
                    string.IsNullOrWhiteSpace(selectedSwitchSlot) ? "Slot 1 (Chủ PT)" : selectedSwitchSlot,
                    TryReadEditValue(region1.AutoSwitchLevelEdit) ?? "30");

                // Đọc 3 RadioButton chế độ chạy
                int runMode = 0;
                var rbAll5 = FindRadioByContains(root, "Chạy đơn cả 5");
                var rbSlot = FindRadioByContains(root, "Chạy đơn Slot");
                if (IsRadioSelected(rbAll5)) runMode = 1;
                else if (IsRadioSelected(rbSlot)) runMode = 2;

                string singleSlot = "1";
                var singleSlotCombo = FindSingleSlotComboBox(root, rbSlot);
                if (singleSlotCombo is not null)
                {
                    ReadComboBoxItems(singleSlotCombo, out string curSlot);
                    if (!string.IsNullOrWhiteSpace(curSlot))
                        singleSlot = curSlot;
                }

                bool warpXa = TryReadToggleState(FindCheckBoxByName(mainHwnd, "Warp xa")) == ToggleState.On;
                bool warpCong = TryReadToggleState(FindCheckBoxByName(mainHwnd, "Warp cổng")) == ToggleState.On;
                bool dungIm = TryReadToggleState(FindCheckBoxByName(mainHwnd, "Đứng im")) == ToggleState.On;
                bool chongToCao = TryReadToggleState(FindCheckBoxByName(mainHwnd, "Chống tố cáo")) == ToggleState.On;
                bool lapKenh = TryReadToggleState(FindCheckBoxByName(mainHwnd, "Chế độ lấp kênh")) == ToggleState.On;

                return new ScriptTrainSnapshot(
                    true,
                    null,
                    spotItems,
                    switchSlotItems,
                    spot1,
                    runMode,
                    singleSlot,
                    warpXa,
                    warpCong,
                    dungIm,
                    chongToCao,
                    lapKenh);
            }
            catch (Exception ex)
            {
                return new ScriptTrainSnapshot(false, ex.Message, [], [], defaultSpot1, 0, "1", false, false, true, false, false);
            }
        }, ct);
    }

    /// <summary>
    /// Đồng bộ toàn bộ thiết lập khu vực "Script Train" từ cửa sổ giả lập lên 1 tiến trình Alla AI,
    /// sau đó xác minh lại các trạng thái CheckBox / RadioButton / TextBox.
    /// </summary>
    public static async Task<ScriptTrainVerifyResult> SyncAndVerifyScriptTrainOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        ScriptTrainSyncSpec spec,
        CancellationToken ct)
    {
        var (navOk, navErr) = await NavigateToScriptTrainSubTabAsync(mainHwnd, ct);
        if (!navOk)
            return new ScriptTrainVerifyResult(false, 0, 0, [], navErr);

        try
        {
            // 1. Áp dụng từng Bãi Train (1, 2, 3) nếu được bật áp dụng
            var spots = new[] { spec.Spot1, spec.Spot2, spec.Spot3 };
            foreach (var spot in spots)
            {
                ct.ThrowIfCancellationRequested();
                if (!spot.ApplyThisSpot)
                    continue;

                await RunWithAutoConfirmAsync(
                    () => ApplySingleScriptSpot(mainHwnd, spot, spec.ClickSaveScript), pid, ct,
                    initialWaitMs: spec.ClickSaveScript ? 1200 : 180);
            }

            // 2. Áp dụng Chế độ chạy (RadioButton + ComboBox Slot)
            await Task.Run(() =>
            {
                AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
                if (root is null)
                    return;

                string targetRadioKeyword = spec.RunModeIndex switch
                {
                    1 => "Chạy đơn cả 5",
                    2 => "Chạy đơn Slot",
                    _ => "Chạy chủ party"
                };

                var radio = FindRadioByContains(root, targetRadioKeyword);
                if (radio is not null && radio.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj) && selObj is SelectionItemPattern sp)
                {
                    sp.Select();
                    Thread.Sleep(50);
                }

                if (spec.RunModeIndex == 2 && !string.IsNullOrWhiteSpace(spec.SingleSlotNumber))
                {
                    var slotCombo = FindSingleSlotComboBox(root, radio);
                    if (slotCombo is not null)
                        SelectComboBoxItemByText(slotCombo, spec.SingleSlotNumber);
                }
            }, ct);

            // 3. Áp dụng 5 CheckBox Di chuyển Train (chạy ngầm)
            var checkTargets = new (string Name, bool Expected)[]
            {
                ("Warp xa", spec.WarpXa),
                ("Warp cổng", spec.WarpCong),
                ("Đứng im", spec.DungIm),
                ("Chống tố cáo", spec.ChongToCao),
                ("Chế độ lấp kênh", spec.LapKenh)
            };

            foreach (var (cbName, expectedOn) in checkTargets)
            {
                ct.ThrowIfCancellationRequested();
                var cb = await Task.Run(() => FindCheckBoxByName(mainHwnd, cbName), ct);
                if (cb is not null)
                    await ToggleCheckBoxBackgroundAsync(mainHwnd, cb, expectedOn, ct);
            }

            // 4. Bấm nút "Lưu cấu hình" trong khu vực Script Train (nếu bật)
            if (spec.ClickSaveConfig)
            {
                var saveCfgBtn = await Task.Run(() => FindBestButton(mainHwnd, "Lưu cấu hình", out _), ct);
                if (saveCfgBtn is not null && saveCfgBtn.IsEnabled)
                {
                    var saveResult = await ActivateButtonAsync(mainHwnd, saveCfgBtn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: false, ct);
                    if (!saveResult.Ok)
                        return new ScriptTrainVerifyResult(false, 0, 0, [], saveResult.Error);
                }
            }

            // 5. Xác minh lại các CheckBox & Bãi 1 (nếu có áp dụng)
            await Task.Delay(140, ct);
            int totalChecks = 0;
            int matchedChecks = 0;
            var mismatches = new List<string>();

            foreach (var (cbName, expectedOn) in checkTargets)
            {
                var cb = await Task.Run(() => FindCheckBoxByName(mainHwnd, cbName), ct);
                if (cb is null)
                    continue;

                totalChecks++;
                bool actual = TryReadToggleState(cb) == ToggleState.On;
                if (actual == expectedOn)
                    matchedChecks++;
                else
                    mismatches.Add($"{cbName} (Cần={(expectedOn ? "Bật" : "Tắt")})");
            }

            if (spec.Spot1.ApplyThisSpot)
            {
                await Task.Run(() =>
                {
                    AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
                    if (root is null) return;
                    var r1 = LocateSpotRegionElements(root, 1);

                    VerifyOptionalEdit("Bãi 1 Map", spec.Spot1.MapId, r1.MapEdit, ref totalChecks, ref matchedChecks, mismatches);
                    VerifyOptionalEdit("Bãi 1 Điểm train", spec.Spot1.TrainPoint, r1.TrainPointEdit, ref totalChecks, ref matchedChecks, mismatches);
                    VerifyOptionalEdit("Bãi 1 SafeSpot", spec.Spot1.SafeSpot, r1.SafeSpotEdit, ref totalChecks, ref matchedChecks, mismatches);
                    VerifyOptionalEdit("Bãi 1 UID quái", spec.Spot1.MonsterUid, r1.MonsterUidEdit, ref totalChecks, ref matchedChecks, mismatches);
                }, ct);
            }

            // 6. Bấm nút "Chạy Train" trong Script Train nếu người dùng chủ động bật
            if (spec.ClickRunTrain)
            {
                var runBtn = await Task.Run(() => FindBestButton(mainHwnd, "Chạy Train", out _), ct);
                if (runBtn is not null && runBtn.IsEnabled)
                {
                    var runResult = await ActivateButtonAsync(mainHwnd, runBtn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: false, ct);
                    if (!runResult.Ok)
                        return new ScriptTrainVerifyResult(false, matchedChecks, totalChecks, mismatches, runResult.Error);
                }
            }

            return new ScriptTrainVerifyResult(true, matchedChecks, totalChecks, mismatches, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"SyncAndVerifyScriptTrainOnWindowAsync(PID={pid}) lỗi: {ex.Message}");
            return new ScriptTrainVerifyResult(false, 0, 0, [], ex.Message);
        }
    }

    private static void VerifyOptionalEdit(
        string label,
        string expected,
        AutomationElement? editEl,
        ref int totalChecks,
        ref int matchedChecks,
        List<string> mismatches)
    {
        string exp = expected.Trim();
        if (string.IsNullOrEmpty(exp) || editEl is null)
            return;

        totalChecks++;
        string actual = TryReadEditValue(editEl) ?? string.Empty;
        if (string.Equals(exp, actual, StringComparison.OrdinalIgnoreCase))
            matchedChecks++;
        else
            mismatches.Add($"{label} (Cần='{exp}', Thực='{actual}')");
    }

    private static void ApplySingleScriptSpot(IntPtr mainHwnd, ScriptSpotSpec spot, bool clickSaveScript)
    {
        AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
        if (root is null)
            return;

        if (spot.SpotNumber >= 2)
        {
            ExpandSpotSection(root, spot.SpotNumber);
            Thread.Sleep(120);
        }

        var region = LocateSpotRegionElements(root, spot.SpotNumber);

        string effectiveFilterLv = spot.FilterLv.Trim();
        if (string.IsNullOrEmpty(effectiveFilterLv) && !string.IsNullOrWhiteSpace(spot.SelectedSpotText))
        {
            var m = System.Text.RegularExpressions.Regex.Match(spot.SelectedSpotText, @"Lv\.?\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (m.Success)
                effectiveFilterLv = m.Groups[1].Value;
        }

        if (!string.IsNullOrEmpty(effectiveFilterLv) && region.FilterLvEdit is not null)
        {
            TrySetEditValue(region.FilterLvEdit, effectiveFilterLv);
            Thread.Sleep(120);
        }

        if (!string.IsNullOrWhiteSpace(spot.SelectedSpotText) && region.SpotCombo is not null)
        {
            SelectComboBoxItemByText(region.SpotCombo, spot.SelectedSpotText);
            Thread.Sleep(140);
            region = LocateSpotRegionElements(root, spot.SpotNumber);
        }

        if (!string.IsNullOrWhiteSpace(spot.ScriptName))
            TrySetEditValue(region.ScriptNameEdit, spot.ScriptName.Trim());
        if (!string.IsNullOrWhiteSpace(spot.MapId))
            TrySetEditValue(region.MapEdit, spot.MapId.Trim());
        if (!string.IsNullOrWhiteSpace(spot.TrainPoint))
            TrySetEditValue(region.TrainPointEdit, spot.TrainPoint.Trim());
        if (!string.IsNullOrWhiteSpace(spot.SafeSpot))
            TrySetEditValue(region.SafeSpotEdit, spot.SafeSpot.Trim());
        if (!string.IsNullOrWhiteSpace(spot.MonsterUid))
            TrySetEditValue(region.MonsterUidEdit, spot.MonsterUid.Trim());

        if (region.AutoSwitchCheckBox is not null
            && region.AutoSwitchCheckBox.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj)
            && togObj is TogglePattern tp)
        {
            bool cur = tp.Current.ToggleState == ToggleState.On;
            if (cur != spot.AutoSwitchEnabled)
            {
                tp.Toggle();
                Thread.Sleep(45);
            }
        }

        if (spot.AutoSwitchEnabled)
        {
            if (!string.IsNullOrWhiteSpace(spot.AutoSwitchSlotText) && region.AutoSwitchSlotCombo is not null)
                SelectComboBoxItemByText(region.AutoSwitchSlotCombo, spot.AutoSwitchSlotText);
            if (!string.IsNullOrWhiteSpace(spot.AutoSwitchLevel) && region.AutoSwitchLevelEdit is not null)
                TrySetEditValue(region.AutoSwitchLevelEdit, spot.AutoSwitchLevel.Trim());
        }

        if (clickSaveScript && region.SaveScriptBtn is not null
            && region.SaveScriptBtn.TryGetCurrentPattern(InvokePattern.Pattern, out object? invObj)
            && invObj is InvokePattern ip)
        {
            ip.Invoke();
        }
    }

    private static void ExpandSpotSection(AutomationElement root, int spotNumber)
    {
        string keyword = spotNumber == 2 ? "2. Bãi Train 2" : "3. Bãi Train 3";
        try
        {
            var cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Custom));

            foreach (AutomationElement el in root.FindAll(TreeScope.Descendants, cond))
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(el));
                    if (!norm.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (el.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expObj) && expObj is ExpandCollapsePattern ep)
                    {
                        if (ep.Current.ExpandCollapseState != ExpandCollapseState.Expanded)
                            ep.Expand();
                        return;
                    }

                    if (el.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj) && togObj is TogglePattern tp)
                    {
                        if (tp.Current.ToggleState != ToggleState.On)
                            tp.Toggle();
                        return;
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    private static SpotRegionElements LocateSpotRegionElements(AutomationElement root, int spotNumber)
    {
        double y1 = FindLabelTop(root, "1. Bãi Train 1");
        double y2 = FindLabelTop(root, "2. Bãi Train 2");
        double y3 = FindLabelTop(root, "3. Bãi Train 3");
        double yEnd = FindLabelTop(root, "Chạy chủ party");

        double minY = spotNumber switch
        {
            1 => double.IsNaN(y1) ? 0 : y1 - 8,
            2 => double.IsNaN(y2) ? 0 : y2 - 8,
            _ => double.IsNaN(y3) ? 0 : y3 - 8
        };
        double maxY = spotNumber switch
        {
            1 => !double.IsNaN(y2) ? y2 : (!double.IsNaN(yEnd) ? yEnd : double.MaxValue),
            2 => !double.IsNaN(y3) ? y3 : (!double.IsNaN(yEnd) ? yEnd : double.MaxValue),
            _ => !double.IsNaN(yEnd) ? yEnd : double.MaxValue
        };

        var edits = CollectVisibleElementsInBand(root, ControlType.Edit, minY, maxY);
        var combos = CollectVisibleElementsInBand(root, ControlType.ComboBox, minY, maxY);
        var texts = CollectVisibleElementsInBand(root, ControlType.Text, minY, maxY);
        var checks = CollectVisibleElementsInBand(root, ControlType.CheckBox, minY, maxY);
        var buttons = CollectVisibleElementsInBand(root, ControlType.Button, minY, maxY);

        AutomationElement? FindEditAfterLabel(string labelContains)
        {
            var lbl = texts.FirstOrDefault(t =>
                ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(t.El))
                    .Contains(labelContains, StringComparison.OrdinalIgnoreCase));
            if (lbl.El is null)
                return null;

            double midY = lbl.Bounds.Top + lbl.Bounds.Height / 2.0;
            return edits
                .Where(e => Math.Abs((e.Bounds.Top + e.Bounds.Height / 2.0) - midY) <= 16
                         && e.Bounds.Left >= lbl.Bounds.Right - 8)
                .OrderBy(e => e.Bounds.Left)
                .Select(e => e.El)
                .FirstOrDefault();
        }

        var spotCombo = combos
            .OrderByDescending(c => c.Bounds.Width)
            .Select(c => c.El)
            .FirstOrDefault();

        var autoSwitchCb = checks
            .Where(c => ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(c.El))
                .Contains("Tự chuyển sang", StringComparison.OrdinalIgnoreCase))
            .Select(c => c.El)
            .FirstOrDefault();

        AutomationElement? autoSwitchSlotCombo = null;
        if (autoSwitchCb is not null)
        {
            Rect cbRect = autoSwitchCb.Current.BoundingRectangle;
            double cbMidY = cbRect.Top + cbRect.Height / 2.0;
            autoSwitchSlotCombo = combos
                .Where(c => c.El != spotCombo && Math.Abs((c.Bounds.Top + c.Bounds.Height / 2.0) - cbMidY) <= 18)
                .OrderBy(c => c.Bounds.Left)
                .Select(c => c.El)
                .FirstOrDefault();
        }

        var saveScriptBtn = buttons
            .Where(b => ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(b.El))
                .Equals("Lưu script", StringComparison.OrdinalIgnoreCase))
            .Select(b => b.El)
            .FirstOrDefault();

        return new SpotRegionElements(
            FilterLvEdit: FindEditAfterLabel("Lọc Lv"),
            SpotCombo: spotCombo,
            ScriptNameEdit: FindEditAfterLabel("Tên script"),
            MapEdit: FindEditAfterLabel("Map:"),
            TrainPointEdit: FindEditAfterLabel("Điểm train"),
            SafeSpotEdit: FindEditAfterLabel("SafeSpot"),
            MonsterUidEdit: FindEditAfterLabel("UID quái"),
            SaveScriptBtn: saveScriptBtn,
            AutoSwitchCheckBox: autoSwitchCb,
            AutoSwitchSlotCombo: autoSwitchSlotCombo,
            AutoSwitchLevelEdit: FindEditAfterLabel("đạt cấp"));
    }

    private static double FindLabelTop(AutomationElement root, string keyword)
    {
        try
        {
            var cond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Group));

            foreach (AutomationElement el in root.FindAll(TreeScope.Descendants, cond))
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(el));
                    if (norm.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    {
                        Rect r = el.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Height > 0)
                            return r.Top;
                    }
                }
                catch { }
            }
        }
        catch { }

        return double.NaN;
    }

    private static List<(AutomationElement El, Rect Bounds)> CollectVisibleElementsInBand(
        AutomationElement root,
        ControlType type,
        double minY,
        double maxY)
    {
        var list = new List<(AutomationElement, Rect)>();
        try
        {
            var found = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
            foreach (AutomationElement el in found)
            {
                try
                {
                    Rect r = el.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                        continue;

                    double midY = r.Top + r.Height / 2.0;
                    if (midY >= minY && midY <= maxY)
                        list.Add((el, r));
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    private static List<string> ReadComboBoxItems(AutomationElement? comboEl, out string selectedText)
    {
        selectedText = string.Empty;
        var items = new List<string>();
        if (comboEl is null)
            return items;

        try
        {
            if (comboEl.TryGetCurrentPattern(SelectionPattern.Pattern, out object? selObj) && selObj is SelectionPattern sp)
            {
                var curSel = sp.Current.GetSelection();
                if (curSel.Length > 0)
                    selectedText = ExtractDisplayName(curSel[0]).Trim();
            }

            if (string.IsNullOrEmpty(selectedText))
                selectedText = TryReadEditValue(comboEl) ?? ExtractDisplayName(comboEl).Trim();

            ExpandCollapsePattern? exp = null;
            bool expandedByUs = false;
            if (comboEl.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expObj) && expObj is ExpandCollapsePattern ep)
            {
                exp = ep;
                if (ep.Current.ExpandCollapseState != ExpandCollapseState.Expanded)
                {
                    ep.Expand();
                    expandedByUs = true;
                    Thread.Sleep(110);
                }
            }

            try
            {
                var listItems = comboEl.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                foreach (AutomationElement li in listItems)
                {
                    try
                    {
                        string text = ExtractDisplayName(li).Trim();
                        if (!string.IsNullOrWhiteSpace(text))
                            items.Add(text);
                    }
                    catch { }
                }
            }
            finally
            {
                if (expandedByUs && exp is not null)
                {
                    try { exp.Collapse(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"ReadComboBoxItems lỗi: {ex.Message}");
        }

        if (!string.IsNullOrWhiteSpace(selectedText) && !items.Contains(selectedText, StringComparer.OrdinalIgnoreCase))
            items.Insert(0, selectedText);

        return items;
    }

    private static bool SelectComboBoxItemByText(AutomationElement comboEl, string targetText)
    {
        string targetNorm = ProcessWindowScanner.NormalizeControlText(targetText);
        if (string.IsNullOrWhiteSpace(targetNorm))
            return false;

        try
        {
            ExpandCollapsePattern? exp = null;
            bool expandedByUs = false;
            if (comboEl.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expObj) && expObj is ExpandCollapsePattern ep)
            {
                exp = ep;
                if (ep.Current.ExpandCollapseState != ExpandCollapseState.Expanded)
                {
                    ep.Expand();
                    expandedByUs = true;
                    Thread.Sleep(110);
                }
            }

            try
            {
                var listItems = comboEl.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));

                AutomationElement? exact = null;
                AutomationElement? contains = null;

                foreach (AutomationElement li in listItems)
                {
                    try
                    {
                        string text = ExtractDisplayName(li).Trim();
                        string norm = ProcessWindowScanner.NormalizeControlText(text);

                        if (string.Equals(text, targetText.Trim(), StringComparison.OrdinalIgnoreCase)
                            || string.Equals(norm, targetNorm, StringComparison.OrdinalIgnoreCase))
                        {
                            exact = li;
                            break;
                        }

                        if (contains is null && targetNorm.Length >= 4
                            && (norm.Contains(targetNorm, StringComparison.OrdinalIgnoreCase)
                                || targetNorm.Contains(norm, StringComparison.OrdinalIgnoreCase)))
                        {
                            contains = li;
                        }
                    }
                    catch { }
                }

                var chosen = exact ?? contains;
                if (chosen is not null && chosen.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj) && selObj is SelectionItemPattern sip)
                {
                    sip.Select();
                    Thread.Sleep(50);
                    return true;
                }
            }
            finally
            {
                if (expandedByUs && exp is not null)
                {
                    try { exp.Collapse(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"SelectComboBoxItemByText('{targetText}') lỗi: {ex.Message}");
        }

        return false;
    }

    private static AutomationElement? FindRadioByContains(AutomationElement root, string keyword)
    {
        try
        {
            var found = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton));
            foreach (AutomationElement rb in found)
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(rb));
                    if (norm.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                        return rb;
                }
                catch { }
            }
        }
        catch { }
        return null;
    }

    private static bool IsRadioSelected(AutomationElement? rb)
    {
        if (rb is null) return false;
        try
        {
            if (rb.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? obj) && obj is SelectionItemPattern sp)
                return sp.Current.IsSelected;
        }
        catch { }
        return false;
    }

    private static AutomationElement? FindSingleSlotComboBox(AutomationElement root, AutomationElement? radioSingleSlot)
    {
        if (radioSingleSlot is null)
            return null;

        try
        {
            Rect r = radioSingleSlot.Current.BoundingRectangle;
            if (r.IsEmpty) return null;

            double midY = r.Top + r.Height / 2.0;
            var found = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox));

            foreach (AutomationElement cb in found)
            {
                try
                {
                    Rect cr = cb.Current.BoundingRectangle;
                    if (!cr.IsEmpty && Math.Abs((cr.Top + cr.Height / 2.0) - midY) <= 18 && cr.Left >= r.Right - 8)
                        return cb;
                }
                catch { }
            }
        }
        catch { }

        return null;
    }

    #endregion

    #region Khu vực "Tiện ích" (Menu 2 cấp theo từng tài khoản trong team)

    /// <summary>
    /// Đảm bảo cửa sổ Alla AI đang đứng ở một tab đội hình (vì nút "Tiện ích" nằm bên trong tab đội hình).
    /// </summary>
    private static async Task EnsureOnAnyTeamMemberTabAsync(IntPtr mainHwnd, CancellationToken ct)
    {
        var btn = await Task.Run(() => FindBestButton(mainHwnd, "Tiện ích", out _), ct);
        if (btn is not null)
            return;

        var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
        if (teamTabs.Count > 0)
        {
            await SelectTabElementAsync(mainHwnd, teamTabs[0].Element, teamTabs[0].NormalizedName, ct);
            await Task.Delay(150, ct);
        }
    }

    /// <summary>
    /// Đọc toàn bộ cây menu 2 cấp của nút "Tiện ích" từ tiến trình mẫu (bao gồm cả các mục con trong Nhà trọ, Tiền trang, Sự kiện & MiniGame).
    /// </summary>
    public static async Task<(List<UiaTienIchNode> Nodes, string? Error)> ScanTienIchMenuTreeAsync(
        IntPtr mainHwnd,
        uint pid,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return ([], "Cửa sổ tiến trình không còn tồn tại.");

        await EnsureOnAnyTeamMemberTabAsync(mainHwnd, ct);

        var (topItems, openErr) = await OpenButtonMenuAndScanItemsAsync(mainHwnd, pid, "Tiện ích", bringToFrontFirst: false, ct);
        if (topItems.Count == 0)
            return ([], openErr ?? "Không mở được menu 'Tiện ích'.");

        try
        {
            var nodes = await Task.Run(() =>
            {
                var list = new List<UiaTienIchNode>();
                var seenTop = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in topItems)
                {
                    if (!seenTop.Add(item.NormalizedName))
                        continue;

                    var children = new List<UiaTienIchNode>();
                    try
                    {
                        if (item.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expObj)
                            && expObj is ExpandCollapsePattern ep
                            && ep.Current.ExpandCollapseState != ExpandCollapseState.LeafNode)
                        {
                            ep.Expand();
                            Thread.Sleep(150);

                            var subItems = item.Element.FindAll(TreeScope.Children,
                                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));

                            // Nếu WPF đặt submenu trong PopupRoot riêng thuộc cùng PID -> quét thêm popup mới
                            if (subItems.Count == 0)
                            {
                                var allNow = ScanProcessMenuItems(pid, mainHwnd);
                                foreach (var sub in allNow)
                                {
                                    if (!seenTop.Contains(sub.NormalizedName)
                                        && !topItems.Any(t => string.Equals(t.NormalizedName, sub.NormalizedName, StringComparison.OrdinalIgnoreCase)))
                                    {
                                        children.Add(new UiaTienIchNode(sub.DisplayName, sub.NormalizedName, []));
                                    }
                                }
                            }
                            else
                            {
                                foreach (AutomationElement subEl in subItems)
                                {
                                    try
                                    {
                                        string disp = ExtractDisplayName(subEl);
                                        string norm = ProcessWindowScanner.NormalizeControlText(disp);
                                        if (!string.IsNullOrWhiteSpace(norm))
                                            children.Add(new UiaTienIchNode(disp, norm, []));
                                    }
                                    catch { }
                                }
                            }

                            try { ep.Collapse(); Thread.Sleep(50); } catch { }
                        }
                    }
                    catch { }

                    list.Add(new UiaTienIchNode(item.DisplayName, item.NormalizedName, children));
                }

                return list;
            }, ct);

            return (nodes, null);
        }
        finally
        {
            // Đóng menu mẫu sạch sẽ bằng Esc
            try
            {
                IntPtr vkEsc = (IntPtr)(int)Keys.Escape;
                User32.PostMessage(mainHwnd, User32.WM_KEYDOWN, vkEsc, User32.MakeKeyLParam(Keys.Escape, false));
                await Task.Delay(25, CancellationToken.None);
                User32.PostMessage(mainHwnd, User32.WM_KEYUP, vkEsc, User32.MakeKeyLParam(Keys.Escape, true));
            }
            catch { }
        }
    }

    private static bool IsExpandInventory5SlotsAction(TienIchActionSpec action)
    {
        return action.TargetNormalizedName.Contains("Mở thêm 5 ô thùng đồ", StringComparison.OrdinalIgnoreCase)
            || action.TargetNormalizedName.Contains("5 ô thùng đồ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Đọc chỉ số X/Y (số đồ hiện tại / sức chứa tối đa) từ tab "Thùng đồ (X/Y)" trên tiến trình Alla AI.
    /// </summary>
    public static bool TryReadInventoryCapacity(IntPtr mainHwnd, out int used, out int capacity, out string rawTabText)
    {
        used = 0;
        capacity = 0;
        rawTabText = string.Empty;

        if (!User32.IsWindow(mainHwnd))
            return false;

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
            if (root is null)
                return false;

            var tabCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            var tabs = root.FindAll(TreeScope.Descendants, tabCond);

            foreach (AutomationElement tab in tabs)
            {
                try
                {
                    string disp = ExtractDisplayName(tab);
                    string norm = ProcessWindowScanner.NormalizeControlText(disp);
                    if (!norm.Contains("Thùng đồ", StringComparison.OrdinalIgnoreCase))
                        continue;

                    rawTabText = norm;
                    var match = System.Text.RegularExpressions.Regex.Match(norm, @"(\d+)\s*/\s*(\d+)");
                    if (match.Success
                        && int.TryParse(match.Groups[1].Value, out used)
                        && int.TryParse(match.Groups[2].Value, out capacity)
                        && capacity > 0)
                    {
                        return true;
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"TryReadInventoryCapacity lỗi: {ex.Message}");
        }

        return false;
    }

    /// <summary>
    /// Thực thi 1 mục trong menu "Tiện ích" (cấp 1 hoặc cấp 2) trên một tiến trình Alla AI,
    /// hỗ trợ tự duyệt qua toàn bộ tài khoản phụ trong team nếu syncSubAccounts = true.
    /// Riêng mục "Mở thêm 5 ô thùng đồ": kiểm tra tab "Thùng đồ (X/Y)" — nếu Y - X > 20 thì bỏ qua không mở.
    /// </summary>
    public static async Task<TienIchWindowResult> ExecuteTienIchActionOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        TienIchActionSpec action,
        bool syncSubAccounts,
        CancellationToken ct)
    {
        try
        {
            return await ExecuteTienIchActionOnWindowCoreAsync(mainHwnd, pid, action, syncSubAccounts, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new TienIchWindowResult(false, 0, 0, 1, ex.Message);
        }
    }

    private static async Task<TienIchWindowResult> ExecuteTienIchActionOnWindowCoreAsync(
        IntPtr mainHwnd,
        uint pid,
        TienIchActionSpec action,
        bool syncSubAccounts,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return new TienIchWindowResult(false, 0, 0, 0, "Cửa sổ tiến trình không còn tồn tại.");

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        bool checkInventoryThreshold = IsExpandInventory5SlotsAction(action);
        SweepExistingConfirmOrOkDialogs(pid);

        if (syncSubAccounts)
        {
            var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
            if (teamTabs.Count > 0)
            {
                int okAcc = 0;
                int skippedAcc = 0;
                string? lastErr = null;

                for (int t = 0; t < teamTabs.Count; t++)
                {
                    ct.ThrowIfCancellationRequested();
                    SweepExistingConfirmOrOkDialogs(pid);
                    var tab = teamTabs[t];
                    var (selOk, _, selErr) = await SelectTabElementAsync(mainHwnd, tab.Element, tab.NormalizedName, ct);
                    if (!selOk)
                    {
                        lastErr = $"[{tab.NormalizedName}] {selErr}";
                        continue;
                    }

                    await Task.Delay(140, ct);

                    if (checkInventoryThreshold)
                    {
                        var (shouldOpen, reason) = await Task.Run(() => EvaluateExpandInventoryRule(mainHwnd), ct);
                        if (!shouldOpen)
                        {
                            skippedAcc++;
                            DebugLogger.Info($"[Tiện ích - Mở 5 ô] PID={pid} [{tab.NormalizedName}]: BỎ QUA -> {reason}");
                            continue;
                        }
                        DebugLogger.Info($"[Tiện ích - Mở 5 ô] PID={pid} [{tab.NormalizedName}]: THỎA ĐIỀU KIỆN -> {reason}");
                    }

                    var (actOk, _, actErr) = await ExecuteSingleTienIchActionAsync(mainHwnd, pid, action, ct);
                    if (actOk)
                    {
                        okAcc++;
                    }
                    else
                    {
                        lastErr = $"[{tab.NormalizedName}] {actErr}";
                    }

                    if (t < teamTabs.Count - 1)
                        await Task.Delay(130, ct);
                }

                // Trả lại tab đầu tiên (đội trưởng) sau khi chạy xong cả team
                try
                {
                    await SelectTabElementAsync(mainHwnd, teamTabs[0].Element, teamTabs[0].NormalizedName, CancellationToken.None);
                }
                catch { }

                bool allClean = (okAcc + skippedAcc) == teamTabs.Count;
                return new TienIchWindowResult(allClean, okAcc, skippedAcc, teamTabs.Count, allClean ? null : lastErr);
            }
        }

        await EnsureOnAnyTeamMemberTabAsync(mainHwnd, ct);

        if (checkInventoryThreshold)
        {
            var (shouldOpen, reason) = await Task.Run(() => EvaluateExpandInventoryRule(mainHwnd), ct);
            if (!shouldOpen)
            {
                DebugLogger.Info($"[Tiện ích - Mở 5 ô] PID={pid}: BỎ QUA -> {reason}");
                return new TienIchWindowResult(true, 0, 1, 1, null);
            }
            DebugLogger.Info($"[Tiện ích - Mở 5 ô] PID={pid}: THỎA ĐIỀU KIỆN -> {reason}");
        }

        var (singleOk, _, singleErr) = await ExecuteSingleTienIchActionAsync(mainHwnd, pid, action, ct);
        return new TienIchWindowResult(singleOk, singleOk ? 1 : 0, 0, 1, singleErr);
    }

    private static (bool ShouldOpen, string Reason) EvaluateExpandInventoryRule(IntPtr mainHwnd)
    {
        if (!TryReadInventoryCapacity(mainHwnd, out int used, out int capacity, out string rawTab))
        {
            string info = string.IsNullOrWhiteSpace(rawTab) ? "không tìm thấy tab Thùng đồ" : $"'{rawTab}' chưa có số X/Y";
            return (false, info);
        }

        int freeSlots = capacity - used;
        if (freeSlots > 20)
            return (false, $"'{rawTab}' còn trống {freeSlots} > 20 ô");

        return (true, $"'{rawTab}' còn trống {freeSlots} <= 20 ô");
    }

    private static async Task<(bool Ok, string MethodUsed, string? Error)> ExecuteSingleTienIchActionAsync(
        IntPtr mainHwnd,
        uint pid,
        TienIchActionSpec action,
        CancellationToken ct)
    {
        var (topItems, openErr) = await OpenButtonMenuAndScanItemsAsync(mainHwnd, pid, "Tiện ích", bringToFrontFirst: false, ct);
        if (topItems.Count == 0)
            return (false, "Tiện ích", openErr ?? "Không mở được menu 'Tiện ích'.");

        // Trường hợp 1: Mục cấp 1 (không có Parent)
        if (string.IsNullOrWhiteSpace(action.ParentNormalizedName))
        {
            var match = FindMenuItemByNormalizedText(topItems, action.TargetNormalizedName);
            if (match is null)
                return (false, "Tiện ích", $"Không tìm thấy mục '{action.TargetNormalizedName}' trong menu Tiện ích.");

            return await ActivateMenuItemAsync(match, ct, pid);
        }

        // Trường hợp 2: Mục cấp 2 (Parent -> Child, vd: Nhà trọ -> ...)
        var parentItem = FindMenuItemByNormalizedText(topItems, action.ParentNormalizedName);
        if (parentItem is null)
            return (false, "Tiện ích", $"Không tìm thấy nhóm '{action.ParentNormalizedName}' trong menu Tiện ích.");

        try
        {
            if (parentItem.Element.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out object? expObj)
                && expObj is ExpandCollapsePattern ep)
            {
                await Task.Run(() => ep.Expand(), ct);
                await Task.Delay(160, ct);
            }
            else
            {
                // Dự phòng hover vào mục cha để WPF bung submenu
                Rect pr = parentItem.BoundingRect;
                if (!pr.IsEmpty && User32.IsWindow(parentItem.PopupHwnd))
                {
                    var pt = new User32.POINT { X = (int)(pr.Left + pr.Width / 2.0), Y = (int)(pr.Top + pr.Height / 2.0) };
                    if (User32.ScreenToClient(parentItem.PopupHwnd, ref pt))
                        User32.PostMessage(parentItem.PopupHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, User32.MakeLParam(pt.X, pt.Y));
                    await Task.Delay(180, ct);
                }
            }

            // Quét tìm mục con (cả trong Children của parentItem lẫn popup mới của PID)
            UiaMenuItemMatch? childMatch = null;
            var submenuWait = System.Diagnostics.Stopwatch.StartNew();
            while (childMatch is null && submenuWait.ElapsedMilliseconds < 1800)
            {
                ct.ThrowIfCancellationRequested();
                childMatch = await Task.Run(() =>
                {
                    var directChildren = new List<UiaMenuItemMatch>();
                    try
                    {
                        var found = parentItem.Element.FindAll(TreeScope.Children,
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem));
                        int idx = 0;
                        foreach (AutomationElement el in found)
                        {
                            try
                            {
                                if (el.Current.IsOffscreen) continue;
                                string disp = ExtractDisplayName(el);
                                string norm = ProcessWindowScanner.NormalizeControlText(disp);
                                if (string.IsNullOrWhiteSpace(norm)) continue;
                                directChildren.Add(new UiaMenuItemMatch(el, parentItem.PopupHwnd, disp, norm, el.Current.AutomationId ?? string.Empty, el.Current.BoundingRectangle, idx++));
                            }
                            catch { }
                        }
                    }
                    catch { }

                    var m = FindMenuItemByNormalizedText(directChildren, action.TargetNormalizedName);
                    if (m is not null)
                        return m;

                    // Fallback: quét toàn bộ popup MenuItem thuộc PID
                    var allPopupItems = ScanProcessMenuItems(pid, mainHwnd);
                    return FindMenuItemByNormalizedText(allPopupItems, action.TargetNormalizedName);
                }, ct);

                if (childMatch is null)
                    await Task.Delay(70, ct);
            }

            if (childMatch is null)
                return (false, "Tiện ích", $"Không tìm thấy mục con '{action.TargetNormalizedName}' trong '{action.ParentNormalizedName}'.");

            return await ActivateMenuItemAsync(childMatch, ct, pid);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return (false, "Tiện ích", $"Lỗi thao tác '{action.FullDisplayLabel}': {ex.Message}");
        }
    }

    private static UiaMenuItemMatch? FindMenuItemByNormalizedText(IReadOnlyList<UiaMenuItemMatch> items, string targetNorm)
    {
        if (items.Count == 0 || string.IsNullOrWhiteSpace(targetNorm))
            return null;

        var exact = items.FirstOrDefault(x => string.Equals(x.NormalizedName, targetNorm, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact;

        if (targetNorm.Length >= 4)
        {
            return items.FirstOrDefault(x =>
                x.NormalizedName.Contains(targetNorm, StringComparison.OrdinalIgnoreCase)
                || targetNorm.Contains(x.NormalizedName, StringComparison.OrdinalIgnoreCase));
        }

        return null;
    }

    #endregion

    #region Check Lò (Shop -> Lò thường / Lò hoàng kim, Thùng đồ -> Bảng, Tự mua Double-Click không chiếm chuột)

    private static readonly System.Text.RegularExpressions.Regex FurnaceBracketIdRegex =
        new(@"\[(\d{3,8})\]", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex PureDigitsIdRegex =
        new(@"^\d{3,8}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex PriceTextRegex =
        new(@"^[\d,\.]+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Chọn chính xác một TabItem (ưu tiên tab đang hiển thị trên màn hình) mà không nhầm sang Button cùng tên.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> SelectTabItemOnlyAsync(
        IntPtr windowHwnd,
        string targetText,
        CancellationToken ct)
    {
        if (!User32.IsWindow(windowHwnd))
            return (false, "UIA", "Cửa sổ không còn tồn tại.");

        string targetNorm = ProcessWindowScanner.NormalizeControlText(targetText);

        var (matchedEl, matchedName) = await Task.Run(() =>
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return ((AutomationElement?)null, string.Empty);

            var tabCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            var tabs = root.FindAll(TreeScope.Descendants, tabCond);

            AutomationElement? exactVisible = null;
            string exactVisibleName = string.Empty;
            AutomationElement? exactAny = null;
            string exactAnyName = string.Empty;
            AutomationElement? containsVisible = null;
            string containsVisibleName = string.Empty;
            AutomationElement? containsAny = null;
            string containsAnyName = string.Empty;

            foreach (AutomationElement tab in tabs)
            {
                try
                {
                    string disp = ExtractDisplayName(tab);
                    string norm = ProcessWindowScanner.NormalizeControlText(disp);
                    if (string.IsNullOrWhiteSpace(norm))
                        continue;

                    bool visible = !tab.Current.IsOffscreen && !tab.Current.BoundingRectangle.IsEmpty;

                    if (string.Equals(norm, targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        if (visible)
                        {
                            exactVisible = tab;
                            exactVisibleName = norm;
                            break;
                        }
                        if (exactAny is null)
                        {
                            exactAny = tab;
                            exactAnyName = norm;
                        }
                    }
                    else if (targetNorm.Length >= 4 && norm.Contains(targetNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        if (visible && containsVisible is null)
                        {
                            containsVisible = tab;
                            containsVisibleName = norm;
                        }
                        else if (containsAny is null)
                        {
                            containsAny = tab;
                            containsAnyName = norm;
                        }
                    }
                }
                catch { }
            }

            if (exactVisible is not null) return (exactVisible, exactVisibleName);
            if (exactAny is not null) return (exactAny, exactAnyName);
            if (containsVisible is not null) return (containsVisible, containsVisibleName);
            return (containsAny, containsAnyName);
        }, ct);

        if (matchedEl is null)
            return (false, "UIA", $"Không tìm thấy tab '{targetText}'.");

        return await SelectTabElementAsync(windowHwnd, matchedEl, matchedName, ct);
    }

    private static bool HasVisibleTabItem(IntPtr windowHwnd, string targetText)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return false;

            string targetNorm = ProcessWindowScanner.NormalizeControlText(targetText);
            var tabs = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

            foreach (AutomationElement tab in tabs)
            {
                try
                {
                    if (tab.Current.IsOffscreen || tab.Current.BoundingRectangle.IsEmpty)
                        continue;

                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(tab));
                    if (string.Equals(norm, targetNorm, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch { }
            }
        }
        catch { }

        return false;
    }

    /// <summary>
    /// Đảm bảo cửa sổ Alla AI (trên tab tài khoản đang chọn) đã mở đúng khu vực Thông báo & Chat -> Shop.
    /// </summary>
    private static async Task<(bool Ok, string? Error)> EnsureInShopTabAsync(IntPtr mainHwnd, CancellationToken ct)
    {
        if (await Task.Run(() => HasVisibleTabItem(mainHwnd, "Lò thường") || HasVisibleTabItem(mainHwnd, "Lò hoàng kim"), ct))
            return (true, null);

        var (shopOk, _, _) = await SelectTabItemOnlyAsync(mainHwnd, "Shop", ct);
        if (shopOk)
        {
            await Task.Delay(150, ct);
            if (await Task.Run(() => HasVisibleTabItem(mainHwnd, "Lò thường") || HasVisibleTabItem(mainHwnd, "Lò hoàng kim"), ct))
                return (true, null);
        }

        var (chatOk, _, chatErr) = await SelectTabItemOnlyAsync(mainHwnd, "Thông báo & Chat", ct);
        if (!chatOk)
            return (false, chatErr ?? "Không tìm thấy tab 'Thông báo & Chat'.");

        await Task.Delay(90, ct);
        var (shopOk2, _, shopErr2) = await SelectTabItemOnlyAsync(mainHwnd, "Shop", ct);
        if (!shopOk2)
            return (false, shopErr2 ?? "Không tìm thấy tab 'Shop'.");

        await Task.Delay(105, ct);
        return (true, null);
    }

    /// <summary>
    /// Chạy Check Lò siêu tốc trên một tiến trình Alla AI:
    /// - Lưu chính xác vị trí tài khoản phụ (AccountSlot: 1..5).
    /// - Quét Lò thường & Lò hoàng kim bằng CacheRequest (1 COM call/bảng).
    /// - Với các tài khoản có item khớp, kiểm tra ngay Thùng đồ -> Bảng (CacheRequest + Early-Stop)
    ///   để báo trạng thái đã có hay chưa có trong thùng đồ.
    /// - Luôn giữ tiến trình Alla AI nằm phía dưới Bot Manager (không đè Bot Manager hay ứng dụng khác).
    /// </summary>
    public static async Task<FurnaceWindowCheckResult> CheckFurnaceWithInventoryFirstOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        string windowTitle,
        HashSet<string> targetItemIds,
        FurnaceScanOptions scanOptions,
        bool scanSubAccounts,
        IntPtr botManagerTopHwnd,
        Action<FurnaceCheckReportEntry>? onEntryFound,
        Action<string>? onProgressText,
        CancellationToken ct)
    {
        var entries = new List<FurnaceCheckReportEntry>();

        if (!User32.IsWindow(mainHwnd))
            return new FurnaceWindowCheckResult(false, 0, entries, "Cửa sổ tiến trình không còn tồn tại.");

        // Khôi phục ngầm không cướp focus và luôn đặt Alla AI nằm dưới Bot Manager
        User32.RestoreWindowSilentlyBelow(mainHwnd, botManagerTopHwnd);
        if (User32.IsIconic(mainHwnd))
            await Task.Delay(90, ct);

        SweepExistingConfirmOrOkDialogs(pid);

        if (scanSubAccounts)
        {
            var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
            if (teamTabs.Count > 0)
            {
                int scannedAccounts = 0;
                string? lastErr = null;
                bool startWithGoldTab = false;

                for (int t = 0; t < teamTabs.Count; t++)
                {
                    ct.ThrowIfCancellationRequested();
                    SweepExistingConfirmOrOkDialogs(pid);
                    var tab = teamTabs[t];
                    int slotNumber = t + 1; // Vị trí tài khoản phụ 1..5 từ trái sang phải
                    onProgressText?.Invoke($"{windowTitle} — Acc {slotNumber}/{teamTabs.Count}...");

                    var (selOk, _, selErr) = await SelectTabElementAsync(mainHwnd, tab.Element, tab.NormalizedName, ct);
                    if (!selOk)
                    {
                        lastErr = $"[Acc {slotNumber}] {selErr}";
                        continue;
                    }

                    await Task.Delay(55, ct);
                    scannedAccounts++;

                    var (accErr, endedOnGoldTab) = await CheckFurnaceOnCurrentAccountFastAsync(
                        mainHwnd,
                        pid,
                        windowTitle,
                        slotNumber,
                        tab.NormalizedName,
                        targetItemIds,
                        scanOptions,
                        preferGoldFirst: startWithGoldTab,
                        entries,
                        onEntryFound,
                        onProgressText,
                        ct);

                    startWithGoldTab = endedOnGoldTab;

                    if (!string.IsNullOrWhiteSpace(accErr))
                        lastErr = $"[Acc {slotNumber}] {accErr}";

                    if (t < teamTabs.Count - 1)
                        await Task.Delay(20, ct);
                }

                // Trả lại tab đầu tiên (Acc 1) cho gọn
                try
                {
                    await SelectTabElementAsync(mainHwnd, teamTabs[0].Element, teamTabs[0].NormalizedName, CancellationToken.None);
                }
                catch { }

                return new FurnaceWindowCheckResult(scannedAccounts > 0, scannedAccounts, entries, lastErr);
            }
        }

        await EnsureOnAnyTeamMemberTabAsync(mainHwnd, ct);
        onProgressText?.Invoke($"{windowTitle} — Đang kiểm tra Lò & Thùng đồ...");
        var (singleErr, _) = await CheckFurnaceOnCurrentAccountFastAsync(
            mainHwnd,
            pid,
            windowTitle,
            accountSlot: 1,
            accountName: "Acc 1",
            targetItemIds,
            scanOptions,
            preferGoldFirst: false,
            entries,
            onEntryFound,
            onProgressText,
            ct);

        return new FurnaceWindowCheckResult(string.IsNullOrWhiteSpace(singleErr), 1, entries, singleErr);
    }

    private static async Task<(string? Error, bool EndedOnGoldTab)> CheckFurnaceOnCurrentAccountFastAsync(
        IntPtr mainHwnd,
        uint pid,
        string windowTitle,
        int accountSlot,
        string accountName,
        HashSet<string> targetItemIds,
        FurnaceScanOptions scanOptions,
        bool preferGoldFirst,
        List<FurnaceCheckReportEntry> allEntries,
        Action<FurnaceCheckReportEntry>? onEntryFound,
        Action<string>? onProgressText,
        CancellationToken ct)
    {
        // 1. Mở tab Shop và quét nhanh đúng loại lò đã chọn (chỉ 1 chế độ tại một thời điểm)
        var (shopOk, shopErr) = await EnsureInShopTabAsync(mainHwnd, ct);
        if (!shopOk)
            return (shopErr ?? "Không mở được tab Shop.", false);

        var matchedItems = new List<FurnaceItemMatch>();
        bool endedOnGold = false;

        // Chế độ chỉ quét Lò Trang bị (1.340): Lò trang bị giá 1.340 chỉ xuất hiện trong "Lò thường" (HK giá 100/520/1.380),
        // nên chỉ cần quét 1 tab "Lò thường" -> nhanh gấp đôi!
        if (scanOptions.ScanEquipmentFurnace && !scanOptions.ScanSkillAndSealFurnace)
        {
            var (normTabOk, _, _) = await SelectTabItemOnlyAsync(mainHwnd, "Lò thường", ct);
            if (!normTabOk)
                return ("Không thấy tab 'Lò thường' trong Shop.", false);

            await Task.Delay(55, ct);
            var normalMatches = await Task.Run(() => ScanVisibleFurnaceItems(mainHwnd, "Lò thường", targetItemIds, scanOptions), ct);
            matchedItems.AddRange(normalMatches);
            endedOnGold = false;
        }
        else
        {
            // Chế độ Lò Bí cấp - Kim tỏa: quét zig-zag (Lò thường <-> Lò hoàng kim) giữa các Acc để giảm số lần chuyển tab
            string firstTab = preferGoldFirst ? "Lò hoàng kim" : "Lò thường";
            string secondTab = preferGoldFirst ? "Lò thường" : "Lò hoàng kim";

            var (firstOk, _, _) = await SelectTabItemOnlyAsync(mainHwnd, firstTab, ct);
            if (firstOk)
            {
                await Task.Delay(55, ct);
                var firstMatches = await Task.Run(() => ScanVisibleFurnaceItems(mainHwnd, firstTab, targetItemIds, scanOptions), ct);
                matchedItems.AddRange(firstMatches);
                endedOnGold = firstTab.Contains("hoàng kim", StringComparison.OrdinalIgnoreCase);
            }

            var (secondOk, _, _) = await SelectTabItemOnlyAsync(mainHwnd, secondTab, ct);
            if (secondOk)
            {
                await Task.Delay(55, ct);
                var secondMatches = await Task.Run(() => ScanVisibleFurnaceItems(mainHwnd, secondTab, targetItemIds, scanOptions), ct);
                matchedItems.AddRange(secondMatches);
                endedOnGold = secondTab.Contains("hoàng kim", StringComparison.OrdinalIgnoreCase);
            }

            if (!firstOk && !secondOk)
                return ("Không thấy tab 'Lò thường' hay 'Lò hoàng kim' trong Shop.", false);
        }

        // Không có item nào khớp trên tài khoản này -> bỏ qua mở Thùng đồ để giữ tốc độ tối đa!
        if (matchedItems.Count == 0)
            return (null, endedOnGold);

        // 2. Có item khớp -> kiểm tra ngay Thùng đồ -> Bảng của chính tài khoản này (CacheRequest + Early-Stop)
        var neededIds = matchedItems.Select(x => x.ItemId).ToHashSet(StringComparer.Ordinal);
        onProgressText?.Invoke($"{windowTitle} [Acc {accountSlot}]: Thấy {matchedItems.Count} item — đang kiểm tra Thùng đồ...");
        var (invOk, inventoryIds, invRowsScanned, invErr) = await ReadInventoryTableItemIdsAsync(mainHwnd, ct, earlyStopWhenAllFound: neededIds);
        DebugLogger.Info($"[Check Lò] PID={pid} Acc={accountSlot} ('{accountName}'): Matched={matchedItems.Count}, InvOk={invOk}, UniqueIDs={inventoryIds.Count}, Rows={invRowsScanned}");

        // 3. Đối chiếu và trả về ngay trạng thái có / chưa có trong thùng đồ kèm đúng AccountSlot (1..5)
        foreach (var item in matchedItems)
        {
            FurnaceCheckActionStatus status;
            string note;

            if (!invOk)
            {
                status = FurnaceCheckActionStatus.UnknownInventory;
                note = $"Chưa đọc được Thùng đồ -> Bảng ({invErr})";
            }
            else if (inventoryIds.Contains(item.ItemId))
            {
                status = FurnaceCheckActionStatus.OwnedInInventory;
                note = "Đã có sẵn ID này trong Thùng đồ";
            }
            else
            {
                status = FurnaceCheckActionStatus.NotInInventory;
                note = "Chưa có trong Thùng đồ — sẵn sàng mua";
            }

            var entry = new FurnaceCheckReportEntry(
                pid,
                windowTitle,
                accountSlot,
                accountName,
                item.FurnaceTabName,
                item.FurnaceSectionName,
                item.ItemId,
                item.ItemDisplayName,
                item.PriceText,
                status,
                note);

            allEntries.Add(entry);
            onEntryFound?.Invoke(entry);
        }

        return (null, false);
    }

    /// <summary>
    /// Thực hiện bước [Mua ngay] cho đúng các dòng/tiến trình người dùng đã tick chọn:
    /// mở CHÍNH XÁC tab tài khoản phụ theo vị trí AccountSlot (1..5) -> Shop -> Lò thường / Lò hoàng kim ->
    /// bắn Double-Click chuẩn xác (SendInput, tôn trọng Z-Order không đè YouTube/Bot Manager) + tự bấm Yes/OK.
    /// </summary>
    public static async Task<FurnaceWindowCheckResult> ExecuteBuyFromCheckedEntriesOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        string windowTitle,
        IReadOnlyList<FurnaceCheckReportEntry> selectedEntriesForWindow,
        IntPtr botManagerTopHwnd,
        Action<FurnaceCheckReportEntry>? onEntryProcessed,
        Action<string>? onProgressText,
        CancellationToken ct)
    {
        var results = new List<FurnaceCheckReportEntry>();

        if (!User32.IsWindow(mainHwnd))
            return new FurnaceWindowCheckResult(false, 0, results, "Cửa sổ tiến trình không còn tồn tại.");

        if (selectedEntriesForWindow.Count == 0)
            return new FurnaceWindowCheckResult(true, 0, results, null);

        User32.RestoreWindowSilentlyBelow(mainHwnd, botManagerTopHwnd);
        if (User32.IsIconic(mainHwnd))
            await Task.Delay(100, ct);

        SweepExistingConfirmOrOkDialogs(pid);

        var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
        // Nhóm theo đúng vị trí tài khoản phụ AccountSlot (1..5)
        var slotGroups = selectedEntriesForWindow
            .GroupBy(e => e.AccountSlot)
            .OrderBy(g => g.Key)
            .ToList();

        int accountsProcessed = 0;
        string? lastErr = null;

        foreach (var group in slotGroups)
            {
                ct.ThrowIfCancellationRequested();
                SweepExistingConfirmOrOkDialogs(pid);
                int slotNumber = group.Key;
                var slotItems = group.ToList();
                string accDisplay = slotNumber > 0 ? $"Acc {slotNumber}" : slotItems[0].AccountName;

                // Chọn CHÍNH XÁC vị trí tab tài khoản phụ 1..5 từ trái sang phải!
                if (teamTabs.Count > 0)
                {
                    UiaTeamTabMatch? targetTab = null;
                    if (slotNumber >= 1 && slotNumber <= teamTabs.Count)
                    {
                        targetTab = teamTabs[slotNumber - 1];
                    }
                    else
                    {
                        string fallbackName = slotItems[0].AccountName;
                        targetTab = teamTabs.FirstOrDefault(t => string.Equals(t.NormalizedName, fallbackName, StringComparison.OrdinalIgnoreCase));
                    }

                    if (targetTab is null)
                    {
                        string errMsg = $"Không tìm thấy vị trí tài khoản phụ số {slotNumber} (tiến trình chỉ có {teamTabs.Count} tab).";
                        lastErr = errMsg;
                        foreach (var item in slotItems)
                        {
                            var fail = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = errMsg };
                            results.Add(fail);
                            onEntryProcessed?.Invoke(fail);
                        }
                        continue;
                    }

                    var (selOk, _, selErr) = await SelectTabElementAsync(mainHwnd, targetTab.Element, targetTab.NormalizedName, ct);
                    if (!selOk)
                    {
                        lastErr = $"[{accDisplay}] {selErr}";
                        foreach (var item in slotItems)
                        {
                            var fail = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = $"Không chuyển được sang {accDisplay}: {selErr}" };
                            results.Add(fail);
                            onEntryProcessed?.Invoke(fail);
                        }
                        continue;
                    }

                    await Task.Delay(110, ct);
                }
                else
                {
                    await EnsureOnAnyTeamMemberTabAsync(mainHwnd, ct);
                }

                accountsProcessed++;

                // Mở Thông báo & Chat -> Shop
                var (shopOk, shopErr) = await EnsureInShopTabAsync(mainHwnd, ct);
                if (!shopOk)
                {
                    lastErr = shopErr;
                    foreach (var item in slotItems)
                    {
                        var fail = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = $"Không mở được tab Shop ({shopErr})." };
                        results.Add(fail);
                        onEntryProcessed?.Invoke(fail);
                    }
                    continue;
                }

                string[] furnaceOrder = ["Lò thường", "Lò hoàng kim"];
                foreach (string tabName in furnaceOrder)
                {
                    var tabItems = slotItems.Where(x => string.Equals(x.FurnaceTabName, tabName, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (tabItems.Count == 0)
                        continue;

                    var (selFurnaceOk, _, selFurnaceErr) = await SelectTabItemOnlyAsync(mainHwnd, tabName, ct);
                    if (!selFurnaceOk)
                    {
                        lastErr = selFurnaceErr;
                        foreach (var item in tabItems)
                        {
                            var fail = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = $"Không mở được tab '{tabName}' ({selFurnaceErr})." };
                            results.Add(fail);
                            onEntryProcessed?.Invoke(fail);
                        }
                        continue;
                    }

                    await Task.Delay(125, ct);

                    foreach (var item in tabItems)
                    {
                        ct.ThrowIfCancellationRequested();

                        var buyLookupOptions = new FurnaceScanOptions(
                            ScanSkillAndSealFurnace: true,
                            ScanEquipmentFurnace: true,
                            TargetEquipmentPriceDigits: string.Empty,
                            BypassEquipmentPriceFilter: true);

                        var liveMatches = await Task.Run(() => ScanVisibleFurnaceItems(
                            mainHwnd,
                            tabName,
                            new HashSet<string>(StringComparer.Ordinal) { item.ItemId },
                            buyLookupOptions), ct);
                        var liveItem = liveMatches.FirstOrDefault(x =>
                                           string.Equals(x.FurnaceSectionName, item.FurnaceSectionName, StringComparison.OrdinalIgnoreCase)
                                           && string.Equals(x.ItemId, item.ItemId, StringComparison.Ordinal))
                                       ?? liveMatches.FirstOrDefault(x => string.Equals(x.ItemId, item.ItemId, StringComparison.Ordinal));

                        if (liveItem is null)
                        {
                            var miss = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = $"Không còn thấy [{item.ItemId}] trên '{tabName}' tại {accDisplay}." };
                            results.Add(miss);
                            onEntryProcessed?.Invoke(miss);
                            continue;
                        }

                        onProgressText?.Invoke($"{windowTitle} [{accDisplay}]: Đang mua {item.CleanItemName}...");
                        var (dblOk, dblMethod, dblErr) = await RespectfulZOrderDoubleClickElementAsync(
                            mainHwnd,
                            pid,
                            botManagerTopHwnd,
                            liveItem.RowElement,
                            liveItem.ClickTargetElement,
                            ct);

                        if (dblOk)
                        {
                            int dialogClicks = await TryAutoConfirmDialogsAsync(pid, initialWaitMs: 850, ct, followUpWaitAfterYesMs: 2600);

                            string note = dialogClicks > 0
                                ? $"Đã double-click mua ({dblMethod}) + tự xác nhận {dialogClicks} hộp thoại"
                                : $"Đã double-click mua ({dblMethod})";

                            DebugLogger.Info($"[Check Lò - Mua] PID={pid} [{accDisplay}] {liveItem.FurnaceSectionName}: [{liveItem.ItemId}] {item.CleanItemName} -> {note}");

                            var bought = item with { Status = FurnaceCheckActionStatus.AutoBought, Note = note };
                            results.Add(bought);
                            onEntryProcessed?.Invoke(bought);
                        }
                        else
                        {
                            DebugLogger.Warn($"[Check Lò - Mua] PID={pid} [{accDisplay}] [{liveItem.ItemId}] {item.CleanItemName}: Lỗi -> {dblErr}");
                            var fail = item with { Status = FurnaceCheckActionStatus.BuyFailed, Note = dblErr ?? "Không thể gửi double-click mua." };
                            results.Add(fail);
                            onEntryProcessed?.Invoke(fail);
                        }

                    await Task.Delay(180, ct);
                }
            }
        }

        return new FurnaceWindowCheckResult(accountsProcessed > 0, accountsProcessed, results, lastErr);
    }

    /// <summary>
    /// Quét SIÊU TỐC tất cả item đang hiển thị trong 3 bảng Lò bằng UIA CacheRequest (1 lần đọc ControlType.Text/bảng),
    /// chỉ truy cập sâu vào các dòng thực sự khớp targetItemIds.
    /// </summary>
    private static string NormalizePriceDigitsOnly(string? priceText)
    {
        if (string.IsNullOrWhiteSpace(priceText))
            return string.Empty;

        var sb = new System.Text.StringBuilder(priceText.Length);
        foreach (char c in priceText)
        {
            if (char.IsDigit(c))
                sb.Append(c);
        }
        return sb.ToString();
    }

    private static List<FurnaceItemMatch> ScanVisibleFurnaceItems(
        IntPtr mainHwnd,
        string furnaceTabName,
        HashSet<string> targetItemIds,
        FurnaceScanOptions? options = null)
    {
        options ??= new FurnaceScanOptions();
        var results = new List<FurnaceItemMatch>();
        if (!User32.IsWindow(mainHwnd) || !options.HasAnySelected)
            return results;

        if (!options.ScanEquipmentFurnace && !options.BypassEquipmentPriceFilter && targetItemIds.Count == 0)
            return results;

        try
        {
            AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
            if (root is null)
                return results;

            var gridCond = new OrCondition(
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Table),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List));

            var gridCache = new CacheRequest();
            gridCache.Add(AutomationElement.IsOffscreenProperty);
            gridCache.Add(AutomationElement.BoundingRectangleProperty);
            gridCache.TreeScope = TreeScope.Element;

            var furnaceGrids = new List<(AutomationElement Grid, string SectionName, double Left)>();
            using (gridCache.Activate())
            {
                var allGrids = root.FindAll(TreeScope.Descendants, gridCond);
                foreach (AutomationElement grid in allGrids)
                {
                    try
                    {
                        if (grid.Cached.IsOffscreen)
                            continue;

                        Rect r = grid.Cached.BoundingRectangle;
                        if (r.IsEmpty || r.Width < 100 || r.Height < 60)
                            continue;

                        string sectionName = FindAncestorFurnaceGroupName(grid);
                        bool looksLikeFurnace = !string.IsNullOrEmpty(sectionName) || GridHasFurnaceHeaders(grid);
                        if (!looksLikeFurnace)
                            continue;

                        furnaceGrids.Add((grid, sectionName, r.Left));
                    }
                    catch { }
                }
            }

            furnaceGrids.Sort((a, b) => a.Left.CompareTo(b.Left));

            string[] defaultSections = furnaceTabName.Contains("hoàng kim", StringComparison.OrdinalIgnoreCase)
                ? ["Lò bí cấp HK", "Lò trang bị HK", "Lò kim tỏa HK"]
                : ["Lò bí cấp", "Lò trang bị", "Lò kim tỏa"];

            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            var textCache = new CacheRequest();
            textCache.Add(AutomationElement.NameProperty);
            textCache.Add(AutomationElement.BoundingRectangleProperty);
            textCache.Add(AutomationElement.IsOffscreenProperty);
            textCache.TreeScope = TreeScope.Element;

            string targetPriceDigits = string.IsNullOrWhiteSpace(options.TargetEquipmentPriceDigits)
                ? "1340"
                : options.TargetEquipmentPriceDigits;

            for (int gIdx = 0; gIdx < furnaceGrids.Count; gIdx++)
            {
                var (grid, rawSection, _) = furnaceGrids[gIdx];
                string sectionName = !string.IsNullOrWhiteSpace(rawSection)
                    ? rawSection
                    : (gIdx < defaultSections.Length ? defaultSections[gIdx] : $"Lò #{gIdx + 1}");

                bool isEquipSection = sectionName.Contains("trang bị", StringComparison.OrdinalIgnoreCase)
                    || (string.IsNullOrWhiteSpace(rawSection) && gIdx == 1);

                // Bỏ qua ngay nếu loại lò này không được người dùng chọn quét
                if (isEquipSection && !options.ScanEquipmentFurnace)
                    continue;
                if (!isEquipSection && !options.ScanSkillAndSealFurnace)
                    continue;
                if (!isEquipSection && targetItemIds.Count == 0)
                    continue;

                try
                {
                    // 1 COM call duy nhất lấy toàn bộ TextBlock trong bảng Lò kèm Name + Bounds trong cache!
                    AutomationElementCollection textEls;
                    using (textCache.Activate())
                    {
                        textEls = grid.FindAll(TreeScope.Descendants, textCond);
                    }

                    bool matchedViaFastText = false;
                    var seenRowKeys = new HashSet<string>(StringComparer.Ordinal);

                    if (isEquipSection && !options.BypassEquipmentPriceFilter)
                    {
                        // Chế độ Lò Trang bị: chỉ lọc các món trang bị có đúng giá 1.340 (1340) rồi lấy [ID] Tên trên cùng dòng!
                        var cachedTexts = new List<(AutomationElement El, string Text, Rect Bounds)>();
                        foreach (AutomationElement tEl in textEls)
                        {
                            try
                            {
                                if (tEl.Cached.IsOffscreen)
                                    continue;

                                string txt = (tEl.Cached.Name ?? string.Empty).Trim();
                                if (string.IsNullOrEmpty(txt))
                                    continue;

                                Rect tr = tEl.Cached.BoundingRectangle;
                                if (tr.IsEmpty)
                                    continue;

                                cachedTexts.Add((tEl, txt, tr));
                            }
                            catch { }
                        }

                        var priceHits = cachedTexts
                            .Where(t => PriceTextRegex.IsMatch(t.Text) && string.Equals(NormalizePriceDigitsOnly(t.Text), targetPriceDigits, StringComparison.Ordinal))
                            .ToList();

                        foreach (var priceHit in priceHits)
                        {
                            double priceMidY = priceHit.Bounds.Top + priceHit.Bounds.Height / 2.0;

                            // Tìm [ID] Tên nằm cùng hàng (trái hoặc cùng DataItem) với ô Giá = 1.340
                            var nameMatches = cachedTexts
                                .Where(t => t.El != priceHit.El
                                    && Math.Abs((t.Bounds.Top + t.Bounds.Height / 2.0) - priceMidY) <= 14
                                    && FurnaceBracketIdRegex.IsMatch(t.Text))
                                .OrderBy(t => Math.Abs((t.Bounds.Top + t.Bounds.Height / 2.0) - priceMidY))
                                .ToList();

                            if (nameMatches.Count == 0)
                                continue;

                            var nameHit = nameMatches[0];
                            var m = FurnaceBracketIdRegex.Match(nameHit.Text);
                            if (!m.Success)
                                continue;

                            string itemId = m.Groups[1].Value;
                            string dedupKey = $"{itemId}@{(int)Math.Round(nameHit.Bounds.Top / 4.0)}";
                            if (!seenRowKeys.Add(dedupKey))
                                continue;

                            AutomationElement rowEl = FindAncestorRowElement(nameHit.El) ?? nameHit.El;
                            results.Add(new FurnaceItemMatch(
                                furnaceTabName,
                                sectionName,
                                itemId,
                                nameHit.Text,
                                priceHit.Text,
                                rowEl,
                                nameHit.El));
                            matchedViaFastText = true;
                        }
                    }
                    else
                    {
                        foreach (AutomationElement tEl in textEls)
                        {
                            try
                            {
                                if (tEl.Cached.IsOffscreen)
                                    continue;

                                string txt = (tEl.Cached.Name ?? string.Empty).Trim();
                                if (txt.Length < 5 || txt[0] != '[')
                                {
                                    if (!txt.Contains('['))
                                        continue;
                                }

                                var m = FurnaceBracketIdRegex.Match(txt);
                                if (!m.Success)
                                    continue;

                                string itemId = m.Groups[1].Value;
                                if (!targetItemIds.Contains(itemId))
                                    continue;

                                Rect tr = tEl.Cached.BoundingRectangle;
                                string dedupKey = $"{itemId}@{(int)Math.Round(tr.Top / 4.0)}";
                                if (!seenRowKeys.Add(dedupKey))
                                    continue;

                                AutomationElement rowEl = FindAncestorRowElement(tEl) ?? tEl;
                                results.Add(new FurnaceItemMatch(
                                    furnaceTabName,
                                    sectionName,
                                    itemId,
                                    txt,
                                    string.Empty,
                                    rowEl,
                                    tEl));
                                matchedViaFastText = true;
                            }
                            catch { }
                        }
                    }

                    // Dự phòng nếu bảng không expose TextBlock con (chỉ có DataItem/ValuePattern)
                    if (!matchedViaFastText && textEls.Count == 0)
                    {
                        var rowCond = new OrCondition(
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
                            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));
                        var rows = grid.FindAll(TreeScope.Descendants, rowCond);
                        foreach (AutomationElement row in rows)
                        {
                            try
                            {
                                if (row.Current.IsOffscreen)
                                    continue;
                                var parsed = ParseFurnaceRow(row);
                                if (parsed is null)
                                    continue;

                                if (isEquipSection && !options.BypassEquipmentPriceFilter)
                                {
                                    if (!string.Equals(NormalizePriceDigitsOnly(parsed.Value.PriceText), targetPriceDigits, StringComparison.Ordinal))
                                        continue;
                                }
                                else if (!targetItemIds.Contains(parsed.Value.ItemId))
                                {
                                    continue;
                                }

                                results.Add(new FurnaceItemMatch(
                                    furnaceTabName,
                                    sectionName,
                                    parsed.Value.ItemId,
                                    parsed.Value.DisplayName,
                                    parsed.Value.PriceText,
                                    row,
                                    parsed.Value.ClickTarget));
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"ScanVisibleFurnaceItems('{furnaceTabName}') lỗi: {ex.Message}");
        }

        return results;
    }

    private static AutomationElement? FindAncestorRowElement(AutomationElement element)
    {
        try
        {
            AutomationElement? cur = TreeWalker.ControlViewWalker.GetParent(element);
            for (int depth = 0; depth < 5 && cur is not null; depth++)
            {
                var ct = cur.Current.ControlType;
                if (ct == ControlType.DataItem || ct == ControlType.ListItem)
                    return cur;
                cur = TreeWalker.ControlViewWalker.GetParent(cur);
            }
        }
        catch { }
        return null;
    }

    private static string FindAncestorFurnaceGroupName(AutomationElement element)
    {
        try
        {
            AutomationElement? cur = TreeWalker.ControlViewWalker.GetParent(element);
            for (int depth = 0; depth < 5 && cur is not null; depth++)
            {
                if (cur.Current.ControlType == ControlType.Group)
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(cur));
                    if (norm.Contains("Lò", StringComparison.OrdinalIgnoreCase))
                        return norm;
                }
                cur = TreeWalker.ControlViewWalker.GetParent(cur);
            }
        }
        catch { }

        return string.Empty;
    }

    private static bool GridHasFurnaceHeaders(AutomationElement grid)
    {
        try
        {
            var headers = grid.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.HeaderItem));

            bool hasTen = false;
            bool hasGia = false;
            foreach (AutomationElement h in headers)
            {
                try
                {
                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(h));
                    if (string.Equals(norm, "Tên", StringComparison.OrdinalIgnoreCase))
                        hasTen = true;
                    else if (string.Equals(norm, "Giá", StringComparison.OrdinalIgnoreCase))
                        hasGia = true;
                }
                catch { }
            }

            return hasTen && hasGia;
        }
        catch
        {
            return false;
        }
    }

    private static (string ItemId, string DisplayName, string PriceText, AutomationElement ClickTarget)? ParseFurnaceRow(AutomationElement row)
    {
        var cellItems = new List<(AutomationElement El, string Text, double Left)>();

        try
        {
            var children = row.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
            foreach (AutomationElement child in children)
            {
                try
                {
                    string txt = ExtractCellText(child);
                    if (string.IsNullOrWhiteSpace(txt))
                        continue;

                    Rect r = child.Current.BoundingRectangle;
                    cellItems.Add((child, txt, r.IsEmpty ? 0 : r.Left));
                }
                catch { }
            }

            if (cellItems.Count == 0)
            {
                var texts = row.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                foreach (AutomationElement t in texts)
                {
                    try
                    {
                        string txt = (t.Current.Name ?? string.Empty).Trim();
                        if (string.IsNullOrWhiteSpace(txt))
                            continue;

                        Rect r = t.Current.BoundingRectangle;
                        cellItems.Add((t, txt, r.IsEmpty ? 0 : r.Left));
                    }
                    catch { }
                }
            }
        }
        catch { }

        if (cellItems.Count == 0)
            return null;

        cellItems.Sort((a, b) => a.Left.CompareTo(b.Left));

        // Ưu tiên chuẩn 100%: tìm chuỗi có mã dạng [51737] Tên vật phẩm
        for (int i = 0; i < cellItems.Count; i++)
        {
            var m = FurnaceBracketIdRegex.Match(cellItems[i].Text);
            if (!m.Success)
                continue;

            string itemId = m.Groups[1].Value;
            string displayName = cellItems[i].Text;
            string price = string.Empty;

            // Giá nằm ở cột bên phải cột Tên
            for (int j = i + 1; j < cellItems.Count; j++)
            {
                if (PriceTextRegex.IsMatch(cellItems[j].Text))
                {
                    price = cellItems[j].Text;
                    break;
                }
            }

            return (itemId, displayName, price, cellItems[i].El);
        }

        // Dự phòng: nếu row không bọc [ID] trong tên mà đặt thẳng ID (>= 3 chữ số) ở 1 ô
        for (int i = 0; i < cellItems.Count; i++)
        {
            if (!PureDigitsIdRegex.IsMatch(cellItems[i].Text))
                continue;

            // Không nhận nhầm cột Giá ở cuối cùng
            if (i == cellItems.Count - 1 && cellItems.Count >= 2)
                continue;

            string itemId = cellItems[i].Text;
            string displayName = (i + 1 < cellItems.Count && !PriceTextRegex.IsMatch(cellItems[i + 1].Text))
                ? $"[{itemId}] {cellItems[i + 1].Text}"
                : $"[{itemId}]";
            string price = cellItems.Count >= 2 && PriceTextRegex.IsMatch(cellItems[^1].Text)
                ? cellItems[^1].Text
                : string.Empty;

            return (itemId, displayName, price, cellItems[i].El);
        }

        return null;
    }

    private static string ExtractCellText(AutomationElement cell)
    {
        // Ưu tiên 1: đọc trực tiếp các TextBlock con bên trong DataGridCell
        // (tránh WPF DataGridCell.Name trả về "Item: FurnaceOffer { Category = ..., Name = ... }")
        try
        {
            var texts = cell.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
            if (texts.Count > 0)
            {
                var sb = new System.Text.StringBuilder();
                foreach (AutomationElement t in texts)
                {
                    try
                    {
                        string part = (t.Current.Name ?? string.Empty).Trim();
                        if (string.IsNullOrEmpty(part))
                            continue;
                        if (sb.Length > 0) sb.Append(' ');
                        sb.Append(part);
                    }
                    catch { }
                }
                string joined = sb.ToString().Trim();
                if (!string.IsNullOrEmpty(joined))
                    return joined;
            }
        }
        catch { }

        // Ưu tiên 2: ValuePattern (nếu cell là DataGridTextColumn chuẩn)
        try
        {
            if (cell.TryGetCurrentPattern(ValuePattern.Pattern, out object? valObj) && valObj is ValuePattern vp)
            {
                string v = (vp.Current.Value ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(v) && !IsWpfDataContextDump(v))
                    return v;
            }
        }
        catch { }

        // Ưu tiên 3: AutomationElement.Name của cell (chỉ dùng nếu KHÔNG phải chuỗi dump C# record "Item: ... { ... }")
        try
        {
            string name = (cell.Current.Name ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(name) && !IsWpfDataContextDump(name))
                return name;
        }
        catch { }

        return string.Empty;
    }

    private static bool IsWpfDataContextDump(string text)
    {
        return text.StartsWith("Item:", StringComparison.OrdinalIgnoreCase)
            || (text.Contains('{') && text.Contains("ItemId", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Chuyển sang tab "Thùng đồ (...)" -> sub-tab "Bảng" và đọc SIÊU TỐC các Item ID bằng UIA CacheRequest
    /// (chỉ 1 COM call / trang + tự động cuộn hết DataGrid, hỗ trợ dừng sớm ngay khi đã thấy đủ earlyStopWhenAllFound).
    /// </summary>
    public static async Task<(bool ReadOk, HashSet<string> ItemIds, int RowsVisited, string? Error)> ReadInventoryTableItemIdsAsync(
        IntPtr mainHwnd,
        CancellationToken ct,
        HashSet<string>? earlyStopWhenAllFound = null)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!User32.IsWindow(mainHwnd))
            return (false, ids, 0, "Cửa sổ không còn tồn tại.");

        var (bagTabOk, _, bagErr) = await SelectTabItemOnlyAsync(mainHwnd, "Thùng đồ", ct);
        if (!bagTabOk)
            return (false, ids, 0, bagErr ?? "Không tìm thấy tab 'Thùng đồ'.");

        await Task.Delay(105, ct);

        var (tableTabOk, _, tableErr) = await SelectTabItemOnlyAsync(mainHwnd, "Bảng", ct);
        if (!tableTabOk)
            return (false, ids, 0, tableErr ?? "Không tìm thấy sub-tab 'Bảng' trong Thùng đồ.");

        await Task.Delay(115, ct);

        return await Task.Run(() =>
        {
            try
            {
                AutomationElement? root = AutomationElement.FromHandle(mainHwnd);
                if (root is null)
                    return (false, ids, 0, "Không truy cập được UIA root.");

                var (invGrid, idHeaderRect, idColIndex) = FindInventoryTableGrid(root);
                if (invGrid is null)
                    return (false, ids, 0, "Không tìm thấy bảng vật phẩm trong 'Thùng đồ -> Bảng'.");

                ScrollPattern? scrollPattern = TryGetVerticalScrollPattern(invGrid);
                int rowsVisited = 0;

                bool AllTargetIdsFound() =>
                    earlyStopWhenAllFound is not null
                    && earlyStopWhenAllFound.Count > 0
                    && earlyStopWhenAllFound.All(id => ids.Contains(id));

                if (scrollPattern is not null && scrollPattern.Current.VerticallyScrollable)
                {
                    try
                    {
                        if (scrollPattern.Current.VerticalScrollPercent > 0.5)
                        {
                            scrollPattern.SetScrollPercent(ScrollPattern.NoScroll, 0.0);
                            Thread.Sleep(40);
                        }
                    }
                    catch { }

                    double lastPct = -1.0;
                    int stuckCount = 0;

                    for (int page = 0; page < 60; page++)
                    {
                        ct.ThrowIfCancellationRequested();

                        rowsVisited += CollectInventoryIdsFastCached(invGrid, idHeaderRect, idColIndex, ids);
                        if (AllTargetIdsFound())
                            break;

                        double curPct;
                        try { curPct = scrollPattern.Current.VerticalScrollPercent; }
                        catch { break; }

                        if (curPct >= 99.5)
                            break;

                        try
                        {
                            scrollPattern.ScrollVertical(ScrollAmount.LargeIncrement);
                            Thread.Sleep(35);
                        }
                        catch
                        {
                            break;
                        }

                        double nextPct;
                        try { nextPct = scrollPattern.Current.VerticalScrollPercent; }
                        catch { break; }

                        if (Math.Abs(nextPct - curPct) < 0.05 || Math.Abs(nextPct - lastPct) < 0.05)
                        {
                            stuckCount++;
                            if (stuckCount == 1 && curPct < 99.0)
                            {
                                try
                                {
                                    scrollPattern.SetScrollPercent(ScrollPattern.NoScroll, Math.Min(100.0, curPct + 18.0));
                                    Thread.Sleep(35);
                                }
                                catch { break; }
                            }
                            else
                            {
                                rowsVisited += CollectInventoryIdsFastCached(invGrid, idHeaderRect, idColIndex, ids);
                                break;
                            }
                        }
                        else
                        {
                            stuckCount = 0;
                        }

                        lastPct = curPct;
                    }
                }
                else
                {
                    rowsVisited += CollectInventoryIdsFastCached(invGrid, idHeaderRect, idColIndex, ids);
                }

                return (true, ids, rowsVisited, (string?)null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return (false, ids, 0, $"Lỗi đọc Thùng đồ -> Bảng: {ex.Message}");
            }
        }, ct);
    }

    private static (AutomationElement? Grid, Rect IdHeaderRect, int IdColIndex) FindInventoryTableGrid(AutomationElement root)
    {
        var gridCond = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataGrid),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Table),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List));

        var grids = root.FindAll(TreeScope.Descendants, gridCond);
        AutomationElement? fallbackGrid = null;
        double fallbackArea = 0;

        foreach (AutomationElement grid in grids)
        {
            try
            {
                if (grid.Current.IsOffscreen)
                    continue;

                Rect gr = grid.Current.BoundingRectangle;
                if (gr.IsEmpty || gr.Width < 200 || gr.Height < 80)
                    continue;

                var headers = grid.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.HeaderItem));

                var headerList = new List<(string Norm, Rect Bounds)>();
                foreach (AutomationElement h in headers)
                {
                    try
                    {
                        string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(h));
                        Rect hr = h.Current.BoundingRectangle;
                        headerList.Add((norm, hr));
                    }
                    catch { }
                }

                headerList.Sort((a, b) => a.Bounds.Left.CompareTo(b.Bounds.Left));

                bool hasTenVatPham = headerList.Any(h =>
                    h.Norm.Contains("Tên vật phẩm", StringComparison.OrdinalIgnoreCase)
                    || h.Norm.Equals("SL", StringComparison.OrdinalIgnoreCase));
                int idIdx = headerList.FindIndex(h => string.Equals(h.Norm, "ID", StringComparison.OrdinalIgnoreCase));

                if (hasTenVatPham && idIdx >= 0)
                {
                    return (grid, headerList[idIdx].Bounds, idIdx);
                }

                double area = gr.Width * gr.Height;
                if (area > fallbackArea)
                {
                    fallbackArea = area;
                    fallbackGrid = grid;
                }
            }
            catch { }
        }

        return (fallbackGrid, Rect.Empty, 2);
    }

    private static ScrollPattern? TryGetVerticalScrollPattern(AutomationElement grid)
    {
        try
        {
            if (grid.TryGetCurrentPattern(ScrollPattern.Pattern, out object? directObj) && directObj is ScrollPattern directSp)
                return directSp;

            var scrollCond = new PropertyCondition(AutomationElement.IsScrollPatternAvailableProperty, true);
            var scrollChild = grid.FindFirst(TreeScope.Descendants, scrollCond);
            if (scrollChild is not null
                && scrollChild.TryGetCurrentPattern(ScrollPattern.Pattern, out object? childObj)
                && childObj is ScrollPattern childSp)
            {
                return childSp;
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Đọc toàn bộ ID trong trang hiển thị hiện tại của Thùng đồ -> Bảng chỉ bằng 1 lần gọi UIA CacheRequest (siêu tốc!).
    /// </summary>
    private static int CollectInventoryIdsFastCached(
        AutomationElement invGrid,
        Rect idHeaderRect,
        int idColIndex,
        HashSet<string> collectedIds)
    {
        bool hasIdRect = !idHeaderRect.IsEmpty && idHeaderRect.Width > 5;
        if (hasIdRect)
        {
            try
            {
                var cacheReq = new CacheRequest();
                cacheReq.Add(AutomationElement.NameProperty);
                cacheReq.Add(AutomationElement.BoundingRectangleProperty);
                cacheReq.TreeScope = TreeScope.Element;

                var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
                AutomationElementCollection texts;
                using (cacheReq.Activate())
                {
                    texts = invGrid.FindAll(TreeScope.Descendants, textCond);
                }

                if (texts.Count > 0)
                {
                    int hits = 0;
                    double minX = idHeaderRect.Left - 5;
                    double maxX = idHeaderRect.Right + 5;
                    double headerBottom = idHeaderRect.Bottom - 2;

                    foreach (AutomationElement t in texts)
                    {
                        try
                        {
                            Rect tr = t.Cached.BoundingRectangle;
                            if (tr.IsEmpty || tr.Width <= 0 || tr.Top < headerBottom)
                                continue;

                            double midX = (tr.Left + tr.Right) / 2.0;
                            if (midX < minX || midX > maxX)
                                continue;

                            string txt = (t.Cached.Name ?? string.Empty).Trim();
                            if (PureDigitsIdRegex.IsMatch(txt))
                            {
                                collectedIds.Add(txt);
                                hits++;
                            }
                        }
                        catch { }
                    }

                    if (hits > 0)
                        return hits;
                }
            }
            catch { }
        }

        // Dự phòng theo từng dòng DataItem nếu bảng không expose TextBlock
        return CollectInventoryIdsFromCurrentViewport(invGrid, idHeaderRect, idColIndex, collectedIds);
    }

    private static int CollectInventoryIdsFromCurrentViewport(
        AutomationElement invGrid,
        Rect idHeaderRect,
        int idColIndex,
        HashSet<string> collectedIds)
    {
        int count = 0;
        var rowCond = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem));

        AutomationElementCollection rows;
        try { rows = invGrid.FindAll(TreeScope.Descendants, rowCond); }
        catch { return 0; }

        foreach (AutomationElement row in rows)
        {
            try
            {
                count++;
                string? foundId = ExtractInventoryRowId(row, idHeaderRect, idColIndex);
                if (!string.IsNullOrEmpty(foundId))
                    collectedIds.Add(foundId);
            }
            catch { }
        }

        return count;
    }

    private static string? ExtractInventoryRowId(AutomationElement row, Rect idHeaderRect, int idColIndex)
    {
        bool hasIdRect = !idHeaderRect.IsEmpty && idHeaderRect.Width > 5;

        // Cách 1 (chính xác tuyệt đối): khớp tọa độ ngang X trực tiếp dưới tiêu đề cột "ID"
        if (hasIdRect)
        {
            try
            {
                var children = row.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
                foreach (AutomationElement cell in children)
                {
                    try
                    {
                        Rect cr = cell.Current.BoundingRectangle;
                        if (cr.IsEmpty || cr.Width <= 0)
                            continue;

                        double midX = (cr.Left + cr.Right) / 2.0;
                        if (midX >= idHeaderRect.Left - 4 && midX <= idHeaderRect.Right + 4)
                        {
                            string txt = ExtractCellText(cell);
                            if (PureDigitsIdRegex.IsMatch(txt))
                                return txt;
                        }
                    }
                    catch { }
                }

                // Dự phòng khi DataItem đặt thẳng TextBlock con không bọc cell
                var texts = row.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text));
                foreach (AutomationElement t in texts)
                {
                    try
                    {
                        Rect tr = t.Current.BoundingRectangle;
                        if (tr.IsEmpty || tr.Width <= 0)
                            continue;

                        double midX = (tr.Left + tr.Right) / 2.0;
                        if (midX >= idHeaderRect.Left - 4 && midX <= idHeaderRect.Right + 4)
                        {
                            string txt = (t.Current.Name ?? string.Empty).Trim();
                            if (PureDigitsIdRegex.IsMatch(txt))
                                return txt;
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        // Cách 2 (dự phòng theo chỉ số cột ID trong danh sách cell từ trái sang phải)
        try
        {
            var children = row.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
            var orderedCells = new List<(AutomationElement El, double Left)>();
            foreach (AutomationElement c in children)
            {
                try
                {
                    Rect cr = c.Current.BoundingRectangle;
                    if (!cr.IsEmpty && cr.Width > 0)
                        orderedCells.Add((c, cr.Left));
                }
                catch { }
            }

            orderedCells.Sort((a, b) => a.Left.CompareTo(b.Left));
            if (idColIndex >= 0 && idColIndex < orderedCells.Count)
            {
                string txt = ExtractCellText(orderedCells[idColIndex].El);
                if (PureDigitsIdRegex.IsMatch(txt))
                    return txt;
            }
        }
        catch { }

        return null;
    }

    private static readonly SemaphoreSlim CursorGateLock = new(1, 1);

    /// <summary>
    /// Thực hiện Double-Click mua item trong bảng Lò WPF ở chế độ nền, KHÔNG cướp chuột của người dùng:
    /// - Không gọi SetForegroundWindow, không gọi SendInput.
    /// - Chờ người dùng rảnh tay (GetLastInputInfo) trước khi chạm vào con trỏ và chỉ giữ con trỏ ở "cổng" vài chục ms.
    /// - Nếu người dùng di chuyển chuột trong lúc đó thì KHÔNG kéo con trỏ về vị trí cũ.
    /// - Các luồng mua song song xếp hàng qua CursorGateLock để không giành con trỏ của nhau.
    /// - Tầng 1: Nếu cửa sổ Alla AI có bất kỳ điểm client nào không bị che trên màn hình, giữ nguyên Z-Order 100% ở dưới đáy và gửi PostMessage DoubleClick.
    /// - Tầng 2: Nếu Alla AI bị che kín 100% (vd đang xem YouTube toàn màn hình), chuyển tạm cửa sổ sang trong suốt 99.6% (Alpha=1/255) trong ~60ms
    ///   để mở cổng WPF HwndMouseInputProvider, gửi PostMessage DoubleClick, rồi hạ ngay xuống dưới Bot Manager trước khi trả lại Alpha=255.
    /// </summary>
    public static async Task<(bool Ok, string MethodUsed, string? Error)> RespectfulZOrderDoubleClickElementAsync(
        IntPtr mainHwnd,
        uint expectedPid,
        IntPtr botManagerTopHwnd,
        AutomationElement rowElement,
        AutomationElement clickTargetElement,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return (false, "PostMessage", "Cửa sổ không còn tồn tại.");

        // 1. Cuộn dòng vào tầm nhìn và chọn sẵn SelectedItem trên WPF DataGrid (chạy ngầm 100%)
        try
        {
            if (rowElement.TryGetCurrentPattern(ScrollItemPattern.Pattern, out object? scObj) && scObj is ScrollItemPattern sp)
            {
                await Task.Run(() => sp.ScrollIntoView(), ct);
                await Task.Delay(25, ct);
            }
        }
        catch { }

        try
        {
            if (rowElement.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj) && selObj is SelectionItemPattern sel)
            {
                await Task.Run(() => sel.Select(), ct);
                await Task.Delay(35, ct);
            }
        }
        catch { }

        // 2. Lấy tọa độ màn hình & tọa độ client của đúng ô Tên vật phẩm cần double-click
        Rect rect = Rect.Empty;
        try { rect = clickTargetElement.Current.BoundingRectangle; } catch { }
        if (rect.IsEmpty || rect.Width <= 4 || rect.Height <= 4)
        {
            try { rect = rowElement.Current.BoundingRectangle; } catch { }
        }

        if (rect.IsEmpty || rect.Width <= 4 || rect.Height <= 4)
            return (false, "PostMessage", "Không lấy được tọa độ dòng vật phẩm trên bảng Lò.");

        int cellScreenX = (int)(rect.Left + Math.Min(55.0, rect.Width * 0.35));
        int cellScreenY = (int)(rect.Top + rect.Height / 2.0);
        var cellClientPt = new User32.POINT { X = cellScreenX, Y = cellScreenY };
        if (!User32.ScreenToClient(mainHwnd, ref cellClientPt))
            return (false, "PostMessage", "Không thể quy đổi tọa độ ô vật phẩm sang client.");

        IntPtr lParam = User32.MakeLParam(cellClientPt.X, cellClientPt.Y);

        await CursorGateLock.WaitAsync(ct);
        try
        {
            await WaitForUserInputIdleAsync(requiredIdleMs: 350, maxWaitMs: 1500, ct);

            // 3. Kiểm tra Tầng 1: Tìm bất kỳ 1 pixel client nào của mainHwnd đang hở trên màn hình (WindowFromPoint == mainHwnd)
            bool foundUncoveredPixel = TryFindAnyUncoveredClientPoint(mainHwnd, cellScreenX, cellScreenY, out int gateScreenX, out int gateScreenY);
            bool hasOrigCursor = User32.GetCursorPos(out var origCursor);

            if (foundUncoveredPixel)
            {
                // TẦNG 1: KHÔNG thay đổi Z-Order, KHÔNG thay đổi style — Alla AI nằm yên 100% dưới đáy!
                try
                {
                    User32.SetCursorPos(gateScreenX, gateScreenY);
                    await Task.Delay(8, ct);

                    await PostWpfBackgroundDoubleClickMessagesAsync(mainHwnd, lParam, ct);
                    return (true, $"Silent PostMessage @ Client({cellClientPt.X},{cellClientPt.Y})", null);
                }
                finally
                {
                    RestoreCursorIfUntouched(hasOrigCursor, origCursor, gateScreenX, gateScreenY);
                }
            }

            // 4. TẦNG 2: Cửa sổ bị che kín 100%
            // -> Bật lớp trong suốt vô hình Alpha=1/255 (99.6% trong suốt, KHÔNG NHÁY, KHÔNG CƯỚP FOCUS) trong ~60ms để mở cổng WPF ReportInput!
            long origExStyle = User32.GetWindowLongPtr(mainHwnd, User32.GWL_EXSTYLE).ToInt64();
            bool originallyLayered = (origExStyle & User32.WS_EX_LAYERED) != 0;

            try
            {
                long hitTestStyle = (origExStyle | User32.WS_EX_LAYERED | User32.WS_EX_NOACTIVATE) & ~User32.WS_EX_TRANSPARENT;
                if (hitTestStyle != origExStyle)
                    User32.SetWindowLongPtr(mainHwnd, User32.GWL_EXSTYLE, (IntPtr)hitTestStyle);

                // Alpha = 1/255: hoàn toàn vô hình trước mắt người dùng nhưng WindowFromPoint vẫn nhận diện đúng mainHwnd!
                User32.SetLayeredWindowAttributes(mainHwnd, 0, 1, User32.LWA_ALPHA);

                // Đưa lớp vô hình lên với SWP_NOACTIVATE (ứng dụng khác đang dùng giữ nguyên 100% focus!)
                User32.SetWindowPos(
                    mainHwnd,
                    User32.HWND_TOPMOST,
                    0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);

                User32.SetCursorPos(cellScreenX, cellScreenY);
                await Task.Delay(8, ct);

                await PostWpfBackgroundDoubleClickMessagesAsync(mainHwnd, lParam, ct);
                return (true, $"Invisible PostMessage @ Client({cellClientPt.X},{cellClientPt.Y})", null);
            }
            finally
            {
                RestoreCursorIfUntouched(hasOrigCursor, origCursor, cellScreenX, cellScreenY);

                // QUAN TRỌNG: Gỡ TopMost và hạ xuống đáy TRƯỚC KHI khôi phục style/alpha để không bao giờ lộ đè lên ứng dụng khác!
                User32.SetWindowPos(
                    mainHwnd,
                    User32.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
                User32.SetWindowPos(
                    mainHwnd,
                    User32.HWND_BOTTOM,
                    0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);

                // Khôi phục lại giao diện gốc của Alla AI khi đã nằm an toàn bên dưới
                User32.SetLayeredWindowAttributes(mainHwnd, 0, 255, User32.LWA_ALPHA);
                if (!originallyLayered)
                {
                    User32.SetWindowLongPtr(mainHwnd, User32.GWL_EXSTYLE, (IntPtr)origExStyle);
                    User32.SetWindowPos(
                        mainHwnd,
                        IntPtr.Zero,
                        0, 0, 0, 0,
                        User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE | User32.SWP_NOZORDER | User32.SWP_FRAMECHANGED);
                }

                User32.RedrawWindow(
                    mainHwnd,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    User32.RDW_INVALIDATE | User32.RDW_ALLCHILDREN | User32.RDW_FRAME);
            }
        }
        finally
        {
            CursorGateLock.Release();
        }
    }

    /// <summary>
    /// Chờ tới khi người dùng rảnh tay (không cử động chuột/bàn phím) trong ít nhất requiredIdleMs,
    /// tối đa maxWaitMs. Trả về số mili-giây đã chờ.
    /// </summary>
    private static async Task<int> WaitForUserInputIdleAsync(int requiredIdleMs, int maxWaitMs, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < maxWaitMs)
        {
            if (User32.GetUserIdleMilliseconds() >= requiredIdleMs)
                return (int)sw.ElapsedMilliseconds;

            await Task.Delay(25, ct);
        }

        return maxWaitMs;
    }

    /// <summary>
    /// Khôi phục con trỏ về vị trí cũ chỉ khi người dùng chưa di chuyển nó khỏi cổng (gate);
    /// nếu người dùng đã dùng chuột trong lúc đó thì giữ nguyên vị trí người dùng muốn.
    /// </summary>
    private static void RestoreCursorIfUntouched(bool hasOrigCursor, User32.POINT origCursor, int gateX, int gateY)
    {
        if (!hasOrigCursor)
            return;

        if (User32.GetCursorPos(out var current)
            && Math.Abs(current.X - gateX) <= 1
            && Math.Abs(current.Y - gateY) <= 1)
        {
            User32.SetCursorPos(origCursor.X, origCursor.Y);
        }
    }

    #region Lịch tự động (Giả lập tương tác 5 sub-tab: Hẹn riêng từng Acc, Dị giới, PB đội, 40NPC, Tự động toàn team)

    private sealed record AutoScheduleSubTabContext(
        AutomationElement TabContainer,
        Rect ContainerBounds,
        double ContentMinY,
        List<(AutomationElement Element, string DisplayTitle, string NormalizedTitle)> SubTabs);

    /// <summary>
    /// Quét toàn bộ các sub-tab bên trong tab "Lịch tự động" của tiến trình mẫu (Hẹn riêng từng Acc,
    /// Hẹn giờ dị giới tổ đội, Hẹn giờ PB đội 20 50 80, 40NPC, Tự Động Toàn Team) để dựng lại giao diện giả lập tương tác.
    /// </summary>
    public static async Task<AutoScheduleFullSnapshot> ScanAutoScheduleSnapshotAsync(
        IntPtr masterHwnd,
        CancellationToken ct)
    {
        if (!User32.IsWindow(masterHwnd))
            return new AutoScheduleFullSnapshot(false, [], "Cửa sổ tiến trình mẫu không còn tồn tại.");

        if (User32.IsIconic(masterHwnd))
        {
            User32.RestoreWindowSilentlyBelow(masterHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        await EnsureOnAnyTeamMemberTabAsync(masterHwnd, ct);

        var (mainTabOk, _, mainTabErr) = await SelectTabItemOnlyAsync(masterHwnd, "Lịch tự động", ct);
        if (!mainTabOk)
            return new AutoScheduleFullSnapshot(false, [], mainTabErr ?? "Không mở được tab 'Lịch tự động'.");

        await Task.Delay(130, ct);

        var subCtx = await Task.Run(() => LocateAutoScheduleSubTabs(masterHwnd), ct);
        if (subCtx is null || subCtx.SubTabs.Count == 0)
            return new AutoScheduleFullSnapshot(false, [], "Không tìm thấy các tab con trong 'Lịch tự động'.");

        var scannedTabs = new List<AutoScheduleSubTabSnapshot>();
        for (int i = 0; i < subCtx.SubTabs.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sub = subCtx.SubTabs[i];

            var (selOk, _, selErr) = await SelectTabElementAsync(masterHwnd, sub.Element, sub.NormalizedTitle, ct);
            if (!selOk)
            {
                scannedTabs.Add(new AutoScheduleSubTabSnapshot(i, sub.DisplayTitle, [], [], selErr ?? "Không chuyển được sub-tab."));
                continue;
            }

            await Task.Delay(120, ct);

            var tabSnap = await Task.Run(() =>
            {
                var freshCtx = LocateAutoScheduleSubTabs(masterHwnd);
                Rect containerRect = freshCtx?.ContainerBounds ?? subCtx.ContainerBounds;
                double contentMinY = freshCtx?.ContentMinY ?? subCtx.ContentMinY;
                AutomationElement containerEl = freshCtx?.TabContainer ?? subCtx.TabContainer;

                return ReadSubTabControlsSnapshot(containerEl, containerRect, contentMinY, i, sub.DisplayTitle);
            }, ct);

            scannedTabs.Add(tabSnap);
        }

        try
        {
            await SelectTabElementAsync(masterHwnd, subCtx.SubTabs[0].Element, subCtx.SubTabs[0].NormalizedTitle, CancellationToken.None);
        }
        catch { }

        return new AutoScheduleFullSnapshot(scannedTabs.Count > 0, scannedTabs, null);
    }

    /// <summary>
    /// Áp dụng các thao tác người dùng đã thiết lập trong giả lập "Lịch tự động" lên một tiến trình Alla AI
    /// (mặc định chỉ áp dụng tab tài khoản hiện tại; nếu applySubAccounts=true thì lặp qua tất cả tài khoản phụ trong team).
    /// </summary>
    public static async Task<AutoScheduleSyncWindowResult> SyncAutoScheduleOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<AutoScheduleTabSyncSpec> tabSpecs,
        bool applySubAccounts,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return new AutoScheduleSyncWindowResult(false, 0, 0, 0, "Cửa sổ không còn tồn tại.");

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        SweepExistingConfirmOrOkDialogs(pid);

        int accountsSynced = 0;
        int totalApplied = 0;
        int totalMismatches = 0;
        string? lastErr = null;

        try
        {
            if (applySubAccounts)
            {
                var teamTabs = await Task.Run(() => FindTeamMemberTabs(mainHwnd), ct);
                if (teamTabs.Count > 0)
                {
                    for (int t = 0; t < teamTabs.Count; t++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var teamTab = teamTabs[t];
                        var (selAccOk, _, selAccErr) = await SelectTabElementAsync(mainHwnd, teamTab.Element, teamTab.NormalizedName, ct);
                        if (!selAccOk)
                        {
                            lastErr = $"[{teamTab.NormalizedName}] {selAccErr}";
                            continue;
                        }

                        await Task.Delay(130, ct);
                        var (okAcc, appliedAcc, mismatchAcc, errAcc) =
                            await ApplyAutoScheduleSpecsOnCurrentAccountAsync(mainHwnd, pid, tabSpecs, ct);

                        if (okAcc)
                        {
                            accountsSynced++;
                            totalApplied += appliedAcc;
                            totalMismatches += mismatchAcc;
                        }
                        else if (!string.IsNullOrEmpty(errAcc))
                        {
                            lastErr = $"[{teamTab.NormalizedName}] {errAcc}";
                        }

                        if (t < teamTabs.Count - 1)
                            await Task.Delay(80, ct);
                    }

                    try
                    {
                        await SelectTabElementAsync(mainHwnd, teamTabs[0].Element, teamTabs[0].NormalizedName, CancellationToken.None);
                    }
                    catch { }

                    await QuickSaveF2WindowAsync(mainHwnd, pid, ct);
                    return new AutoScheduleSyncWindowResult(
                        accountsSynced == teamTabs.Count && totalMismatches == 0,
                        accountsSynced, totalApplied, totalMismatches,
                        lastErr ?? (totalMismatches > 0 ? $"Không áp dụng được {totalMismatches} thao tác." : null));
                }
            }

            await EnsureOnAnyTeamMemberTabAsync(mainHwnd, ct);
            var (okSingle, appliedSingle, mismatchSingle, errSingle) =
                await ApplyAutoScheduleSpecsOnCurrentAccountAsync(mainHwnd, pid, tabSpecs, ct);

            if (okSingle)
            {
                accountsSynced = 1;
                totalApplied = appliedSingle;
                totalMismatches = mismatchSingle;
                await QuickSaveF2WindowAsync(mainHwnd, pid, ct);
            }
            else
            {
                lastErr = errSingle;
            }

            return new AutoScheduleSyncWindowResult(accountsSynced > 0 && totalMismatches == 0,
                accountsSynced, totalApplied, totalMismatches,
                lastErr ?? (totalMismatches > 0 ? $"Không áp dụng được {totalMismatches} thao tác." : null));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new AutoScheduleSyncWindowResult(false, accountsSynced, totalApplied, totalMismatches, ex.Message);
        }
    }

    private static async Task<(bool Ok, int AppliedCount, int MismatchCount, string? Error)>
        ApplyAutoScheduleSpecsOnCurrentAccountAsync(
            IntPtr mainHwnd,
            uint pid,
            IReadOnlyList<AutoScheduleTabSyncSpec> tabSpecs,
            CancellationToken ct)
    {
        var (mainTabOk, _, mainTabErr) = await SelectTabItemOnlyAsync(mainHwnd, "Lịch tự động", ct);
        if (!mainTabOk)
            return (false, 0, 0, mainTabErr ?? "Không mở được tab 'Lịch tự động'.");

        await Task.Delay(120, ct);
        var subCtx = await Task.Run(() => LocateAutoScheduleSubTabs(mainHwnd), ct);
        if (subCtx is null || subCtx.SubTabs.Count == 0)
            return (false, 0, 0, "Không tìm thấy các tab con trong 'Lịch tự động'.");

        int applied = 0;
        int mismatches = 0;

        foreach (var tabSpec in tabSpecs)
        {
            ct.ThrowIfCancellationRequested();
            if (tabSpec.Actions.Count == 0)
                continue;

            var matchedSubTab = FindMatchingAutoScheduleSubTab(subCtx.SubTabs, tabSpec.TabTitle);
            if (matchedSubTab is null)
            {
                mismatches++;
                DebugLogger.Warn($"[Lịch tự động] PID={pid}: Không tìm thấy sub-tab '{tabSpec.TabTitle}'.");
                continue;
            }

            var (selOk, _, _) = await SelectTabElementAsync(mainHwnd, matchedSubTab.Value.Element, matchedSubTab.Value.NormalizedTitle, ct);
            if (!selOk)
            {
                mismatches++;
                continue;
            }

            await Task.Delay(110, ct);

            var settingActions = tabSpec.Actions.Where(a => a.Kind != AutoScheduleControlKind.Button).ToList();
            var buttonActions = tabSpec.Actions.Where(a => a.Kind == AutoScheduleControlKind.Button && a.TriggerButton).ToList();

            if (settingActions.Count > 0)
            {
                var liveElements = await Task.Run(() =>
                {
                    var fresh = LocateAutoScheduleSubTabs(mainHwnd);
                    Rect rc = fresh?.ContainerBounds ?? subCtx.ContainerBounds;
                    double minY = fresh?.ContentMinY ?? subCtx.ContentMinY;
                    AutomationElement el = fresh?.TabContainer ?? subCtx.TabContainer;
                    return CollectLiveSubTabElements(el, rc, minY);
                }, ct);

                foreach (var act in settingActions)
                {
                    ct.ThrowIfCancellationRequested();
                    var matchedEl = MatchLiveScheduleElement(liveElements, act);
                    if (matchedEl is null)
                    {
                        mismatches++;
                        DebugLogger.Debug($"[Lịch tự động] PID={pid} [{tabSpec.TabTitle}]: Không khớp control {act.Kind} '{act.DisplayText}' (#{act.OrdinalWithinKind}).");
                        continue;
                    }

                    bool ok = await ApplySingleScheduleControlAsync(mainHwnd, matchedEl, act, ct);
                    if (ok)
                        applied++;
                    else
                        mismatches++;
                }
            }

            foreach (var btnAct in buttonActions)
            {
                ct.ThrowIfCancellationRequested();
                var liveElements = await Task.Run(() =>
                {
                    var fresh = LocateAutoScheduleSubTabs(mainHwnd);
                    Rect rc = fresh?.ContainerBounds ?? subCtx.ContainerBounds;
                    double minY = fresh?.ContentMinY ?? subCtx.ContentMinY;
                    AutomationElement el = fresh?.TabContainer ?? subCtx.TabContainer;
                    return CollectLiveSubTabElements(el, rc, minY);
                }, ct);

                var btnEl = MatchLiveScheduleElement(liveElements, btnAct);
                if (btnEl is null)
                {
                    mismatches++;
                    continue;
                }

                Rect btnRc = Rect.Empty;
                try { btnRc = btnEl.Current.BoundingRectangle; } catch { }
                var match = new UiaButtonMatch(
                    btnEl,
                    btnAct.DisplayText,
                    btnAct.NormalizedText,
                    btnAct.AutomationId,
                    IsEnabled: true,
                    IsOffscreen: false,
                    btnRc,
                    SupportsInvoke: true,
                    SupportsToggle: false);

                var (clkOk, _, _) = await ActivateButtonAsync(mainHwnd, match, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: false, ct);
                if (clkOk)
                {
                    applied++;
                }
                else
                {
                    mismatches++;
                }
            }
        }

        return (true, applied, mismatches, null);
    }

    private static async Task<bool> ApplySingleScheduleControlAsync(
        IntPtr mainHwnd,
        AutomationElement el,
        AutoScheduleActionSpec act,
        CancellationToken ct)
    {
        switch (act.Kind)
        {
            case AutoScheduleControlKind.CheckBox:
                if (!act.TargetChecked.HasValue)
                    return true;
                bool curChk = TryReadToggleState(el) == ToggleState.On;
                if (curChk == act.TargetChecked.Value)
                    return true;
                await ToggleCheckBoxBackgroundAsync(mainHwnd, el, act.TargetChecked.Value, ct);
                return TryReadToggleState(el) == (act.TargetChecked.Value ? ToggleState.On : ToggleState.Off);

            case AutoScheduleControlKind.RadioButton:
                if (act.TargetChecked != true)
                    return true;
                if (IsRadioSelected(el))
                    return true;
                return await Task.Run(() =>
                {
                    try
                    {
                        if (el.TryGetCurrentPattern(SelectionItemPattern.Pattern, out object? selObj) && selObj is SelectionItemPattern sp)
                        {
                            sp.Select();
                            Thread.Sleep(45);
                            return true;
                        }
                        if (el.TryGetCurrentPattern(TogglePattern.Pattern, out object? togObj) && togObj is TogglePattern tp)
                        {
                            tp.Toggle();
                            Thread.Sleep(45);
                            return true;
                        }
                    }
                    catch { }
                    return false;
                }, ct);

            case AutoScheduleControlKind.ComboBox:
                if (string.IsNullOrWhiteSpace(act.TargetText))
                    return true;
                return await Task.Run(() =>
                {
                    if (SelectComboBoxItemByText(el, act.TargetText))
                        return true;
                    return TrySetEditValue(el, act.TargetText);
                }, ct);

            case AutoScheduleControlKind.Edit:
                if (act.TargetText is null)
                    return true;
                return await Task.Run(() => TrySetEditValue(el, act.TargetText), ct);

            default:
                return false;
        }
    }

    private static (AutomationElement Element, string DisplayTitle, string NormalizedTitle)? FindMatchingAutoScheduleSubTab(
        List<(AutomationElement Element, string DisplayTitle, string NormalizedTitle)> subTabs,
        string requestedTitle)
    {
        string reqCompact = NormalizeScheduleTabKey(requestedTitle);
        foreach (var st in subTabs)
        {
            if (string.Equals(st.NormalizedTitle, requestedTitle, StringComparison.OrdinalIgnoreCase)
                || string.Equals(NormalizeScheduleTabKey(st.DisplayTitle), reqCompact, StringComparison.OrdinalIgnoreCase))
            {
                return st;
            }
        }

        foreach (var st in subTabs)
        {
            string stKey = NormalizeScheduleTabKey(st.DisplayTitle);
            if (reqCompact.Contains("PBDOI", StringComparison.Ordinal) && stKey.Contains("PBDOI", StringComparison.Ordinal))
                return st;
            if (reqCompact.Contains("40NPC", StringComparison.Ordinal) && stKey.Contains("40NPC", StringComparison.Ordinal))
                return st;
        }

        return null;
    }

    private static string NormalizeScheduleTabKey(string raw)
    {
        string norm = ProcessWindowScanner.NormalizeControlText(raw);
        var sb = new System.Text.StringBuilder(norm.Length);
        foreach (char ch in norm)
        {
            if (char.IsLetterOrDigit(ch))
                sb.Append(char.ToUpperInvariant(ch));
        }
        return sb.ToString();
    }

    private static AutoScheduleSubTabContext? LocateAutoScheduleSubTabs(IntPtr windowHwnd)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return null;

            Rect mainScheduleTabRect = Rect.Empty;
            var allTabs = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

            var candidateSubTabs = new List<(AutomationElement El, string Disp, string Norm, Rect Bounds)>();

            foreach (AutomationElement tab in allTabs)
            {
                try
                {
                    if (tab.Current.IsOffscreen || tab.Current.BoundingRectangle.IsEmpty)
                        continue;

                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(tab));
                    if (norm.Equals("Lịch tự động", StringComparison.OrdinalIgnoreCase))
                    {
                        mainScheduleTabRect = tab.Current.BoundingRectangle;
                        break;
                    }
                }
                catch { }
            }

            double minSubTabTop = mainScheduleTabRect.IsEmpty ? 0 : mainScheduleTabRect.Bottom - 6;
            AutomationElement? firstSubTab = null;

            foreach (AutomationElement tab in allTabs)
            {
                try
                {
                    Rect r = tab.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0 || tab.Current.IsOffscreen)
                        continue;

                    string disp = ExtractDisplayName(tab).Trim();
                    string norm = ProcessWindowScanner.NormalizeControlText(disp);
                    if (string.IsNullOrWhiteSpace(norm) || norm.Equals("Lịch tự động", StringComparison.OrdinalIgnoreCase))
                        continue;

                    bool isKnownSubTab =
                        norm.Contains("Hẹn riêng", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("dị giới", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("PB đội", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("40NPC", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("40 NPC", StringComparison.OrdinalIgnoreCase)
                        || norm.Contains("Tự Động Toàn Team", StringComparison.OrdinalIgnoreCase);

                    if ((r.Top >= minSubTabTop && !mainScheduleTabRect.IsEmpty) || isKnownSubTab)
                    {
                        firstSubTab ??= tab;
                        candidateSubTabs.Add((tab, disp, norm, r));
                    }
                }
                catch { }
            }

            if (firstSubTab is null)
                return null;

            AutomationElement? subTabContainer = TreeWalker.ControlViewWalker.GetParent(firstSubTab);
            while (subTabContainer is not null && subTabContainer.Current.ControlType != ControlType.Tab)
            {
                subTabContainer = TreeWalker.ControlViewWalker.GetParent(subTabContainer);
            }

            if (subTabContainer is null)
                return null;

            Rect containerRc = subTabContainer.Current.BoundingRectangle;
            var directSubTabs = new List<(AutomationElement Element, string DisplayTitle, string NormalizedTitle, double Left, double Bottom)>();

            var directTabItems = subTabContainer.FindAll(TreeScope.Children,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

            foreach (AutomationElement ti in directTabItems)
            {
                try
                {
                    Rect r = ti.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                        continue;

                    string disp = ExtractDisplayName(ti).Trim();
                    string norm = ProcessWindowScanner.NormalizeControlText(disp);
                    if (string.IsNullOrWhiteSpace(norm))
                        continue;

                    directSubTabs.Add((ti, disp, norm, r.Left, r.Bottom));
                }
                catch { }
            }

            if (directSubTabs.Count == 0 && candidateSubTabs.Count > 0)
            {
                foreach (var c in candidateSubTabs)
                    directSubTabs.Add((c.El, c.Disp, c.Norm, c.Bounds.Left, c.Bounds.Bottom));
            }

            if (directSubTabs.Count == 0)
                return null;

            double contentMinY = directSubTabs.Max(x => x.Bottom) - 2;
            var ordered = directSubTabs
                .OrderBy(x => x.Left)
                .Select(x => (x.Element, x.DisplayTitle, x.NormalizedTitle))
                .ToList();

            return new AutoScheduleSubTabContext(subTabContainer, containerRc, contentMinY, ordered);
        }
        catch (Exception ex)
        {
            DebugLogger.Debug($"LocateAutoScheduleSubTabs lỗi: {ex.Message}");
            return null;
        }
    }

    private sealed record LiveScheduleElementInfo(
        AutomationElement Element,
        AutoScheduleControlKind Kind,
        string DisplayText,
        string NormalizedText,
        string AutomationId,
        int OrdinalWithinKind,
        Rect Bounds);

    private static List<LiveScheduleElementInfo> CollectLiveSubTabElements(
        AutomationElement container,
        Rect containerRect,
        double contentMinY)
    {
        var rawByKind = new Dictionary<AutoScheduleControlKind, List<(AutomationElement El, string Disp, string Norm, string AutoId, Rect Bounds)>>
        {
            [AutoScheduleControlKind.CheckBox] = [],
            [AutoScheduleControlKind.RadioButton] = [],
            [AutoScheduleControlKind.ComboBox] = [],
            [AutoScheduleControlKind.Edit] = [],
            [AutoScheduleControlKind.Button] = []
        };

        var cond = new OrCondition(
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.CheckBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.RadioButton),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ComboBox),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

        foreach (AutomationElement el in container.FindAll(TreeScope.Descendants, cond))
        {
            try
            {
                if (el.Current.IsOffscreen)
                    continue;

                Rect r = el.Current.BoundingRectangle;
                if (r.IsEmpty || r.Width <= 4 || r.Height <= 4)
                    continue;

                if (r.Top < contentMinY || (!containerRect.IsEmpty && r.Bottom > containerRect.Bottom + 8))
                    continue;

                ControlType ct = el.Current.ControlType;
                AutoScheduleControlKind kind;
                if (ct == ControlType.CheckBox)
                    kind = AutoScheduleControlKind.CheckBox;
                else if (ct == ControlType.RadioButton)
                    kind = AutoScheduleControlKind.RadioButton;
                else if (ct == ControlType.ComboBox)
                    kind = AutoScheduleControlKind.ComboBox;
                else if (ct == ControlType.Edit)
                {
                    var parent = TreeWalker.ControlViewWalker.GetParent(el);
                    if (parent is not null && parent.Current.ControlType == ControlType.ComboBox)
                        continue;
                    kind = AutoScheduleControlKind.Edit;
                }
                else
                {
                    var parent = TreeWalker.ControlViewWalker.GetParent(el);
                    if (parent is not null &&
                        (parent.Current.ControlType == ControlType.ComboBox
                         || parent.Current.ControlType == ControlType.ScrollBar
                         || parent.Current.ControlType == ControlType.TabItem))
                        continue;
                    kind = AutoScheduleControlKind.Button;
                }

                string disp = ExtractDisplayName(el).Trim();
                string norm = ProcessWindowScanner.NormalizeControlText(disp);
                string autoId = el.Current.AutomationId ?? string.Empty;
                rawByKind[kind].Add((el, disp, norm, autoId, r));
            }
            catch { }
        }

        var result = new List<LiveScheduleElementInfo>();
        foreach (var (kind, list) in rawByKind)
        {
            var sorted = list
                .OrderBy(x => Math.Round(x.Bounds.Top / 8.0))
                .ThenBy(x => x.Bounds.Left)
                .ToList();

            for (int i = 0; i < sorted.Count; i++)
            {
                var item = sorted[i];
                result.Add(new LiveScheduleElementInfo(
                    item.El,
                    kind,
                    item.Disp,
                    item.Norm,
                    item.AutoId,
                    OrdinalWithinKind: i,
                    item.Bounds));
            }
        }

        return result;
    }

    private static AutomationElement? MatchLiveScheduleElement(
        List<LiveScheduleElementInfo> liveElements,
        AutoScheduleActionSpec spec)
    {
        var sameKind = liveElements.Where(x => x.Kind == spec.Kind).ToList();
        if (sameKind.Count == 0)
            return null;

        if (!string.IsNullOrWhiteSpace(spec.AutomationId))
        {
            var byId = sameKind.FirstOrDefault(x =>
                string.Equals(x.AutomationId, spec.AutomationId, StringComparison.OrdinalIgnoreCase));
            if (byId is not null)
                return byId.Element;
        }

        if (!string.IsNullOrWhiteSpace(spec.NormalizedText))
        {
            var byName = sameKind
                .Where(x => string.Equals(x.NormalizedText, spec.NormalizedText, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => Math.Abs(x.OrdinalWithinKind - spec.OrdinalWithinKind))
                .FirstOrDefault();
            if (byName is not null)
                return byName.Element;
        }

        return spec.OrdinalWithinKind >= 0 && spec.OrdinalWithinKind < sameKind.Count
            ? sameKind[spec.OrdinalWithinKind].Element
            : null;
    }

    private static AutoScheduleSubTabSnapshot ReadSubTabControlsSnapshot(
        AutomationElement container,
        Rect containerRect,
        double contentMinY,
        int tabIndex,
        string tabTitle)
    {
        var liveControls = CollectLiveSubTabElements(container, containerRect, contentMinY);
        var rawTexts = new List<(string Text, Rect Bounds)>();

        try
        {
            var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
            foreach (AutomationElement txtEl in container.FindAll(TreeScope.Descendants, textCond))
            {
                try
                {
                    if (txtEl.Current.IsOffscreen)
                        continue;

                    Rect r = txtEl.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                        continue;

                    if (r.Top < contentMinY || (!containerRect.IsEmpty && r.Bottom > containerRect.Bottom + 8))
                        continue;

                    bool insideInteractiveControl = false;
                    var p = TreeWalker.ControlViewWalker.GetParent(txtEl);
                    for (int depth = 0; depth < 3 && p is not null; depth++)
                    {
                        var pct = p.Current.ControlType;
                        if (pct == ControlType.CheckBox
                            || pct == ControlType.RadioButton
                            || pct == ControlType.Button
                            || pct == ControlType.ComboBox
                            || pct == ControlType.TabItem
                            || pct == ControlType.ListItem)
                        {
                            insideInteractiveControl = true;
                            break;
                        }
                        if (p == container)
                            break;
                        p = TreeWalker.ControlViewWalker.GetParent(p);
                    }

                    if (insideInteractiveControl)
                        continue;

                    string text = ExtractDisplayName(txtEl).Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                        rawTexts.Add((text, r));
                }
                catch { }
            }
        }
        catch { }

        double originX = double.MaxValue;
        double originY = double.MaxValue;
        foreach (var lc in liveControls)
        {
            originX = Math.Min(originX, lc.Bounds.Left);
            originY = Math.Min(originY, lc.Bounds.Top);
        }
        foreach (var lt in rawTexts)
        {
            originX = Math.Min(originX, lt.Bounds.Left);
            originY = Math.Min(originY, lt.Bounds.Top);
        }
        if (originX == double.MaxValue) originX = containerRect.Left + 8;
        if (originY == double.MaxValue) originY = contentMinY + 6;

        var snapshots = new List<AutoScheduleControlSnapshot>();
        foreach (var lc in liveControls)
        {
            double midY = lc.Bounds.Top + lc.Bounds.Height / 2.0;
            string prefix = rawTexts
                .Where(t => Math.Abs((t.Bounds.Top + t.Bounds.Height / 2.0) - midY) <= 14
                         && t.Bounds.Right <= lc.Bounds.Left + 10)
                .OrderByDescending(t => t.Bounds.Right)
                .Select(t => t.Text)
                .FirstOrDefault() ?? string.Empty;

            bool isChecked = false;
            string textVal = string.Empty;
            var comboItems = new List<string>();

            switch (lc.Kind)
            {
                case AutoScheduleControlKind.CheckBox:
                    isChecked = TryReadToggleState(lc.Element) == ToggleState.On;
                    break;
                case AutoScheduleControlKind.RadioButton:
                    isChecked = IsRadioSelected(lc.Element);
                    break;
                case AutoScheduleControlKind.Edit:
                    textVal = TryReadEditValue(lc.Element) ?? string.Empty;
                    break;
                case AutoScheduleControlKind.ComboBox:
                    comboItems = ReadComboBoxItems(lc.Element, out textVal);
                    break;
            }

            snapshots.Add(new AutoScheduleControlSnapshot(
                Id: $"tab{tabIndex}_{lc.Kind}_{lc.OrdinalWithinKind}",
                Kind: lc.Kind,
                DisplayText: lc.DisplayText,
                NormalizedText: lc.NormalizedText,
                PrefixLabel: prefix,
                AutomationId: lc.AutomationId,
                OrdinalWithinKind: lc.OrdinalWithinKind,
                RelX: Math.Max(0, lc.Bounds.Left - originX),
                RelY: Math.Max(0, lc.Bounds.Top - originY),
                Width: Math.Max(20, lc.Bounds.Width),
                Height: Math.Max(18, lc.Bounds.Height),
                IsChecked: isChecked,
                TextValue: textVal,
                ComboItems: comboItems));
        }

        var notes = rawTexts
            .Select(t =>
            {
                bool isBlue = t.Text.EndsWith(':') || t.Text.StartsWith("Dang ", StringComparison.OrdinalIgnoreCase);
                return new AutoScheduleTextLine(
                    t.Text,
                    Math.Max(0, t.Bounds.Left - originX),
                    Math.Max(0, t.Bounds.Top - originY),
                    isBlue);
            })
            .ToList();

        return new AutoScheduleSubTabSnapshot(tabIndex, tabTitle, snapshots, notes, null);
    }

    #endregion

    #region Premium (Giả lập tương tác quét & đồng bộ hàng loạt trên tab Premium / Đặc biệt)

    private sealed record PremiumContainerContext(
        AutomationElement Container,
        Rect ContainerBounds,
        double ContentMinY,
        bool HasSubTabs,
        List<(AutomationElement Element, string DisplayTitle, string NormalizedTitle)> SubTabs);

    private static async Task<(bool Ok, string? Error)> OpenPremiumTabOnWindowAsync(
        IntPtr hwnd,
        CancellationToken ct)
    {
        var (ok, _, err) = await SelectTabOrClickAsync(hwnd, "Premium", ct);
        if (ok)
            return (true, null);

        var (okOld, _, errOld) = await SelectTabOrClickAsync(hwnd, "Đặc biệt", ct);
        if (okOld)
            return (true, null);

        return (false, err ?? errOld ?? "Không tìm thấy tab 'Premium' (hoặc 'Đặc biệt').");
    }

    private static PremiumContainerContext? LocatePremiumContainer(IntPtr windowHwnd)
    {
        try
        {
            AutomationElement? root = AutomationElement.FromHandle(windowHwnd);
            if (root is null)
                return null;

            Rect mainPremiumRect = Rect.Empty;
            AutomationElement? mainPremiumTab = null;

            var allTabs = root.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

            foreach (AutomationElement tab in allTabs)
            {
                try
                {
                    if (tab.Current.IsOffscreen || tab.Current.BoundingRectangle.IsEmpty)
                        continue;

                    string norm = ProcessWindowScanner.NormalizeControlText(ExtractDisplayName(tab));
                    if (norm.Equals("Premium", StringComparison.OrdinalIgnoreCase) ||
                        norm.Equals("Đặc biệt", StringComparison.OrdinalIgnoreCase))
                    {
                        mainPremiumTab = tab;
                        mainPremiumRect = tab.Current.BoundingRectangle;
                        break;
                    }
                }
                catch { }
            }

            double minSubTabTop = mainPremiumRect.IsEmpty ? 0 : mainPremiumRect.Bottom - 4;
            var candidateSubTabs = new List<(AutomationElement El, string Disp, string Norm, Rect Bounds)>();
            AutomationElement? firstSubTab = null;

            foreach (AutomationElement tab in allTabs)
            {
                try
                {
                    Rect r = tab.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width <= 0 || r.Height <= 0 || tab.Current.IsOffscreen)
                        continue;

                    string disp = ExtractDisplayName(tab).Trim();
                    string norm = ProcessWindowScanner.NormalizeControlText(disp);
                    if (string.IsNullOrWhiteSpace(norm) ||
                        norm.Equals("Premium", StringComparison.OrdinalIgnoreCase) ||
                        norm.Equals("Đặc biệt", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (!mainPremiumRect.IsEmpty && r.Top >= minSubTabTop)
                    {
                        firstSubTab ??= tab;
                        candidateSubTabs.Add((tab, disp, norm, r));
                    }
                }
                catch { }
            }

            if (firstSubTab is not null)
            {
                AutomationElement? subTabContainer = TreeWalker.ControlViewWalker.GetParent(firstSubTab);
                while (subTabContainer is not null && subTabContainer.Current.ControlType != ControlType.Tab)
                    subTabContainer = TreeWalker.ControlViewWalker.GetParent(subTabContainer);

                if (subTabContainer is not null)
                {
                    Rect containerRc = subTabContainer.Current.BoundingRectangle;
                    var directSubTabs = new List<(AutomationElement Element, string DisplayTitle, string NormalizedTitle, double Left, double Bottom)>();

                    var directTabItems = subTabContainer.FindAll(
                        TreeScope.Children,
                        new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));

                    foreach (AutomationElement ti in directTabItems)
                    {
                        try
                        {
                            Rect r = ti.Current.BoundingRectangle;
                            if (r.IsEmpty || r.Width <= 0 || r.Height <= 0)
                                continue;

                            string disp = ExtractDisplayName(ti).Trim();
                            string norm = ProcessWindowScanner.NormalizeControlText(disp);
                            if (string.IsNullOrWhiteSpace(norm))
                                continue;

                            directSubTabs.Add((ti, disp, norm, r.Left, r.Bottom));
                        }
                        catch { }
                    }

                    if (directSubTabs.Count == 0 && candidateSubTabs.Count > 0)
                    {
                        foreach (var c in candidateSubTabs)
                            directSubTabs.Add((c.El, c.Disp, c.Norm, c.Bounds.Left, c.Bounds.Bottom));
                    }

                    if (directSubTabs.Count > 0)
                    {
                        directSubTabs.Sort((a, b) => a.Left.CompareTo(b.Left));
                        double contentMinY = directSubTabs.Max(x => x.Bottom) + 2;
                        var ordered = directSubTabs.Select(x => (x.Element, x.DisplayTitle, x.NormalizedTitle)).ToList();
                        return new PremiumContainerContext(subTabContainer, containerRc, contentMinY, true, ordered);
                    }
                }
            }

            // Không có sub-tab con -> lấy trực tiếp vùng nội dung của tab Premium bên dưới hàng tab trên cùng
            AutomationElement? outerTabContainer = mainPremiumTab is not null
                ? TreeWalker.ControlViewWalker.GetParent(mainPremiumTab)
                : null;
            while (outerTabContainer is not null && outerTabContainer.Current.ControlType != ControlType.Tab)
                outerTabContainer = TreeWalker.ControlViewWalker.GetParent(outerTabContainer);

            AutomationElement contentRoot = outerTabContainer ?? root;
            Rect contentRc = contentRoot.Current.BoundingRectangle;
            double directMinY = !mainPremiumRect.IsEmpty
                ? mainPremiumRect.Bottom + 4
                : contentRc.Top + 36;

            return new PremiumContainerContext(contentRoot, contentRc, directMinY, false, []);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"LocatePremiumContainer lỗi: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Quét toàn bộ giao diện bên trong tab "Premium" (bao gồm tất cả sub-tab nếu có, hoặc nội dung trực tiếp)
    /// của tiến trình mẫu để tái tạo giao diện giả lập tương tác hàng loạt.
    /// </summary>
    public static async Task<AutoScheduleFullSnapshot> ScanPremiumSnapshotAsync(
        IntPtr masterHwnd,
        CancellationToken ct)
    {
        if (!User32.IsWindow(masterHwnd))
            return new AutoScheduleFullSnapshot(false, [], "Cửa sổ tiến trình mẫu không còn tồn tại.");

        if (User32.IsIconic(masterHwnd))
        {
            User32.RestoreWindowSilentlyBelow(masterHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        var (openOk, openErr) = await OpenPremiumTabOnWindowAsync(masterHwnd, ct);
        if (!openOk)
            return new AutoScheduleFullSnapshot(false, [], openErr ?? "Không mở được tab 'Premium'.");

        await Task.Delay(160, ct);

        var ctx = await Task.Run(() => LocatePremiumContainer(masterHwnd), ct);
        if (ctx is null)
            return new AutoScheduleFullSnapshot(false, [], "Không đọc được vùng nội dung trong tab 'Premium'.");

        var scannedTabs = new List<AutoScheduleSubTabSnapshot>();

        if (!ctx.HasSubTabs || ctx.SubTabs.Count == 0)
        {
            var directSnap = await Task.Run(() =>
                ReadSubTabControlsSnapshot(ctx.Container, ctx.ContainerBounds, ctx.ContentMinY, 0, "Premium"), ct);
            scannedTabs.Add(directSnap);
            return new AutoScheduleFullSnapshot(true, scannedTabs, null);
        }

        for (int i = 0; i < ctx.SubTabs.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var sub = ctx.SubTabs[i];

            var (selOk, _, selErr) = await SelectTabElementAsync(masterHwnd, sub.Element, sub.NormalizedTitle, ct);
            if (!selOk)
            {
                scannedTabs.Add(new AutoScheduleSubTabSnapshot(i, sub.DisplayTitle, [], [], selErr ?? "Không chuyển được sub-tab."));
                continue;
            }

            await Task.Delay(120, ct);

            var tabSnap = await Task.Run(() =>
            {
                var fresh = LocatePremiumContainer(masterHwnd);
                Rect rc = fresh?.ContainerBounds ?? ctx.ContainerBounds;
                double minY = fresh?.ContentMinY ?? ctx.ContentMinY;
                AutomationElement el = fresh?.Container ?? ctx.Container;
                return ReadSubTabControlsSnapshot(el, rc, minY, i, sub.DisplayTitle);
            }, ct);

            scannedTabs.Add(tabSnap);
        }

        try
        {
            await SelectTabElementAsync(masterHwnd, ctx.SubTabs[0].Element, ctx.SubTabs[0].NormalizedTitle, CancellationToken.None);
        }
        catch { }

        return new AutoScheduleFullSnapshot(scannedTabs.Count > 0, scannedTabs, null);
    }

    /// <summary>
    /// Đồng bộ các thao tác (bấm nút, tick checkbox, combo, ô nhập) trong giả lập "Premium" lên 1 tiến trình Alla AI.
    /// </summary>
    public static async Task<AutoScheduleSyncWindowResult> SyncPremiumOnWindowAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<AutoScheduleTabSyncSpec> tabSpecs,
        CancellationToken ct)
    {
        try
        {
            return await SyncPremiumOnWindowCoreAsync(mainHwnd, pid, tabSpecs, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return new AutoScheduleSyncWindowResult(false, 0, 0, 1, ex.Message);
        }
    }

    private static async Task<AutoScheduleSyncWindowResult> SyncPremiumOnWindowCoreAsync(
        IntPtr mainHwnd,
        uint pid,
        IReadOnlyList<AutoScheduleTabSyncSpec> tabSpecs,
        CancellationToken ct)
    {
        if (!User32.IsWindow(mainHwnd))
            return new AutoScheduleSyncWindowResult(false, 0, 0, 0, "Cửa sổ không còn tồn tại.");

        if (User32.IsIconic(mainHwnd))
        {
            User32.RestoreWindowSilentlyBelow(mainHwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(110, ct);
        }

        SweepExistingConfirmOrOkDialogs(pid);

        var (openOk, openErr) = await OpenPremiumTabOnWindowAsync(mainHwnd, ct);
        if (!openOk)
            return new AutoScheduleSyncWindowResult(false, 0, 0, 0, openErr ?? "Không mở được tab 'Premium'.");

        await Task.Delay(140, ct);

        var ctx = await Task.Run(() => LocatePremiumContainer(mainHwnd), ct);
        if (ctx is null)
            return new AutoScheduleSyncWindowResult(false, 0, 0, 0, "Không tìm thấy vùng điều khiển 'Premium'.");

        int applied = 0;
        int mismatches = 0;
        bool touchedSettings = false;

        foreach (var tabSpec in tabSpecs)
        {
            ct.ThrowIfCancellationRequested();

            if (ctx.HasSubTabs && ctx.SubTabs.Count > 0)
            {
                string wantNorm = ProcessWindowScanner.NormalizeControlText(tabSpec.TabTitle);
                (AutomationElement Element, string DisplayTitle, string NormalizedTitle)? matchedSub = null;

                foreach (var sub in ctx.SubTabs)
                {
                    if (sub.NormalizedTitle.Equals(wantNorm, StringComparison.OrdinalIgnoreCase) ||
                        sub.DisplayTitle.Equals(tabSpec.TabTitle, StringComparison.OrdinalIgnoreCase))
                    {
                        matchedSub = sub;
                        break;
                    }
                }

                if (matchedSub is null)
                {
                    foreach (var sub in ctx.SubTabs)
                    {
                        if (sub.NormalizedTitle.Contains(wantNorm, StringComparison.OrdinalIgnoreCase) ||
                            wantNorm.Contains(sub.NormalizedTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedSub = sub;
                            break;
                        }
                    }
                }

                if (matchedSub is null)
                {
                    mismatches++;
                    DebugLogger.Warn($"[Premium] PID={pid}: Không tìm thấy sub-tab '{tabSpec.TabTitle}'.");
                    continue;
                }

                var (selOk, _, _) = await SelectTabElementAsync(mainHwnd, matchedSub.Value.Element, matchedSub.Value.NormalizedTitle, ct);
                if (!selOk)
                {
                    mismatches++;
                    continue;
                }

                await Task.Delay(110, ct);
            }

            var settingActions = tabSpec.Actions.Where(a => a.Kind != AutoScheduleControlKind.Button).ToList();
            var buttonActions = tabSpec.Actions.Where(a => a.Kind == AutoScheduleControlKind.Button && a.TriggerButton).ToList();

            if (settingActions.Count > 0)
            {
                touchedSettings = true;
                var liveElements = await Task.Run(() =>
                {
                    var fresh = LocatePremiumContainer(mainHwnd);
                    Rect rc = fresh?.ContainerBounds ?? ctx.ContainerBounds;
                    double minY = fresh?.ContentMinY ?? ctx.ContentMinY;
                    AutomationElement el = fresh?.Container ?? ctx.Container;
                    return CollectLiveSubTabElements(el, rc, minY);
                }, ct);

                foreach (var act in settingActions)
                {
                    ct.ThrowIfCancellationRequested();
                    var matchedEl = MatchLiveScheduleElement(liveElements, act);
                    if (matchedEl is null)
                    {
                        mismatches++;
                        DebugLogger.Debug($"[Premium] PID={pid} [{tabSpec.TabTitle}]: Không khớp control {act.Kind} '{act.DisplayText}' (#{act.OrdinalWithinKind}).");
                        continue;
                    }

                    bool ok = await ApplySingleScheduleControlAsync(mainHwnd, matchedEl, act, ct);
                    if (ok)
                        applied++;
                    else
                        mismatches++;
                }
            }

            foreach (var btnAct in buttonActions)
            {
                ct.ThrowIfCancellationRequested();
                var liveElements = await Task.Run(() =>
                {
                    var fresh = LocatePremiumContainer(mainHwnd);
                    Rect rc = fresh?.ContainerBounds ?? ctx.ContainerBounds;
                    double minY = fresh?.ContentMinY ?? ctx.ContentMinY;
                    AutomationElement el = fresh?.Container ?? ctx.Container;
                    return CollectLiveSubTabElements(el, rc, minY);
                }, ct);

                var btnEl = MatchLiveScheduleElement(liveElements, btnAct);
                if (btnEl is null)
                {
                    var fallbackBtn = await Task.Run(() => FindBestButton(mainHwnd, btnAct.DisplayText, out _), ct);
                    if (fallbackBtn is null)
                    {
                        mismatches++;
                        continue;
                    }

                    var (fbOk, _, _) = await ActivateButtonAsync(mainHwnd, fallbackBtn, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: false, ct);
                    if (fbOk)
                    {
                        applied++;
                    }
                    else
                    {
                        mismatches++;
                    }
                    continue;
                }

                Rect btnRc = Rect.Empty;
                try { btnRc = btnEl.Current.BoundingRectangle; } catch { }
                var match = new UiaButtonMatch(
                    btnEl,
                    btnAct.DisplayText,
                    btnAct.NormalizedText,
                    btnAct.AutomationId,
                    IsEnabled: true,
                    IsOffscreen: false,
                    btnRc,
                    SupportsInvoke: true,
                    SupportsToggle: false);

                var (clkOk, _, _) = await ActivateButtonAsync(mainHwnd, match, ControlClickMethod.UiAutomationInvoke, fireAndForgetForModalDialog: false, ct);
                if (clkOk)
                {
                    applied++;
                }
                else
                {
                    mismatches++;
                }
            }
        }

        if (touchedSettings)
            await QuickSaveF2WindowAsync(mainHwnd, pid, ct);

        return new AutoScheduleSyncWindowResult(mismatches == 0, 1, applied, mismatches,
            mismatches > 0 ? $"Không áp dụng được {mismatches} thao tác." : null);
    }

    #endregion

    private static async Task PostWpfBackgroundDoubleClickMessagesAsync(
        IntPtr mainHwnd,
        IntPtr clientLParam,
        CancellationToken ct)
    {
        User32.PostMessage(mainHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, clientLParam);
        await Task.Delay(6, ct);

        User32.PostMessage(mainHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, clientLParam);
        await Task.Delay(8, ct);
        User32.PostMessage(mainHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, clientLParam);
        await Task.Delay(10, ct);

        User32.PostMessage(mainHwnd, User32.WM_LBUTTONDBLCLK, (IntPtr)User32.MK_LBUTTON, clientLParam);
        await Task.Delay(8, ct);
        User32.PostMessage(mainHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, clientLParam);
        await Task.Delay(12, ct);
    }

    private static bool TryFindAnyUncoveredClientPoint(
        IntPtr mainHwnd,
        int preferredScreenX,
        int preferredScreenY,
        out int foundX,
        out int foundY)
    {
        foundX = preferredScreenX;
        foundY = preferredScreenY;

        if (User32.WindowFromPoint(new User32.POINT { X = preferredScreenX, Y = preferredScreenY }) == mainHwnd)
            return true;

        if (!User32.GetClientRect(mainHwnd, out var cliRc) || cliRc.Width < 30 || cliRc.Height < 30)
            return false;

        var origin = new User32.POINT { X = 0, Y = 0 };
        if (!User32.ClientToScreen(mainHwnd, ref origin))
            return false;

        int left = origin.X + 10;
        int top = origin.Y + 10;
        int right = origin.X + cliRc.Width - 10;
        int bottom = origin.Y + cliRc.Height - 10;
        if (right <= left || bottom <= top)
            return false;

        const int cols = 6;
        const int rows = 5;
        for (int r = 0; r < rows; r++)
        {
            int py = top + (bottom - top) * r / (rows - 1);
            for (int c = 0; c < cols; c++)
            {
                int px = left + (right - left) * c / (cols - 1);
                if (User32.WindowFromPoint(new User32.POINT { X = px, Y = py }) == mainHwnd)
                {
                    foundX = px;
                    foundY = py;
                    return true;
                }
            }
        }

        return false;
    }

    #endregion
}
