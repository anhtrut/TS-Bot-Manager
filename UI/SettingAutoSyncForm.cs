using System.Drawing.Drawing2D;
using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// CheckBox giả lập hỗ trợ 4 trạng thái trực quan:
/// - Click thường: Tick Xanh dương (Bật) ↔ Trống (Tắt)
/// - Shift + Click: Tick Đỏ (Bật toàn đội) ↔ Viền đỏ gạch ngang (Tắt toàn đội)
/// </summary>
public sealed class TriColorSettingCheckBox : Control
{
    private SettingCheckState _state = SettingCheckState.UncheckedNormal;
    private bool _hovered;

    public string DisplayName { get; }
    public string NormalizedName { get; }
    public string AutomationId { get; }
    public int OrdinalIndex { get; }

    public SettingCheckState State
    {
        get => _state;
        set
        {
            if (_state == value)
                return;
            _state = value;
            Invalidate();
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? StateChanged;

    public TriColorSettingCheckBox(
        string displayName,
        string normalizedName,
        string automationId,
        int ordinalIndex,
        SettingCheckState initialState)
    {
        DisplayName = displayName;
        NormalizedName = normalizedName;
        AutomationId = automationId;
        OrdinalIndex = ordinalIndex;
        _state = initialState;

        Text = string.IsNullOrWhiteSpace(displayName) ? normalizedName : displayName;
        Height = 24;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        BackColor = Color.White;
        Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
        Margin = new Padding(2, 1, 2, 1);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !Enabled)
            return;

        bool shiftHeld = (ModifierKeys & Keys.Shift) == Keys.Shift;
        if (shiftHeld)
        {
            // Shift + Click: chuyển sang Tick Đỏ (hoặc nếu đang Tick Đỏ -> chuyển sang Tắt Shift viền đỏ)
            State = _state == SettingCheckState.CheckedShift
                ? SettingCheckState.UncheckedShift
                : SettingCheckState.CheckedShift;
        }
        else
        {
            // Click thường: nếu đang bật (xanh hoặc đỏ) -> tắt; nếu đang tắt -> bật xanh dương
            State = _state is SettingCheckState.CheckedNormal or SettingCheckState.CheckedShift
                ? SettingCheckState.UncheckedNormal
                : SettingCheckState.CheckedNormal;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // Nền hover nhẹ
        Color bg = _hovered ? Color.FromArgb(241, 245, 249) : BackColor;
        using (var bgBrush = new SolidBrush(bg))
            g.FillRectangle(bgBrush, ClientRectangle);

        // Vẽ hộp vuông 15x15
        int boxSize = 15;
        int boxX = 4;
        int boxY = (Height - boxSize) / 2;
        var boxRect = new Rectangle(boxX, boxY, boxSize, boxSize);

        Color blueFill = ThemeColors.Primary;
        Color redFill = ThemeColors.Danger;

        switch (_state)
        {
            case SettingCheckState.CheckedNormal:
                using (var fill = new SolidBrush(blueFill))
                    g.FillRectangle(fill, boxRect);
                using (var pen = new Pen(blueFill, 1.2f))
                    g.DrawRectangle(pen, boxRect);
                DrawCheckMark(g, boxRect, Color.White);
                break;

            case SettingCheckState.CheckedShift:
                using (var fill = new SolidBrush(redFill))
                    g.FillRectangle(fill, boxRect);
                using (var pen = new Pen(redFill, 1.2f))
                    g.DrawRectangle(pen, boxRect);
                DrawCheckMark(g, boxRect, Color.White);
                break;

            case SettingCheckState.UncheckedShift:
                using (var fill = new SolidBrush(Color.FromArgb(254, 242, 242)))
                    g.FillRectangle(fill, boxRect);
                using (var pen = new Pen(redFill, 1.5f))
                    g.DrawRectangle(pen, boxRect);
                using (var dashPen = new Pen(redFill, 2f))
                    g.DrawLine(dashPen, boxRect.Left + 3, boxRect.Top + boxSize / 2, boxRect.Right - 3, boxRect.Top + boxSize / 2);
                break;

            default: // UncheckedNormal
                using (var fill = new SolidBrush(Color.White))
                    g.FillRectangle(fill, boxRect);
                using (var pen = new Pen(Color.FromArgb(148, 163, 184), 1.2f))
                    g.DrawRectangle(pen, boxRect);
                break;
        }

        // Vẽ nhãn văn bản + badge [Shift] nếu là trạng thái đỏ
        bool isShiftState = _state is SettingCheckState.CheckedShift or SettingCheckState.UncheckedShift;
        string badgeText = _state switch
        {
            SettingCheckState.CheckedShift => " [Shift]",
            SettingCheckState.UncheckedShift => " [Shift: Tắt]",
            _ => string.Empty
        };

        int textX = boxRect.Right + 7;
        int textWidth = Math.Max(40, Width - textX - 4);
        var textRect = new Rectangle(textX, 0, textWidth, Height);

        Color textColor = isShiftState ? Color.FromArgb(185, 28, 28) : ThemeColors.TextPrimary;
        var fontToUse = _state is SettingCheckState.CheckedNormal or SettingCheckState.CheckedShift
            ? new Font(Font, FontStyle.Bold)
            : Font;

        TextRenderer.DrawText(
            g,
            Text + badgeText,
            fontToUse,
            textRect,
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (!ReferenceEquals(fontToUse, Font))
            fontToUse.Dispose();
    }

    private static void DrawCheckMark(Graphics g, Rectangle rect, Color color)
    {
        using var pen = new Pen(color, 2f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        g.DrawLines(pen, new[]
        {
            new Point(rect.Left + 3, rect.Top + 8),
            new Point(rect.Left + 6, rect.Top + 11),
            new Point(rect.Left + 12, rect.Top + 4)
        });
    }
}

/// <summary>
/// Cửa sổ giả lập điều khiển tổng "Setting Tự Động":
/// - Cho phép thiết lập bảng tiêu chuẩn (Click = tick xanh dương, Shift+Click = tick đỏ)
/// - Bấm "Đồng bộ hóa ngay" để áp dụng chạy ngầm lên toàn bộ tiến trình đang điều khiển
/// - Tự động so sánh & xác minh lại trạng thái sau khi bấm trên từng tiến trình.
/// </summary>
public sealed class SettingAutoSyncForm : Form
{
    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private readonly List<TriColorSettingCheckBox> _checkBoxes = [];
    private CancellationTokenSource? _syncCts;
    private bool _isSyncing;

    private Panel _scrollHost = null!;
    private Label _lblSummaryCounts = null!;
    private Label _lblProgressStatus = null!;
    private ProgressBar _progressBar = null!;
    private TextBox _txtVerifyLog = null!;
    private CheckBox _chkSyncSubAccounts = null!;
    private CheckBox _chkCloseAfterSync = null!;
    private Button _btnReloadFromMaster = null!;
    private Button _btnClearAll = null!;
    private Button _btnSyncNow = null!;
    private Button _btnCancel = null!;

    // 4 ô giá trị HP/SP (chỉ đồng bộ những ô người dùng thay đổi so với giá trị gốc)
    private TextBox _txtBuyHp = null!;
    private TextBox _txtBuySp = null!;
    private TextBox _txtThreshHp = null!;
    private TextBox _txtThreshSp = null!;
    private Label _lblHpSpChangedBadge = null!;
    private string _origBuyHp = "100";
    private string _origBuySp = "999";
    private string _origThreshHp = "85";
    private string _origThreshSp = "90";

    public SettingAutoSyncForm(
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus)
    {
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;

        InitializeForm();
        BuildLayout();

        Shown += async (_, _) => await LoadTemplateFromFirstProcessAsync();
        FormClosing += (_, _) => _syncCts?.Cancel();
    }

    private void InitializeForm()
    {
        Text = $"Setting Tự Động — Điều khiển tổng ({_targets.Count} tiến trình)";
        Size = new Size(920, 680);
        MinimumSize = new Size(760, 560);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Font = new Font("Segoe UI", 9f);
        Icon = SystemIcons.Application;
    }

    private void BuildLayout()
    {
        // Header xanh dương gradient nhẹ đồng bộ giao diện chính
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 6, 14, 6)
        };

        var lblTitle = new Label
        {
            Text = $"⚙ Setting Tự Động — Giả lập điều khiển tổng ({_targets.Count} tiến trình)",
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 6)
        };

        var lblLegend = new Label
        {
            Text = "Click thường = Tick xanh dương (Bật/Tắt)    •    Shift + Click = Tick đỏ (Áp dụng toàn đội)    •    Xong tự bấm F2 lưu cấu hình",
            Font = new Font("Segoe UI", 8.25f, FontStyle.Regular),
            ForeColor = Color.FromArgb(219, 234, 254),
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 29)
        };

        header.Controls.Add(lblTitle);
        header.Controls.Add(lblLegend);

        // Footer: trạng thái xác minh + nút Đồng bộ hóa ngay / Hủy
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 166,
            BackColor = Color.White,
            Padding = new Padding(12, 8, 12, 10)
        };

