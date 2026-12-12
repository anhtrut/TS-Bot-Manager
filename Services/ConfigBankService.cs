using System.Runtime.InteropServices;
using BotManager.Models;
using BotManager.Native;

namespace BotManager.Services;

public sealed record ConfigLoadProgress(int CurrentIndex, int TotalCount, string FileName, WindowInfo Target);

/// <summary>
/// Quản lý thư mục "Config Bank" (.ini) và tự động hóa việc bấm nút "Tải" (qua UI Automation WPF / Win32)
/// -> điền đường dẫn file .ini vào hộp thoại #32770 -> xác nhận đổi tiêu đề cửa sổ thành công tuần tự từng tiến trình.
/// </summary>
public sealed class ConfigBankService
{
    public List<string> ScanIniFiles(string? folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return [];

        try
        {
            var files = Directory.EnumerateFiles(folderPath, "*.ini", SearchOption.TopDirectoryOnly)
                .Where(f => string.Equals(Path.GetExtension(f), ".ini", StringComparison.OrdinalIgnoreCase))
                .ToList();

            files.Sort((a, b) =>
                User32.StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));

            return files;
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Không thể quét thư mục Config Bank '{folderPath}': {ex.Message}");
            return [];
        }
    }

    /// <summary>
    /// Nạp tuần tự từng file .ini từ Config Bank vào từng tiến trình đã chọn.
    /// Chỉ coi là THÀNH CÔNG khi tiêu đề cửa sổ tiến trình gốc thực sự đổi thành tên file .ini tương ứng (vd: "Alla Ai - Tonbook Team 116").
    /// </summary>
    public async Task<OperationResult> LoadConfigsSequentiallyAsync(
        IReadOnlyList<WindowInfo> targets,
        IReadOnlyList<string> iniFiles,
        int delayBetweenProcessesMs,
        IProgress<ConfigLoadProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        int loadCount = Math.Min(targets.Count, iniFiles.Count);
        if (loadCount == 0)
            return new OperationResult(0, 0);

        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        DebugLogger.Info($"=== Bắt đầu nạp Config Bank tuần tự: {loadCount} file .ini cho {targets.Count} tiến trình (Delay={delayBetweenProcessesMs}ms) ===");

        for (int i = 0; i < loadCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var target = targets[i];
            string fullIniPath = Path.GetFullPath(iniFiles[i]);
            string fileName = Path.GetFileName(fullIniPath);
            string expectedConfigName = Path.GetFileNameWithoutExtension(fullIniPath);

            progress?.Report(new ConfigLoadProgress(i + 1, loadCount, fileName, target));
            DebugLogger.Info($"[{i + 1}/{loadCount}] PID={target.ProcessId} ({target.HwndHex}, hiện tại='{target.Title}') <- '{fileName}' (kỳ vọng tiêu đề chứa '{expectedConfigName}')");

            var (dialogOk, dialogErr) = await LoadSingleConfigIntoWindowAsync(target, fullIniPath, cancellationToken);
            if (!dialogOk)
            {
                failed++;
                lastError = dialogErr;
                DebugLogger.Error($"[{i + 1}/{loadCount}] PID={target.ProcessId}: THẤT BẠI -> {dialogErr}");
            }
            else
            {
                // Xác minh nghiêm ngặt: tiêu đề cửa sổ tiến trình gốc PHẢI đổi khớp tên file .ini
                var (titleMatched, finalTitle) = await VerifyTargetTitleMatchesConfigAsync(target, expectedConfigName, cancellationToken);
                if (!string.IsNullOrWhiteSpace(finalTitle))
                    target.Title = finalTitle;

                if (titleMatched)
                {
                    succeeded++;
                    DebugLogger.Info($"[{i + 1}/{loadCount}] PID={target.ProcessId}: THÀNH CÔNG -> Tiêu đề đã đổi thành '{finalTitle}' (khớp '{expectedConfigName}').");
                }
                else
                {
                    failed++;
                    lastError = $"Tiêu đề cửa sổ chưa đổi sang '{expectedConfigName}' (hiện tại: '{finalTitle}').";
                    DebugLogger.Error($"[{i + 1}/{loadCount}] PID={target.ProcessId}: THẤT BẠI -> {lastError}");
                }
            }

            if (delayBetweenProcessesMs > 0 && i < loadCount - 1)
                await Task.Delay(delayBetweenProcessesMs, cancellationToken);
        }

        DebugLogger.Info($"=== Kết thúc nạp Config Bank: {succeeded}/{loadCount} thành công, {failed} lỗi ===");
        return new OperationResult(succeeded, failed, lastError);
    }

    private static async Task<(bool Ok, string? Error)> LoadSingleConfigIntoWindowAsync(
        WindowInfo target,
        string fullIniPath,
        CancellationToken ct)
    {
        if (!File.Exists(fullIniPath))
            return (false, $"File không tồn tại: {fullIniPath}");

        if (!User32.IsWindow(target.Hwnd))
            return (false, "Cửa sổ tiến trình không còn tồn tại.");

        if (User32.IsIconic(target.Hwnd))
        {
            DebugLogger.Debug($"PID={target.ProcessId}: Cửa sổ đang thu nhỏ, tự động khôi phục ngầm dưới Bot Manager trước khi bấm 'Tải'...");
            User32.RestoreWindowSilentlyBelow(target.Hwnd, WindowController.BotManagerAnchorHwnd);
            await Task.Delay(120, ct);
        }
        else if (!WindowController.IsUserManuallyViewing(target.Hwnd))
        {
            User32.PlaceWindowBelow(target.Hwnd, WindowController.BotManagerAnchorHwnd);
        }

        // 1. Kiểm tra xem tiến trình đã có hộp thoại OpenFile (#32770) mở sẵn chưa
        var existingDialogs = FindProcessDialogs(target.ProcessId);
        IntPtr dlgHwnd = IntPtr.Zero;

        foreach (IntPtr existing in existingDialogs)
        {
            if (TryFindFileDialogControls(existing, out _, out _, out _))
            {
                dlgHwnd = existing;
                DebugLogger.Debug($"PID={target.ProcessId}: Tái sử dụng hộp thoại chọn file (#32770) đang mở sẵn (0x{dlgHwnd.ToInt64():X8}).");
                break;
            }
        }

        // 2. Bấm nút "Tải" trên cửa sổ gốc (ưu tiên UI Automation WPF -> dự phòng click tọa độ UIA -> dự phòng Win32 Child HWND)
        if (dlgHwnd == IntPtr.Zero)
        {
            var (openedDlg, triggerErr) = await TriggerLoadButtonAndWaitForDialogAsync(target, existingDialogs, ct);
            if (openedDlg == IntPtr.Zero)
                return (false, triggerErr ?? "Không mở được hộp thoại chọn file (#32770).");

            dlgHwnd = openedDlg;
        }

        string dlgTitle = User32.ReadWindowText(dlgHwnd);
        DebugLogger.Debug($"PID={target.ProcessId}: Đã bắt được hộp thoại #32770 (0x{dlgHwnd.ToInt64():X8}, Title='{dlgTitle}').");

        // 3. Chờ ngắn để Shell Common Item Dialog khởi tạo xong view thư mục
        await Task.Delay(220, ct);

        // 4A. Ưu tiên điền đường dẫn tuyệt đối + bấm Open bằng UI Automation (ValuePattern + InvokePattern)
        var uiaDialogRes = await Task.Run(() => UiAutomationHelper.TryFillAndOpenDialogViaUia(dlgHwnd, fullIniPath), ct);
        DebugLogger.Debug($"PID={target.ProcessId}: Thử nạp dialog qua UIA -> {uiaDialogRes.Detail}");

        if (uiaDialogRes.Filled && uiaDialogRes.ClickedOpen)
        {
            if (await WaitForDialogCloseAsync(dlgHwnd, timeoutMs: 1200, ct))
            {
                DebugLogger.Debug($"PID={target.ProcessId}: Hộp thoại #32770 đã đóng thành công qua UIA.");
                return (true, null);
            }
        }

        // 4B. Dự phòng Win32 (WM_SETTEXT vào Edit 1148/1152 + BM_CLICK/WM_COMMAND IDOK + Enter)
        IntPtr editHwnd = IntPtr.Zero;
        int editCtrlId = 0;
        IntPtr openBtnHwnd = IntPtr.Zero;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 1500)
        {
            ct.ThrowIfCancellationRequested();
            if (!User32.IsWindow(dlgHwnd) || !User32.IsWindowVisible(dlgHwnd))
                return (true, null);

            if (TryFindFileDialogControls(dlgHwnd, out editHwnd, out editCtrlId, out openBtnHwnd))
                break;

            await Task.Delay(75, ct);
        }

        if (editHwnd == IntPtr.Zero)
            return (false, "Không tìm thấy ô nhập 'File name' (Edit 1148/1152) trong hộp thoại chọn file.");

        DebugLogger.Debug($"PID={target.ProcessId}: Fallback Win32 Edit=0x{editHwnd.ToInt64():X8} (CtrlID={editCtrlId}), OpenBtn=0x{openBtnHwnd.ToInt64():X8}.");

        SetDialogFilePath(dlgHwnd, editHwnd, editCtrlId, fullIniPath);
        await Task.Delay(100, ct);

        string currentText = User32.ReadControlTextCrossProcess(editHwnd);
        if (!string.Equals(currentText, fullIniPath, StringComparison.OrdinalIgnoreCase))
        {
            DebugLogger.Debug($"PID={target.ProcessId}: Ô Edit hiện tại='{currentText}', ghi lại đường dẫn Config Bank...");
            await Task.Delay(100, ct);
            SetDialogFilePath(dlgHwnd, editHwnd, editCtrlId, fullIniPath);
            await Task.Delay(70, ct);
        }

        if (openBtnHwnd != IntPtr.Zero)
            User32.PostMessage(openBtnHwnd, User32.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
        else
            User32.PostMessage(dlgHwnd, User32.WM_COMMAND, (IntPtr)User32.IDOK, openBtnHwnd);

        if (await WaitForDialogCloseAsync(dlgHwnd, timeoutMs: 800, ct))
            return (true, null);

        DebugLogger.Debug($"PID={target.ProcessId}: Hộp thoại vẫn mở, gửi tiếp WM_COMMAND (IDOK=1)...");
        if (!string.Equals(User32.ReadControlTextCrossProcess(editHwnd), fullIniPath, StringComparison.OrdinalIgnoreCase))
            SetDialogFilePath(dlgHwnd, editHwnd, editCtrlId, fullIniPath);

        User32.PostMessage(dlgHwnd, User32.WM_COMMAND, (IntPtr)User32.IDOK, openBtnHwnd);
        if (await WaitForDialogCloseAsync(dlgHwnd, timeoutMs: 800, ct))
            return (true, null);

        DebugLogger.Debug($"PID={target.ProcessId}: Gửi tiếp phím Enter (VK_RETURN) vào ô Edit...");
        if (!string.Equals(User32.ReadControlTextCrossProcess(editHwnd), fullIniPath, StringComparison.OrdinalIgnoreCase))
            SetDialogFilePath(dlgHwnd, editHwnd, editCtrlId, fullIniPath);

        IntPtr vkReturn = (IntPtr)(int)Keys.Enter;
        User32.PostMessage(editHwnd, User32.WM_KEYDOWN, vkReturn, User32.MakeKeyLParam(Keys.Enter, isKeyUp: false));
        await Task.Delay(30, ct);
        User32.PostMessage(editHwnd, User32.WM_KEYUP, vkReturn, User32.MakeKeyLParam(Keys.Enter, isKeyUp: true));

        if (await WaitForDialogCloseAsync(dlgHwnd, timeoutMs: 2500, ct))
            return (true, null);

        return (false, "Hộp thoại chọn file (#32770) không tự đóng sau khi gửi đường dẫn và lệnh Mở.");
    }

    private static async Task<(IntPtr DialogHwnd, string? Error)> TriggerLoadButtonAndWaitForDialogAsync(
        WindowInfo target,
        HashSet<IntPtr> existingDialogs,
        CancellationToken ct)
    {
        // Bước 1: Tìm nút "Tải" bằng UI Automation (chuẩn WPF AllaBotCS.exe)
        var (uiaBtn, discoveredUia) = await Task.Run(() =>
        {
            var match = UiAutomationHelper.FindBestButton(target.Hwnd, "Tải", out var names);
            return (match, names);
        }, ct);

        // Nếu không thấy nút "Tải" (do tiến trình gốc đang bật chế độ thu gọn), kiểm tra nút "Menu & Party"
        if (uiaBtn is null)
        {
            var menuPartyBtn = await Task.Run(() =>
                UiAutomationHelper.FindBestButton(target.Hwnd, "Menu & Party", out _), ct);

            if (menuPartyBtn is not null)
            {
                DebugLogger.Info($"PID={target.ProcessId}: Không thấy nút 'Tải' (chế độ thu gọn) -> Thấy nút '{menuPartyBtn.DisplayName}', tiến hành bấm để mở rộng...");
                var (menuOk, menuMethod, _) = await UiAutomationHelper.ActivateButtonAsync(
                    target.Hwnd,
                    menuPartyBtn,
                    ControlClickMethod.UiAutomationInvoke,
                    fireAndForgetForModalDialog: false,
                    ct);

                if (!menuOk)
                {
                    await UiAutomationHelper.ActivateButtonAsync(
                        target.Hwnd,
                        menuPartyBtn,
                        ControlClickMethod.MouseMessages,
                        fireAndForgetForModalDialog: false,
                        ct);
                }
                else
                {
                    DebugLogger.Debug($"PID={target.ProcessId}: Đã bấm 'Menu & Party' ({menuMethod}), chờ hiện nút 'Tải'...");
                }

                await Task.Delay(380, ct);
                (uiaBtn, discoveredUia) = await Task.Run(() =>
                {
                    var match = UiAutomationHelper.FindBestButton(target.Hwnd, "Tải", out var names);
                    return (match, names);
                }, ct);
            }
        }

        if (uiaBtn is not null)
        {
            DebugLogger.Debug($"PID={target.ProcessId}: Tìm thấy nút UIA '{uiaBtn.DisplayName}' (Enabled={uiaBtn.IsEnabled}, Invoke={uiaBtn.SupportsInvoke}, AutoId='{uiaBtn.AutomationId}').");

            var (okInvoke, methodUsed, invokeErr) = await UiAutomationHelper.ActivateButtonAsync(
                target.Hwnd,
                uiaBtn,
                ControlClickMethod.UiAutomationInvoke,
                fireAndForgetForModalDialog: true,
                ct);

            if (okInvoke)
            {
                DebugLogger.Debug($"PID={target.ProcessId}: Đã kích hoạt nút 'Tải' qua {methodUsed}, đang chờ hộp thoại #32770...");
                IntPtr dlg = await WaitForNewFileDialogAsync(target.ProcessId, existingDialogs, timeoutMs: 2200, ct);
                if (dlg != IntPtr.Zero)
                    return (dlg, null);

                // Fallback: thử click tọa độ client của nút UIA đó
                DebugLogger.Debug($"PID={target.ProcessId}: Chưa thấy #32770 sau UIA Invoke, thử gửi click tọa độ client tới nút 'Tải'...");
                await UiAutomationHelper.ActivateButtonAsync(
                    target.Hwnd,
                    uiaBtn,
                    ControlClickMethod.MouseMessages,
                    fireAndForgetForModalDialog: true,
                    ct);

                dlg = await WaitForNewFileDialogAsync(target.ProcessId, existingDialogs, timeoutMs: 2600, ct);
                if (dlg != IntPtr.Zero)
                    return (dlg, null);

                return (IntPtr.Zero, "Đã bấm nút 'Tải' qua UIA nhưng không thấy hộp thoại chọn file (#32770) xuất hiện.");
            }

            return (IntPtr.Zero, invokeErr ?? "Không thể kích hoạt nút 'Tải' qua UIA.");
        }

        // Bước 2: Dự phòng Win32 EnumChildWindows (cho ứng dụng WinForms/Win32)
        var controls = ProcessWindowScanner.ScanChildControls(target.Hwnd, includeHidden: true);
        var taiBtn = FindWin32LoadButton(controls);

        if (taiBtn is null)
        {
            string uiaSample = string.Join(", ", discoveredUia.Take(15).Select(n => $"'{n}'"));
            DebugLogger.Warn($"PID={target.ProcessId}: Không tìm thấy nút 'Tải'. Nút UIA tìm thấy ({discoveredUia.Count}): [{uiaSample}]. Win32 children: {controls.Count}.");
            return (IntPtr.Zero, "Không tìm thấy nút 'Tải' trên giao diện tiến trình gốc (cả UIA lẫn Win32).");
        }

        DebugLogger.Debug($"PID={target.ProcessId}: Dự phòng bấm nút Win32 '{taiBtn.NormalizedText}' ({taiBtn.HwndHex})...");
        if (!await PostClickAsync(taiBtn.Hwnd, ct))
        {
            int winErr = Marshal.GetLastPInvokeError();
            string reason = winErr == 5
                ? "Access Denied (UIPI) - Hãy chạy Bot Manager bằng quyền Administrator."
                : $"PostMessage thất bại (Win32 Error {winErr}).";
            return (IntPtr.Zero, reason);
        }

        IntPtr winDlg = await WaitForNewFileDialogAsync(target.ProcessId, existingDialogs, timeoutMs: 1600, ct);
        if (winDlg == IntPtr.Zero)
        {
            User32.PostMessage(taiBtn.Hwnd, User32.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
            winDlg = await WaitForNewFileDialogAsync(target.ProcessId, existingDialogs, timeoutMs: 2800, ct);
        }

        return winDlg != IntPtr.Zero
            ? (winDlg, null)
            : (IntPtr.Zero, "Đã bấm 'Tải' (Win32) nhưng không thấy hộp thoại chọn file (#32770) xuất hiện.");
    }

    private static async Task<(bool Matched, string FinalTitle)> VerifyTargetTitleMatchesConfigAsync(
        WindowInfo target,
        string expectedConfigName,
        CancellationToken ct)
    {
        string lastTitle = User32.ReadWindowText(target.Hwnd);
        var sw = System.Diagnostics.Stopwatch.StartNew();

        while (sw.ElapsedMilliseconds < 4500)
        {
            ct.ThrowIfCancellationRequested();

            if (!User32.IsWindow(target.Hwnd))
                return (false, "(Cửa sổ đã đóng)");

            // Tự động bấm OK nếu tiến trình gốc hiện thông báo xác nhận phụ (#32770)
            var popups = FindProcessDialogs(target.ProcessId);
            foreach (IntPtr popup in popups)
            {
                if (!TryFindFileDialogControls(popup, out _, out _, out _))
                {
                    IntPtr okBtn = User32.GetDlgItem(popup, User32.IDOK);
                    if (okBtn != IntPtr.Zero)
                    {
                        DebugLogger.Debug($"PID={target.ProcessId}: Tự bấm OK trên hộp thoại phụ (0x{popup.ToInt64():X8}, '{User32.ReadWindowText(popup)}').");
                        User32.PostMessage(okBtn, User32.BM_CLICK, IntPtr.Zero, IntPtr.Zero);
                    }
                }
            }

            lastTitle = User32.ReadWindowText(target.Hwnd);
            if (DoesTitleMatchConfig(lastTitle, expectedConfigName))
            {
                await Task.Delay(150, ct);
                return (true, lastTitle);
            }

            await Task.Delay(120, ct);
        }

        return (DoesTitleMatchConfig(lastTitle, expectedConfigName), lastTitle);
    }

    private static bool DoesTitleMatchConfig(string windowTitle, string expectedConfigName)
    {
        if (string.IsNullOrWhiteSpace(windowTitle) || string.IsNullOrWhiteSpace(expectedConfigName))
            return false;

        string trimmedTitle = windowTitle.Trim();
        string trimmedExpected = expectedConfigName.Trim();

        // Ví dụ: "Alla Ai - Tonbook Team 116" khớp "Tonbook Team 116"
        if (trimmedTitle.Equals($"Alla Ai - {trimmedExpected}", StringComparison.OrdinalIgnoreCase))
            return true;

        // Tránh nhận nhầm tiêu đề mặc định "Alla Ai - config" trừ khi file .ini thực sự tên là "config.ini"
        if (trimmedTitle.Equals("Alla Ai - config", StringComparison.OrdinalIgnoreCase)
            && !trimmedExpected.Equals("config", StringComparison.OrdinalIgnoreCase))
            return false;

        return trimmedTitle.Contains(trimmedExpected, StringComparison.OrdinalIgnoreCase);
    }

    private static ChildControlInfo? FindWin32LoadButton(List<ChildControlInfo> controls)
    {
        return controls.FirstOrDefault(c =>
                   c.IsVisible && c.Kind == ControlKind.Button &&
                   string.Equals(c.NormalizedText, "Tải", StringComparison.OrdinalIgnoreCase))
            ?? controls.FirstOrDefault(c =>
                   c.IsVisible &&
                   string.Equals(c.NormalizedText, "Tải", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<bool> PostClickAsync(IntPtr buttonHwnd, CancellationToken ct)
    {
        int cx = 8;
        int cy = 8;
        if (User32.GetClientRect(buttonHwnd, out var rc) && rc.Width > 0 && rc.Height > 0)
        {
            cx = rc.Width / 2;
            cy = rc.Height / 2;
        }

        IntPtr lParam = User32.MakeLParam(cx, cy);
        User32.PostMessage(buttonHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam);
        bool downOk = User32.PostMessage(buttonHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam);
        await Task.Delay(35, ct);
        bool upOk = User32.PostMessage(buttonHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam);
        return downOk && upOk;
    }

    private static HashSet<IntPtr> FindProcessDialogs(uint processId)
    {
        var dialogs = new HashSet<IntPtr>();
        User32.EnumWindows((hwnd, _) =>
        {
            if (!User32.IsWindowVisible(hwnd))
                return true;

            User32.GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid != processId)
                return true;

            if (string.Equals(User32.ReadClassName(hwnd), "#32770", StringComparison.Ordinal))
                dialogs.Add(hwnd);

            return true;
        }, IntPtr.Zero);

        return dialogs;
    }

    private static async Task<IntPtr> WaitForNewFileDialogAsync(
        uint processId,
        HashSet<IntPtr> previousDialogs,
        int timeoutMs,
        CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            var current = FindProcessDialogs(processId);
            foreach (IntPtr hwnd in current)
            {
                if (!previousDialogs.Contains(hwnd))
                    return hwnd;
            }
            await Task.Delay(75, ct);
        }
        return IntPtr.Zero;
    }

    private static bool TryFindFileDialogControls(
        IntPtr dlgHwnd,
        out IntPtr editHwnd,
        out int editCtrlId,
        out IntPtr openBtnHwnd)
    {
        editHwnd = IntPtr.Zero;
        editCtrlId = 0;
        openBtnHwnd = User32.GetDlgItem(dlgHwnd, User32.IDOK);

        User32.GetWindowRect(dlgHwnd, out var dlgRect);
        int dlgMidY = dlgRect.Top + dlgRect.Height / 2;

        IntPtr combo1148Edit = IntPtr.Zero;
        IntPtr direct1152Edit = IntPtr.Zero;
        IntPtr bottomFallbackEdit = IntPtr.Zero;
        int bottomFallbackY = int.MinValue;
        IntPtr fallbackOpenBtn = openBtnHwnd;

        User32.EnumChildWindows(dlgHwnd, (child, _) =>
        {
            string cls = User32.ReadClassName(child);
            int ctrlId = User32.GetDlgCtrlID(child);

            if (fallbackOpenBtn == IntPtr.Zero
                && cls.Contains("Button", StringComparison.OrdinalIgnoreCase))
            {
                if (ctrlId == User32.IDOK)
                {
                    fallbackOpenBtn = child;
                }
                else
                {
                    string btnText = User32.ReadWindowText(child).Replace("&", "").Trim();
                    if (string.Equals(btnText, "Open", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(btnText, "Mở", StringComparison.OrdinalIgnoreCase))
                    {
                        fallbackOpenBtn = child;
                    }
                }
            }

            if (cls.Equals("Edit", StringComparison.OrdinalIgnoreCase))
            {
                IntPtr parent = User32.GetParent(child);
                IntPtr grandParent = parent != IntPtr.Zero ? User32.GetParent(parent) : IntPtr.Zero;

                int parentId = parent != IntPtr.Zero ? User32.GetDlgCtrlID(parent) : 0;
                int grandId = grandParent != IntPtr.Zero ? User32.GetDlgCtrlID(grandParent) : 0;

                if (ctrlId == User32.DLG_FILENAME_COMBO_ID
                    || parentId == User32.DLG_FILENAME_COMBO_ID
                    || grandId == User32.DLG_FILENAME_COMBO_ID)
                {
                    combo1148Edit = child;
                }
                else if (ctrlId == User32.DLG_FILENAME_EDIT_ID)
                {
                    direct1152Edit = child;
                }
                else if (User32.IsWindowVisible(child) && User32.GetWindowRect(child, out var rc))
                {
                    if (rc.Top >= dlgMidY && rc.Top > bottomFallbackY)
                    {
                        bottomFallbackY = rc.Top;
                        bottomFallbackEdit = child;
                    }
                }
            }

            return true;
        }, IntPtr.Zero);

        openBtnHwnd = fallbackOpenBtn;

        if (combo1148Edit != IntPtr.Zero)
        {
            editHwnd = combo1148Edit;
            editCtrlId = User32.GetDlgCtrlID(combo1148Edit);
            return true;
        }

        if (direct1152Edit != IntPtr.Zero)
        {
            editHwnd = direct1152Edit;
            editCtrlId = User32.DLG_FILENAME_EDIT_ID;
            return true;
        }

        if (bottomFallbackEdit != IntPtr.Zero)
        {
            editHwnd = bottomFallbackEdit;
            editCtrlId = User32.GetDlgCtrlID(bottomFallbackEdit);
            return true;
        }

        return false;
    }

    private static void SetDialogFilePath(IntPtr dlgHwnd, IntPtr editHwnd, int editCtrlId, string fullIniPath)
    {
        User32.SendMessageText(editHwnd, User32.WM_SETTEXT, IntPtr.Zero, fullIniPath);

        IntPtr parent = User32.GetParent(editHwnd);
        if (parent != IntPtr.Zero)
        {
            User32.PostMessage(parent, User32.WM_COMMAND, User32.MakeWParam(editCtrlId, User32.EN_CHANGE), editHwnd);
            User32.PostMessage(dlgHwnd, User32.WM_COMMAND, User32.MakeWParam(User32.DLG_FILENAME_COMBO_ID, User32.CBN_EDITCHANGE), parent);
        }
        else
        {
            User32.PostMessage(dlgHwnd, User32.WM_COMMAND, User32.MakeWParam(editCtrlId, User32.EN_CHANGE), editHwnd);
        }
    }

    private static async Task<bool> WaitForDialogCloseAsync(IntPtr dlgHwnd, int timeoutMs, CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            ct.ThrowIfCancellationRequested();
            if (!User32.IsWindow(dlgHwnd) || !User32.IsWindowVisible(dlgHwnd))
                return true;
            await Task.Delay(60, ct);
        }
        return !User32.IsWindow(dlgHwnd) || !User32.IsWindowVisible(dlgHwnd);
    }
}
