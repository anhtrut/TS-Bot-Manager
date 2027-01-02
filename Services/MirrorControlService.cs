using System.Threading.Channels;
using System.Windows.Automation;
using BotManager.Models;
using BotManager.Native;

namespace BotManager.Services;

public enum ActiveMirrorMode
{
    None,
    AllMenu,
    SettingAuto
}

/// <summary>
/// Điều phối đồng bộ thao tác từ tiến trình gốc (Master) sang tất cả các tiến trình Alla AI còn lại:
/// 1. Menu "Tất cả" (bấm Tất cả -> chọn 1 dòng trên Master -> tự động thực hiện đúng dòng đó trên mọi tiến trình khác).
/// 2. Cửa sổ "[ Setting Tự Động ]" (mở trên mọi tiến trình -> Click hoặc Shift+Click trên Master -> đồng bộ cùng ô sang mọi tiến trình khác).
/// </summary>
public sealed class MirrorControlService : IDisposable
{
    private sealed record SlaveSettingState(WindowInfo Target, IntPtr SettingHwnd, bool IsSeparateWindow);

    private readonly Control _syncHost;
    private readonly GlobalMouseHook _mouseHook = new();
    private readonly System.Windows.Forms.Timer _watchTimer = new() { Interval = 1200 };
    private int _isWatchChecking;

    private CancellationTokenSource? _sessionCts;
    private Func<int> _getDelayMs = () => 700;

    // Trạng thái chung
    public ActiveMirrorMode CurrentMode { get; private set; } = ActiveMirrorMode.None;

    // Dữ liệu phiên "Tất cả"
    private WindowInfo? _allMaster;
    private List<WindowInfo> _allSlaves = [];
    private List<UiaMenuItemMatch> _cachedAllMenuItems = [];
    private bool _allMenuSelectionTriggered;

    // Dữ liệu phiên "Setting Tự Động"
    private WindowInfo? _settingMaster;
    private IntPtr _settingMasterHwnd;
    private bool _settingMasterIsSeparate;
    private List<SlaveSettingState> _settingSlaves = [];
    private Channel<SettingMirrorAction>? _settingActionChannel;
    private bool _hasPendingSettingDown;
    private Point _settingDownPt;
    private bool _settingDownShift;
    private Task<CapturedSettingControl?>? _settingCaptureTask;
    private bool _isClosingSlavesOnExit;

    public event Action<string, Color?>? StatusChanged;
    public event Action<ActiveMirrorMode>? ModeChanged;

    public MirrorControlService(Control syncHost)
    {
        _syncHost = syncHost;
        _mouseHook.LeftButtonDown += OnHookLeftButtonDown;
        _mouseHook.LeftButtonUp += OnHookLeftButtonUp;
        _watchTimer.Tick += OnWatchTimerTick;
    }

    private void RunOnUi(Action action)
    {
        if (_syncHost.IsDisposed)
            return;

        if (_syncHost.InvokeRequired)
        {
            try { _syncHost.BeginInvoke(action); } catch { }
        }
        else
        {
            action();
        }
    }

    /// <summary>
    /// Chạy body song song trên nhiều tiến trình độc lập, giới hạn tối đa maxParallel cùng lúc.
    /// </summary>
    private static async Task RunWithSlotsAsync<T>(
        IEnumerable<T> items,
        int maxParallel,
        Func<T, Task> body,
        CancellationToken ct)
    {
        using var slots = new SemaphoreSlim(Math.Max(1, maxParallel));
        var workers = items.Select(async item =>
        {
            await slots.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                await body(item);
            }
            finally
            {
                slots.Release();
            }
        }).ToArray();