        var footerBorder = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _txtVerifyLog = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 76,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(248, 250, 252),
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Consolas", 8.5f),
            BorderStyle = BorderStyle.FixedSingle
        };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 8,
            Style = ProgressBarStyle.Continuous,
            Margin = new Padding(0, 4, 0, 4)
        };

        var statusRow = new Panel
        {
            Dock = DockStyle.Top,
            Height = 24
        };

        _lblProgressStatus = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Đang chuẩn bị bảng Setting Tự Động...",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _lblSummaryCounts = new Label
        {
            Dock = DockStyle.Right,
            Width = 280,
            Text = "Tick xanh: 0 | Tick đỏ (Shift): 0",
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleRight
        };

        statusRow.Controls.Add(_lblProgressStatus);
        statusRow.Controls.Add(_lblSummaryCounts);

        var actionBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36
        };

        var leftTools = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0)
        };

        _btnReloadFromMaster = ButtonStyler.CreateSecondary("🔄 Đọc lại từ tiến trình 1", 28);
        _btnReloadFromMaster.AutoSize = true;
        _btnReloadFromMaster.Padding = new Padding(8, 0, 8, 0);
        _btnReloadFromMaster.Margin = new Padding(0, 0, 6, 0);
        _btnReloadFromMaster.Click += async (_, _) => await LoadTemplateFromFirstProcessAsync();

        _btnClearAll = ButtonStyler.CreateSecondary("🧹 Bỏ tick hết", 28);
        _btnClearAll.AutoSize = true;
        _btnClearAll.Padding = new Padding(8, 0, 8, 0);
        _btnClearAll.Margin = new Padding(0, 0, 10, 0);
        _btnClearAll.Click += (_, _) => ClearAllCheckBoxes();

        _chkSyncSubAccounts = new CheckBox
        {
            Text = "Đồng bộ cả tài khoản phụ",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 5, 10, 0)
        };

        _chkCloseAfterSync = new CheckBox
        {
            Text = "Tự đóng Setting",
            Checked = true,
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(0, 5, 0, 0)
        };

        leftTools.Controls.Add(_btnReloadFromMaster);
        leftTools.Controls.Add(_btnClearAll);
        leftTools.Controls.Add(_chkSyncSubAccounts);
        leftTools.Controls.Add(_chkCloseAfterSync);

        var rightBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };

        _btnCancel = ButtonStyler.CreateSecondary("✕ Hủy", 30);
        _btnCancel.Width = 96;
        _btnCancel.Margin = new Padding(6, 0, 0, 0);
        _btnCancel.Click += (_, _) => OnCancelOrStopClicked();

        _btnSyncNow = ButtonStyler.CreatePrimary("▶ Đồng bộ hóa ngay", 30);
        _btnSyncNow.Width = 172;
        _btnSyncNow.Click += async (_, _) => await ExecuteSyncAllAsync();

        rightBtns.Controls.Add(_btnCancel);
        rightBtns.Controls.Add(_btnSyncNow);

        actionBar.Controls.Add(leftTools);
        actionBar.Controls.Add(rightBtns);

        footer.Controls.Add(actionBar);
        footer.Controls.Add(statusRow);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(_txtVerifyLog);
        footer.Controls.Add(footerBorder);

        // Vùng cuộn giữa chứa 4 nhóm CheckBox giả lập giống ảnh
        _scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = ThemeColors.PageBackground
        };

        Controls.Add(_scrollHost);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private async Task LoadTemplateFromFirstProcessAsync()
    {
        if (_isSyncing)
            return;

        SetUiBusyForLoad(true);
        _lblProgressStatus.Text = "Đang đọc danh sách & trạng thái Setting Tự Động từ tiến trình mẫu (tự mở Menu & Party nếu thu gọn)...";
        _lblProgressStatus.ForeColor = ThemeColors.Primary;

        List<UiaSettingCheckBoxInfo> scanned = [];
        HpSpValues? scannedHpSp = null;
        WindowInfo? master = _targets.FirstOrDefault();

        if (master is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var (settingHwnd, isSep, err) = await UiAutomationHelper.OpenSettingAutoWindowAsync(master.Hwnd, master.ProcessId, cts.Token);
                if (settingHwnd != IntPtr.Zero)
                {
                    await Task.Delay(160, cts.Token);
                    scanned = await Task.Run(() => UiAutomationHelper.ScanSettingCheckBoxes(settingHwnd), cts.Token);
                    scannedHpSp = await Task.Run(() => UiAutomationHelper.ReadHpSpValues(settingHwnd), cts.Token);
                    // Tự đóng lại cửa sổ Setting trên tiến trình 1 sau khi đọc mẫu xong để không che màn hình
                    await UiAutomationHelper.CloseSettingWindowAsync(settingHwnd, isSep, CancellationToken.None);
                    AppendLog($"✓ Đã đọc {scanned.Count} ô Setting Tự Động từ tiến trình mẫu PID={master.ProcessId} ({master.Title}).");
                }
                else
                {
                    AppendLog($"⚠ Không đọc được từ tiến trình mẫu PID={master.ProcessId} ({err}) -> dùng danh sách mẫu chuẩn.");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"⚠ Lỗi đọc mẫu: {ex.Message} -> dùng danh sách mẫu chuẩn.");
            }
        }

        _origBuyHp = scannedHpSp?.BuyHp ?? "100";
        _origBuySp = scannedHpSp?.BuySp ?? "999";
        _origThreshHp = scannedHpSp?.ThresholdHp ?? "85";
        _origThreshSp = scannedHpSp?.ThresholdSp ?? "90";

        if (scanned.Count > 0)
        {
            PopulateGroupsFromScannedBoxes(scanned);
            _lblProgressStatus.Text = $"Đã nạp {scanned.Count} ô từ tiến trình mẫu. Chỉnh xong bấm 'Đồng bộ hóa ngay'.";
        }
        else
        {
            PopulateDefaultFallbackBoxes();
            _lblProgressStatus.Text = "Đang hiển thị bộ mẫu chuẩn. Chỉnh xong bấm 'Đồng bộ hóa ngay'.";
        }

        UpdateSummaryCounts();
        SetUiBusyForLoad(false);
    }

    private void PopulateGroupsFromScannedBoxes(List<UiaSettingCheckBoxInfo> scanned)
    {
        var g1 = new List<UiaSettingCheckBoxInfo>(); // 1. Điểm danh & Phúc lợi
        var g2 = new List<UiaSettingCheckBoxInfo>(); // 2. Túi đồ & Vật phẩm tiêu hao
        var g3 = new List<UiaSettingCheckBoxInfo>(); // 3. Phúc thần & Buff EXP
        var g4 = new List<UiaSettingCheckBoxInfo>(); // 4. An toàn & Tự phục hồi kết nối
        var g5 = new List<UiaSettingCheckBoxInfo>(); // 5. Tùy chọn bổ sung (nếu có)

        foreach (var box in scanned)
        {
            int grp = ClassifySettingGroup(box.NormalizedName);
            switch (grp)
            {
                case 1: g1.Add(box); break;
                case 2: g2.Add(box); break;
                case 3: g3.Add(box); break;
                case 4: g4.Add(box); break;
                default: g5.Add(box); break;
            }
        }

        BuildGroupedCheckBoxLayout(g1, g2, g3, g4, g5);
    }

    private void PopulateDefaultFallbackBoxes()
    {
        static UiaSettingCheckBoxInfo Make(string name, bool isChecked = false) =>
            new(null!, name, ProcessWindowScanner.NormalizeControlText(name), string.Empty, 0, isChecked, System.Windows.Rect.Empty);

        var g1 = new List<UiaSettingCheckBoxInfo>
        {
            Make("Tự nhận EXP offline (đồng)"),
            Make("Tự nhận EXP offline (vàng)"),
            Make("Tự mở rương tàng long"),
            Make("Tự động vận tiêu"),
            Make("Vận tiêu tự tính toán")
        };

        var g2 = new List<UiaSettingCheckBoxInfo>
        {
            Make("Set item sử dụng, vứt, phân giải theo config"),
            Make("Set item sử dụng, vứt, phân giải theo hệ thống"),
            Make("Đổi 4 loại quà Noel lấy Giáng Sinh Đỏ"),
            Make("Tự nạp Xu Vàng vào Xổ Quà (31171)"),
            Make("Tự mở và nạp ngựa"),
            Make("Tự động mua HP/SP"),
            Make("Tự động hồi HP/SP"),
            Make("Cắn hp sp 4 pet dị giới"),
            Make("Tự động Dị Giới khi còn thời gian"),
            Make("Bán đồ chỉ 1 lần lúc load config và login")
        };

        var g3 = new List<UiaSettingCheckBoxInfo>
        {
            Make("Đeo ngọc x2 (và ngọc khác)"),
            Make("Tự ăn Phúc Thần (46038, 46037)"),
            Make("Tự mở 1 túi ngọc PT/ĐPT nếu túi đồ thiếu ngọc"),
            Make("Ăn phù dị giới"),
            Make("Ăn phù dị giới (ngừng sau 22h45)")
        };

        var g4 = new List<UiaSettingCheckBoxInfo>
        {
            Make("Tự login lại nếu dis"),
            Make("Điều phối login"),
            Make("Sử dụng proxy"),
            Make("Tự gọi đội khi login train"),
            Make("Tự động set quân sư slot 2 theo đúng uid"),
            Make("Kiểm tra tổ đội thực mỗi 2p (qua kết quả chiến đấu)"),
            Make("Tự tổ đội nhân vật ngoài bot"),
            Make("Tự kết bạn qua chat kênh toàn (al kb)")
        };

        BuildGroupedCheckBoxLayout(g1, g2, g3, g4, []);
    }

    private void BuildGroupedCheckBoxLayout(
        List<UiaSettingCheckBoxInfo> g1,
        List<UiaSettingCheckBoxInfo> g2,
        List<UiaSettingCheckBoxInfo> g3,
        List<UiaSettingCheckBoxInfo> g4,
        List<UiaSettingCheckBoxInfo> g5)
    {
        _scrollHost.SuspendLayout();
        _scrollHost.Controls.Clear();
        _checkBoxes.Clear();

        var columns = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.PageBackground
        };
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));

        var leftCol = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = new Padding(0, 0, 8, 0)
        };
        leftCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var rightCol = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Margin = new Padding(0)
        };
        rightCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        if (g1.Count > 0)
            leftCol.Controls.Add(CreateSettingGroupCard("1. Điểm danh & Phúc lợi", g1));
        if (g3.Count > 0)
            leftCol.Controls.Add(CreateSettingGroupCard("3. Phúc thần & Buff EXP", g3));
        leftCol.Controls.Add(CreateHpSpCard());
        if (g5.Count > 0)
            leftCol.Controls.Add(CreateSettingGroupCard("5. Tùy chọn bổ sung", g5));

        if (g2.Count > 0)
            rightCol.Controls.Add(CreateSettingGroupCard("2. Túi đồ & Vật phẩm tiêu hao", g2));
        if (g4.Count > 0)
            rightCol.Controls.Add(CreateSettingGroupCard("4. An toàn & Tự phục hồi kết nối", g4));

        columns.Controls.Add(leftCol, 0, 0);
        columns.Controls.Add(rightCol, 1, 0);
        _scrollHost.Controls.Add(columns);
        _scrollHost.ResumeLayout();
    }

    private SectionCard CreateHpSpCard()
    {
        var card = new SectionCard("HP/SP & Ngưỡng hồi (Chỉ đồng bộ nếu thay đổi)", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 5,
            RowCount = 3,
            BackColor = Color.White
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));

        _txtBuyHp = CreateHpSpInput(_origBuyHp);
        _txtBuySp = CreateHpSpInput(_origBuySp);
        _txtThreshHp = CreateHpSpInput(_origThreshHp);
        _txtThreshSp = CreateHpSpInput(_origThreshSp);

        grid.Controls.Add(MakeSmallLabel("Số lượng mua:"), 0, 0);
        grid.Controls.Add(MakeSmallLabel("HP:"), 1, 0);
        grid.Controls.Add(_txtBuyHp, 2, 0);
        grid.Controls.Add(MakeSmallLabel("SP:"), 3, 0);
        grid.Controls.Add(_txtBuySp, 4, 0);

        grid.Controls.Add(MakeSmallLabel("Ngưỡng hồi (%):"), 0, 1);
        grid.Controls.Add(MakeSmallLabel("HP:"), 1, 1);
        grid.Controls.Add(_txtThreshHp, 2, 1);
        grid.Controls.Add(MakeSmallLabel("SP:"), 3, 1);
        grid.Controls.Add(_txtThreshSp, 4, 1);

        _lblHpSpChangedBadge = new Label
        {
            Text = "Giữ nguyên theo từng tiến trình (nhập số mới nếu muốn đồng bộ)",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Italic),
            Margin = new Padding(0, 4, 0, 0)
        };
        grid.Controls.Add(_lblHpSpChangedBadge, 0, 2);
        grid.SetColumnSpan(_lblHpSpChangedBadge, 5);

        card.Body.Controls.Add(grid);
        return card;
    }

    private TextBox CreateHpSpInput(string initialValue)
    {
        var txt = new TextBox
        {
            Text = initialValue,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 2, 8, 3),
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = HorizontalAlignment.Center
        };
        txt.TextChanged += (_, _) => UpdateHpSpHighlight();
        return txt;
    }

    private static Label MakeSmallLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 5, 4, 2)
        };
    }

    private HpSpSyncSpec BuildHpSpSyncSpec()
    {
        if (_txtBuyHp is null)
            return new HpSpSyncSpec(null, null, null, null);

        string bHp = _txtBuyHp.Text.Trim();
        string bSp = _txtBuySp.Text.Trim();
        string tHp = _txtThreshHp.Text.Trim();
        string tSp = _txtThreshSp.Text.Trim();

        return new HpSpSyncSpec(
            !string.IsNullOrEmpty(bHp) && !string.Equals(bHp, _origBuyHp, StringComparison.Ordinal) ? bHp : null,
            !string.IsNullOrEmpty(bSp) && !string.Equals(bSp, _origBuySp, StringComparison.Ordinal) ? bSp : null,
            !string.IsNullOrEmpty(tHp) && !string.Equals(tHp, _origThreshHp, StringComparison.Ordinal) ? tHp : null,
            !string.IsNullOrEmpty(tSp) && !string.Equals(tSp, _origThreshSp, StringComparison.Ordinal) ? tSp : null);
    }

    private void UpdateHpSpHighlight()
    {
        var spec = BuildHpSpSyncSpec();
        ApplyBoxHighlight(_txtBuyHp, spec.NewBuyHp is not null);
        ApplyBoxHighlight(_txtBuySp, spec.NewBuySp is not null);
        ApplyBoxHighlight(_txtThreshHp, spec.NewThresholdHp is not null);
        ApplyBoxHighlight(_txtThreshSp, spec.NewThresholdSp is not null);

        if (spec.HasAnyChange)
        {
            var changedParts = new List<string>();
            if (spec.NewBuyHp is not null) changedParts.Add($"Mua HP={spec.NewBuyHp}");
            if (spec.NewBuySp is not null) changedParts.Add($"Mua SP={spec.NewBuySp}");
            if (spec.NewThresholdHp is not null) changedParts.Add($"Ngưỡng HP={spec.NewThresholdHp}%");
            if (spec.NewThresholdSp is not null) changedParts.Add($"Ngưỡng SP={spec.NewThresholdSp}%");
            _lblHpSpChangedBadge.Text = $"• Sẽ đồng bộ: {string.Join(", ", changedParts)}";
            _lblHpSpChangedBadge.ForeColor = ThemeColors.Primary;
        }
        else
        {
            _lblHpSpChangedBadge.Text = "Giữ nguyên theo từng tiến trình (nhập số mới nếu muốn đồng bộ)";
            _lblHpSpChangedBadge.ForeColor = ThemeColors.TextSecondary;
        }
    }

    private static void ApplyBoxHighlight(TextBox txt, bool changed)
    {
        txt.BackColor = changed ? Color.FromArgb(239, 246, 255) : Color.White;
        txt.ForeColor = changed ? ThemeColors.PrimaryDark : ThemeColors.TextPrimary;
    }

    private SectionCard CreateSettingGroupCard(string title, List<UiaSettingCheckBoxInfo> items)
    {
        var card = new SectionCard(title, ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = items.Count,
            BackColor = Color.White
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            var initialState = item.IsChecked ? SettingCheckState.CheckedNormal : SettingCheckState.UncheckedNormal;
            var cb = new TriColorSettingCheckBox(
                item.DisplayName,
                item.NormalizedName,
                item.AutomationId,
                item.OrdinalIndex,
                initialState)
            {
                Dock = DockStyle.Top
            };
            cb.StateChanged += (_, _) => UpdateSummaryCounts();

            _checkBoxes.Add(cb);
            stack.Controls.Add(cb, 0, i);
        }

        card.Body.Controls.Add(stack);
        return card;
    }

    private static int ClassifySettingGroup(string norm)
    {
        string s = norm.ToLowerInvariant();

        // Nhóm 1: Điểm danh & Phúc lợi
        if (s.Contains("exp offline") || s.Contains("rương tàng long") || s.Contains("vận tiêu"))
            return 1;

        // Nhóm 3: Phúc thần & Buff EXP
        if (s.Contains("ngọc x2") || s.Contains("phúc thần") || s.Contains("túi ngọc") || s.Contains("ăn phù dị giới"))
            return 3;

        // Nhóm 2: Túi đồ & Vật phẩm tiêu hao
        if (s.Contains("set item") || s.Contains("đổi 4 loại") || s.Contains("xu vàng")
            || s.Contains("nạp ngựa") || s.Contains("hp/sp") || s.Contains("hp sp")
            || s.Contains("dị giới khi còn thời gian") || s.Contains("bán đồ"))
            return 2;

        // Nhóm 4: An toàn & Tự phục hồi kết nối
        if (s.Contains("login") || s.Contains("proxy") || s.Contains("gọi đội")
            || s.Contains("quân sư") || s.Contains("tổ đội") || s.Contains("kết bạn")
            || s.Contains("kênh toàn") || s.Contains("đồng bộ"))
            return 4;

        return 5;
    }

    private void ClearAllCheckBoxes()
    {
        foreach (var cb in _checkBoxes)
            cb.State = SettingCheckState.UncheckedNormal;
        UpdateSummaryCounts();
    }

    private void UpdateSummaryCounts()
    {
        int blue = _checkBoxes.Count(c => c.State == SettingCheckState.CheckedNormal);
        int redOn = _checkBoxes.Count(c => c.State == SettingCheckState.CheckedShift);
        int redOff = _checkBoxes.Count(c => c.State == SettingCheckState.UncheckedShift);

        _lblSummaryCounts.Text = redOff > 0
            ? $"Tick xanh: {blue} | Tick đỏ: {redOn} | Tắt Shift: {redOff}"
            : $"Tick xanh: {blue} | Tick đỏ (Shift): {redOn}";
    }

    private void OnCancelOrStopClicked()
    {
        if (_isSyncing)
        {
            _syncCts?.Cancel();
            _lblProgressStatus.Text = "Đang dừng quá trình đồng bộ hóa...";
            _lblProgressStatus.ForeColor = ThemeColors.Danger;
            return;
        }

        DialogResult = DialogResult.Cancel;
        Close();
    }

    private async Task ExecuteSyncAllAsync()
    {
        if (_isSyncing || _checkBoxes.Count == 0)
            return;

        var specs = _checkBoxes
            .Select(cb => new SettingSyncItemSpec(cb.DisplayName, cb.NormalizedName, cb.AutomationId, cb.OrdinalIndex, cb.State))
            .ToList();
        var hpSpSpec = BuildHpSpSyncSpec();
        bool syncSubAccounts = _chkSyncSubAccounts.Checked;
        bool closeAfter = _chkCloseAfterSync.Checked;

        int redCount = specs.Count(s => s.TargetState is SettingCheckState.CheckedShift or SettingCheckState.UncheckedShift);
        int blueCount = specs.Count(s => s.TargetState == SettingCheckState.CheckedNormal);

        _isSyncing = true;
        _syncCts?.Cancel();
        _syncCts = new CancellationTokenSource();
        CancellationToken ct = _syncCts.Token;

        SetUiBusyForSync(true);
        _progressBar.Maximum = _targets.Count * 2; // Nửa đầu: Đồng bộ Setting, nửa sau: Bấm F2 lưu cấu hình
        _progressBar.Value = 0;
        _txtVerifyLog.Clear();

        AppendLog($"=== Bắt đầu đồng bộ Setting Tự Động tới {_targets.Count} tiến trình (Xanh={blueCount}, Đỏ/Shift={redCount}, TK phụ={(syncSubAccounts ? "Có" : "Không")}, HP/SP={(hpSpSpec.HasAnyChange ? "Có" : "Giữ nguyên")}) ===");
        DebugLogger.Info($"[Setting Tổng] Bắt đầu đồng bộ {specs.Count} ô tiêu chuẩn (Xanh={blueCount}, Đỏ/Shift={redCount}, SubAcc={syncSubAccounts}, HpSpChanged={hpSpSpec.HasAnyChange}) tới {_targets.Count} tiến trình...");

        int delayMs = Math.Max(100, _getDelayMs());
        int fullMatchProcesses = 0;
        int partialOrErrorProcesses = 0;

        try
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var target = _targets[i];

                string stepMsg = $"Đang đồng bộ & kiểm tra [{i + 1}/{_targets.Count}] → PID {target.ProcessId} ({target.Title})...";
                _lblProgressStatus.Text = stepMsg;
                _lblProgressStatus.ForeColor = ThemeColors.Primary;
                _onMainStatus(stepMsg, ThemeColors.Primary);

                var verify = await UiAutomationHelper.SyncAndVerifySettingOnWindowAsync(
                    target.Hwnd,
                    target.ProcessId,
                    specs,
                    hpSpSpec,
                    syncSubAccounts,
                    closeAfterSync: closeAfter,
                    ct);

                _progressBar.Value = Math.Min(i + 1, _progressBar.Maximum);

                string accNote = syncSubAccounts && verify.AccountsSynced > 1 ? $" ({verify.AccountsSynced} TK trong team)" : string.Empty;

                if (!verify.OpenedSetting || !string.IsNullOrEmpty(verify.Error))
                {
                    partialOrErrorProcesses++;
                    string line = $"✗ [{i + 1}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): LỖI — {verify.Error}";
                    AppendLog(line);
                    DebugLogger.Error($"[Setting Tổng] {line}");
                }
                else if (verify.MismatchedNames.Count == 0)
                {
                    fullMatchProcesses++;
                    string line = $"✓ [{i + 1}/{_targets.Count}] PID={target.ProcessId} ({target.Title}){accNote}: KHỚP 100% ({verify.MatchedCount}/{verify.TotalExpected} ô, cập nhật {verify.AppliedChanges}).";
                    AppendLog(line);
                    DebugLogger.Info($"[Setting Tổng] {line}");
                }
                else
                {
                    partialOrErrorProcesses++;
                    string detailMismatch = string.Join("; ", verify.MismatchedNames.Take(4));
                    string line = $"⚠ [{i + 1}/{_targets.Count}] PID={target.ProcessId} ({target.Title}){accNote}: Khớp {verify.MatchedCount}/{verify.TotalExpected} ô — Lệch: {detailMismatch}";
                    AppendLog(line);
                    DebugLogger.Warn($"[Setting Tổng] {line}");
                }

                if (delayMs > 0 && i < _targets.Count - 1)
                    await Task.Delay(delayMs, ct);
            }

            // BƯỚC CUỐI: Tự động bấm F2 (Lưu Nhanh) cho tất cả các tiến trình rồi mới ngưng thao tác!
            AppendLog($"--- Đang tự động Lưu Nhanh (F2) cho {_targets.Count} tiến trình... ---");
            int savedOk = 0;
            for (int i = 0; i < _targets.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var target = _targets[i];
                string f2Msg = $"Đang Lưu Nhanh (F2) [{i + 1}/{_targets.Count}] → PID {target.ProcessId} ({target.Title})...";
                _lblProgressStatus.Text = f2Msg;
                _onMainStatus(f2Msg, ThemeColors.Primary);

                var (f2Ok, f2Method, f2Err) = await UiAutomationHelper.QuickSaveF2WindowAsync(target.Hwnd, target.ProcessId, ct);
                _progressBar.Value = Math.Min(_targets.Count + i + 1, _progressBar.Maximum);

                if (f2Ok)
                {
                    savedOk++;
                    DebugLogger.Info($"[Setting Tổng - F2] PID={target.ProcessId}: Đã lưu ({f2Method}).");
                }
                else
                {
                    AppendLog($"⚠ Lưu F2 PID={target.ProcessId} lỗi: {f2Err}");
                    DebugLogger.Warn($"[Setting Tổng - F2] PID={target.ProcessId}: Lỗi ({f2Err}).");
                }

                if (i < _targets.Count - 1)
                    await Task.Delay(Math.Min(delayMs, 350), ct);
            }

            AppendLog($"✓ Đã bấm Lưu Nhanh (F2) xong cho {savedOk}/{_targets.Count} tiến trình.");

            string finalMsg = partialOrErrorProcesses == 0
                ? $"Hoàn tất Setting Tự Động & Lưu F2: {fullMatchProcesses}/{_targets.Count} tiến trình KHỚP 100% (F2: {savedOk}/{_targets.Count})!"
                : $"Hoàn tất Setting Tự Động: {fullMatchProcesses}/{_targets.Count} khớp 100%, {partialOrErrorProcesses} lệch/lỗi (F2: {savedOk}/{_targets.Count}).";

            _lblProgressStatus.Text = finalMsg;
            _lblProgressStatus.ForeColor = partialOrErrorProcesses == 0 ? ThemeColors.Primary : ThemeColors.Danger;
            _onMainStatus(finalMsg, partialOrErrorProcesses == 0 ? ThemeColors.Primary : ThemeColors.Warning);
            AppendLog("=== " + finalMsg + " ===");
        }
        catch (OperationCanceledException)
        {
            string cancelMsg = "Đã dừng đồng bộ hóa Setting Tự Động giữa chừng.";
            _lblProgressStatus.Text = cancelMsg;
            _lblProgressStatus.ForeColor = ThemeColors.Warning;
            _onMainStatus(cancelMsg, ThemeColors.Warning);
            AppendLog("⚠ " + cancelMsg);
        }
        catch (Exception ex)
        {
            string errMsg = $"Lỗi ngoại lệ khi đồng bộ Setting Tự Động: {ex.Message}";
            _lblProgressStatus.Text = errMsg;
            _lblProgressStatus.ForeColor = ThemeColors.Danger;
            _onMainStatus(errMsg, ThemeColors.Danger);
            AppendLog("✗ " + errMsg);
        }
        finally
        {
            _isSyncing = false;
            SetUiBusyForSync(false);
        }
    }

    private void SetUiBusyForLoad(bool loading)
    {
        _btnReloadFromMaster.Enabled = !loading;
        _btnClearAll.Enabled = !loading;
        _btnSyncNow.Enabled = !loading;
        _scrollHost.Enabled = !loading;
    }

    private void SetUiBusyForSync(bool syncing)
    {
        _btnReloadFromMaster.Enabled = !syncing;
        _btnClearAll.Enabled = !syncing;
        _chkSyncSubAccounts.Enabled = !syncing;
        _chkCloseAfterSync.Enabled = !syncing;
        _btnSyncNow.Enabled = !syncing;
        _scrollHost.Enabled = !syncing;

        if (syncing)
        {
            _btnCancel.Text = "⏹ Dừng";
            _btnCancel.BackColor = ThemeColors.Danger;
            _btnCancel.ForeColor = Color.White;
            _btnCancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
        }
        else
        {
            _btnCancel.Text = "✕ Đóng / Hủy";
            _btnCancel.BackColor = ThemeColors.SecondaryBtnBg;
            _btnCancel.ForeColor = ThemeColors.TextPrimary;
            _btnCancel.FlatAppearance.MouseOverBackColor = ThemeColors.SecondaryBtnHover;
        }
    }

    private void AppendLog(string line)
    {
        if (IsDisposed)
            return;

        _txtVerifyLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
    }
}
