using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using BotManager.Models;
using BotManager.Native;

namespace BotManager.Services;

public enum ArrangeMode
{
    AddSizeAndCascade,
    KeepSizeAndCascade,
    RestoreDefault,
    GridTile
}

public enum WindowAction
{
    Restore,
    Minimize,
    Maximize,
    Hide,
    Show,
    BringToFront,
    Close
}

public enum BackgroundMouseButton
{
    Left,
    Right,
    Middle
}

public enum ControlClickMethod
{
    UiAutomationInvoke,
    MouseMessages,
    BmClick
}

public sealed record OperationResult(int Succeeded, int Failed, string? LastError = null);

/// <summary>
/// Điều khiển vị trí, kích thước, trạng thái và gửi phím/click chuột ngầm thông qua user32.dll.
/// </summary>
public sealed class WindowController
{
    /// <summary>
    /// Handle cửa sổ chính Bot Manager — dùng làm mốc Z-Order để các tiến trình bị điều khiển
    /// luôn nằm phía dưới Bot Manager (và Bot Manager nằm dưới các ứng dụng khác như YouTube/trình duyệt).
    /// </summary>
    public static IntPtr BotManagerAnchorHwnd { get; set; }

    /// <summary>
    /// Danh sách các cửa sổ Alla AI mà người dùng vừa tự tay click chọn để xem trực tiếp.
    /// Khi một cửa sổ nằm trong tập này, Z-Order sẽ tạm cho phép hành xử như mặc định Windows
    /// (không cưỡng ép đẩy xuống dưới Bot Manager) cho tới khi người dùng quay lại Bot Manager.
    /// </summary>
    private static readonly ConcurrentDictionary<IntPtr, byte> UserManuallyViewingHwnds = new();

    public static bool IsUserManuallyViewing(IntPtr hwnd) =>
        hwnd != IntPtr.Zero && UserManuallyViewingHwnds.ContainsKey(hwnd);

    public static bool HasAnyUserManuallyViewing() => !UserManuallyViewingHwnds.IsEmpty;

    public static void MarkUserManuallyViewing(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
            UserManuallyViewingHwnds[hwnd] = 1;
    }