        await Task.WhenAll(workers);
    }

    public void ConfigureDelayProvider(Func<int> getDelayMs)
    {
        _getDelayMs = getDelayMs;
    }

    #region 1. Phiên đồng bộ Menu "Tất cả"

    public async Task StartAllMenuSessionAsync(IReadOnlyList<WindowInfo> targets)
    {
        StopActiveSession(silent: true);

        if (targets.Count == 0)
            return;

        _sessionCts = new CancellationTokenSource();
        CancellationToken ct = _sessionCts.Token;

        _allMaster = targets[0];
        _allSlaves = targets.Skip(1).ToList();
        _cachedAllMenuItems = [];
        _allMenuSelectionTriggered = false;

        SetMode(ActiveMirrorMode.AllMenu);
        EmitStatus($"Đang mở hộp thoại 'Tất cả' trên tiến trình gốc PID {_allMaster.ProcessId}...", Color.FromArgb(37, 99, 235));
        DebugLogger.Info($"[Tất cả] Mở menu 'Tất cả' trên Master PID={_allMaster.ProcessId} ({_allMaster.Title}), chuẩn bị đồng bộ sang {_allSlaves.Count} tiến trình còn lại.");

        try
        {
            var (items, err) = await UiAutomationHelper.OpenAllMenuAndScanItemsAsync(
                _allMaster.Hwnd,
                _allMaster.ProcessId,
                bringToFrontFirst: true,
                ct);

            if (items.Count == 0)
            {
                DebugLogger.Error($"[Tất cả] Không mở được menu trên PID={_allMaster.ProcessId}: {err}");
                EmitStatus($"Không mở được menu 'Tất cả': {err}", Color.FromArgb(220, 38, 38));
                StopActiveSession(silent: true);
                return;
            }

            _cachedAllMenuItems = items;
            DebugLogger.Info($"[Tất cả] Đã quét được {items.Count} mục menu trên Master PID={_allMaster.ProcessId}. Đang chờ bạn chọn 1 dòng...");

            if (!_mouseHook.Start())
            {
                DebugLogger.Error("[Tất cả] Không thể cài hook chuột theo dõi chọn menu.");
                EmitStatus("Không thể cài hook theo dõi thao tác trên tiến trình gốc.", Color.FromArgb(220, 38, 38));
                StopActiveSession(silent: true);
                return;
            }

            _watchTimer.Start();
            EmitStatus($"Hãy chọn 1 mục trong hộp thoại 'Tất cả' trên PID {_allMaster.ProcessId} — Bot Manager sẽ tự chạy cho {_allSlaves.Count} tiến trình còn lại!", Color.FromArgb(37, 99, 235));
        }
        catch (OperationCanceledException)
        {
            StopActiveSession(silent: true);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Tất cả] Lỗi mở phiên: {ex.Message}");
            EmitStatus($"Lỗi mở 'Tất cả': {ex.Message}", Color.FromArgb(220, 38, 38));
            StopActiveSession(silent: true);
        }
    }

    private void HandleAllMenuMouseDown(Point pt)
    {
        if (_allMenuSelectionTriggered || _allMaster is null)
            return;

        // Kiểm tra siêu nhanh (<0.01ms) trong danh sách bounding rect đã cache — KHÔNG gọi UIA trong hook!
        var wp = new System.Windows.Point(pt.X, pt.Y);
        UiaMenuItemMatch? hit = null;
        foreach (var item in _cachedAllMenuItems)
        {
            if (item.BoundingRect.Contains(wp))
            {
                hit = item;
                break;
            }
        }

        if (hit is not null)
        {
            _allMenuSelectionTriggered = true;
            _mouseHook.Stop();
            _watchTimer.Stop();

            var chosen = hit;
            var slavesCopy = _allSlaves.ToList();
            var masterCopy = _allMaster;
            var ct = _sessionCts?.Token ?? CancellationToken.None;

            _ = Task.Run(async () => await BroadcastAllMenuItemToSlavesAsync(masterCopy, slavesCopy, chosen, ct));
            return;
        }

        // Click ra ngoài menu -> kiểm tra ngắn sau 250ms nếu popup đã đóng thì kết thúc phiên
        var master = _allMaster;
        _ = Task.Run(async () =>
        {
            await Task.Delay(250);
            if (CurrentMode != ActiveMirrorMode.AllMenu || _allMenuSelectionTriggered)
                return;

            var stillOpen = UiAutomationHelper.ScanProcessMenuItems(master.ProcessId, master.Hwnd);
            if (stillOpen.Count == 0)
            {
                DebugLogger.Info("[Tất cả] Người dùng đã đóng menu mà không chọn mục nào.");
                StopActiveSession(silent: false, customMessage: "Đã hủy chọn trong hộp thoại 'Tất cả'.");
            }
        });
    }

    private async Task BroadcastAllMenuItemToSlavesAsync(
        WindowInfo master,
        List<WindowInfo> slaves,
        UiaMenuItemMatch chosenItem,
        CancellationToken ct)
    {
        try
        {
            DebugLogger.Info($"[Tất cả] Đã bắt được lựa chọn trên Master PID={master.ProcessId}: '{chosenItem.NormalizedName}' (Index={chosenItem.Index}).");

            // Chờ Master hoàn tất xử lý click và tự bấm Yes/OK nếu Master hiện hộp thoại xác nhận/thông báo
            await Task.Delay(220, ct);
            await UiAutomationHelper.TryAutoConfirmDialogsAsync(master.ProcessId, initialWaitMs: 550, ct);

            if (slaves.Count == 0)
            {
                EmitStatus($"Đã chọn '{chosenItem.NormalizedName}' trên PID {master.ProcessId}.", Color.FromArgb(37, 99, 235));
                StopActiveSession(silent: true);
                return;
            }

            int succeeded = 0;
            int failed = 0;
            string? lastErr = null;
            int started = 0;
            object resultLock = new();

            await RunWithSlotsAsync(slaves, 4, async slave =>
            {
                int order = Interlocked.Increment(ref started);
                EmitStatus($"[Tất cả: '{chosenItem.NormalizedName}'] Đang chạy [{order}/{slaves.Count}] → PID {slave.ProcessId} ({slave.Title})...", Color.FromArgb(37, 99, 235));

                var (items, openErr) = await UiAutomationHelper.OpenAllMenuAndScanItemsAsync(
                    slave.Hwnd,
                    slave.ProcessId,
                    bringToFrontFirst: false,
                    ct);

                if (items.Count == 0)
                {
                    string err = openErr ?? "Không mở được menu 'Tất cả'.";
                    lock (resultLock)
                    {
                        failed++;
                        lastErr = err;
                    }
                    DebugLogger.Warn($"[Tất cả] PID={slave.ProcessId}: THẤT BẠI mở menu -> {err}");
                    return;
                }

                var match = UiAutomationHelper.FindMatchingMenuItem(items, chosenItem);
                if (match is null)
                {
                    string err = $"Không tìm thấy mục '{chosenItem.NormalizedName}' trong menu.";
                    lock (resultLock)
                    {
                        failed++;
                        lastErr = err;
                    }
                    DebugLogger.Warn($"[Tất cả] PID={slave.ProcessId}: {err}");
                    return;
                }

                var (actOk, method, actErr) = await UiAutomationHelper.ActivateMenuItemAsync(match, ct, slave.ProcessId);
                if (actOk)
                {
                    lock (resultLock) { succeeded++; }
                    DebugLogger.Info($"[Tất cả] PID={slave.ProcessId}: THÀNH CÔNG '{match.NormalizedName}' ({method}).");
                }
                else
                {
                    lock (resultLock)
                    {
                        failed++;
                        lastErr = actErr;
                    }
                    DebugLogger.Warn($"[Tất cả] PID={slave.ProcessId}: THẤT BẠI kích hoạt '{match.NormalizedName}' -> {actErr}");
                }
            }, ct);

            int totalAll = slaves.Count + 1;
            if (failed == 0)
            {
                EmitStatus($"Hoàn tất '{chosenItem.NormalizedName}' trên {succeeded + 1}/{totalAll} tiến trình!", Color.FromArgb(37, 99, 235));
            }
            else
            {
                EmitStatus($"Xong '{chosenItem.NormalizedName}': {succeeded + 1}/{totalAll} thành công, {failed} lỗi ({lastErr}).", Color.FromArgb(71, 85, 105));
            }
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("[Tất cả] Đã hủy giữa chừng quá trình đồng bộ menu 'Tất cả'.");
            EmitStatus("Đã dừng đồng bộ 'Tất cả'.", Color.FromArgb(71, 85, 105));
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Tất cả] Lỗi ngoại lệ khi đồng bộ: {ex.Message}");
            EmitStatus($"Lỗi đồng bộ 'Tất cả': {ex.Message}", Color.FromArgb(220, 38, 38));
        }
        finally
        {
            StopActiveSession(silent: true);
        }
    }

    #endregion

    #region 2. Phiên đồng bộ "[ Setting Tự Động ]" (Click & Shift+Click)

    public async Task StartSettingAutoSessionAsync(IReadOnlyList<WindowInfo> targets)
    {
        StopActiveSession(silent: true);

        if (targets.Count == 0)
            return;

        _sessionCts = new CancellationTokenSource();
        CancellationToken ct = _sessionCts.Token;

        _settingMaster = targets[0];
        var slaves = targets.Skip(1).ToList();
        _settingSlaves = [];
        _hasPendingSettingDown = false;
        _settingCaptureTask = null;
        _isClosingSlavesOnExit = false;

        SetMode(ActiveMirrorMode.SettingAuto);
        DebugLogger.Info($"[Setting Tự Động] Bắt đầu mở '[ Setting Tự Động ]' trên {targets.Count} tiến trình (Master PID={_settingMaster.ProcessId})...");

        try
        {
            int started = 0;
            object listLock = new();

            // 1. Mở sẵn cửa sổ "[ Setting Tự Động ]" trên tất cả các tiến trình slave trước (ngầm, không nhảy cửa sổ)
            await RunWithSlotsAsync(slaves, 4, async slave =>
            {
                int order = Interlocked.Increment(ref started);
                EmitStatus($"Đang mở 'Setting Tự Động' [{order}/{targets.Count}] → PID {slave.ProcessId}...", Color.FromArgb(37, 99, 235));

                var (hwnd, isSep, err) = await UiAutomationHelper.OpenSettingAutoWindowAsync(slave.Hwnd, slave.ProcessId, ct);
                if (hwnd != IntPtr.Zero)
                {
                    lock (listLock)
                        _settingSlaves.Add(new SlaveSettingState(slave, hwnd, isSep));
                    DebugLogger.Info($"[Setting Tự Động] Đã mở trên Slave PID={slave.ProcessId} (HWND=0x{hwnd.ToInt64():X8}, Riêng={isSep}).");
                }
                else
                {
                    DebugLogger.Warn($"[Setting Tự Động] Không mở được trên Slave PID={slave.ProcessId}: {err}");
                }
            }, ct);

            // 2. Mở trên Master cuối cùng và đưa lên trên cùng để người dùng thao tác
            EmitStatus($"Đang mở 'Setting Tự Động' trên tiến trình gốc PID {_settingMaster.ProcessId}...", Color.FromArgb(37, 99, 235));
            var (masterHwnd, masterIsSep, masterErr) = await UiAutomationHelper.OpenSettingAutoWindowAsync(
                _settingMaster.Hwnd,
                _settingMaster.ProcessId,
                ct);

            if (masterHwnd == IntPtr.Zero)
            {
                DebugLogger.Error($"[Setting Tự Động] Không mở được trên Master PID={_settingMaster.ProcessId}: {masterErr}");
                EmitStatus($"Không mở được 'Setting Tự Động': {masterErr}", Color.FromArgb(220, 38, 38));
                StopActiveSession(silent: true);
                return;
            }

            _settingMasterHwnd = masterHwnd;
            _settingMasterIsSeparate = masterIsSep;
            UiAutomationHelper.BringWindowForeground(masterHwnd);

            // 3. Khởi động hàng đợi tuần tự và hook chuột toàn cục
            _settingActionChannel = Channel.CreateUnbounded<SettingMirrorAction>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            _ = Task.Run(() => ConsumeSettingActionsLoopAsync(_settingActionChannel.Reader, ct), ct);

            if (!_mouseHook.Start())
            {
                DebugLogger.Error("[Setting Tự Động] Không thể cài hook chuột theo dõi Setting Tự Động.");
                EmitStatus("Không thể cài hook theo dõi thao tác 'Setting Tự Động'.", Color.FromArgb(220, 38, 38));
                StopActiveSession(silent: true);
                return;
            }

            _watchTimer.Start();
            EmitStatus(
                $"Đang đồng bộ 'Setting Tự Động' (Master PID {_settingMaster.ProcessId} → {_settingSlaves.Count} tiến trình) — Click hoặc Shift+Click để đồng bộ, bấm 'Đóng' để kết thúc.",
                Color.FromArgb(37, 99, 235));
        }
        catch (OperationCanceledException)
        {
            StopActiveSession(silent: true);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Setting Tự Động] Lỗi khởi động phiên: {ex.Message}");
            EmitStatus($"Lỗi mở 'Setting Tự Động': {ex.Message}", Color.FromArgb(220, 38, 38));
            StopActiveSession(silent: true);
        }
    }

    private void HandleSettingMouseDown(Point pt, bool shiftPressed)
    {
        if (_settingMaster is null || _settingMasterHwnd == IntPtr.Zero)
            return;

        // Kiểm tra siêu nhanh xem điểm click có nằm trên cửa sổ Setting Tự Động của Master hay không
        IntPtr rawHwnd = User32.WindowFromPoint(new User32.POINT { X = pt.X, Y = pt.Y });
        if (rawHwnd == IntPtr.Zero)
            return;

        IntPtr rootHwnd = User32.GetAncestor(rawHwnd, User32.GA_ROOT);
        if (rootHwnd == IntPtr.Zero)
            rootHwnd = rawHwnd;

        User32.GetWindowThreadProcessId(rootHwnd, out uint clickedPid);
        if (clickedPid != _settingMaster.ProcessId)
            return;

        if (_settingMasterIsSeparate && rootHwnd != _settingMasterHwnd)
            return;

        _hasPendingSettingDown = true;
        _settingDownPt = pt;
        _settingDownShift = shiftPressed;

        uint masterPid = _settingMaster.ProcessId;
        IntPtr masterSettingHwnd = _settingMasterHwnd;

        // Chụp ngay định danh ô/nút dưới chuột trên background thread (trước khi cửa sổ có thể đóng bởi nút "Đóng")
        _settingCaptureTask = Task.Run(() =>
            UiAutomationHelper.CaptureSettingControlAtPoint(masterPid, masterSettingHwnd, pt));
    }

    private void HandleSettingMouseUp(Point pt, bool shiftPressed)
    {
        if (!_hasPendingSettingDown)
            return;

        _hasPendingSettingDown = false;
        int dx = Math.Abs(pt.X - _settingDownPt.X);
        int dy = Math.Abs(pt.Y - _settingDownPt.Y);

        // Nếu người dùng kéo chuột (vd: kéo thanh cuộn ScrollBar) thì bỏ qua
        if (dx > 24 || dy > 24)
            return;

        bool isShift = _settingDownShift || shiftPressed;
        var captureTask = _settingCaptureTask;
        var channel = _settingActionChannel;
        if (captureTask is null || channel is null)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                var captured = await captureTask;
                if (captured is null)
                    return;

                bool isCloseBtn = string.Equals(captured.ControlTypeName, "Button", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(captured.NormalizedName, "Đóng", StringComparison.OrdinalIgnoreCase);

                ToggleState? desiredToggle = null;
                if (!isShift && string.Equals(captured.ControlTypeName, "CheckBox", StringComparison.OrdinalIgnoreCase))
                {
                    // Chờ Master cập nhật xong trạng thái CheckBox sau cú click
                    await Task.Delay(110);
                    desiredToggle = UiAutomationHelper.TryReadToggleState(captured.Element);
                }

                var action = new SettingMirrorAction(
                    captured.ControlTypeName,
                    captured.DisplayName,
                    captured.NormalizedName,
                    captured.AutomationId,
                    captured.OrdinalIndex,
                    isShift,
                    desiredToggle);

                DebugLogger.Info($"[Setting Tự Động] Bắt được {(isShift ? "Shift+Click" : "Click")} trên {action.ControlTypeName} '{action.NormalizedName}'" +
                    (desiredToggle.HasValue ? $" (Trạng thái mới: {desiredToggle.Value})" : string.Empty));

                channel.Writer.TryWrite(action);

                if (isCloseBtn)
                    _isClosingSlavesOnExit = true;
            }
            catch (Exception ex)
            {
                DebugLogger.Debug($"[Setting Tự Động] Lỗi xử lý sự kiện thả chuột: {ex.Message}");
            }
        });
    }

    private async Task ConsumeSettingActionsLoopAsync(ChannelReader<SettingMirrorAction> reader, CancellationToken ct)
    {
        try
        {
            await foreach (var action in reader.ReadAllAsync(ct))
            {
                bool isCloseBtn = string.Equals(action.ControlTypeName, "Button", StringComparison.OrdinalIgnoreCase)
                    && string.Equals(action.NormalizedName, "Đóng", StringComparison.OrdinalIgnoreCase);

                if (_settingSlaves.Count == 0)
                {
                    if (isCloseBtn)
                    {
                        StopActiveSession(silent: false, customMessage: "Đã đóng 'Setting Tự Động' và kết thúc đồng bộ.");
                        return;
                    }
                    continue;
                }

                string opLabel = action.IsShiftClick ? "Shift+Click (ngầm)" : "Click (ngầm)";
                int slaveCount = _settingSlaves.Count;

                int okCount = 0;
                int failCount = 0;
                object slaveUpdateLock = new();

                var indexedSlaves = _settingSlaves.Select((slave, index) => (Slave: slave, Index: index)).ToList();

                await RunWithSlotsAsync(indexedSlaves, 4, async entry =>
                {
                    ct.ThrowIfCancellationRequested();
                    var slave = entry.Slave;

                    // Nếu cửa sổ Setting Tự Động trên slave chưa mở (và không phải lệnh Đóng) -> tự động mở lại ngầm
                    if (!isCloseBtn && !UiAutomationHelper.IsSettingUiStillOpen(slave.Target.ProcessId, slave.SettingHwnd, slave.Target.Hwnd, slave.IsSeparateWindow))
                    {
                        var (reHwnd, reSep, _) = await UiAutomationHelper.OpenSettingAutoWindowAsync(slave.Target.Hwnd, slave.Target.ProcessId, ct);
                        if (reHwnd != IntPtr.Zero)
                        {
                            slave = new SlaveSettingState(slave.Target, reHwnd, reSep);
                            lock (slaveUpdateLock)
                            {
                                if (entry.Index < _settingSlaves.Count)
                                    _settingSlaves[entry.Index] = slave;
                            }
                        }
                    }

                    var (ok, method, err) = await UiAutomationHelper.ApplySettingActionAsync(slave.SettingHwnd, action, ct);
                    if (ok)
                    {
                        lock (slaveUpdateLock) { okCount++; }
                        DebugLogger.Debug($"[Setting Tự Động] {opLabel} '{action.NormalizedName}' -> PID={slave.Target.ProcessId}: OK ({method}).");
                    }
                    else
                    {
                        lock (slaveUpdateLock) { failCount++; }
                        DebugLogger.Warn($"[Setting Tự Động] {opLabel} '{action.NormalizedName}' -> PID={slave.Target.ProcessId}: LỖI ({err}).");
                    }
                }, ct);

                EmitStatus(
                    $"[Setting Tự Động] Đã đồng bộ {opLabel} '{action.NormalizedName}' → {okCount}/{slaveCount} tiến trình" +
                    (failCount > 0 ? $" ({failCount} lỗi)." : " thành công!"),
                    failCount > 0 ? Color.FromArgb(71, 85, 105) : Color.FromArgb(37, 99, 235));

                if (isCloseBtn)
                {
                    StopActiveSession(silent: false, customMessage: $"Đã đóng 'Setting Tự Động' đồng bộ trên {okCount + 1}/{_settingSlaves.Count + 1} tiến trình.");
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Phiên đã dừng
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Setting Tự Động] Lỗi luồng đồng bộ: {ex.Message}");
        }
    }

    #endregion

    private void OnHookLeftButtonDown(Point pt, bool shiftPressed)
    {
        if (CurrentMode == ActiveMirrorMode.AllMenu)
            HandleAllMenuMouseDown(pt);
        else if (CurrentMode == ActiveMirrorMode.SettingAuto)
            HandleSettingMouseDown(pt, shiftPressed);
    }

    private void OnHookLeftButtonUp(Point pt, bool shiftPressed)
    {
        if (CurrentMode == ActiveMirrorMode.SettingAuto)
            HandleSettingMouseUp(pt, shiftPressed);
    }

    private void OnWatchTimerTick(object? sender, EventArgs e)
    {
        if (Interlocked.CompareExchange(ref _isWatchChecking, 1, 0) != 0)
            return;

        if (CurrentMode == ActiveMirrorMode.AllMenu && !_allMenuSelectionTriggered && _allMaster is not null)
        {
            var master = _allMaster;
            _ = Task.Run(() =>
            {
                try
                {
                    if (CurrentMode != ActiveMirrorMode.AllMenu || _allMenuSelectionTriggered)
                        return;

                    var items = UiAutomationHelper.ScanProcessMenuItems(master.ProcessId, master.Hwnd);
                    if (items.Count == 0)
                    {
                        DebugLogger.Info("[Tất cả] Hộp thoại menu 'Tất cả' trên tiến trình gốc đã đóng -> kết thúc chờ.");
                        StopActiveSession(silent: false, customMessage: "Hộp thoại 'Tất cả' đã đóng.");
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _isWatchChecking, 0);
                }
            });
        }
        else if (CurrentMode == ActiveMirrorMode.SettingAuto && !_isClosingSlavesOnExit && _settingMaster is not null)
        {
            var master = _settingMaster;
            IntPtr masterHwnd = _settingMasterHwnd;
            bool isSep = _settingMasterIsSeparate;
            var slavesCopy = _settingSlaves.ToList();

            _ = Task.Run(async () =>
            {
                try
                {
                    if (CurrentMode != ActiveMirrorMode.SettingAuto || _isClosingSlavesOnExit)
                        return;

                    bool stillOpen = UiAutomationHelper.IsSettingUiStillOpen(master.ProcessId, masterHwnd, master.Hwnd, isSep);
                    if (!stillOpen)
                    {
                        _isClosingSlavesOnExit = true;
                        DebugLogger.Info("[Setting Tự Động] Cửa sổ Setting Tự Động trên Master đã đóng -> tự động đóng trên các tiến trình còn lại.");

                        foreach (var s in slavesCopy)
                        {
                            try
                            {
                                await UiAutomationHelper.CloseSettingWindowAsync(s.SettingHwnd, s.IsSeparateWindow, CancellationToken.None);
                            }
                            catch { }
                        }

                        StopActiveSession(silent: false, customMessage: "Đã đóng 'Setting Tự Động' và dừng chế độ đồng bộ.");
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _isWatchChecking, 0);
                }
            });
        }
        else
        {
            Interlocked.Exchange(ref _isWatchChecking, 0);
        }
    }

    public void StopActiveSession(bool silent = false, string? customMessage = null)
    {
        RunOnUi(() =>
        {
            _watchTimer.Stop();
            _mouseHook.Stop();
            _mouseHook.SuppressCapture = false;

            try { _settingActionChannel?.Writer.TryComplete(); } catch { }
            _settingActionChannel = null;

            _sessionCts?.Cancel();
            _sessionCts?.Dispose();
            _sessionCts = null;

            _allMaster = null;
            _allSlaves = [];
            _cachedAllMenuItems = [];
            _allMenuSelectionTriggered = false;

            _settingMaster = null;
            _settingMasterHwnd = IntPtr.Zero;
            _settingSlaves = [];
            _hasPendingSettingDown = false;
            _settingCaptureTask = null;
            _isClosingSlavesOnExit = false;

            bool wasActive = CurrentMode != ActiveMirrorMode.None;
            SetMode(ActiveMirrorMode.None);

            if (!silent && wasActive)
            {
                EmitStatus(customMessage ?? "Đã dừng chế độ đồng bộ.", Color.FromArgb(71, 85, 105));
            }
        });
    }

    private void SetMode(ActiveMirrorMode mode)
    {
        if (CurrentMode == mode)
            return;

        CurrentMode = mode;
        RunOnUi(() => ModeChanged?.Invoke(mode));
    }

    private void EmitStatus(string message, Color? color)
    {
        StatusChanged?.Invoke(message, color);
    }

    public void Dispose()
    {
        StopActiveSession(silent: true);
        _watchTimer.Dispose();
        _mouseHook.Dispose();
    }
}