    public static void UnmarkUserManuallyViewing(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero)
            UserManuallyViewingHwnds.TryRemove(hwnd, out _);
    }

    public static void ClearUserManuallyViewing() => UserManuallyViewingHwnds.Clear();
    public OperationResult ArrangeWindows(
        IReadOnlyList<WindowInfo> targets,
        ArrangeMode mode,
        int addWidth,
        int addHeight,
        int stepX,
        int stepY,
        int defaultWidth,
        int defaultHeight,
        Rectangle? workingArea = null)
    {
        if (targets.Count == 0)
            return new OperationResult(0, 0);

        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        int startX = mode == ArrangeMode.RestoreDefault ? 0 : 15;
        int startY = mode == ArrangeMode.RestoreDefault ? 0 : 15;

        Rectangle area = workingArea ?? Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);
        int cols = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(targets.Count)));
        int rows = Math.Max(1, (int)Math.Ceiling((double)targets.Count / cols));
        int cellW = Math.Max(300, area.Width / cols);
        int cellH = Math.Max(200, area.Height / rows);

        IntPtr anchorBelow = (BotManagerAnchorHwnd != IntPtr.Zero && User32.IsWindow(BotManagerAnchorHwnd))
            ? BotManagerAnchorHwnd
            : User32.HWND_TOP;

        for (int i = 0; i < targets.Count; i++)
        {
            IntPtr hwnd = targets[i].Hwnd;
            if (!User32.IsWindow(hwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                continue;
            }

            if (User32.IsIconic(hwnd))
                User32.ShowWindow(hwnd, User32.SW_SHOWNOACTIVATE);
            if (!User32.GetWindowRect(hwnd, out var rect))
            {
                failed++;
                lastError = GetLastWin32Message();
                continue;
            }

            int curW = rect.Width;
            int curH = rect.Height;
            int newW, newH, posX, posY;

            switch (mode)
            {
                case ArrangeMode.RestoreDefault:
                    newW = defaultWidth;
                    newH = defaultHeight;
                    posX = startX + i * stepX;
                    posY = startY + i * stepY;
                    break;

                case ArrangeMode.AddSizeAndCascade:
                    newW = Math.Max(300, curW + addWidth);
                    newH = Math.Max(200, curH + addHeight);
                    posX = startX + i * stepX;
                    posY = startY + i * stepY;
                    break;

                case ArrangeMode.KeepSizeAndCascade:
                    newW = curW;
                    newH = curH;
                    posX = startX + i * stepX;
                    posY = startY + i * stepY;
                    break;

                case ArrangeMode.GridTile:
                    int col = i % cols;
                    int row = i / cols;
                    posX = area.Left + col * cellW;
                    posY = area.Top + row * cellH;
                    newW = cellW;
                    newH = cellH;
                    break;

                default:
                    continue;
            }

            if (User32.HasTopMostStyle(hwnd))
            {
                User32.SetWindowPos(
                    hwnd,
                    User32.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    User32.SWP_NOMOVE | User32.SWP_NOSIZE | User32.SWP_NOACTIVATE);
            }

            bool ok = User32.SetWindowPos(
                hwnd,
                anchorBelow,
                posX,
                posY,
                newW,
                newH,
                User32.SWP_SHOWWINDOW | User32.SWP_NOACTIVATE);

            if (ok)
            {
                succeeded++;
                targets[i].X = posX;
                targets[i].Y = posY;
                targets[i].Width = newW;
                targets[i].Height = newH;
                anchorBelow = hwnd; // Xếp các tiến trình nối tiếp nhau ngay phía dưới Bot Manager
            }
            else
            {
                failed++;
                lastError = GetLastWin32Message();
            }
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    public OperationResult ExecuteWindowAction(IReadOnlyList<WindowInfo> targets, WindowAction action)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        foreach (var win in targets)
        {
            IntPtr hwnd = win.Hwnd;
            if (!User32.IsWindow(hwnd))
            {
                failed++;
                lastError = "Cửa sổ đã đóng.";
                continue;
            }

            bool ok = action switch
            {
                WindowAction.Restore => User32.ShowWindow(hwnd, User32.SW_RESTORE),
                WindowAction.Minimize => User32.ShowWindow(hwnd, User32.SW_MINIMIZE),
                WindowAction.Maximize => User32.ShowWindow(hwnd, User32.SW_SHOWMAXIMIZED),
                WindowAction.Hide => User32.ShowWindow(hwnd, User32.SW_HIDE),
                WindowAction.Show => User32.ShowWindow(hwnd, User32.SW_SHOW),
                WindowAction.BringToFront => BringToFront(hwnd),
                WindowAction.Close => User32.PostMessage(hwnd, User32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero),
                _ => false
            };

            if (ok)
                succeeded++;
            else
            {
                failed++;
                lastError = GetLastWin32Message();
            }
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    public async Task<OperationResult> SendBackgroundClickAsync(
        IReadOnlyList<WindowInfo> targets,
        int x,
        int y,
        BackgroundMouseButton button,
        bool doubleClick,
        bool useSendMessage,
        bool resolveChildControl,
        int delayBetweenWindowsMs,
        CancellationToken cancellationToken = default)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        (uint downMsg, uint upMsg, uint dblMsg, int wParamFlag) = button switch
        {
            BackgroundMouseButton.Right => (User32.WM_RBUTTONDOWN, User32.WM_RBUTTONUP, User32.WM_RBUTTONDBLCLK, User32.MK_RBUTTON),
            BackgroundMouseButton.Middle => (User32.WM_MBUTTONDOWN, User32.WM_MBUTTONUP, User32.WM_MBUTTONDBLCLK, User32.MK_MBUTTON),
            _ => (User32.WM_LBUTTONDOWN, User32.WM_LBUTTONUP, User32.WM_LBUTTONDBLCLK, User32.MK_LBUTTON)
        };

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IntPtr targetHwnd = targets[i].Hwnd;
            if (!User32.IsWindow(targetHwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                continue;
            }

            int targetX = x;
            int targetY = y;

            if (resolveChildControl)
            {
                (targetHwnd, targetX, targetY) = ResolveDeepestChildAtClientPoint(targetHwnd, x, y);
            }

            IntPtr lParam = User32.MakeLParam(targetX, targetY);

            bool ok = DispatchMessage(targetHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam, useSendMessage);
            ok &= DispatchMessage(targetHwnd, downMsg, (IntPtr)wParamFlag, lParam, useSendMessage);
            await Task.Delay(35, cancellationToken);
            ok &= DispatchMessage(targetHwnd, upMsg, IntPtr.Zero, lParam, useSendMessage);

            if (doubleClick)
            {
                await Task.Delay(40, cancellationToken);
                ok &= DispatchMessage(targetHwnd, dblMsg, (IntPtr)wParamFlag, lParam, useSendMessage);
                await Task.Delay(35, cancellationToken);
                ok &= DispatchMessage(targetHwnd, upMsg, IntPtr.Zero, lParam, useSendMessage);
            }

            if (ok)
                succeeded++;
            else
            {
                failed++;
                lastError = GetLastWin32Message();
            }

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
                await Task.Delay(delayBetweenWindowsMs, cancellationToken);
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    public async Task<OperationResult> SendBackgroundKeyAsync(
        IReadOnlyList<WindowInfo> targets,
        Keys key,
        bool useSendMessage,
        int delayBetweenWindowsMs,
        CancellationToken cancellationToken = default)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        IntPtr vk = (IntPtr)(int)(key & Keys.KeyCode);
        IntPtr downLParam = User32.MakeKeyLParam(key, isKeyUp: false);
        IntPtr upLParam = User32.MakeKeyLParam(key, isKeyUp: true);

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IntPtr hwnd = targets[i].Hwnd;
            if (!User32.IsWindow(hwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                continue;
            }

            bool ok = DispatchMessage(hwnd, User32.WM_KEYDOWN, vk, downLParam, useSendMessage);
            await Task.Delay(25, cancellationToken);
            ok &= DispatchMessage(hwnd, User32.WM_KEYUP, vk, upLParam, useSendMessage);

            if (ok)
                succeeded++;
            else
            {
                failed++;
                lastError = GetLastWin32Message();
            }

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
                await Task.Delay(delayBetweenWindowsMs, cancellationToken);
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    public async Task<OperationResult> SendBackgroundTextAsync(
        IReadOnlyList<WindowInfo> targets,
        string text,
        bool useSendMessage,
        int delayBetweenWindowsMs,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(text))
            return new OperationResult(0, 0);

        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IntPtr hwnd = targets[i].Hwnd;
            if (!User32.IsWindow(hwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                continue;
            }

            bool ok = true;
            foreach (char ch in text)
            {
                if (!DispatchMessage(hwnd, User32.WM_CHAR, (IntPtr)ch, (IntPtr)1, useSendMessage))
                {
                    ok = false;
                    lastError = GetLastWin32Message();
                    break;
                }
                await Task.Delay(8, cancellationToken);
            }

            if (ok)
                succeeded++;
            else
                failed++;

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
                await Task.Delay(delayBetweenWindowsMs, cancellationToken);
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    /// <summary>
    /// Tìm nút theo tên trên từng cửa sổ đã chọn (ưu tiên UI Automation cho WPF AllaBotCS.exe, dự phòng Win32 Child HWND)
    /// và gửi thao tác bấm tuần tự kèm ghi Debug chi tiết từng tiến trình.
    /// </summary>
    public async Task<OperationResult> SendControlClickAsync(
        IReadOnlyList<WindowInfo> targets,
        string buttonText,
        int? hintRelX,
        int? hintRelY,
        ControlClickMethod clickMethod,
        bool useSendMessage,
        int delayBetweenWindowsMs,
        IProgress<(int Current, int Total, WindowInfo Target)>? progress = null,
        CancellationToken cancellationToken = default,
        Action<int, int, int, WindowInfo>? onDelayCountdown = null)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;
        string targetNorm = ProcessWindowScanner.NormalizeControlText(buttonText);

        DebugLogger.Info($"=== Bắt đầu gửi lệnh bấm nút '{buttonText}' tới {targets.Count} tiến trình (Delay={delayBetweenWindowsMs}ms) ===");

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var target = targets[i];
            IntPtr parentHwnd = target.Hwnd;
            progress?.Report((i + 1, targets.Count, target));

            if (!User32.IsWindow(parentHwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ({target.HwndHex}): THẤT BẠI - {lastError}");
                continue;
            }

            if (User32.IsIconic(parentHwnd))
            {
                DebugLogger.Debug($"[{i + 1}/{targets.Count}] PID={target.ProcessId}: Cửa sổ đang thu nhỏ (minimized), đang khôi phục ngầm dưới Bot Manager...");
                User32.RestoreWindowSilentlyBelow(parentHwnd, BotManagerAnchorHwnd);
                await Task.Delay(110, cancellationToken);
            }

            // Dọn sẵn mọi hộp thoại Yes/OK cũ nếu còn sót lại trên tiến trình trước khi bấm nút mới
            UiAutomationHelper.SweepExistingConfirmOrOkDialogs(target.ProcessId);

            var (uiaBtn, discoveredUia) = await Task.Run(() =>
            {
                var match = UiAutomationHelper.FindBestButton(parentHwnd, buttonText, out var names);
                return (match, names);
            }, cancellationToken);

            if (uiaBtn is not null)
            {
                DebugLogger.Debug($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): Tìm thấy nút UIA '{uiaBtn.DisplayName}' (Enabled={uiaBtn.IsEnabled}, Invoke={uiaBtn.SupportsInvoke}, AutoId='{uiaBtn.AutomationId}').");

                var (okUia, methodUsed, uiaErr) = await UiAutomationHelper.ActivateButtonAsync(
                    parentHwnd,
                    uiaBtn,
                    ControlClickMethod.UiAutomationInvoke,
                    fireAndForgetForModalDialog: false,
                    cancellationToken);

                if (okUia)
                {
                    succeeded++;
                    DebugLogger.Info($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THÀNH CÔNG -> Đã bấm '{uiaBtn.DisplayName}' ({methodUsed}).");
                }
                else
                {
                    failed++;
                    lastError = uiaErr ?? "Kích hoạt nút UIA thất bại.";
                    DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THẤT BẠI -> {lastError}");
                }
            }
            else
            {
                failed++;
                if (discoveredUia.Count > 0)
                {
                    string sample = string.Join(", ", discoveredUia.Take(15).Select(n => $"'{n}'"));
                    lastError = $"Không tìm thấy nút '{buttonText}' trong {discoveredUia.Count} nút UIA.";
                    DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THẤT BẠI -> {lastError} [{sample}]");
                }
                else
                {
                    lastError = $"Không tìm thấy nút '{buttonText}' qua UI Automation.";
                    DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THẤT BẠI -> {lastError}");
                }
            }

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
            {
                await WaitWithCountdownAsync(
                    delayBetweenWindowsMs,
                    i + 1,
                    targets.Count,
                    targets[i + 1],
                    onDelayCountdown,
                    cancellationToken);
            }
        }

        DebugLogger.Info($"=== Kết thúc lệnh '{buttonText}': {succeeded}/{targets.Count} thành công, {failed} lỗi ===");
        return new OperationResult(succeeded, failed, lastError);
    }

    /// <summary>
    /// Chọn một tab hoặc nút (TabItem / RadioButton / Button) tuần tự trên danh sách tiến trình qua UI Automation.
    /// </summary>
    public async Task<OperationResult> SelectTabOrClickSequentiallyAsync(
        IReadOnlyList<WindowInfo> targets,
        string tabText,
        int delayBetweenWindowsMs,
        IProgress<(int Current, int Total, WindowInfo Target)>? progress = null,
        CancellationToken cancellationToken = default)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        DebugLogger.Info($"=== Bắt đầu mở tab/nút '{tabText}' trên {targets.Count} tiến trình (Delay={delayBetweenWindowsMs}ms) ===");

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var target = targets[i];
            progress?.Report((i + 1, targets.Count, target));

            if (!User32.IsWindow(target.Hwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId}: THẤT BẠI - {lastError}");
                continue;
            }

            if (User32.IsIconic(target.Hwnd))
            {
                User32.RestoreWindowSilentlyBelow(target.Hwnd, BotManagerAnchorHwnd);
                await Task.Delay(110, cancellationToken);
            }

            var (ok, methodUsed, err) = await UiAutomationHelper.SelectTabOrClickAsync(target.Hwnd, tabText, cancellationToken);
            if (ok)
            {
                succeeded++;
                DebugLogger.Info($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THÀNH CÔNG -> {methodUsed}");
            }
            else
            {
                failed++;
                lastError = err ?? $"Không mở được '{tabText}'.";
                DebugLogger.Error($"[{i + 1}/{targets.Count}] PID={target.ProcessId} ('{target.Title}'): THẤT BẠI -> {lastError}");
            }

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
                await Task.Delay(delayBetweenWindowsMs, cancellationToken);
        }

        DebugLogger.Info($"=== Kết thúc mở '{tabText}': {succeeded}/{targets.Count} thành công, {failed} lỗi ===");
        return new OperationResult(succeeded, failed, lastError);
    }

    private static async Task WaitWithCountdownAsync(
        int totalDelayMs,
        int completedIndex,
        int totalCount,
        WindowInfo nextTarget,
        Action<int, int, int, WindowInfo>? onDelayCountdown,
        CancellationToken ct)
    {
        if (onDelayCountdown is null || totalDelayMs < 2000)
        {
            await Task.Delay(totalDelayMs, ct);
            return;
        }

        int remainingMs = totalDelayMs;
        while (remainingMs > 0)
        {
            int remainingSec = (int)Math.Ceiling(remainingMs / 1000.0);
            onDelayCountdown(completedIndex, totalCount, remainingSec, nextTarget);

            int step = Math.Min(1000, remainingMs);
            await Task.Delay(step, ct);
            remainingMs -= step;
        }
    }

    /// <summary>
    /// Điền nội dung vào ô nhập liệu (Edit) nằm ngay bên trái nút lệnh rồi bấm nút đó trên tất cả cửa sổ đã chọn.
    /// </summary>
    public async Task<OperationResult> SendCommandTextAndClickAsync(
        IReadOnlyList<WindowInfo> targets,
        string buttonText,
        string textToSend,
        ControlClickMethod clickMethod,
        bool useSendMessage,
        int delayBetweenWindowsMs,
        CancellationToken cancellationToken = default)
    {
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;
        string targetNorm = ProcessWindowScanner.NormalizeControlText(buttonText);

        for (int i = 0; i < targets.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            IntPtr parentHwnd = targets[i].Hwnd;
            if (!User32.IsWindow(parentHwnd))
            {
                failed++;
                lastError = "Cửa sổ không còn tồn tại.";
                continue;
            }

            var controls = ProcessWindowScanner.ScanChildControls(parentHwnd, includeHidden: false);
            var btn = FindBestMatchingButton(controls, targetNorm, null, null);
            if (btn is null)
            {
                failed++;
                lastError = $"Không tìm thấy nút '{buttonText}'.";
                continue;
            }

            var edit = controls
                .Where(c => c.Kind == ControlKind.Edit
                    && c.IsVisible
                    && Math.Abs(c.CenterY - btn.CenterY) <= Math.Max(22, btn.Height)
                    && c.Right <= btn.RelX + 20)
                .OrderByDescending(c => c.Right)
                .FirstOrDefault();

            if (edit is null)
            {
                failed++;
                lastError = $"Không tìm thấy ô nhập cạnh nút '{buttonText}'.";
                continue;
            }

            Marshal.SetLastPInvokeError(0);
            User32.SendMessageText(edit.Hwnd, User32.WM_SETTEXT, IntPtr.Zero, textToSend);
            int err = Marshal.GetLastPInvokeError();
            if (err == 5)
            {
                failed++;
                lastError = "Access Denied (UIPI) - Cửa sổ đích đang chạy quyền Admin cao hơn.";
                continue;
            }

            await Task.Delay(25, cancellationToken);
            bool ok = await ClickChildControlAsync(btn.Hwnd, clickMethod, useSendMessage, cancellationToken);
            if (ok)
                succeeded++;
            else
            {
                failed++;
                lastError = GetLastWin32Message();
            }

            if (delayBetweenWindowsMs > 0 && i < targets.Count - 1)
                await Task.Delay(delayBetweenWindowsMs, cancellationToken);
        }

        return new OperationResult(succeeded, failed, lastError);
    }

    private static async Task<bool> ClickChildControlAsync(
        IntPtr childHwnd,
        ControlClickMethod clickMethod,
        bool useSendMessage,
        CancellationToken cancellationToken)
    {
        if (clickMethod == ControlClickMethod.BmClick)
        {
            return DispatchMessage(childHwnd, User32.BM_CLICK, IntPtr.Zero, IntPtr.Zero, useSendMessage);
        }

        int cx = 6;
        int cy = 6;
        if (User32.GetClientRect(childHwnd, out var rc) && rc.Width > 0 && rc.Height > 0)
        {
            cx = rc.Width / 2;
            cy = rc.Height / 2;
        }

        IntPtr lParam = User32.MakeLParam(cx, cy);
        bool ok = DispatchMessage(childHwnd, User32.WM_MOUSEMOVE, IntPtr.Zero, lParam, useSendMessage);
        ok &= DispatchMessage(childHwnd, User32.WM_LBUTTONDOWN, (IntPtr)User32.MK_LBUTTON, lParam, useSendMessage);
        await Task.Delay(30, cancellationToken);
        ok &= DispatchMessage(childHwnd, User32.WM_LBUTTONUP, IntPtr.Zero, lParam, useSendMessage);
        return ok;
    }

    private static ChildControlInfo? FindBestMatchingButton(
        List<ChildControlInfo> controls,
        string targetNorm,
        int? hintRelX,
        int? hintRelY)
    {
        if (string.IsNullOrEmpty(targetNorm))
            return null;

        var candidates = controls
            .Where(c => c.IsVisible && c.Kind == ControlKind.Button && string.Equals(c.NormalizedText, targetNorm, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (candidates.Count == 0)
        {
            candidates = controls
                .Where(c => c.IsVisible && string.Equals(c.NormalizedText, targetNorm, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (candidates.Count == 0)
        {
            candidates = controls
                .Where(c => c.IsVisible && c.Kind == ControlKind.Button && c.NormalizedText.Contains(targetNorm, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (candidates.Count == 0)
        {
            candidates = controls
                .Where(c => c.Kind == ControlKind.Button && string.Equals(c.NormalizedText, targetNorm, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (candidates.Count == 0)
            return null;

        if (hintRelX.HasValue && hintRelY.HasValue)
        {
            return candidates
                .OrderBy(c => Math.Abs(c.RelX - hintRelX.Value) + Math.Abs(c.RelY - hintRelY.Value))
                .First();
        }

        return candidates[0];
    }

    private static bool BringToFront(IntPtr hwnd)
    {
        if (User32.IsIconic(hwnd))
            User32.ShowWindow(hwnd, User32.SW_RESTORE);

        bool a = User32.BringWindowToTop(hwnd);
        bool b = User32.SetForegroundWindow(hwnd);
        return a || b;
    }

    private static bool DispatchMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, bool useSendMessage)
    {
        if (useSendMessage)
        {
            // SendMessage trả về kết quả xử lý; SetLastError kiểm tra lỗi UIPI/quyền truy cập nếu thất bại
            Marshal.SetLastPInvokeError(0);
            User32.SendMessage(hwnd, msg, wParam, lParam);
            int err = Marshal.GetLastPInvokeError();
            return err == 0;
        }

        return User32.PostMessage(hwnd, msg, wParam, lParam);
    }

    private static (IntPtr ChildHwnd, int ClientX, int ClientY) ResolveDeepestChildAtClientPoint(IntPtr rootHwnd, int clientX, int clientY)
    {
        var screenPt = new User32.POINT { X = clientX, Y = clientY };
        if (!User32.ClientToScreen(rootHwnd, ref screenPt))
            return (rootHwnd, clientX, clientY);

        IntPtr current = rootHwnd;
        for (int depth = 0; depth < 8; depth++)
        {
            var localPt = screenPt;
            if (!User32.ScreenToClient(current, ref localPt))
                break;

            IntPtr child = User32.ChildWindowFromPointEx(
                current,
                localPt,
                User32.CWP_SKIPINVISIBLE | User32.CWP_SKIPDISABLED | User32.CWP_SKIPTRANSPARENT);

            if (child == IntPtr.Zero || child == current)
                break;

            current = child;
        }

        var finalPt = screenPt;
        if (current != rootHwnd && User32.ScreenToClient(current, ref finalPt))
            return (current, finalPt.X, finalPt.Y);

        return (rootHwnd, clientX, clientY);
    }

    private static string GetLastWin32Message()
    {
        int err = Marshal.GetLastPInvokeError();
        if (err == 5)
            return "Access Denied (UIPI) - Cửa sổ đích đang chạy quyền Admin cao hơn.";
        return err != 0 ? new Win32Exception(err).Message : "Thao tác thất bại.";
    }
}
