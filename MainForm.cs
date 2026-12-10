using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using BotManager.Models;
using BotManager.Services;
using BotManager.UI;

namespace BotManager;

public sealed class MainForm : Form
{
    private static readonly string AppVersion = UpdateService.GetCurrentVersionTag();
    private const int MaxUiDebugLines = 400;
    private const int DefaultWindowDelayMs = 700;
    private const int DefaultLogAllDelaySec = 20;

    private readonly LauncherService _launcherService = new();
    private readonly ProcessWindowScanner _windowScanner = new();
    private readonly WindowController _windowController = new();
    private readonly ConfigBankService _configBankService = new();
    private MirrorControlService _mirrorService = null!;

    private CancellationTokenSource? _autoFindCts;
    private CancellationTokenSource? _launchCts;
    private CancellationTokenSource? _inputCts;
    private CancellationTokenSource? _scheduleCts;

    private List<WindowInfo> _allWindows = [];
    private List<WindowInfo> _filteredWindows = [];
    private List<string> _configBankFiles = [];
    private List<string> _manualSwapConfigFiles = [];
    private List<RotationScheduleSlot> _rotationSlots = [];
    private readonly Queue<string> _debugLogLines = new();
    private bool _isBindingGrid;
    private bool _isControlling;
    private bool _isRotationArmed;
    private bool _isSwapExecuting;
    private RotationScheduleSlot? _nextRotationSlot;
    private DateTime? _activeScheduleRunAt;
    private string _activeScheduleStepText = string.Empty;
    private readonly Dictionary<IntPtr, ControlOverlayForm> _overlays = [];
    private readonly System.Windows.Forms.Timer _overlayTimer = new() { Interval = 150 };
    private readonly System.Windows.Forms.Timer _scheduleTimer = new() { Interval = 1000 };

    // Header update controls
    private Button _btnCheckUpdate = null!;
    private Label _lblUpdateNotice = null!;

    // Khu vực 1: Khởi chạy ứng dụng
    private TextBox _txtExePath = null!;
    private Button _btnBrowseExe = null!;
    private Button _btnAutoFindExe = null!;
    private NumericUpDown _numLaunchCount = null!;
    private NumericUpDown _numLaunchDelay = null!;
    private Button _btnStartLaunch = null!;
    private Button _btnStopLaunch = null!;
    private ProgressBar _launchProgress = null!;

    // Khu vực 2: Tiến trình & Danh sách cửa sổ
    private Button _btnScanProcesses = null!;
    private Button _btnSelectAll = null!;
    private Button _btnUnselectAll = null!;
    private Button _btnToggleControl = null!;
    private CheckBox _chkOnlyAllaAi = null!;
    private ModernDataGridView _gridWindows = null!;

    // Khu vực 3: Điều khiển cửa sổ (gọn, hiện đại)
    private ComboBox _cmbWindowSizePreset = null!;
    private NumericUpDown _numCustomW = null!;
    private NumericUpDown _numCustomH = null!;
    private Label _lblCustomSizeX = null!;
    private Button _btnApplyWindowSize = null!;
    private Button _btnArrangeCascade = null!;

    private NumericUpDown _numWindowDelayMs = null!;
    private NumericUpDown _numLogAllDelaySec = null!;

    // Config Bank (.ini)
    private TextBox _txtConfigBankDir = null!;
    private Button _btnBrowseConfigBank = null!;
    private Button _btnScanConfigBank = null!;
    private Label _lblConfigBankCount = null!;

    // Các nút mô phỏng trọng tâm của Alla AI
    private Button _btnAllaLogAll = null!;
    private Button _btnAllaDisAll = null!;
    private Button _btnAllaStartTrain = null!;
    private Button _btnAllaStopTrain = null!;
    private Button _btnAllaLoadConfig = null!;
    private Button _btnAllaSpecial = null!;
    private Button _btnAllaAllMenu = null!;
    private Button _btnAllaSettingAuto = null!;
    private Button _btnAllaQuickSaveF2 = null!;
    private Button _btnAllaShop = null!;
    private Label _lblAllaHint = null!;

    // Khu vực 4: Tự động Thay Team theo lịch trình (Chế độ Luân phiên / Chế độ Thủ công)
    private RadioButton _radModeRotation = null!;
    private RadioButton _radModeManual = null!;
    private Label _lblScheduleFlowSummary = null!;
    private Panel _panelRotationMode = null!;
    private Panel _panelManualMode = null!;

    // Controls Chế độ Luân phiên
    private ComboBox _cmbRotHour = null!;
    private ComboBox _cmbRotMinute = null!;
    private TextBox _txtRotConfigBankDir = null!;
    private Button _btnBrowseRotDir = null!;
    private Button _btnAddRotSlot = null!;
    private Button _btnRemoveRotSlot = null!;
    private Button _btnToggleRotation = null!;
    private CheckBox _chkRotUseSpecial = null!;
    private NumericUpDown _numRotSpecialCount = null!;
    private ModernDataGridView _gridRotationSlots = null!;

    // Controls Chế độ Thủ công
    private TextBox _txtManualConfigBankDir = null!;
    private Button _btnBrowseManualDir = null!;
    private Button _btnScanManualDir = null!;
    private Label _lblManualConfigCount = null!;
    private Button _btnRunManualSwap = null!;
    private CheckBox _chkManualUseSpecial = null!;
    private NumericUpDown _numManualSpecialCount = null!;

    // Debug Tab
    private TextBox _txtDebugLog = null!;
    private Button _btnProbeUiaButtons = null!;
    private Button _btnCopyDebugLog = null!;
    private Button _btnClearDebugLog = null!;
    private Button _btnOpenLogFolder = null!;

    // Status bar
    private Label _lblStatus = null!;
    private Label _lblScheduleCountdown = null!;

    public MainForm()
    {
        InitializeWindow();
        BuildLayout();
        _mirrorService = new MirrorControlService(this);
        _mirrorService.ConfigureDelayProvider(() => (int)_numWindowDelayMs.Value);
        _mirrorService.StatusChanged += (msg, col) => SetStatus(msg, col);
        _mirrorService.ModeChanged += OnMirrorModeChanged;
        WireEvents();
        DebugLogger.EntryLogged += OnDebugEntryLogged;

        Shown += async (_, _) =>
        {
            DebugLogger.Info($"Khởi động Bot Manager {AppVersion} | OS={Environment.OSVersion} | Admin={IsRunningAsAdministrator()} | BaseDir={AppContext.BaseDirectory}");
            RefreshProcessGrid();
            TryLoadSavedConfigBankPath();
            TryLoadSavedManualConfigBankPath();
            TryLoadSavedRotationSlots();
            _ = CheckUpdateSilentlyOnStartupAsync();
            if (!TryLoadSavedExePath())
            {
                await StartAutoFindExeAsync();
            }
        };

        FormClosing += (_, _) =>
        {
            DebugLogger.EntryLogged -= OnDebugEntryLogged;
            _mirrorService.Dispose();
            _overlayTimer.Stop();
            _scheduleTimer.Stop();
            ClearAllOverlays();
            _autoFindCts?.Cancel();
            _launchCts?.Cancel();
            _inputCts?.Cancel();
            _scheduleCts?.Cancel();
        };
    }

    private void InitializeWindow()
    {
        Text = $"Bot Manager {AppVersion}";
        Size = new Size(1260, 860);
        MinimumSize = new Size(640, 520);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.25f);
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Icon = SystemIcons.Application;
        AutoScroll = true;
    }

    private void BuildLayout()
    {
        var header = BuildHeaderBar();
        var statusBar = BuildStatusBar();
        var scheduleContainer = BuildScheduleContainer();

        var mainSplit = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 8),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = ThemeColors.PageBackground
        };
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        mainSplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        mainSplit.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // CỘT TRÁI (có cuộn lăn khi thu nhỏ): Khởi chạy + Quét tiến trình
        var leftScrollPanel = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Margin = new Padding(0, 0, 8, 0)
        };

        var leftLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(430, 560),
            ColumnCount = 1,
            RowCount = 2
        };
        leftLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var launchCard = BuildLaunchSection();
        var processCard = BuildProcessScannerSection();
        processCard.MinimumSize = new Size(430, 265);

        leftLayout.Controls.Add(launchCard, 0, 0);
        leftLayout.Controls.Add(processCard, 0, 1);
        leftScrollPanel.Controls.Add(leftLayout);

        // CỘT PHẢI (có cuộn lăn khi thu nhỏ): Điều khiển cửa sổ
        var rightScrollPanel = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Margin = new Padding(0)
        };

        var controlCard = BuildWindowControlSection();
        controlCard.MinimumSize = new Size(340, 260);
        rightScrollPanel.Controls.Add(controlCard);

        mainSplit.Controls.Add(leftScrollPanel, 0, 0);
        mainSplit.Controls.Add(rightScrollPanel, 1, 0);

        Controls.Add(mainSplit);
        Controls.Add(scheduleContainer);
        Controls.Add(statusBar);
        Controls.Add(header);
    }

    private Panel BuildHeaderBar()
    {
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(16, 8, 16, 8)
        };

        var lblTitle = new Label
        {
            Text = "Bot Manager",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true
        };

        var lblVersion = new Label
        {
            Text = AppVersion,
            AutoSize = true,
            BackColor = Color.FromArgb(30, 58, 138),
            ForeColor = Color.FromArgb(219, 234, 254),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(7, 3, 7, 3)
        };

        _btnCheckUpdate = new Button
        {
            Text = "⬆ Cập nhật",
            AutoSize = true,
            Height = 25,
            BackColor = ThemeColors.PrimaryDark,
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(9, 2, 9, 2),
            UseVisualStyleBackColor = false
        };
        _btnCheckUpdate.FlatAppearance.BorderSize = 0;
        _btnCheckUpdate.FlatAppearance.MouseOverBackColor = ThemeColors.Primary;

        _lblUpdateNotice = new Label
        {
            Text = string.Empty,
            Visible = false,
            AutoSize = true,
            BackColor = ThemeColors.PrimaryDark,
            ForeColor = Color.FromArgb(219, 234, 254),
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(8, 3, 8, 3)
        };

        header.Controls.Add(lblTitle);
        header.Controls.Add(lblVersion);
        header.Controls.Add(_btnCheckUpdate);
        header.Controls.Add(_lblUpdateNotice);

        void LayoutHeaderItems()
        {
            int x = 16;
            lblTitle.Location = new Point(x, (header.Height - lblTitle.Height) / 2);
            x += lblTitle.Width + 10;
            lblVersion.Location = new Point(x, (header.Height - lblVersion.Height) / 2);
            x += lblVersion.Width + 10;
            _btnCheckUpdate.Location = new Point(x, (header.Height - _btnCheckUpdate.Height) / 2);
            x += _btnCheckUpdate.Width + 8;
            _lblUpdateNotice.Location = new Point(x, (header.Height - _lblUpdateNotice.Height) / 2);
        }

        header.Layout += (_, _) => LayoutHeaderItems();
        _lblUpdateNotice.TextChanged += (_, _) => LayoutHeaderItems();
        return header;
    }

    private Panel BuildStatusBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            BackColor = Color.White,
            Padding = new Padding(14, 0, 14, 0)
        };

        var topLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Trạng thái: Sẵn sàng",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _lblScheduleCountdown = new Label
        {
            Dock = DockStyle.Right,
            Width = 370,
            Text = "Lịch hẹn: Không có",
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleRight
        };

        bar.Controls.Add(_lblStatus);
        bar.Controls.Add(_lblScheduleCountdown);
        bar.Controls.Add(topLine);
        return bar;
    }

    private Panel BuildScheduleContainer()
    {
        var wrapper = new Panel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.PageBackground,
            Padding = new Padding(12, 0, 12, 8)
        };

        var card = new SectionCard("4. TỰ ĐỘNG THAY TEAM THEO LỊCH TRÌNH", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0)
        };

        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Hàng chọn 1 trong 2 chế độ: Luân phiên | Thủ công
        var modeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        _radModeRotation = new RadioButton
        {
            Text = "Chế độ Luân phiên (Hẹn giờ vòng lặp A → B → C → A)",
            Checked = true,
            AutoSize = true,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.Primary,
            Margin = new Padding(4, 4, 16, 2)
        };

        _radModeManual = new RadioButton
        {
            Text = "Chế độ Thủ công (Chạy ngay, không hẹn giờ)",
            AutoSize = true,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            Margin = new Padding(0, 4, 14, 2)
        };

        _lblScheduleFlowSummary = new Label
        {
            Text = $"Quy trình: 1. Dừng Train → Chờ 1p → 2. Dis All → 3. Tải Config Bank → 4. Log All ({DefaultLogAllDelaySec}s/app) [+ 5. Đặc biệt nếu mốc có chọn]",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Italic),
            Margin = new Padding(0, 6, 0, 0)
        };

        modeRow.Controls.Add(MakeFieldLabel("Chế độ:"));
        modeRow.Controls.Add(_radModeRotation);
        modeRow.Controls.Add(_radModeManual);
        modeRow.Controls.Add(_lblScheduleFlowSummary);
        outer.Controls.Add(modeRow, 0, 0);

        // === PANEL 1: CHẾ ĐỘ LUÂN PHIÊN ===
        _panelRotationMode = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(0)
        };

        var rotLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3
        };
        rotLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Thanh thêm mốc luân phiên
        var rotBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            ColumnCount = 9,
            Margin = new Padding(0, 0, 0, 4)
        };
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // Label Giờ
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58)); // Hour
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // :
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58)); // Minute
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); // Dir TextBox
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96)); // Browse
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92)); // Add
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76)); // Remove
        rotBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 118)); // Toggle Bật/Hủy

        _cmbRotHour = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 3, 2, 0)
        };
        for (int h = 0; h <= 24; h++)
            _cmbRotHour.Items.Add(h.ToString("00"));
        _cmbRotHour.SelectedIndex = DateTime.Now.Hour;

        _cmbRotMinute = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Dock = DockStyle.Fill,
            Margin = new Padding(2, 3, 6, 0)
        };
        for (int m = 0; m <= 60; m++)
            _cmbRotMinute.Items.Add(m.ToString("00"));
        _cmbRotMinute.SelectedIndex = DateTime.Now.Minute;

        _txtRotConfigBankDir = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn hoặc kéo thả thư mục Config Bank (các mốc phải khác nhau)...",
            AllowDrop = true,
            Margin = new Padding(0, 3, 6, 0)
        };

        _btnBrowseRotDir = ButtonStyler.CreateSecondary("Chọn thư mục", 28);
        _btnBrowseRotDir.Dock = DockStyle.Fill;
        _btnBrowseRotDir.Margin = new Padding(0, 1, 4, 1);

        _btnAddRotSlot = ButtonStyler.CreatePrimary("➕ Thêm lịch", 28);
        _btnAddRotSlot.Dock = DockStyle.Fill;
        _btnAddRotSlot.Margin = new Padding(0, 1, 4, 1);

        _btnRemoveRotSlot = ButtonStyler.CreateSecondary("🗑 Xóa", 28);
        _btnRemoveRotSlot.Dock = DockStyle.Fill;
        _btnRemoveRotSlot.Margin = new Padding(0, 1, 6, 1);

        _btnToggleRotation = ButtonStyler.CreateSuccess("▶ Bật hẹn giờ", 28);
        _btnToggleRotation.Dock = DockStyle.Fill;
        _btnToggleRotation.Margin = new Padding(0, 1, 0, 1);

        rotBar.Controls.Add(MakeFieldLabel("Giờ (24h):"), 0, 0);
        rotBar.Controls.Add(_cmbRotHour, 1, 0);
        rotBar.Controls.Add(MakeFieldLabel(":"), 2, 0);
        rotBar.Controls.Add(_cmbRotMinute, 3, 0);
        rotBar.Controls.Add(_txtRotConfigBankDir, 4, 0);
        rotBar.Controls.Add(_btnBrowseRotDir, 5, 0);
        rotBar.Controls.Add(_btnAddRotSlot, 6, 0);
        rotBar.Controls.Add(_btnRemoveRotSlot, 7, 0);
        rotBar.Controls.Add(_btnToggleRotation, 8, 0);

        // Tùy chọn Đặc biệt riêng cho từng mốc lịch (mặc định tắt lại sau khi thêm lịch)
        var rotSpecialRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 4)
        };

        _chkRotUseSpecial = new CheckBox
        {
            Text = "Có bấm 'Đặc biệt' cho mốc này",
            Checked = false,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(146, 64, 14),
            Margin = new Padding(0, 4, 6, 0)
        };

        _numRotSpecialCount = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 100,
            Value = 3,
            Width = 54,
            Enabled = false,
            Margin = new Padding(0, 1, 10, 0)
        };

        rotSpecialRow.Controls.Add(_chkRotUseSpecial);
        rotSpecialRow.Controls.Add(MakeFieldLabel("SL tiến trình:"));
        rotSpecialRow.Controls.Add(_numRotSpecialCount);
        rotSpecialRow.Controls.Add(new Label
        {
            Text = "(Mặc định tự tắt sau khi bấm 'Thêm lịch' — chỉ áp dụng riêng cho mốc có chọn)",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Italic),
            Margin = new Padding(0, 5, 0, 0)
        });

        _gridRotationSlots = new ModernDataGridView
        {
            Dock = DockStyle.Top,
            Height = 82
        };
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotOrder",
            HeaderText = "#",
            Width = 34,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotTime",
            HeaderText = "Giờ chạy (24h)",
            Width = 96,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotDir",
            HeaderText = "Thư mục Config Bank (phải khác nhau)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 200,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotCount",
            HeaderText = "Số file .ini",
            Width = 78,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotSpecial",
            HeaderText = "Đặc biệt",
            Width = 92,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotStatus",
            HeaderText = "Trạng thái",
            Width = 155,
            ReadOnly = true
        });

        rotLayout.Controls.Add(rotBar, 0, 0);
        rotLayout.Controls.Add(rotSpecialRow, 0, 1);
        rotLayout.Controls.Add(_gridRotationSlots, 0, 2);
        _panelRotationMode.Controls.Add(rotLayout);

        // === PANEL 2: CHẾ ĐỘ THỦ CÔNG ===
        _panelManualMode = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Visible = false,
            Margin = new Padding(0)
        };

        var manualLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 2,
            Margin = new Padding(0)
        };
        manualLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var manualBar = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 6,
            Margin = new Padding(0, 2, 0, 4)
        };
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        manualBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));

        _txtManualConfigBankDir = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn hoặc kéo thả thư mục Config Bank cần nạp khi Thay Team thủ công...",
            AllowDrop = true,
            Margin = new Padding(4, 4, 6, 0)
        };

        _btnBrowseManualDir = ButtonStyler.CreateSecondary("Chọn thư mục", 29);
        _btnBrowseManualDir.Dock = DockStyle.Fill;
        _btnBrowseManualDir.Margin = new Padding(0, 1, 4, 1);

        _btnScanManualDir = ButtonStyler.CreateSecondary("Quét .ini", 29);
        _btnScanManualDir.Dock = DockStyle.Fill;
        _btnScanManualDir.Margin = new Padding(0, 1, 6, 1);

        _lblManualConfigCount = new Label
        {
            Text = "0 file .ini",
            AutoSize = true,
            BackColor = Color.FromArgb(226, 232, 240),
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(8, 6, 8, 6),
            Margin = new Padding(0, 2, 8, 0)
        };

        _btnRunManualSwap = ButtonStyler.CreateSuccess("▶ Tiến hành ngay (4 bước)", 30);
        _btnRunManualSwap.Dock = DockStyle.Fill;
        _btnRunManualSwap.Margin = new Padding(0, 1, 0, 1);

        manualBar.Controls.Add(MakeFieldLabel("Config Bank mới:"), 0, 0);
        manualBar.Controls.Add(_txtManualConfigBankDir, 1, 0);
        manualBar.Controls.Add(_btnBrowseManualDir, 2, 0);
        manualBar.Controls.Add(_btnScanManualDir, 3, 0);
        manualBar.Controls.Add(_lblManualConfigCount, 4, 0);
        manualBar.Controls.Add(_btnRunManualSwap, 5, 0);

        var manualSpecialRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 2)
        };

        _chkManualUseSpecial = new CheckBox
        {
            Text = "Có bấm 'Đặc biệt' sau khi Log All",
            Checked = false,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(146, 64, 14),
            Margin = new Padding(0, 4, 6, 0)
        };

        _numManualSpecialCount = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 100,
            Value = 3,
            Width = 54,
            Enabled = false,
            Margin = new Padding(0, 1, 10, 0)
        };

        manualSpecialRow.Controls.Add(_chkManualUseSpecial);
        manualSpecialRow.Controls.Add(MakeFieldLabel("SL tiến trình:"));
        manualSpecialRow.Controls.Add(_numManualSpecialCount);

        manualLayout.Controls.Add(manualBar, 0, 0);
        manualLayout.Controls.Add(manualSpecialRow, 0, 1);
        _panelManualMode.Controls.Add(manualLayout);

        outer.Controls.Add(_panelRotationMode, 0, 1);
        outer.Controls.Add(_panelManualMode, 0, 2);

        card.Body.Controls.Add(outer);
        wrapper.Controls.Add(card);
        return wrapper;
    }

    private SectionCard BuildLaunchSection()
    {
        var card = new SectionCard("1. KHỞI CHẠY ỨNG DỤNG", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 6
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        layout.Controls.Add(new Label
        {
            Text = "Đường dẫn file thực thi (.exe):",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);

        var pathRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 8)
        };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));

        _txtExePath = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn, kéo thả hoặc nhập đường dẫn file cần thực thi...",
            AllowDrop = true,
            Margin = new Padding(0, 3, 6, 0)
        };
        _btnBrowseExe = ButtonStyler.CreateSecondary("Chọn...", 28);
        _btnBrowseExe.Dock = DockStyle.Fill;
        _btnBrowseExe.Margin = new Padding(0, 1, 4, 1);

        _btnAutoFindExe = ButtonStyler.CreateSecondary("Tìm lại", 28);
        _btnAutoFindExe.Dock = DockStyle.Fill;
        _btnAutoFindExe.Margin = new Padding(0, 1, 0, 1);

        pathRow.Controls.Add(_txtExePath, 0, 0);
        pathRow.Controls.Add(_btnBrowseExe, 1, 0);
        pathRow.Controls.Add(_btnAutoFindExe, 2, 0);
        layout.Controls.Add(pathRow, 0, 1);

        var spinRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            ColumnCount = 4,
            Margin = new Padding(0, 0, 0, 8)
        };
        spinRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        spinRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        spinRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        spinRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _numLaunchCount = CreateNumeric(1, 100, 10);
        _numLaunchDelay = CreateNumeric(0, 120, 5);

        spinRow.Controls.Add(MakeFieldLabel("Số lượng:"), 0, 0);
        spinRow.Controls.Add(_numLaunchCount, 1, 0);
        spinRow.Controls.Add(MakeFieldLabel("Độ trễ (giây):"), 2, 0);
        spinRow.Controls.Add(_numLaunchDelay, 3, 0);
        layout.Controls.Add(spinRow, 0, 2);

        var btnRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 6)
        };
        btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        btnRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

        _btnStartLaunch = ButtonStyler.CreatePrimary("▶ Bắt đầu mở", 34);
        _btnStartLaunch.Dock = DockStyle.Fill;
        _btnStartLaunch.Margin = new Padding(0, 0, 5, 0);

        _btnStopLaunch = ButtonStyler.CreateWarning("⏹ Dừng", 34);
        _btnStopLaunch.Dock = DockStyle.Fill;
        _btnStopLaunch.Margin = new Padding(5, 0, 0, 0);
        _btnStopLaunch.Enabled = false;

        btnRow.Controls.Add(_btnStartLaunch, 0, 0);
        btnRow.Controls.Add(_btnStopLaunch, 1, 0);
        layout.Controls.Add(btnRow, 0, 3);

        _launchProgress = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 8,
            Style = ProgressBarStyle.Continuous,
            Value = 0,
            Margin = new Padding(0, 2, 0, 6)
        };
        layout.Controls.Add(_launchProgress, 0, 4);

        // Hàng 5: Kích cỡ & Xếp chồng cửa sổ (gộp gọn vào Khu vực 1)
        var sizeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0),
            Margin = new Padding(0, 2, 0, 0)
        };

        _cmbWindowSizePreset = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 128,
            Margin = new Padding(0, 2, 6, 0)
        };
        _cmbWindowSizePreset.Items.AddRange(
        [
            "1800 × 800",
            "1920 × 1080",
            "1600 × 900",
            "1280 × 720",
            "Toàn màn hình",
            "Tùy chọn (W × H)..."
        ]);
        _cmbWindowSizePreset.SelectedIndex = 0;

        _numCustomW = CreateNumeric(200, 7680, 1800, 58);
        _numCustomH = CreateNumeric(150, 4320, 800, 58);
        _lblCustomSizeX = MakeFieldLabel("×");
        _numCustomW.Visible = false;
        _numCustomH.Visible = false;
        _lblCustomSizeX.Visible = false;

        _btnApplyWindowSize = MakeCompactControlButton("Áp dụng size", ThemeColors.Primary, Color.White, ThemeColors.PrimaryHover);
        _btnArrangeCascade = MakeCompactControlButton("❐ Xếp chồng", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);

        sizeRow.Controls.Add(MakeFieldLabel("Kích cỡ:"));
        sizeRow.Controls.Add(_cmbWindowSizePreset);
        sizeRow.Controls.Add(_numCustomW);
        sizeRow.Controls.Add(_lblCustomSizeX);
        sizeRow.Controls.Add(_numCustomH);
        sizeRow.Controls.Add(_btnApplyWindowSize);
        sizeRow.Controls.Add(_btnArrangeCascade);
        layout.Controls.Add(sizeRow, 0, 5);

        card.Body.Controls.Add(layout);
        return card;
    }

    private SectionCard BuildProcessScannerSection()
    {
        var card = new SectionCard("2. CHỌN TIẾN TRÌNH ĐỂ ĐIỀU KHIỂN", ThemeColors.Primary, fillBody: true)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 6)
        };

        _btnScanProcesses = ButtonStyler.CreatePrimary("🔍 Quét lại", 29);
        _btnScanProcesses.AutoSize = true;
        _btnScanProcesses.Padding = new Padding(8, 0, 8, 0);
        _btnScanProcesses.Margin = new Padding(0, 2, 6, 2);

        _btnSelectAll = ButtonStyler.CreateSecondary("Chọn tất cả", 29);
        _btnSelectAll.AutoSize = true;
        _btnSelectAll.Padding = new Padding(8, 0, 8, 0);
        _btnSelectAll.Margin = new Padding(0, 2, 6, 2);

        _btnUnselectAll = ButtonStyler.CreateSecondary("Bỏ chọn tất cả", 29);
        _btnUnselectAll.AutoSize = true;
        _btnUnselectAll.Padding = new Padding(8, 0, 8, 0);
        _btnUnselectAll.Margin = new Padding(0, 2, 6, 2);

        _btnToggleControl = ButtonStyler.CreateSuccess("▶ Điều khiển", 29);
        _btnToggleControl.AutoSize = true;
        _btnToggleControl.Padding = new Padding(10, 0, 10, 0);
        _btnToggleControl.Margin = new Padding(0, 2, 8, 2);

        _chkOnlyAllaAi = new CheckBox
        {
            Text = "Chỉ hiện Alla AI",
            AutoSize = true,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            Margin = new Padding(0, 7, 0, 2)
        };

        toolbar.Controls.Add(_btnScanProcesses);
        toolbar.Controls.Add(_btnSelectAll);
        toolbar.Controls.Add(_btnUnselectAll);
        toolbar.Controls.Add(_btnToggleControl);
        toolbar.Controls.Add(_chkOnlyAllaAi);

        _gridWindows = new ModernDataGridView
        {
            Dock = DockStyle.Fill
        };

        _gridWindows.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "ColSelect",
            HeaderText = "Chọn",
            Width = 50,
            Resizable = DataGridViewTriState.False,
            ReadOnly = false
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColProcess",
            HeaderText = "Tiến trình (.exe)",
            Width = 125,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColPid",
            HeaderText = "PID",
            Width = 60,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColStatus",
            HeaderText = "Trạng thái",
            Width = 122,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColTitle",
            HeaderText = "Tiêu đề cửa sổ",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 120,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColGeometry",
            HeaderText = "Vị trí / Kích thước",
            Width = 140,
            ReadOnly = true
        });

        card.Body.Controls.Add(_gridWindows);
        card.Body.Controls.Add(toolbar);
        return card;
    }

    private SectionCard BuildWindowControlSection()
    {
        var card = new SectionCard("3. ĐIỀU KHIỂN BOT", ThemeColors.Primary, fillBody: true)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };
        card.Body.AutoScroll = true;

        // VÙNG A: Cài đặt Delay giữa các tiến trình & Log All (giây)
        var topActionRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 2)
        };

        _numWindowDelayMs = CreateNumeric(0, 60000, DefaultWindowDelayMs, 62);
        _numLogAllDelaySec = CreateNumeric(1, 300, DefaultLogAllDelaySec, 52);

        topActionRow.Controls.Add(MakeFieldLabel("Delay (ms):"));
        topActionRow.Controls.Add(_numWindowDelayMs);
        topActionRow.Controls.Add(MakeFieldLabel("Log All (s):"));
        topActionRow.Controls.Add(_numLogAllDelaySec);

        // VÙNG C: Thư mục Config Bank (.ini)
        var configBankRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 5,
            Margin = new Padding(0, 0, 0, 2)
        };
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _txtConfigBankDir = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn hoặc kéo thả thư mục Config Bank (.ini)...",
            AllowDrop = true,
            Margin = new Padding(4, 2, 5, 0)
        };

        _btnBrowseConfigBank = ButtonStyler.CreateSecondary("Chọn thư mục", 25);
        _btnBrowseConfigBank.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnBrowseConfigBank.Dock = DockStyle.Fill;
        _btnBrowseConfigBank.Margin = new Padding(0, 1, 4, 1);

        _btnScanConfigBank = ButtonStyler.CreateSecondary("Quét .ini", 25);
        _btnScanConfigBank.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnScanConfigBank.Dock = DockStyle.Fill;
        _btnScanConfigBank.Margin = new Padding(0, 1, 5, 1);

        _lblConfigBankCount = new Label
        {
            Text = "0 file .ini",
            AutoSize = true,
            BackColor = Color.FromArgb(226, 232, 240),
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(6, 4, 6, 4),
            Margin = new Padding(0, 2, 0, 0)
        };

        configBankRow.Controls.Add(MakeFieldLabel("Config Bank:"), 0, 0);
        configBankRow.Controls.Add(_txtConfigBankDir, 1, 0);
        configBankRow.Controls.Add(_btnBrowseConfigBank, 2, 0);
        configBankRow.Controls.Add(_btnScanConfigBank, 3, 0);
        configBankRow.Controls.Add(_lblConfigBankCount, 4, 0);

        // VÙNG D: 2 Tab trọng tâm (Điều khiển Alla AI | Nhật ký Debug)
        var tabs = new TabControl
        {
            Dock = DockStyle.Top,
            Height = 206,
            Font = new Font("Segoe UI", 8.75f)
        };

        tabs.TabPages.Add(BuildAllaAiControlTab());
        tabs.TabPages.Add(BuildDebugLogTab());

        // Trong WinForms, Dock=Top xếp từ dưới lên theo thứ tự Add
        card.Body.Controls.Add(tabs);
        card.Body.Controls.Add(MakeDivider());
        card.Body.Controls.Add(configBankRow);
        card.Body.Controls.Add(MakeDivider());
        card.Body.Controls.Add(topActionRow);
        return card;
    }

    private static Button MakeCompactControlButton(string text, Color backColor, Color foreColor, Color hoverColor, bool hasBorder = false)
    {
        var btn = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 26,
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(6, 0, 6, 0),
            Margin = new Padding(0, 1, 4, 2),
            UseVisualStyleBackColor = false
        };
        btn.FlatAppearance.BorderSize = hasBorder ? 1 : 0;
        if (hasBorder)
            btn.FlatAppearance.BorderColor = ThemeColors.Border;
        btn.FlatAppearance.MouseOverBackColor = hoverColor;
        return btn;
    }

    private static Panel MakeDivider()
    {
        return new Panel
        {
            Dock = DockStyle.Top,
            Height = 1,
            BackColor = ThemeColors.Border,
            Margin = new Padding(0, 4, 0, 6)
        };
    }

    private TabPage BuildAllaAiControlTab()
    {
        var page = new TabPage("🎮 Điều khiển Alla AI")
        {
            BackColor = Color.White,
            Padding = new Padding(8, 6, 8, 6),
            AutoScroll = true
        };

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Hàng 1: Log All | Dis All | Chạy Train | Dừng Train (gọn, vừa khít)
        var mainButtonsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 4,
            Margin = new Padding(0, 2, 0, 6)
        };
        mainButtonsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        mainButtonsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        mainButtonsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        mainButtonsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

        _btnAllaLogAll = MakeCoreAllaButton($"Log All ({DefaultLogAllDelaySec}s)", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaDisAll = MakeCoreAllaButton("Dis All", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaStartTrain = MakeCoreAllaButton("Chạy Train", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaStopTrain = MakeCoreAllaButton("Dừng Train", Color.FromArgb(254, 242, 242), ThemeColors.Danger);

        _btnAllaLogAll.Margin = new Padding(0, 0, 4, 0);
        _btnAllaDisAll.Margin = new Padding(2, 0, 4, 0);
        _btnAllaStartTrain.Margin = new Padding(2, 0, 4, 0);
        _btnAllaStopTrain.Margin = new Padding(2, 0, 0, 0);

        mainButtonsGrid.Controls.Add(_btnAllaLogAll, 0, 0);
        mainButtonsGrid.Controls.Add(_btnAllaDisAll, 1, 0);
        mainButtonsGrid.Controls.Add(_btnAllaStartTrain, 2, 0);
        mainButtonsGrid.Controls.Add(_btnAllaStopTrain, 3, 0);
        panel.Controls.Add(mainButtonsGrid, 0, 0);

        // Hàng 2: Nút Tải (Nạp Config Bank tuần tự) | Nút Đặc biệt (15 Acc + Nhận quà & Vận tiêu + PBĐ 2x)
        var secondRowGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 6)
        };
        secondRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
        secondRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));

        _btnAllaLoadConfig = ButtonStyler.CreatePrimary("📂 Tải — Nạp Config Bank tuần tự", 32);
        _btnAllaLoadConfig.Dock = DockStyle.Fill;
        _btnAllaLoadConfig.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _btnAllaLoadConfig.Margin = new Padding(0, 0, 4, 0);

        _btnAllaSpecial = MakeCoreAllaButton("⭐ Đặc biệt (15 Acc + PBĐ)", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaSpecial.Margin = new Padding(2, 0, 0, 0);

        secondRowGrid.Controls.Add(_btnAllaLoadConfig, 0, 0);
        secondRowGrid.Controls.Add(_btnAllaSpecial, 1, 0);
        panel.Controls.Add(secondRowGrid, 0, 1);

        // Hàng 3: Nút Tất cả | Nút Setting Tự Động | Nút Lưu Nhanh (F2) | Nút Shop
        var thirdRowGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            ColumnCount = 4,
            Margin = new Padding(0, 0, 0, 6)
        };
        thirdRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
        thirdRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        thirdRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 27));
        thirdRowGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 19));

        _btnAllaAllMenu = MakeCoreAllaButton("📋 Tất cả", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaAllMenu.Margin = new Padding(0, 0, 4, 0);

        _btnAllaSettingAuto = MakeCoreAllaButton("⚙ Setting Tự Động", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaSettingAuto.Margin = new Padding(2, 0, 4, 0);

        _btnAllaQuickSaveF2 = MakeCoreAllaButton("💾 Lưu Nhanh (F2)", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaQuickSaveF2.Margin = new Padding(2, 0, 4, 0);

        _btnAllaShop = MakeCoreAllaButton("🛒 Shop", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaShop.Margin = new Padding(2, 0, 0, 0);

        thirdRowGrid.Controls.Add(_btnAllaAllMenu, 0, 0);
        thirdRowGrid.Controls.Add(_btnAllaSettingAuto, 1, 0);
        thirdRowGrid.Controls.Add(_btnAllaQuickSaveF2, 2, 0);
        thirdRowGrid.Controls.Add(_btnAllaShop, 3, 0);
        panel.Controls.Add(thirdRowGrid, 0, 2);

        // Ghi chú ngắn gọn
        _lblAllaHint = new Label
        {
            Text = $"• 'Log All' {DefaultLogAllDelaySec}s/app | 'Đặc biệt': 5s→5s→60s | 'Setting': đồng bộ ngầm Click/Shift+Click | 'Shop': tự duyệt toàn bộ tab đội hình & tick 'Tự động mua Vé Dị Giới'.",
            AutoSize = true,
            MaximumSize = new Size(560, 0),
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Italic),
            Margin = new Padding(0)
        };
        panel.Controls.Add(_lblAllaHint, 0, 3);

        page.Controls.Add(panel);
        return page;
    }

    private static Button MakeCoreAllaButton(string text, Color backColor, Color foreColor)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            UseVisualStyleBackColor = false
        };
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = ThemeColors.Border;
        return btn;
    }

    private TabPage BuildDebugLogTab()
    {
        var page = new TabPage("📋 Nhật ký Debug")
        {
            BackColor = Color.White,
            Padding = new Padding(8, 6, 8, 6)
        };

        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(0, 0, 0, 6)
        };

        _btnProbeUiaButtons = ButtonStyler.CreatePrimary("🔍 Quét thử nút UIA", 27);
        _btnProbeUiaButtons.AutoSize = true;
        _btnProbeUiaButtons.Padding = new Padding(8, 0, 8, 0);
        _btnProbeUiaButtons.Margin = new Padding(0, 1, 6, 1);

        _btnCopyDebugLog = ButtonStyler.CreateSecondary("📋 Sao chép Log", 27);
        _btnCopyDebugLog.AutoSize = true;
        _btnCopyDebugLog.Padding = new Padding(8, 0, 8, 0);
        _btnCopyDebugLog.Margin = new Padding(0, 1, 6, 1);

        _btnClearDebugLog = ButtonStyler.CreateSecondary("🗑 Xóa hiển thị", 27);
        _btnClearDebugLog.AutoSize = true;
        _btnClearDebugLog.Padding = new Padding(8, 0, 8, 0);
        _btnClearDebugLog.Margin = new Padding(0, 1, 6, 1);

        _btnOpenLogFolder = ButtonStyler.CreateSecondary("📂 Mở thư mục Log", 27);
        _btnOpenLogFolder.AutoSize = true;
        _btnOpenLogFolder.Padding = new Padding(8, 0, 8, 0);
        _btnOpenLogFolder.Margin = new Padding(0, 1, 10, 1);

        var lblLogHint = new Label
        {
            Text = "Lưu tại: logs\\botmanager_debug.log",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Italic),
            Margin = new Padding(0, 6, 0, 0)
        };

        toolbar.Controls.Add(_btnProbeUiaButtons);
        toolbar.Controls.Add(_btnCopyDebugLog);
        toolbar.Controls.Add(_btnClearDebugLog);
        toolbar.Controls.Add(_btnOpenLogFolder);
        toolbar.Controls.Add(lblLogHint);

        _txtDebugLog = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            WordWrap = false,
            ScrollBars = ScrollBars.Both,
            BackColor = Color.FromArgb(15, 23, 42),
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = new Font("Consolas", 8.75f)
        };

        page.Controls.Add(_txtDebugLog);
        page.Controls.Add(toolbar);
        return page;
    }

    private Button MakeActionButton(string text, Action onClick)
    {
        var btn = MakeCompactControlButton(text, ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Label MakeFieldLabel(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 7, 4, 0)
        };
    }

    private static NumericUpDown CreateNumeric(int min, int max, int value, int width = 76)
    {
        return new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Width = width,
            Margin = new Padding(0, 3, 8, 0)
        };
    }

    private void WireEvents()
    {
        _btnBrowseExe.Click += (_, _) => BrowseExe();
        _btnCheckUpdate.Click += async (_, _) => await CheckAndApplyUpdateAsync();
        _btnAutoFindExe.Click += async (_, _) => await StartAutoFindExeAsync(overwriteExisting: true);
        _txtExePath.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _txtExePath.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0 && File.Exists(files[0]))
            {
                SetSelectedExePath(files[0], "Đã chọn file thực thi bằng thao tác kéo thả.");
            }
        };
        _btnStartLaunch.Click += async (_, _) => await StartBatchLaunchAsync();
        _btnStopLaunch.Click += (_, _) => StopBatchLaunch();

        _numLogAllDelaySec.ValueChanged += (_, _) => UpdateLogAllDelayDisplays();

        _cmbWindowSizePreset.SelectedIndexChanged += (_, _) =>
        {
            bool isCustom = _cmbWindowSizePreset.SelectedIndex == 5;
            _numCustomW.Visible = isCustom;
            _lblCustomSizeX.Visible = isCustom;
            _numCustomH.Visible = isCustom;
        };
        _btnApplyWindowSize.Click += (_, _) => ApplySelectedWindowSize();
        _btnArrangeCascade.Click += (_, _) => ArrangeTargets(ArrangeMode.KeepSizeAndCascade);

        _btnScanProcesses.Click += (_, _) => RefreshProcessGrid();
        _btnSelectAll.Click += (_, _) => SetAllFilteredSelection(true);
        _btnUnselectAll.Click += (_, _) => SetAllFilteredSelection(false);
        _btnToggleControl.Click += (_, _) => ToggleControlState();
        _chkOnlyAllaAi.CheckedChanged += (_, _) => ApplyFilter();
        _overlayTimer.Tick += (_, _) => TickSyncOverlays();
        _scheduleTimer.Tick += async (_, _) => await OnScheduleTimerTickAsync();

        _gridWindows.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_gridWindows.IsCurrentCellDirty)
                _gridWindows.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _gridWindows.CellValueChanged += GridWindows_CellValueChanged;
        _gridWindows.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex != 0 && e.RowIndex < _filteredWindows.Count)
            {
                _windowController.ExecuteWindowAction([_filteredWindows[e.RowIndex]], WindowAction.BringToFront);
                SetStatus($"Đã đưa cửa sổ '{_filteredWindows[e.RowIndex].Title}' lên trên.", ThemeColors.Primary);
            }
        };

        // Các nút trọng tâm Alla AI
        _btnAllaLogAll.Click += async (_, _) => await ClickAllaButtonSequentiallyAsync("Log All");
        _btnAllaDisAll.Click += async (_, _) => await ClickAllaButtonSequentiallyAsync("Dis All");
        _btnAllaStartTrain.Click += async (_, _) => await ClickAllaButtonSequentiallyAsync("Chạy Train");
        _btnAllaStopTrain.Click += async (_, _) => await ClickAllaButtonSequentiallyAsync("Dừng Train");
        _btnAllaLoadConfig.Click += async (_, _) => await ExecuteConfigBankLoadAsync();
        _btnAllaSpecial.Click += async (_, _) => await ExecuteSpecialSequenceAsync();
        _btnAllaAllMenu.Click += async (_, _) => await ToggleAllMenuMirrorAsync();
        _btnAllaSettingAuto.Click += async (_, _) => await ToggleSettingAutoMirrorAsync();
        _btnAllaQuickSaveF2.Click += async (_, _) => await ExecuteQuickSaveF2Async();
        _btnAllaShop.Click += async (_, _) => await ExecuteShopAutoTicketAsync();

        _btnBrowseConfigBank.Click += (_, _) => BrowseConfigBankFolder();
        _btnScanConfigBank.Click += (_, _) => RefreshConfigBankFiles(logDetails: true);
        _txtConfigBankDir.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _txtConfigBankDir.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                string dropped = paths[0];
                string? dir = Directory.Exists(dropped) ? dropped : Path.GetDirectoryName(dropped);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    SetConfigBankFolder(dir);
                }
            }
        };

        // Khu vực 4: Chuyển đổi chế độ Luân phiên / Thủ công + tùy chọn Đặc biệt riêng cho từng chế độ
        _radModeRotation.CheckedChanged += (_, _) => OnScheduleModeChanged();
        _radModeManual.CheckedChanged += (_, _) => OnScheduleModeChanged();
        _chkRotUseSpecial.CheckedChanged += (_, _) => _numRotSpecialCount.Enabled = _chkRotUseSpecial.Checked;
        _chkManualUseSpecial.CheckedChanged += (_, _) => OnManualSpecialOptionChanged();
        _numManualSpecialCount.ValueChanged += (_, _) => OnManualSpecialOptionChanged();

        _btnBrowseRotDir.Click += (_, _) => BrowseRotationConfigBankFolder();
        _btnAddRotSlot.Click += (_, _) => AddRotationSlot();
        _btnRemoveRotSlot.Click += (_, _) => RemoveSelectedRotationSlot();
        _btnToggleRotation.Click += (_, _) => ToggleRotationSchedule();
        _txtRotConfigBankDir.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _txtRotConfigBankDir.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                string dropped = paths[0];
                string? dir = Directory.Exists(dropped) ? dropped : Path.GetDirectoryName(dropped);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    _txtRotConfigBankDir.Text = Path.GetFullPath(dir);
            }
        };

        _btnBrowseManualDir.Click += (_, _) => BrowseManualConfigBankFolder();
        _btnScanManualDir.Click += (_, _) => RefreshManualConfigBankFiles(logDetails: true);
        _btnRunManualSwap.Click += async (_, _) => await ToggleOrRunManualSwapAsync();
        _txtManualConfigBankDir.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _txtManualConfigBankDir.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                string dropped = paths[0];
                string? dir = Directory.Exists(dropped) ? dropped : Path.GetDirectoryName(dropped);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    SetManualConfigBankFolder(dir);
            }
        };

        _btnProbeUiaButtons.Click += async (_, _) => await ProbeSelectedWindowUiaAsync();
        _btnCopyDebugLog.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_txtDebugLog.Text))
            {
                Clipboard.SetText(_txtDebugLog.Text);
                SetStatus("Đã sao chép nhật ký Debug vào Clipboard.", ThemeColors.Success);
            }
        };
        _btnClearDebugLog.Click += (_, _) =>
        {
            _debugLogLines.Clear();
            _txtDebugLog.Clear();
        };
        _btnOpenLogFolder.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(DebugLogger.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", DebugLogger.LogDirectory) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DebugLogger.Error($"Không thể mở thư mục log: {ex.Message}");
            }
        };
    }

    private int CurrentLogAllDelaySec => (int)_numLogAllDelaySec.Value;
    private int CurrentLogAllDelayMs => CurrentLogAllDelaySec * 1000;

    private void ApplySelectedWindowSize()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Không có cửa sổ nào đang được điều khiển!", ThemeColors.Danger);
            return;
        }

        // Index 4: Toàn màn hình
        if (_cmbWindowSizePreset.SelectedIndex == 4)
        {
            var maxRes = _windowController.ExecuteWindowAction(targets, WindowAction.Maximize);
            SetStatus($"Đã phóng to toàn màn hình cho {maxRes.Succeeded}/{targets.Count} cửa sổ.", ThemeColors.Primary);
            return;
        }

        (int w, int h) = _cmbWindowSizePreset.SelectedIndex switch
        {
            0 => (1800, 800),
            1 => (1920, 1080),
            2 => (1600, 900),
            3 => (1280, 720),
            5 => ((int)_numCustomW.Value, (int)_numCustomH.Value),
            _ => (1800, 800)
        };

        var workArea = Screen.FromControl(this).WorkingArea;
        var res = _windowController.ArrangeWindows(
            targets,
            ArrangeMode.RestoreDefault,
            0,
            0,
            30,
            32,
            w,
            h,
            workArea);

        BindGridRows();
        SetStatus($"Đã đặt kích cỡ {w} × {h} cho {res.Succeeded}/{targets.Count} cửa sổ.",
            res.Failed > 0 ? ThemeColors.Warning : ThemeColors.Primary);
    }

    private void UpdateLogAllDelayDisplays()
    {
        int sec = CurrentLogAllDelaySec;
        _btnAllaLogAll.Text = $"Log All ({sec}s)";
        _lblAllaHint.Text = $"• 'Log All' {sec}s/app | 'Đặc biệt': 5s→5s→60s | 'Setting': đồng bộ ngầm Click/Shift+Click | 'Shop': tự duyệt toàn bộ tab đội hình & tick 'Tự động mua Vé Dị Giới'.";
        _lblScheduleFlowSummary.Text = $"Quy trình: 1. Dừng Train → Chờ 1p → 2. Dis All → 3. Tải Config Bank → 4. Log All ({sec}s/app) [+ 5. Đặc biệt nếu mốc có chọn]";
    }

    private void SetStatus(string message, Color? color = null)
    {
        if (InvokeRequired)
        {
            BeginInvoke(() => SetStatus(message, color));
            return;
        }

        _lblStatus.Text = $"Trạng thái: {message}";
        _lblStatus.ForeColor = color ?? ThemeColors.Primary;
    }

    private static string SavedPathConfigFile => Path.Combine(AppContext.BaseDirectory, "botmanager.path.txt");
    private static string SavedConfigBankFile => Path.Combine(AppContext.BaseDirectory, "botmanager.configbank.txt");
    private static string SavedManualConfigBankFile => Path.Combine(AppContext.BaseDirectory, "botmanager.schedule_configbank.txt");
    private static string SavedRotationSlotsFile => Path.Combine(AppContext.BaseDirectory, "botmanager.rotation.json");

    private void OnDebugEntryLogged(string line)
    {
        if (IsDisposed)
            return;

        if (InvokeRequired)
        {
            try { BeginInvoke(() => OnDebugEntryLogged(line)); } catch { }
            return;
        }

        _debugLogLines.Enqueue(line);
        while (_debugLogLines.Count > MaxUiDebugLines)
            _debugLogLines.Dequeue();

        if (_txtDebugLog is not null && !_txtDebugLog.IsDisposed)
        {
            _txtDebugLog.AppendText(line + Environment.NewLine);
            if (_debugLogLines.Count == MaxUiDebugLines && _txtDebugLog.TextLength > 60000)
            {
                _txtDebugLog.Text = string.Join(Environment.NewLine, _debugLogLines) + Environment.NewLine;
                _txtDebugLog.SelectionStart = _txtDebugLog.TextLength;
                _txtDebugLog.ScrollToCaret();
            }
        }
    }

    private void TryLoadSavedConfigBankPath()
    {
        try
        {
            if (!File.Exists(SavedConfigBankFile))
                return;

            string savedDir = File.ReadAllText(SavedConfigBankFile).Trim().Trim('"');
            if (!string.IsNullOrEmpty(savedDir) && Directory.Exists(savedDir))
            {
                _txtConfigBankDir.Text = savedDir;
                RefreshConfigBankFiles(logDetails: true);
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Warn($"Không đọc được cấu hình Config Bank đã lưu: {ex.Message}");
        }
    }

    private void SetConfigBankFolder(string folderPath)
    {
        string fullDir = Path.GetFullPath(folderPath.Trim().Trim('"'));
        _txtConfigBankDir.Text = fullDir;

        try
        {
            File.WriteAllText(SavedConfigBankFile, fullDir);
        }
        catch
        {
            // Bỏ qua lỗi ghi cấu hình
        }

        RefreshConfigBankFiles(logDetails: true);
        SetStatus($"Đã chọn Config Bank: {fullDir} ({_configBankFiles.Count} file .ini).",
            _configBankFiles.Count > 0 ? ThemeColors.Success : ThemeColors.Warning);
    }

    private bool BrowseConfigBankFolder()
    {
        try
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Chọn thư mục Config Bank chứa các file cấu hình (.ini)",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            string current = _txtConfigBankDir.Text.Trim().Trim('"');
            if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                dlg.InitialDirectory = current;

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                SetConfigBankFolder(dlg.SelectedPath);
                return true;
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Lỗi mở hộp thoại chọn thư mục Config Bank: {ex.Message}");
            MessageBox.Show(this, $"Không thể chọn thư mục: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        return false;
    }

    private void RefreshConfigBankFiles(bool logDetails)
    {
        string dir = _txtConfigBankDir.Text.Trim().Trim('"');
        _configBankFiles = _configBankService.ScanIniFiles(dir);

        _lblConfigBankCount.Text = $"{_configBankFiles.Count} file .ini";
        if (_configBankFiles.Count > 0)
        {
            _lblConfigBankCount.BackColor = Color.FromArgb(220, 252, 231);
            _lblConfigBankCount.ForeColor = Color.FromArgb(21, 128, 61);
        }
        else
        {
            _lblConfigBankCount.BackColor = Color.FromArgb(226, 232, 240);
            _lblConfigBankCount.ForeColor = ThemeColors.TextPrimary;
        }

        if (logDetails && !string.IsNullOrEmpty(dir))
        {
            string preview = string.Join(", ", _configBankFiles.Take(10).Select(Path.GetFileName));
            if (_configBankFiles.Count > 10)
                preview += $", ... (+{_configBankFiles.Count - 10} file)";
            DebugLogger.Info($"Quét Config Bank '{dir}': tìm thấy {_configBankFiles.Count} file .ini [{preview}]");
        }
    }

    private bool TryLoadSavedExePath()
    {
        try
        {
            if (!File.Exists(SavedPathConfigFile))
                return false;

            string saved = File.ReadAllText(SavedPathConfigFile).Trim().Trim('"');
            if (!string.IsNullOrEmpty(saved) && File.Exists(saved))
            {
                _txtExePath.Text = saved;
                SetStatus($"Sẵn sàng ({saved})", ThemeColors.Success);
                return true;
            }
        }
        catch
        {
            // Bỏ qua lỗi đọc file cấu hình
        }
        return false;
    }

    private void SetSelectedExePath(string filePath, string statusMessage)
    {
        _autoFindCts?.Cancel();
        string fullPath = Path.GetFullPath(filePath.Trim().Trim('"'));
        _txtExePath.Text = fullPath;

        try
        {
            File.WriteAllText(SavedPathConfigFile, fullPath);
        }
        catch
        {
            // Không bắt buộc lưu được file cấu hình
        }

        SetStatus(statusMessage, ThemeColors.Success);
    }

    private void BrowseExe()
    {
        try
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Chọn file cần thực thi",
                Filter = "File thực thi (*.exe;*.bat;*.cmd;*.lnk)|*.exe;*.bat;*.cmd;*.lnk|Tất cả tập tin (*.*)|*.*",
                FilterIndex = 1,
                CheckFileExists = true,
                CheckPathExists = true,
                DereferenceLinks = true,
                RestoreDirectory = true
            };

            string current = _txtExePath.Text.Trim().Trim('"');
            if (!string.IsNullOrEmpty(current))
            {
                string? dir = File.Exists(current) ? Path.GetDirectoryName(current) : (Directory.Exists(current) ? current : null);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    dlg.InitialDirectory = dir;
            }

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.FileName))
            {
                SetSelectedExePath(dlg.FileName, $"Đã chọn: {Path.GetFileName(dlg.FileName)}");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không thể mở hộp thoại chọn file: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            SetStatus($"Lỗi chọn file: {ex.Message}", ThemeColors.Danger);
        }
    }

    private async Task StartAutoFindExeAsync(bool overwriteExisting = false)
    {
        _autoFindCts?.Cancel();
        _autoFindCts = new CancellationTokenSource();
        var token = _autoFindCts.Token;

        SetStatus("Đang tìm AllaLauncher.exe trong hệ thống...", ThemeColors.Primary);
        _btnAutoFindExe.Enabled = false;

        try
        {
            string? found = await _launcherService.AutoFindExeAsync(token);
            if (found is not null)
            {
                if (overwriteExisting || string.IsNullOrWhiteSpace(_txtExePath.Text))
                {
                    SetSelectedExePath(found, $"Sẵn sàng ({found})");
                }
            }
            else if (string.IsNullOrWhiteSpace(_txtExePath.Text))
            {
                SetStatus("Chưa có file thực thi, hãy bấm 'Chọn...' để chọn đường dẫn.", ThemeColors.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            // Bị hủy khi người dùng chọn thủ công hoặc đóng app
        }
        finally
        {
            _btnAutoFindExe.Enabled = true;
        }
    }

    private async Task StartBatchLaunchAsync()
    {
        string exe = _txtExePath.Text.Trim().Trim('"');
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
        {
            MessageBox.Show(this, "Đường dẫn file thực thi không hợp lệ hoặc không tồn tại!", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        int count = (int)_numLaunchCount.Value;
        int delay = (int)_numLaunchDelay.Value;

        _launchCts?.Cancel();
        _launchCts = new CancellationTokenSource();

        _btnStartLaunch.Enabled = false;
        _btnStopLaunch.Enabled = true;
        _launchProgress.Maximum = count;
        _launchProgress.Value = 0;

        var progress = new Progress<int>(i =>
        {
            _launchProgress.Value = Math.Min(i, _launchProgress.Maximum);
            SetStatus($"Đã khởi động: {i}/{count} cửa sổ...", ThemeColors.Primary);
        });

        var (launched, error) = await _launcherService.LaunchBatchAsync(exe, count, delay, progress, _launchCts.Token);

        if (error is not null)
        {
            DebugLogger.Error(error);
            SetStatus(error, ThemeColors.Danger);
        }
        else if (_launchCts.IsCancellationRequested)
        {
            SetStatus($"Đã dừng ở cửa sổ {launched}/{count}.", ThemeColors.Warning);
        }
        else
        {
            DebugLogger.Info($"Hoàn tất mở hàng loạt {launched}/{count} cửa sổ từ '{exe}'.");
            SetStatus($"Hoàn tất! Đã mở đủ {launched}/{count} cửa sổ.", ThemeColors.Success);
            RefreshProcessGrid();
        }

        _btnStartLaunch.Enabled = true;
        _btnStopLaunch.Enabled = false;
    }

    private void StopBatchLaunch()
    {
        _launchCts?.Cancel();
        SetStatus("Đang dừng quá trình mở...", ThemeColors.Warning);
    }

    private void RefreshProcessGrid()
    {
        var previousSelectedHwnds = _allWindows
            .Where(w => w.IsSelected)
            .Select(w => w.Hwnd)
            .ToHashSet();

        var previousControlledHwnds = _allWindows
            .Where(w => w.IsControlled)
            .Select(w => w.Hwnd)
            .ToHashSet();

        _allWindows = _windowScanner.ScanVisibleWindows();

        foreach (var win in _allWindows)
        {
            if (previousSelectedHwnds.Contains(win.Hwnd))
                win.IsSelected = true;
            if (_isControlling && previousControlledHwnds.Contains(win.Hwnd))
                win.IsControlled = true;
        }

        if (_isControlling)
            SyncOverlaysWithControlledWindows();

        ApplyFilter();
        SetStatus($"Đã quét {_allWindows.Count} cửa sổ đang hiển thị.", ThemeColors.Primary);
    }

    private static bool IsAllaAiWindow(WindowInfo win) => ProcessWindowScanner.IsAllaAiWindow(win);

    private void ApplyFilter()
    {
        _filteredWindows = _chkOnlyAllaAi.Checked
            ? _allWindows.Where(IsAllaAiWindow).ToList()
            : [.. _allWindows];

        BindGridRows();
        UpdateBadges();
    }

    private void BindGridRows()
    {
        _isBindingGrid = true;
        try
        {
            _gridWindows.SuspendLayout();
            _gridWindows.Rows.Clear();

            foreach (var win in _filteredWindows)
            {
                int rowIndex = _gridWindows.Rows.Add(
                    win.IsSelected,
                    win.ProcessName,
                    win.ProcessId,
                    win.ControlStatusText,
                    win.Title,
                    win.GeometryText);

                var row = _gridWindows.Rows[rowIndex];
                row.Tag = win;
                ApplyRowControlStyle(row, win.IsControlled);
            }
        }
        finally
        {
            _gridWindows.ResumeLayout();
            _isBindingGrid = false;
        }
    }

    private static void ApplyRowControlStyle(DataGridViewRow row, bool isControlled)
    {
        if (isControlled)
        {
            row.DefaultCellStyle.BackColor = Color.FromArgb(240, 253, 244);
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.Success;
            row.Cells["ColStatus"].Style.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
        }
        else
        {
            row.DefaultCellStyle.BackColor = Color.Empty;
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.TextSecondary;
            row.Cells["ColStatus"].Style.Font = null;
        }
    }

    private void GridWindows_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
    {
        if (_isBindingGrid || e.RowIndex < 0 || e.ColumnIndex != 0)
            return;

        if (_gridWindows.Rows[e.RowIndex].Tag is WindowInfo win)
        {
            bool isChecked = Convert.ToBoolean(_gridWindows.Rows[e.RowIndex].Cells[0].Value);
            win.IsSelected = isChecked;

            if (_isControlling)
            {
                win.IsControlled = isChecked;
                _gridWindows.Rows[e.RowIndex].Cells["ColStatus"].Value = win.ControlStatusText;
                ApplyRowControlStyle(_gridWindows.Rows[e.RowIndex], win.IsControlled);
                SyncOverlaysWithControlledWindows();

                if (!_allWindows.Any(w => w.IsControlled))
                    StopControlling();
            }

            UpdateBadges();
        }
    }

    private void SetAllFilteredSelection(bool selected)
    {
        foreach (var win in _filteredWindows)
        {
            win.IsSelected = selected;
            if (_isControlling)
                win.IsControlled = selected;
        }

        if (_isControlling)
        {
            SyncOverlaysWithControlledWindows();
            if (!_allWindows.Any(w => w.IsControlled))
                StopControlling();
        }

        BindGridRows();
        UpdateBadges();
        SetStatus(
            selected ? $"Đã chọn tất cả {_filteredWindows.Count} cửa sổ đang hiển thị." : "Đã bỏ chọn tất cả cửa sổ.",
            ThemeColors.Primary);
    }

    private void ToggleControlState()
    {
        if (_isControlling)
        {
            StopControlling();
            return;
        }

        var selected = _allWindows.Where(w => w.IsSelected).ToList();
        if (selected.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ để bắt đầu điều khiển.", ThemeColors.Warning);
            return;
        }

        _isControlling = true;
        foreach (var win in _allWindows)
            win.IsControlled = win.IsSelected;

        _btnToggleControl.Text = "⏹ Dừng điều khiển";
        _btnToggleControl.BackColor = ThemeColors.Danger;
        _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);

        SyncOverlaysWithControlledWindows();
        _overlayTimer.Start();

        BindGridRows();
        UpdateBadges();
        DebugLogger.Info($"Bắt đầu điều khiển {selected.Count} cửa sổ: [{string.Join(", ", selected.Select(w => $"PID={w.ProcessId}({w.HwndHex})"))}]");
        SetStatus($"Đang điều khiển {selected.Count} cửa sổ đã chọn.", ThemeColors.Success);
    }

    private void StopControlling()
    {
        _mirrorService.StopActiveSession(silent: true);
        _inputCts?.Cancel();
        if (_isSwapExecuting)
            CancelAllScheduleOrSwap(logReason: "Bị hủy do người dùng bấm Dừng điều khiển.");

        _isControlling = false;
        _overlayTimer.Stop();
        ClearAllOverlays();

        foreach (var win in _allWindows)
            win.IsControlled = false;

        _btnToggleControl.Text = "▶ Điều khiển";
        _btnToggleControl.BackColor = ThemeColors.Success;
        _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);

        BindGridRows();
        UpdateBadges();
        DebugLogger.Info("Đã dừng chế độ điều khiển.");
        SetStatus("Đã dừng điều khiển các ứng dụng.", ThemeColors.Warning);
    }

    private void SyncOverlaysWithControlledWindows()
    {
        var desired = _allWindows
            .Where(w => w.IsControlled)
            .Select(w => w.Hwnd)
            .ToHashSet();

        foreach (IntPtr hwnd in _overlays.Keys.Where(h => !desired.Contains(h)).ToList())
        {
            _overlays[hwnd].Close();
            _overlays[hwnd].Dispose();
            _overlays.Remove(hwnd);
        }

        foreach (IntPtr hwnd in desired)
        {
            if (!_overlays.ContainsKey(hwnd))
            {
                _overlays[hwnd] = new ControlOverlayForm(hwnd);
            }
        }

        TickSyncOverlays();
    }

    private void TickSyncOverlays()
    {
        if (!_isControlling || _overlays.Count == 0)
            return;

        var ownHandles = _overlays.Values
            .Where(o => o.IsHandleCreated)
            .Select(o => o.Handle)
            .ToHashSet();

        List<IntPtr>? closedTargets = null;
        foreach (var (targetHwnd, overlay) in _overlays)
        {
            if (!overlay.SyncWithTarget(ownHandles))
            {
                closedTargets ??= [];
                closedTargets.Add(targetHwnd);
            }
        }

        if (closedTargets is not null)
        {
            foreach (IntPtr hwnd in closedTargets)
            {
                _overlays[hwnd].Close();
                _overlays[hwnd].Dispose();
                _overlays.Remove(hwnd);

                var win = _allWindows.FirstOrDefault(w => w.Hwnd == hwnd);
                if (win is not null)
                    win.IsControlled = false;
            }

            if (_overlays.Count == 0)
                StopControlling();
            else
                BindGridRows();
        }
    }

    private void ClearAllOverlays()
    {
        foreach (var overlay in _overlays.Values)
        {
            overlay.Close();
            overlay.Dispose();
        }
        _overlays.Clear();
    }

    private bool EnsureControllingActive()
    {
        if (_isControlling)
            return true;

        SetStatus("Đang dừng — hãy tick cửa sổ và bấm nút xanh '▶ Điều khiển' ở Khu vực 2.", ThemeColors.Warning);
        return false;
    }

    private void UpdateBadges()
    {
        // Đã lược bỏ các badge Hiển thị / Đã tick / Quyền trên thanh header theo yêu cầu UI tối giản.
    }

    private List<WindowInfo> GetControlledWindows()
    {
        var targets = _allWindows.Where(w => w.IsControlled).ToList();
        targets.Sort(ProcessWindowScanner.CompareWindowsNaturally);
        return targets;
    }

    private void ArrangeTargets(ArrangeMode mode)
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Không có cửa sổ nào đang được điều khiển!", ThemeColors.Danger);
            return;
        }

        var workArea = Screen.FromControl(this).WorkingArea;
        var res = _windowController.ArrangeWindows(
            targets,
            mode,
            0,
            0,
            30,
            32,
            1800,
            800,
            workArea);

        BindGridRows();

        if (res.Failed > 0 && res.Succeeded == 0)
        {
            DebugLogger.Error($"Sắp xếp cửa sổ thất bại: {res.LastError}");
            SetStatus($"Sắp xếp thất bại: {res.LastError}", ThemeColors.Danger);
            return;
        }

        string msg = $"Đã xếp chồng {res.Succeeded} cửa sổ đang điều khiển.";

        if (res.Failed > 0)
            msg += $" (Lỗi: {res.Failed})";

        SetStatus(msg, res.Failed > 0 ? ThemeColors.Warning : ThemeColors.Success);
    }

    private void RunWindowAction(WindowAction action, bool confirmClose = false)
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ trong bảng để điều khiển.", ThemeColors.Warning);
            return;
        }

        if (confirmClose)
        {
            var confirm = MessageBox.Show(
                this,
                $"Bạn có chắc muốn gửi lệnh đóng (WM_CLOSE) tới {targets.Count} cửa sổ đang điều khiển?",
                "Xác nhận đóng cửa sổ",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (confirm != DialogResult.Yes)
                return;
        }

        var res = _windowController.ExecuteWindowAction(targets, action);
        if (res.Failed > 0 && res.Succeeded == 0)
        {
            DebugLogger.Error($"Lỗi thực thi '{action}': {res.LastError}");
            SetStatus($"Lỗi điều khiển cửa sổ: {res.LastError}", ThemeColors.Danger);
        }
        else
        {
            SetStatus($"Đã thực thi '{action}' trên {res.Succeeded}/{targets.Count} cửa sổ.", ThemeColors.Success);
            if (action == WindowAction.Close)
                RefreshProcessGrid();
        }
    }

    private async Task ProbeSelectedWindowUiaAsync()
    {
        var sample = _allWindows.FirstOrDefault(w => w.IsControlled)
            ?? _allWindows.FirstOrDefault(w => w.IsSelected)
            ?? _allWindows.FirstOrDefault(IsAllaAiWindow);

        if (sample is null)
        {
            SetStatus("Hãy tick chọn 1 cửa sổ Alla AI để quét thử nút UIA.", ThemeColors.Warning);
            return;
        }

        _btnProbeUiaButtons.Enabled = false;
        try
        {
            DebugLogger.Info($"--- Quét thử UI Automation trên PID={sample.ProcessId} ({sample.HwndHex}, '{sample.Title}') ---");
            var buttons = await Task.Run(() => UiAutomationHelper.ScanWindowButtons(sample.Hwnd));
            DebugLogger.Info($"Tìm thấy tổng cộng {buttons.Count} nút UIA:");
            foreach (var b in buttons.Where(x => !string.IsNullOrWhiteSpace(x.NormalizedName)).Take(40))
            {
                DebugLogger.Debug($"  [UIA Button] Name='{b.DisplayName}' | Norm='{b.NormalizedName}' | Enabled={b.IsEnabled} | Invoke={b.SupportsInvoke} | AutoId='{b.AutomationId}'");
            }
            SetStatus($"Quét UIA xong: tìm thấy {buttons.Count} nút trên PID {sample.ProcessId} (xem Nhật ký Debug).", ThemeColors.Success);
        }
        finally
        {
            _btnProbeUiaButtons.Enabled = true;
        }
    }

    private async Task ClickAllaButtonSequentiallyAsync(string buttonText)
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để điều khiển.", ThemeColors.Warning);
            return;
        }

        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();
        ToggleAllaButtons(false);

        bool isLogAll = string.Equals(buttonText, "Log All", StringComparison.OrdinalIgnoreCase);
        int delayMs = isLogAll ? CurrentLogAllDelayMs : (int)_numWindowDelayMs.Value;

        var progress = new Progress<(int Current, int Total, WindowInfo Target)>(p =>
        {
            SetStatus($"Đang bấm '{buttonText}' [{p.Current}/{p.Total}] → PID {p.Target.ProcessId} ({p.Target.Title})...", ThemeColors.Primary);
        });

        Action<int, int, int, WindowInfo>? delayCountdown = isLogAll
            ? (doneIdx, total, remainSec, nextWin) =>
                SetStatus($"Đã bấm 'Log All' [{doneIdx}/{total}] — chờ an toàn {remainSec}s trước khi chuyển sang PID {nextWin.ProcessId}...", ThemeColors.Warning)
            : null;

        try
        {
            var res = await _windowController.SendControlClickAsync(
                targets,
                buttonText,
                hintRelX: null,
                hintRelY: null,
                ControlClickMethod.UiAutomationInvoke,
                useSendMessage: false,
                delayMs,
                progress,
                _inputCts.Token,
                delayCountdown);

            if (res.Failed > 0 && res.Succeeded == 0)
            {
                DebugLogger.Error($"Bấm '{buttonText}' thất bại toàn bộ ({res.Failed} lỗi): {res.LastError}");
                SetStatus($"Bấm '{buttonText}' thất bại: {res.LastError}", ThemeColors.Danger);
            }
            else if (res.Failed > 0)
            {
                DebugLogger.Warn($"Bấm '{buttonText}': {res.Succeeded} thành công, {res.Failed} lỗi ({res.LastError}).");
                SetStatus($"Đã bấm '{buttonText}': {res.Succeeded}/{targets.Count} thành công, {res.Failed} lỗi.", ThemeColors.Warning);
            }
            else
            {
                DebugLogger.Info($"Hoàn tất bấm tuần tự '{buttonText}' trên {res.Succeeded}/{targets.Count} tiến trình.");
                SetStatus($"Hoàn tất bấm '{buttonText}' trên {res.Succeeded}/{targets.Count} tiến trình.", ThemeColors.Success);
            }
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn($"Đã hủy thao tác bấm tuần tự '{buttonText}'.");
            SetStatus($"Đã dừng thao tác '{buttonText}'.", ThemeColors.Warning);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    #region Khu vực 4: Tự động Thay Team theo lịch trình (Luân phiên & Thủ công)

    private static bool AreSameFolder(string? dirA, string? dirB)
    {
        if (string.IsNullOrWhiteSpace(dirA) || string.IsNullOrWhiteSpace(dirB))
            return false;

        try
        {
            string normA = Path.GetFullPath(dirA.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string normB = Path.GetFullPath(dirB.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(normA, normB, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private void OnManualSpecialOptionChanged()
    {
        bool enabled = _chkManualUseSpecial.Checked;
        int count = (int)_numManualSpecialCount.Value;
        _numManualSpecialCount.Enabled = enabled;

        if (!_isSwapExecuting)
        {
            _btnRunManualSwap.Text = enabled
                ? $"▶ Tiến hành ngay (+Đặc biệt ×{count})"
                : "▶ Tiến hành ngay (4 bước)";
        }
    }

    private void OnScheduleModeChanged()
    {
        bool isRotation = _radModeRotation.Checked;
        _panelRotationMode.Visible = isRotation;
        _panelManualMode.Visible = !isRotation;

        _radModeRotation.ForeColor = isRotation ? ThemeColors.Primary : ThemeColors.TextPrimary;
        _radModeManual.ForeColor = !isRotation ? ThemeColors.Primary : ThemeColors.TextPrimary;
    }

    private void TryLoadSavedRotationSlots()
    {
        try
        {
            if (!File.Exists(SavedRotationSlotsFile))
                return;

            string json = File.ReadAllText(SavedRotationSlotsFile);
            var loaded = JsonSerializer.Deserialize<List<RotationScheduleSlot>>(json);
            if (loaded is null)
                return;

            _rotationSlots = loaded
                .Where(s => !string.IsNullOrWhiteSpace(s.ConfigBankDir))
                .ToList();

            foreach (var slot in _rotationSlots)
                slot.IniFileCount = _configBankService.ScanIniFiles(slot.ConfigBankDir).Count;

            SortAndBindRotationGrid();
            DebugLogger.Info($"Đã khôi phục {_rotationSlots.Count} mốc lịch trình Luân phiên từ cấu hình.");
        }
        catch (Exception ex)
        {
            DebugLogger.Warn($"Không đọc được danh sách lịch trình Luân phiên đã lưu: {ex.Message}");
        }
    }

    private void SaveRotationSlots()
    {
        try
        {
            string json = JsonSerializer.Serialize(_rotationSlots, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(SavedRotationSlotsFile, json);
        }
        catch
        {
            // Bỏ qua lỗi lưu file cấu hình
        }
    }

    private void BrowseRotationConfigBankFolder()
    {
        try
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Chọn thư mục Config Bank cho mốc lịch trình Luân phiên",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            string current = _txtRotConfigBankDir.Text.Trim().Trim('"');
            if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                dlg.InitialDirectory = current;

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                _txtRotConfigBankDir.Text = Path.GetFullPath(dlg.SelectedPath);
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Lỗi chọn thư mục Config Bank luân phiên: {ex.Message}");
            MessageBox.Show(this, $"Không thể chọn thư mục: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AddRotationSlot()
    {
        if (_isRotationArmed || _isSwapExecuting)
        {
            SetStatus("Hãy bấm '⏹ Hủy' chế độ Luân phiên trước khi chỉnh sửa danh sách lịch trình.", ThemeColors.Warning);
            return;
        }

        string dir = _txtRotConfigBankDir.Text.Trim().Trim('"');
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            SetStatus("Vui lòng chọn một thư mục Config Bank hợp lệ trước khi thêm vào lịch.", ThemeColors.Warning);
            return;
        }

        string fullDir = Path.GetFullPath(dir);
        if (_rotationSlots.Any(s => AreSameFolder(s.ConfigBankDir, fullDir)))
        {
            MessageBox.Show(
                this,
                $"Thư mục Config Bank này đã có trong danh sách Luân phiên!\n{fullDir}\n\nMỗi mốc luân phiên phải sử dụng một thư mục Config Bank khác nhau.",
                "Trùng thư mục Config Bank",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        int hour = _cmbRotHour.SelectedIndex >= 0 ? _cmbRotHour.SelectedIndex : 0;
        int minute = _cmbRotMinute.SelectedIndex >= 0 ? _cmbRotMinute.SelectedIndex : 0;

        var candidate = new RotationScheduleSlot
        {
            Hour = hour,
            Minute = minute,
            ConfigBankDir = fullDir,
            UseSpecial = _chkRotUseSpecial.Checked,
            SpecialCount = (int)_numRotSpecialCount.Value
        };

        if (_rotationSlots.Any(s => s.NormalizedMinutesOfDay == candidate.NormalizedMinutesOfDay))
        {
            MessageBox.Show(
                this,
                $"Mốc giờ {candidate.TimeText} đã tồn tại trong danh sách Luân phiên!\nVui lòng chọn một mốc giờ khác.",
                "Trùng thời gian hẹn",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        var iniFiles = _configBankService.ScanIniFiles(fullDir);
        if (iniFiles.Count == 0)
        {
            MessageBox.Show(
                this,
                $"Thư mục '{fullDir}' không có file .ini nào!",
                "Config Bank trống",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        candidate.IniFileCount = iniFiles.Count;
        _rotationSlots.Add(candidate);
        SortAndBindRotationGrid();
        SaveRotationSlots();

        _txtRotConfigBankDir.Clear();
        // Mặc định sau khi thêm lịch sẽ tự động tắt tùy chọn Đặc biệt cho lần thêm kế tiếp
        _chkRotUseSpecial.Checked = false;
        _numRotSpecialCount.Enabled = false;

        DebugLogger.Info($"Đã thêm mốc Luân phiên: {candidate.TimeText} -> '{fullDir}' ({candidate.IniFileCount} file .ini, Đặc biệt: {candidate.SpecialDisplayText}).");
        SetStatus($"Đã thêm mốc {candidate.TimeText} ({candidate.FolderDisplayName}, {candidate.IniFileCount} file .ini | Đặc biệt: {candidate.SpecialDisplayText}).", ThemeColors.Success);
    }

    private void RemoveSelectedRotationSlot()
    {
        if (_isRotationArmed || _isSwapExecuting)
        {
            SetStatus("Hãy bấm '⏹ Hủy' trước khi xóa mốc khỏi danh sách Luân phiên.", ThemeColors.Warning);
            return;
        }

        if (_gridRotationSlots.SelectedRows.Count == 0)
        {
            SetStatus("Hãy chọn 1 dòng trong bảng lịch trình để xóa.", ThemeColors.Warning);
            return;
        }

        if (_gridRotationSlots.SelectedRows[0].Tag is RotationScheduleSlot slot)
        {
            _rotationSlots.Remove(slot);
            SortAndBindRotationGrid();
            SaveRotationSlots();
            DebugLogger.Info($"Đã xóa mốc Luân phiên: {slot.TimeText} -> '{slot.ConfigBankDir}'.");
            SetStatus($"Đã xóa mốc {slot.TimeText} ({slot.FolderDisplayName}).", ThemeColors.Primary);
        }
    }

    private void SortAndBindRotationGrid()
    {
        _rotationSlots.Sort((a, b) => a.NormalizedMinutesOfDay.CompareTo(b.NormalizedMinutesOfDay));

        _gridRotationSlots.SuspendLayout();
        try
        {
            _gridRotationSlots.Rows.Clear();
            for (int i = 0; i < _rotationSlots.Count; i++)
            {
                var slot = _rotationSlots[i];
                int idx = _gridRotationSlots.Rows.Add(
                    i + 1,
                    slot.TimeText,
                    slot.ConfigBankDir,
                    $"{slot.IniFileCount} file",
                    slot.SpecialDisplayText,
                    slot.RuntimeStatus);

                var row = _gridRotationSlots.Rows[idx];
                row.Tag = slot;

                if (slot.UseSpecial)
                {
                    row.Cells["ColRotSpecial"].Style.ForeColor = Color.FromArgb(180, 83, 9);
                    row.Cells["ColRotSpecial"].Style.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                }
                else
                {
                    row.Cells["ColRotSpecial"].Style.ForeColor = ThemeColors.TextSecondary;
                }

                if (slot == _nextRotationSlot && _isRotationArmed)
                {
                    row.DefaultCellStyle.BackColor = Color.FromArgb(240, 253, 244);
                    row.Cells["ColRotStatus"].Style.ForeColor = ThemeColors.Success;
                    row.Cells["ColRotStatus"].Style.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                }
            }
        }
        finally
        {
            _gridRotationSlots.ResumeLayout();
        }
    }

    private void ToggleRotationSchedule()
    {
        if (_isRotationArmed || _isSwapExecuting)
        {
            CancelAllScheduleOrSwap(logReason: "Người dùng bấm nút Hủy chế độ Luân phiên.");
            return;
        }

        if (!_isControlling || GetControlledWindows().Count == 0)
        {
            SetStatus("Hãy tick chọn tiến trình và bấm nút xanh '▶ Điều khiển' ở Khu vực 2 trước!", ThemeColors.Warning);
            MessageBox.Show(
                this,
                "Bạn cần tick chọn các tiến trình và bấm nút xanh '▶ Điều khiển' trước khi bật chế độ Luân phiên.",
                "Chưa bật chế độ điều khiển",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        if (_rotationSlots.Count == 0)
        {
            SetStatus("Chưa có mốc lịch trình nào! Hãy chọn giờ + thư mục Config Bank rồi bấm '➕ Thêm lịch'.", ThemeColors.Warning);
            MessageBox.Show(
                this,
                "Danh sách lịch trình Luân phiên đang trống.\nHãy chọn Giờ : Phút và thư mục Config Bank rồi bấm '➕ Thêm lịch' (khuyến nghị từ 2 mốc trở lên để luân phiên vòng lặp).",
                "Chưa có lịch trình",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // Quét lại và kiểm tra tất cả các thư mục Config Bank trong danh sách
        for (int i = 0; i < _rotationSlots.Count; i++)
        {
            var slot = _rotationSlots[i];
            if (!Directory.Exists(slot.ConfigBankDir))
            {
                MessageBox.Show(this, $"Thư mục Config Bank của mốc {slot.TimeText} không tồn tại:\n{slot.ConfigBankDir}", "Lỗi thư mục", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            slot.IniFileCount = _configBankService.ScanIniFiles(slot.ConfigBankDir).Count;
            if (slot.IniFileCount == 0)
            {
                MessageBox.Show(this, $"Thư mục Config Bank của mốc {slot.TimeText} không có file .ini nào:\n{slot.ConfigBankDir}", "Config Bank trống", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            for (int j = i + 1; j < _rotationSlots.Count; j++)
            {
                if (AreSameFolder(slot.ConfigBankDir, _rotationSlots[j].ConfigBankDir))
                {
                    MessageBox.Show(this, $"Mốc {slot.TimeText} và mốc {_rotationSlots[j].TimeText} đang dùng TRÙNG thư mục Config Bank!", "Trùng Config Bank", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            slot.RuntimeStatus = "Chờ lượt";
        }

        _isRotationArmed = true;
        _radModeManual.Enabled = false;
        _btnAddRotSlot.Enabled = false;
        _btnRemoveRotSlot.Enabled = false;
        _chkRotUseSpecial.Enabled = false;
        _numRotSpecialCount.Enabled = false;

        _btnToggleRotation.Text = "⏹ Hủy";
        _btnToggleRotation.BackColor = ThemeColors.Danger;
        _btnToggleRotation.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);

        ArmNextRotationSlot(DateTime.Now);
        _scheduleTimer.Start();

        DebugLogger.Info($"ĐÃ BẬT CHẾ ĐỘ LUÂN PHIÊN ({_rotationSlots.Count} mốc). Mốc kế tiếp: {_nextRotationSlot?.TimeText} -> '{_nextRotationSlot?.FolderDisplayName}' lúc {_activeScheduleRunAt:HH:mm dd/MM}.");
        SetStatus($"Đang bật chế độ Luân phiên — mốc kế tiếp: {_nextRotationSlot?.TimeText} ({_nextRotationSlot?.FolderDisplayName}).", ThemeColors.Success);
    }

    private void ArmNextRotationSlot(DateTime referenceNow)
    {
        if (_rotationSlots.Count == 0)
            return;

        RotationScheduleSlot? bestSlot = null;
        DateTime bestTime = DateTime.MaxValue;

        foreach (var slot in _rotationSlots)
        {
            DateTime nextOcc = slot.ComputeNextOccurrence(referenceNow);
            if (nextOcc < bestTime)
            {
                bestTime = nextOcc;
                bestSlot = slot;
            }
        }

        _nextRotationSlot = bestSlot;
        _activeScheduleRunAt = bestTime;

        foreach (var slot in _rotationSlots)
        {
            if (slot == bestSlot)
                slot.RuntimeStatus = $"⏳ Kế tiếp ({bestTime:HH:mm dd/MM})";
            else if (!slot.RuntimeStatus.StartsWith("✓", StringComparison.Ordinal))
                slot.RuntimeStatus = "Chờ lượt";
        }

        SortAndBindRotationGrid();
        UpdateScheduleCountdownLabel();
    }

    private void TryLoadSavedManualConfigBankPath()
    {
        try
        {
            if (!File.Exists(SavedManualConfigBankFile))
                return;

            string savedDir = File.ReadAllText(SavedManualConfigBankFile).Trim().Trim('"');
            if (!string.IsNullOrEmpty(savedDir) && Directory.Exists(savedDir))
            {
                _txtManualConfigBankDir.Text = savedDir;
                RefreshManualConfigBankFiles(logDetails: true);
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Warn($"Không đọc được cấu hình Config Bank thủ công: {ex.Message}");
        }
    }

    private void SetManualConfigBankFolder(string folderPath)
    {
        string fullDir = Path.GetFullPath(folderPath.Trim().Trim('"'));
        _txtManualConfigBankDir.Text = fullDir;

        try
        {
            File.WriteAllText(SavedManualConfigBankFile, fullDir);
        }
        catch
        {
            // Bỏ qua lỗi lưu cấu hình
        }

        RefreshManualConfigBankFiles(logDetails: true);
        SetStatus($"Đã chọn Config Bank Thay Team thủ công: {fullDir} ({_manualSwapConfigFiles.Count} file .ini).",
            _manualSwapConfigFiles.Count > 0 ? ThemeColors.Success : ThemeColors.Warning);
    }

    private bool BrowseManualConfigBankFolder()
    {
        try
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "Chọn thư mục Config Bank (.ini) để Thay Team thủ công",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            string current = _txtManualConfigBankDir.Text.Trim().Trim('"');
            if (!string.IsNullOrEmpty(current) && Directory.Exists(current))
                dlg.InitialDirectory = current;

            if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
            {
                SetManualConfigBankFolder(dlg.SelectedPath);
                return true;
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Lỗi chọn thư mục Config Bank thủ công: {ex.Message}");
            MessageBox.Show(this, $"Không thể chọn thư mục: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        return false;
    }

    private void RefreshManualConfigBankFiles(bool logDetails)
    {
        string dir = _txtManualConfigBankDir.Text.Trim().Trim('"');
        _manualSwapConfigFiles = _configBankService.ScanIniFiles(dir);

        _lblManualConfigCount.Text = $"{_manualSwapConfigFiles.Count} file .ini";
        if (_manualSwapConfigFiles.Count > 0)
        {
            _lblManualConfigCount.BackColor = Color.FromArgb(220, 252, 231);
            _lblManualConfigCount.ForeColor = Color.FromArgb(21, 128, 61);
        }
        else
        {
            _lblManualConfigCount.BackColor = Color.FromArgb(226, 232, 240);
            _lblManualConfigCount.ForeColor = ThemeColors.TextPrimary;
        }

        if (logDetails && !string.IsNullOrEmpty(dir))
            DebugLogger.Info($"Quét Config Bank thủ công '{dir}': tìm thấy {_manualSwapConfigFiles.Count} file .ini.");
    }

    private async Task ToggleOrRunManualSwapAsync()
    {
        if (_isSwapExecuting)
        {
            CancelAllScheduleOrSwap(logReason: "Người dùng bấm Hủy Thay Team thủ công.");
            return;
        }

        if (!EnsureControllingActive())
            return;

        string dir = _txtManualConfigBankDir.Text.Trim().Trim('"');
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
        {
            if (!BrowseManualConfigBankFolder())
                return;
            dir = _txtManualConfigBankDir.Text.Trim().Trim('"');
        }

        RefreshManualConfigBankFiles(logDetails: true);
        if (_manualSwapConfigFiles.Count == 0)
        {
            MessageBox.Show(this, $"Thư mục Config Bank không có file .ini nào:\n{dir}", "Config Bank trống", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _radModeRotation.Enabled = false;
        _btnRunManualSwap.Text = "⏹ Hủy đang chạy";
        _btnRunManualSwap.BackColor = ThemeColors.Danger;
        _btnRunManualSwap.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);

        try
        {
            await ExecuteFourStepTeamSwapAsync(
                dir,
                "Thủ công",
                _chkManualUseSpecial.Checked,
                (int)_numManualSpecialCount.Value);
        }
        finally
        {
            _btnRunManualSwap.BackColor = ThemeColors.Success;
            _btnRunManualSwap.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
            _radModeRotation.Enabled = true;
            OnManualSpecialOptionChanged();
            UpdateScheduleCountdownLabel();
        }
    }

    private void CancelAllScheduleOrSwap(string logReason)
    {
        _scheduleTimer.Stop();
        _scheduleCts?.Cancel();
        _isRotationArmed = false;
        _isSwapExecuting = false;
        _nextRotationSlot = null;
        _activeScheduleRunAt = null;
        _activeScheduleStepText = string.Empty;

        foreach (var slot in _rotationSlots)
            slot.RuntimeStatus = "Đã dừng";

        _radModeManual.Enabled = true;
        _radModeRotation.Enabled = true;
        _btnAddRotSlot.Enabled = true;
        _btnRemoveRotSlot.Enabled = true;
        _chkRotUseSpecial.Enabled = true;
        _numRotSpecialCount.Enabled = _chkRotUseSpecial.Checked;

        _btnToggleRotation.Text = "▶ Bật hẹn giờ";
        _btnToggleRotation.BackColor = ThemeColors.Success;
        _btnToggleRotation.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);

        _btnRunManualSwap.BackColor = ThemeColors.Success;
        _btnRunManualSwap.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
        OnManualSpecialOptionChanged();

        SortAndBindRotationGrid();
        UpdateScheduleCountdownLabel();
        DebugLogger.Warn($"Đã ngưng chế độ Thay Team: {logReason}");
        SetStatus($"Đã hủy chế độ hẹn giờ / Thay Team ({logReason}).", ThemeColors.Warning);
    }

    private void UpdateScheduleCountdownLabel()
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(UpdateScheduleCountdownLabel); } catch { }
            return;
        }

        if (_isSwapExecuting)
        {
            _lblScheduleCountdown.Text = string.IsNullOrEmpty(_activeScheduleStepText)
                ? "⚙ Đang thực hiện Thay Team..."
                : $"⚙ {_activeScheduleStepText}";
            _lblScheduleCountdown.ForeColor = ThemeColors.Danger;
            return;
        }

        if (!_isRotationArmed || _activeScheduleRunAt is null || _nextRotationSlot is null)
        {
            _lblScheduleCountdown.Text = "Lịch hẹn: Không có";
            _lblScheduleCountdown.ForeColor = ThemeColors.TextSecondary;
            return;
        }

        TimeSpan remaining = _activeScheduleRunAt.Value - DateTime.Now;
        string bankName = _nextRotationSlot.FolderDisplayName;

        if (remaining <= TimeSpan.Zero)
        {
            _lblScheduleCountdown.Text = $"⏳ Đang chạy [{bankName}]...";
            _lblScheduleCountdown.ForeColor = ThemeColors.Warning;
            return;
        }

        int hours = (int)Math.Floor(remaining.TotalHours);
        int minutes = remaining.Minutes;
        if (remaining.TotalMinutes >= 1)
        {
            _lblScheduleCountdown.Text = $"⏳ [{bankName}] còn: {hours:00} giờ {minutes:00} phút";
            _lblScheduleCountdown.ForeColor = ThemeColors.Success;
        }
        else
        {
            _lblScheduleCountdown.Text = $"⏳ [{bankName}] còn: 00 giờ 00 phút ({Math.Max(0, remaining.Seconds):00}s)";
            _lblScheduleCountdown.ForeColor = ThemeColors.Warning;
        }
    }

    private async Task OnScheduleTimerTickAsync()
    {
        if (!_isRotationArmed || _isSwapExecuting || _activeScheduleRunAt is null || _nextRotationSlot is null)
            return;

        UpdateScheduleCountdownLabel();

        if (DateTime.Now >= _activeScheduleRunAt.Value)
        {
            _scheduleTimer.Stop();
            var runningSlot = _nextRotationSlot;
            DateTime triggeredAt = _activeScheduleRunAt.Value;

            runningSlot.RuntimeStatus = runningSlot.UseSpecial
                ? $"⚙ Đang chạy (+ĐB ×{runningSlot.SpecialCount})..."
                : "⚙ Đang chạy 4 bước...";
            SortAndBindRotationGrid();

            bool completed = await ExecuteFourStepTeamSwapAsync(
                runningSlot.ConfigBankDir,
                $"Luân phiên [{runningSlot.FolderDisplayName}]",
                runningSlot.UseSpecial,
                runningSlot.SpecialCount);

            if (_isRotationArmed)
            {
                runningSlot.RuntimeStatus = completed
                    ? $"✓ Đã chạy lúc {DateTime.Now:HH:mm}"
                    : $"⚠ Lỗi lúc {DateTime.Now:HH:mm}";

                // Tự động vòng lặp sang mốc kế tiếp trong danh sách (A -> B -> C -> A)
                DateTime nextRef = DateTime.Now > triggeredAt.AddMinutes(1) ? DateTime.Now : triggeredAt.AddMinutes(1);
                ArmNextRotationSlot(nextRef);
                _scheduleTimer.Start();

                DebugLogger.Info($"[Luân phiên] Chuyển vòng lặp sang mốc kế tiếp: {_nextRotationSlot?.TimeText} ({_nextRotationSlot?.FolderDisplayName}) lúc {_activeScheduleRunAt:HH:mm dd/MM}.");
                SetStatus($"Hoàn tất lượt '{runningSlot.FolderDisplayName}' — chờ lượt kế tiếp: {_nextRotationSlot?.TimeText} ({_nextRotationSlot?.FolderDisplayName}).", ThemeColors.Success);
            }
        }
    }

    /// <summary>
    /// Quy trình tự động 4 bước (hoặc 5 bước nếu có chọn Đặc biệt cho mốc đó) dùng chung cho Chế độ Luân phiên và Chế độ Thủ công:
    /// 1. Dừng Train + chờ 1 phút -> 2. Dis All -> 3. Load Config Bank theo thứ tự (không hiện cảnh báo dư/thiếu) -> 4. Log All (giãn cách theo cài đặt, mặc định 15s) [-> 5. Đặc biệt].
    /// </summary>
    private async Task<bool> ExecuteFourStepTeamSwapAsync(
        string targetConfigBankDir,
        string modeLabel,
        bool useSpecial,
        int requestedSpecialCount)
    {
        _isSwapExecuting = true;
        _scheduleCts?.Cancel();
        _scheduleCts = new CancellationTokenSource();
        CancellationToken ct = _scheduleCts.Token;

        ToggleAllaButtons(false);
        DebugLogger.Info($"================ BẮT ĐẦU QUY TRÌNH THAY TEAM ({modeLabel} | Đặc biệt: {(useSpecial ? $"Có ×{requestedSpecialCount}" : "Không")}) ================");

        try
        {
            var targets = GetControlledWindows();
            if (!_isControlling || targets.Count == 0)
            {
                DebugLogger.Error($"[{modeLabel}] Không có tiến trình nào đang điều khiển -> Hủy lượt.");
                SetStatus($"[{modeLabel}] Hủy do không có tiến trình nào đang điều khiển.", ThemeColors.Danger);
                return false;
            }

            var iniFiles = _configBankService.ScanIniFiles(targetConfigBankDir);
            if (iniFiles.Count == 0)
            {
                DebugLogger.Error($"[{modeLabel}] Không có file .ini nào trong '{targetConfigBankDir}' -> Hủy lượt.");
                SetStatus($"[{modeLabel}] Không tìm thấy file .ini trong '{targetConfigBankDir}'!", ThemeColors.Danger);
                return false;
            }

            // Dư hay thiếu file .ini vẫn xử lý tự động theo thứ tự, không hiện popup cảnh báo
            if (iniFiles.Count != targets.Count)
            {
                DebugLogger.Info($"[{modeLabel}] Số file .ini ({iniFiles.Count}) khác số tiến trình ({targets.Count}) -> Tự động nạp {Math.Min(iniFiles.Count, targets.Count)} cặp theo thứ tự 0->9, A->Z.");
            }

            int totalSteps = useSpecial ? 5 : 4;
            int baseDelayMs = (int)_numWindowDelayMs.Value;
            int logAllDelaySec = CurrentLogAllDelaySec;
            int logAllDelayMs = logAllDelaySec * 1000;

            // BƯỚC 1: Bấm Dừng Train cho team cũ và chờ 1 phút (60 giây)
            _activeScheduleStepText = $"{modeLabel} - Bước 1/{totalSteps}: Dừng Train";
            UpdateScheduleCountdownLabel();
            DebugLogger.Info($"[{modeLabel} - Bước 1/{totalSteps}] Bấm 'Dừng Train' trên {targets.Count} tiến trình...");

            var stopProgress = new Progress<(int Current, int Total, WindowInfo Target)>(p =>
            {
                SetStatus($"[{modeLabel} 1/{totalSteps}] Dừng Train [{p.Current}/{p.Total}] → PID {p.Target.ProcessId}...", ThemeColors.Primary);
            });

            await _windowController.SendControlClickAsync(
                targets, "Dừng Train", null, null, ControlClickMethod.UiAutomationInvoke, false, baseDelayMs, stopProgress, ct);

            DebugLogger.Info($"[{modeLabel} - Bước 1/{totalSteps}] Đã bấm Dừng Train xong -> Chờ 60 giây...");
            for (int sec = 60; sec >= 1; sec--)
            {
                ct.ThrowIfCancellationRequested();
                _activeScheduleStepText = $"Bước 1/{totalSteps}: Chờ {sec}s trước Dis All";
                UpdateScheduleCountdownLabel();
                SetStatus($"[{modeLabel} 1/{totalSteps}] Đã Dừng Train — chờ {sec}s trước khi bấm Dis All...", ThemeColors.Warning);
                await Task.Delay(1000, ct);
            }

            // BƯỚC 2: Bấm Dis All
            _activeScheduleStepText = $"Bước 2/{totalSteps}: Dis All";
            UpdateScheduleCountdownLabel();
            DebugLogger.Info($"[{modeLabel} - Bước 2/{totalSteps}] Bấm 'Dis All' trên {targets.Count} tiến trình...");

            var disProgress = new Progress<(int Current, int Total, WindowInfo Target)>(p =>
            {
                SetStatus($"[{modeLabel} 2/{totalSteps}] Dis All [{p.Current}/{p.Total}] → PID {p.Target.ProcessId}...", ThemeColors.Primary);
            });

            await _windowController.SendControlClickAsync(
                targets, "Dis All", null, null, ControlClickMethod.UiAutomationInvoke, false, baseDelayMs, disProgress, ct);

            await Task.Delay(2000, ct);

            // BƯỚC 3: Tải Config Bank tuần tự
            _activeScheduleStepText = $"Bước 3/{totalSteps}: Tải Config Bank";
            UpdateScheduleCountdownLabel();
            DebugLogger.Info($"[{modeLabel} - Bước 3/{totalSteps}] Nạp tuần tự từ '{targetConfigBankDir}' ({iniFiles.Count} file .ini)...");

            var loadProgress = new Progress<ConfigLoadProgress>(p =>
            {
                if (p.CurrentIndex > 1)
                    BindGridRows();
                SetStatus($"[{modeLabel} 3/{totalSteps}] Tải Config [{p.CurrentIndex}/{p.TotalCount}]: {p.FileName} → PID {p.Target.ProcessId}...", ThemeColors.Primary);
            });

            var loadRes = await _configBankService.LoadConfigsSequentiallyAsync(
                targets, iniFiles, baseDelayMs, loadProgress, ct);
            BindGridRows();

            DebugLogger.Info($"[{modeLabel} - Bước 3/{totalSteps}] Kết quả nạp Config Bank: {loadRes.Succeeded} thành công, {loadRes.Failed} lỗi.");
            await Task.Delay(1500, ct);

            // BƯỚC 4: Bấm Log All với delay cấu hình (mặc định 15 giây) giữa mỗi tiến trình
            _activeScheduleStepText = $"Bước 4/{totalSteps}: Log All ({logAllDelaySec}s/app)";
            UpdateScheduleCountdownLabel();
            DebugLogger.Info($"[{modeLabel} - Bước 4/{totalSteps}] Bấm 'Log All' trên {targets.Count} tiến trình (Delay {logAllDelaySec}s/tiến trình)...");

            var logProgress = new Progress<(int Current, int Total, WindowInfo Target)>(p =>
            {
                SetStatus($"[{modeLabel} 4/{totalSteps}] Log All [{p.Current}/{p.Total}] → PID {p.Target.ProcessId} ({p.Target.Title})...", ThemeColors.Primary);
            });

            var logRes = await _windowController.SendControlClickAsync(
                targets,
                "Log All",
                null,
                null,
                ControlClickMethod.UiAutomationInvoke,
                false,
                logAllDelayMs,
                logProgress,
                ct,
                (doneIdx, total, remainSec, nextWin) =>
                {
                    _activeScheduleStepText = $"Bước 4/{totalSteps}: Log All [{doneIdx}/{total}] chờ {remainSec}s";
                    UpdateScheduleCountdownLabel();
                    SetStatus($"[{modeLabel} 4/{totalSteps}] Đã Log All [{doneIdx}/{total}] — chờ {remainSec}s trước khi chuyển sang PID {nextWin.ProcessId}...", ThemeColors.Warning);
                });

            // BƯỚC 5 (tùy chọn): Bấm chuỗi tự động 'Đặc biệt' theo thứ tự K tiến trình đầu tiên đã nạp file .ini
            string specialNote = string.Empty;
            if (useSpecial)
            {
                int loadedPairs = Math.Min(targets.Count, iniFiles.Count);
                int specialLimit = Math.Min(requestedSpecialCount, loadedPairs > 0 ? loadedPairs : targets.Count);
                var specialTargets = targets.Take(specialLimit).ToList();

                DebugLogger.Info($"[{modeLabel} - Bước 5/5] Đang chạy quy trình 'Đặc biệt' theo thứ tự cho {specialTargets.Count} tiến trình đầu tiên...");
                await Task.Delay(1500, ct);

                var (specOk, specErr) = await RunSpecialWorkflowSequentiallyAsync(
                    specialTargets,
                    $"{modeLabel} 5/5 - Đặc biệt",
                    stepText =>
                    {
                        _activeScheduleStepText = stepText;
                        UpdateScheduleCountdownLabel();
                    },
                    ct);

                specialNote = $", Đặc biệt: {specOk}/{specialTargets.Count}";
                DebugLogger.Info($"[{modeLabel} - Bước 5/5] Hoàn tất quy trình 'Đặc biệt': {specOk}/{specialTargets.Count} tiến trình không lỗi (tổng lỗi bước con={specErr}).");
            }

            DebugLogger.Info($"================ HOÀN TẤT ({modeLabel}): Load={loadRes.Succeeded}, LogAll={logRes.Succeeded}/{targets.Count}{specialNote} ================");
            SetStatus($"Hoàn tất Thay Team ({modeLabel})! Nạp Config: {loadRes.Succeeded}, Log All: {logRes.Succeeded}/{targets.Count}{specialNote}.", ThemeColors.Success);
            return true;
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn($"[{modeLabel}] Quy trình 4 bước đã bị hủy giữa chừng.");
            SetStatus($"Đã hủy quy trình Thay Team ({modeLabel}).", ThemeColors.Warning);
            return false;
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[{modeLabel}] Lỗi ngoại lệ trong quy trình 4 bước: {ex}");
            SetStatus($"Lỗi Thay Team ({modeLabel}): {ex.Message}", ThemeColors.Danger);
            return false;
        }
        finally
        {
            _isSwapExecuting = false;
            _activeScheduleStepText = string.Empty;
            UpdateScheduleCountdownLabel();
            ToggleAllaButtons(true);
        }
    }

    #endregion

    private async Task ExecuteConfigBankLoadAsync()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ để nạp Config Bank.", ThemeColors.Warning);
            return;
        }

        string bankDir = _txtConfigBankDir.Text.Trim().Trim('"');
        if (string.IsNullOrEmpty(bankDir) || !Directory.Exists(bankDir))
        {
            var pickChoice = MessageBox.Show(
                this,
                "Bạn chưa chọn thư mục Config Bank (chứa các file .ini).\nBạn có muốn chọn thư mục Config Bank ngay bây giờ không?",
                "Chưa chọn Config Bank",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (pickChoice != DialogResult.Yes || !BrowseConfigBankFolder())
                return;

            bankDir = _txtConfigBankDir.Text.Trim().Trim('"');
        }

        RefreshConfigBankFiles(logDetails: true);

        int procCount = targets.Count;
        int fileCount = _configBankFiles.Count;

        if (fileCount == 0)
        {
            DebugLogger.Warn($"Config Bank '{bankDir}' không có file .ini nào.");
            MessageBox.Show(
                this,
                $"Không tìm thấy file .ini nào trong thư mục Config Bank:\n{bankDir}\n\nVui lòng kiểm tra lại thư mục!",
                "Config Bank trống",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        if (fileCount > procCount)
        {
            string previewList = string.Join(
                Environment.NewLine,
                _configBankFiles.Take(Math.Min(procCount, 10)).Select((f, idx) => $"  {idx + 1}. {Path.GetFileName(f)}"));
            if (procCount > 10)
                previewList += $"{Environment.NewLine}  ... (và {procCount - 10} file tiếp theo)";

            DebugLogger.Info($"Config Bank dư file: {fileCount} file .ini > {procCount} tiến trình. Chờ xác nhận nạp theo thứ tự 0->9, A->Z.");

            var confirmSurplus = MessageBox.Show(
                this,
                $"Thư mục Config Bank có {fileCount} file .ini (dư {fileCount - procCount} file so với {procCount} tiến trình đang chọn).\n\n" +
                $"Hệ thống sẽ tự động nạp {procCount} file đầu tiên theo thứ tự tên file (0 → 9, A → Z):\n{previewList}\n\n" +
                "Bấm OK để bắt đầu nạp tuần tự.",
                "Thông báo thứ tự nạp Config Bank",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Information);

            if (confirmSurplus != DialogResult.OK)
            {
                DebugLogger.Info("Người dùng đã hủy nạp Config Bank ở bước thông báo dư file.");
                return;
            }
        }
        else if (fileCount < procCount)
        {
            int missing = procCount - fileCount;
            DebugLogger.Warn($"Config Bank thiếu file: chỉ có {fileCount} file .ini < {procCount} tiến trình (thiếu {missing}).");

            var confirmShortage = MessageBox.Show(
                this,
                $"Cảnh báo: Config Bank chỉ có {fileCount} file .ini nhưng đang chọn {procCount} tiến trình (thiếu {missing} file)!\n\n" +
                $"• Bấm OK nếu không thay đổi: vẫn nạp tự động {fileCount} file cho {fileCount} tiến trình đầu tiên ({missing} tiến trình còn dư sẽ bỏ qua không nạp).\n" +
                "• Bấm Cancel để dừng lại và kiểm tra lại thư mục Config Bank.",
                "Cảnh báo thiếu file Config (.ini)",
                MessageBoxButtons.OKCancel,
                MessageBoxIcon.Warning);

            if (confirmShortage != DialogResult.OK)
            {
                DebugLogger.Info("Người dùng đã dừng nạp Config Bank để kiểm tra lại số lượng file thiếu.");
                return;
            }
        }

        int loadCount = Math.Min(procCount, fileCount);
        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();

        ToggleAllaButtons(false);
        try
        {
            var progress = new Progress<ConfigLoadProgress>(p =>
            {
                if (p.CurrentIndex > 1)
                    BindGridRows();
                SetStatus($"Đang tải Config [{p.CurrentIndex}/{p.TotalCount}]: {p.FileName} → PID {p.Target.ProcessId}...", ThemeColors.Primary);
            });

            var res = await _configBankService.LoadConfigsSequentiallyAsync(
                targets,
                _configBankFiles,
                (int)_numWindowDelayMs.Value,
                progress,
                _inputCts.Token);

            BindGridRows();

            if (res.Failed > 0 && res.Succeeded == 0)
            {
                SetStatus($"Nạp Config Bank thất bại ({res.Failed}/{loadCount}): {res.LastError} (Xem tab Nhật ký Debug)", ThemeColors.Danger);
            }
            else if (res.Failed > 0)
            {
                SetStatus($"Nạp Config Bank xong: {res.Succeeded}/{loadCount} thành công, {res.Failed} lỗi ({res.LastError}).", ThemeColors.Warning);
            }
            else
            {
                string skippedNote = procCount > fileCount ? $" (bỏ qua {procCount - fileCount} tiến trình dư)" : string.Empty;
                SetStatus($"Hoàn tất nạp tuần tự {res.Succeeded}/{loadCount} file Config Bank!{skippedNote}", ThemeColors.Success);
            }
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("Đã hủy giữa chừng tiến trình nạp Config Bank.");
            SetStatus("Đã dừng nạp Config Bank.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Lỗi ngoại lệ khi nạp Config Bank: {ex}");
            SetStatus($"Lỗi nạp Config Bank: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    /// <summary>
    /// Chuỗi thao tác tự động nút "Đặc biệt" dùng chung cho Khu vực 3 và bước Đặc biệt của Khu vực 4.
    /// Chạy tuần tự theo đúng thứ tự từng tiến trình:
    /// 1. Mở tab "Đặc biệt" -> chờ 5s (+ tự chuyển sub-tab "Đội Hình Hỗ Trợ" nếu cần)
    /// 2. Bấm "Kết nối 15 Acc" -> chờ 5s
    /// 3. Bấm "Nhận quà & Vận tiêu" -> chờ 60s
    /// 4. Bấm "PBĐ Tất cả (2x)"
    /// </summary>
    private async Task<(int CleanProcesses, int TotalStepErrors)> RunSpecialWorkflowSequentiallyAsync(
        IReadOnlyList<WindowInfo> targets,
        string prefix,
        Action<string>? onStepStatus,
        CancellationToken ct)
    {
        int baseDelayMs = (int)_numWindowDelayMs.Value;
        int cleanProcesses = 0;
        int totalStepErrors = 0;

        for (int i = 0; i < targets.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var target = targets[i];
            int idx = i + 1;
            int stepErrorsThisWindow = 0;

            DebugLogger.Info($"[{prefix} {idx}/{targets.Count}] Bắt đầu trên PID={target.ProcessId} ({target.Title})...");

            // 1. Bấm tab "Đặc biệt" -> chờ 5s
            string s1 = $"[{prefix} {idx}/{targets.Count}] Mở tab 'Đặc biệt' → PID {target.ProcessId}...";
            onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Mở tab");
            SetStatus(s1, ThemeColors.Primary);

            var r1 = await _windowController.SelectTabOrClickSequentiallyAsync([target], "Đặc biệt", 0, null, ct);
            stepErrorsThisWindow += r1.Failed;

            for (int sec = 5; sec >= 1; sec--)
            {
                ct.ThrowIfCancellationRequested();
                onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Chờ {sec}s → Kết nối 15 Acc");
                SetStatus($"[{prefix} {idx}/{targets.Count}] PID {target.ProcessId} — đã mở tab Đặc biệt, chờ {sec}s trước khi 'Kết nối 15 Acc'...", ThemeColors.Warning);
                await Task.Delay(1000, ct);
            }

            bool hasConnectBtn = await Task.Run(() =>
                UiAutomationHelper.FindBestButton(target.Hwnd, "Kết nối 15 Acc", out _) is not null, ct);
            if (!hasConnectBtn)
            {
                var (subOk, subMethod, _) = await UiAutomationHelper.SelectTabOrClickAsync(target.Hwnd, "Đội Hình Hỗ Trợ", ct);
                if (subOk)
                {
                    DebugLogger.Debug($"PID={target.ProcessId}: Tự chuyển sang sub-tab 'Đội Hình Hỗ Trợ' ({subMethod}).");
                    await Task.Delay(400, ct);
                }
            }

            // 2. Bấm "Kết nối 15 Acc" -> chờ 5s
            onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Kết nối 15 Acc");
            SetStatus($"[{prefix} {idx}/{targets.Count}] Bấm 'Kết nối 15 Acc' → PID {target.ProcessId}...", ThemeColors.Primary);
            var r2 = await _windowController.SendControlClickAsync([target], "Kết nối 15 Acc", null, null, ControlClickMethod.UiAutomationInvoke, false, 0, null, ct);
            stepErrorsThisWindow += r2.Failed;

            for (int sec = 5; sec >= 1; sec--)
            {
                ct.ThrowIfCancellationRequested();
                onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Chờ {sec}s → Quà & Vận tiêu");
                SetStatus($"[{prefix} {idx}/{targets.Count}] PID {target.ProcessId} — đã bấm Kết nối 15 Acc, chờ {sec}s trước khi 'Nhận quà & Vận tiêu'...", ThemeColors.Warning);
                await Task.Delay(1000, ct);
            }

            // 3. Bấm "Nhận quà & Vận tiêu" -> chờ 60s
            onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Quà & Vận tiêu");
            SetStatus($"[{prefix} {idx}/{targets.Count}] Bấm 'Nhận quà & Vận tiêu' → PID {target.ProcessId}...", ThemeColors.Primary);
            var r3 = await _windowController.SendControlClickAsync([target], "Nhận quà & Vận tiêu", null, null, ControlClickMethod.UiAutomationInvoke, false, 0, null, ct);
            stepErrorsThisWindow += r3.Failed;

            for (int sec = 60; sec >= 1; sec--)
            {
                ct.ThrowIfCancellationRequested();
                onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: Chờ {sec}s → PBĐ");
                SetStatus($"[{prefix} {idx}/{targets.Count}] PID {target.ProcessId} — chờ {sec}s trước khi bấm 'PBĐ Tất cả (2x)'...", ThemeColors.Warning);
                await Task.Delay(1000, ct);
            }

            // 4. Bấm "PBĐ Tất cả (2x)"
            onStepStatus?.Invoke($"Đặc biệt [{idx}/{targets.Count}]: PBĐ (2x)");
            SetStatus($"[{prefix} {idx}/{targets.Count}] Bấm 'PBĐ Tất cả (2x)' → PID {target.ProcessId}...", ThemeColors.Primary);
            var r4 = await _windowController.SendControlClickAsync([target], "PBĐ Tất cả (2x)", null, null, ControlClickMethod.UiAutomationInvoke, false, 0, null, ct);
            stepErrorsThisWindow += r4.Failed;

            totalStepErrors += stepErrorsThisWindow;
            if (stepErrorsThisWindow == 0)
            {
                cleanProcesses++;
                DebugLogger.Info($"[{prefix} {idx}/{targets.Count}] Hoàn tất trên PID={target.ProcessId} ({target.Title}) không lỗi.");
            }
            else
            {
                DebugLogger.Warn($"[{prefix} {idx}/{targets.Count}] Hoàn tất trên PID={target.ProcessId} với {stepErrorsThisWindow} lỗi bước con.");
            }

            if (baseDelayMs > 0 && i < targets.Count - 1)
                await Task.Delay(baseDelayMs, ct);
        }

        return (cleanProcesses, totalStepErrors);
    }

    private async Task ExecuteSpecialSequenceAsync()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để chạy tác vụ Đặc biệt.", ThemeColors.Warning);
            return;
        }

        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();
        CancellationToken ct = _inputCts.Token;

        ToggleAllaButtons(false);
        DebugLogger.Info($"================ BẮT ĐẦU QUY TRÌNH 'ĐẶC BIỆT' TRÊN {targets.Count} TIẾN TRÌNH ================");

        try
        {
            var (cleanProcesses, totalErrors) = await RunSpecialWorkflowSequentiallyAsync(targets, "Đặc biệt", null, ct);
            DebugLogger.Info($"================ HOÀN TẤT QUY TRÌNH 'ĐẶC BIỆT' ({cleanProcesses}/{targets.Count} thành công, {totalErrors} lỗi) ================");

            if (totalErrors == 0)
                SetStatus($"Thực hiện xong quy trình Đặc biệt trên {cleanProcesses}/{targets.Count} tiến trình!", ThemeColors.Success);
            else
                SetStatus($"Hoàn tất quy trình Đặc biệt ({cleanProcesses}/{targets.Count} sạch lỗi, {totalErrors} lỗi bước con — xem Nhật ký Debug).", ThemeColors.Warning);
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("[Đặc biệt] Đã hủy quy trình Đặc biệt giữa chừng.");
            SetStatus("Đã dừng quy trình Đặc biệt.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Đặc biệt] Lỗi ngoại lệ: {ex}");
            SetStatus($"Lỗi quy trình Đặc biệt: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    private async Task ToggleAllMenuMirrorAsync()
    {
        if (_mirrorService.CurrentMode == ActiveMirrorMode.AllMenu)
        {
            _mirrorService.StopActiveSession(silent: false, customMessage: "Đã hủy phiên đồng bộ 'Tất cả'.");
            return;
        }

        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Tất cả'.", ThemeColors.Warning);
            return;
        }

        await _mirrorService.StartAllMenuSessionAsync(targets);
    }

    private async Task ToggleSettingAutoMirrorAsync()
    {
        if (_mirrorService.CurrentMode == ActiveMirrorMode.SettingAuto)
        {
            _mirrorService.StopActiveSession(silent: false, customMessage: "Đã dừng đồng bộ 'Setting Tự Động'.");
            return;
        }

        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Setting Tự Động'.", ThemeColors.Warning);
            return;
        }

        await _mirrorService.StartSettingAutoSessionAsync(targets);
    }

    private void OnMirrorModeChanged(ActiveMirrorMode mode)
    {
        if (IsDisposed)
            return;

        switch (mode)
        {
            case ActiveMirrorMode.AllMenu:
                ToggleAllaButtons(false);
                _btnAllaAllMenu.Enabled = true;
                _btnAllaAllMenu.Text = "⏹ Hủy chờ 'Tất cả'";
                _btnAllaAllMenu.BackColor = Color.FromArgb(254, 242, 242);
                _btnAllaAllMenu.ForeColor = ThemeColors.Danger;
                break;

            case ActiveMirrorMode.SettingAuto:
                ToggleAllaButtons(false);
                _btnAllaSettingAuto.Enabled = true;
                _btnAllaSettingAuto.Text = "⏹ Dừng đồng bộ Setting";
                _btnAllaSettingAuto.BackColor = Color.FromArgb(254, 242, 242);
                _btnAllaSettingAuto.ForeColor = ThemeColors.Danger;
                break;

            default:
                _btnAllaAllMenu.Text = "📋 Tất cả";
                _btnAllaAllMenu.BackColor = ThemeColors.SecondaryBtnBg;
                _btnAllaAllMenu.ForeColor = ThemeColors.TextPrimary;

                _btnAllaSettingAuto.Text = "⚙ Setting Tự Động";
                _btnAllaSettingAuto.BackColor = ThemeColors.SecondaryBtnBg;
                _btnAllaSettingAuto.ForeColor = ThemeColors.TextPrimary;

                ToggleAllaButtons(true);
                break;
        }
    }

    private async Task ExecuteQuickSaveF2Async()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để Lưu Nhanh (F2).", ThemeColors.Warning);
            return;
        }

        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();
        CancellationToken ct = _inputCts.Token;

        ToggleAllaButtons(false);
        int delayMs = (int)_numWindowDelayMs.Value;
        int byButton = 0;
        int byKeyF2 = 0;
        int failed = 0;
        string? lastErr = null;

        DebugLogger.Info($"=== Bắt đầu 'Lưu Nhanh (F2)' trên {targets.Count} tiến trình (Delay={delayMs}ms) ===");

        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var target = targets[i];
                SetStatus($"Đang Lưu Nhanh (F2) [{i + 1}/{targets.Count}] → PID {target.ProcessId} ({target.Title})...", ThemeColors.Primary);

                // Ưu tiên 1: Tìm & bấm nút "Lưu Nhanh (F2)" (hoặc "Lưu Nhanh") bằng UI Automation chạy ngầm
                var btn = await Task.Run(() =>
                    UiAutomationHelper.FindBestButton(target.Hwnd, "Lưu Nhanh (F2)", out _)
                    ?? UiAutomationHelper.FindBestButton(target.Hwnd, "Lưu Nhanh", out _), ct);

                bool done = false;
                if (btn is not null && btn.IsEnabled)
                {
                    var (ok, method, err) = await UiAutomationHelper.ActivateButtonAsync(
                        target.Hwnd,
                        btn,
                        ControlClickMethod.UiAutomationInvoke,
                        fireAndForgetForModalDialog: true,
                        ct);

                    if (ok)
                    {
                        byButton++;
                        done = true;
                        DebugLogger.Info($"[Lưu Nhanh F2] [{i + 1}/{targets.Count}] PID={target.ProcessId}: THÀNH CÔNG bằng nút '{btn.DisplayName}' ({method}).");
                    }
                    else
                    {
                        DebugLogger.Warn($"[Lưu Nhanh F2] PID={target.ProcessId}: Bấm nút '{btn.DisplayName}' thất bại ({err}), chuyển sang gửi phím F2...");
                    }
                }

                // Ưu tiên 2 (dự phòng giao diện thu gọn không có nút Lưu Nhanh): Gửi phím F2 chạy ngầm vào tiến trình
                if (!done)
                {
                    var keyRes = await _windowController.SendBackgroundKeyAsync(
                        [target],
                        Keys.F2,
                        useSendMessage: false,
                        delayBetweenWindowsMs: 0,
                        ct);

                    if (keyRes.Succeeded > 0)
                    {
                        byKeyF2++;
                        DebugLogger.Info($"[Lưu Nhanh F2] [{i + 1}/{targets.Count}] PID={target.ProcessId}: Không thấy nút (giao diện thu gọn) -> Đã gửi phím F2 ngầm thành công.");
                    }
                    else
                    {
                        failed++;
                        lastErr = keyRes.LastError ?? "Không thể gửi phím F2.";
                        DebugLogger.Error($"[Lưu Nhanh F2] [{i + 1}/{targets.Count}] PID={target.ProcessId}: THẤT BẠI gửi phím F2 -> {lastErr}");
                    }
                }

                if (delayMs > 0 && i < targets.Count - 1)
                    await Task.Delay(delayMs, ct);
            }

            int totalOk = byButton + byKeyF2;
            DebugLogger.Info($"=== Kết thúc 'Lưu Nhanh (F2)': {totalOk}/{targets.Count} thành công (Nút={byButton}, Phím F2={byKeyF2}, Lỗi={failed}) ===");

            if (failed == 0)
                SetStatus($"Hoàn tất Lưu Nhanh (F2) trên {totalOk}/{targets.Count} tiến trình (Bấm nút: {byButton}, Phím F2: {byKeyF2}).", ThemeColors.Success);
            else
                SetStatus($"Lưu Nhanh (F2): {totalOk}/{targets.Count} thành công (Nút: {byButton}, F2: {byKeyF2}), {failed} lỗi ({lastErr}).", ThemeColors.Warning);
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("[Lưu Nhanh F2] Đã hủy giữa chừng.");
            SetStatus("Đã dừng thao tác Lưu Nhanh (F2).", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Lưu Nhanh F2] Lỗi ngoại lệ: {ex.Message}");
            SetStatus($"Lỗi Lưu Nhanh (F2): {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    private async Task ExecuteShopAutoTicketAsync()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để chạy quy trình Shop.", ThemeColors.Warning);
            return;
        }

        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();
        CancellationToken ct = _inputCts.Token;

        ToggleAllaButtons(false);
        int delayMs = (int)_numWindowDelayMs.Value;
        int totalTabsChecked = 0;
        int newlyCheckedCount = 0;
        int alreadyCheckedCount = 0;
        int errorCount = 0;

        const string targetCheckBoxName = "Tự động mua Vé Dị Giới";
        DebugLogger.Info($"================ BẮT ĐẦU QUY TRÌNH 'SHOP' ({targetCheckBoxName}) TRÊN {targets.Count} TIẾN TRÌNH ================");

        try
        {
            for (int p = 0; p < targets.Count; p++)
            {
                ct.ThrowIfCancellationRequested();
                var target = targets[p];

                if (!Native.User32.IsWindow(target.Hwnd))
                {
                    errorCount++;
                    DebugLogger.Warn($"[Shop] Tiến trình [{p + 1}/{targets.Count}] PID={target.ProcessId}: Cửa sổ không còn tồn tại.");
                    continue;
                }

                if (Native.User32.IsIconic(target.Hwnd))
                {
                    Native.User32.ShowWindow(target.Hwnd, Native.User32.SW_RESTORE);
                    await Task.Delay(120, ct);
                }

                SetStatus($"[Shop] Tiến trình [{p + 1}/{targets.Count}] PID {target.ProcessId}: Đang quét các tab đội hình...", ThemeColors.Primary);
                var teamTabs = await Task.Run(() => UiAutomationHelper.FindTeamMemberTabs(target.Hwnd), ct);
                DebugLogger.Info($"[Shop] Tiến trình [{p + 1}/{targets.Count}] PID={target.ProcessId} ({target.Title}): Tìm thấy {teamTabs.Count} tab đội hình [{string.Join(", ", teamTabs.Select(t => t.NormalizedName))}].");

                if (teamTabs.Count == 0)
                {
                    // Dự phòng nếu không quét được hàng tab đội hình -> kiểm tra ngay tab đang hiển thị
                    totalTabsChecked++;
                    var (st, detail) = await EnsureShopTicketOnCurrentTabAsync(target.Hwnd, targetCheckBoxName, ct);
                    if (st == UiAutomationHelper.CheckBoxEnsureStatus.NewlyChecked)
                        newlyCheckedCount++;
                    else if (st == UiAutomationHelper.CheckBoxEnsureStatus.AlreadyChecked)
                        alreadyCheckedCount++;
                    else
                        errorCount++;

                    DebugLogger.Info($"[Shop] PID={target.ProcessId} (Tab hiện tại): {st} - {detail}");
                }
                else
                {
                    for (int t = 0; t < teamTabs.Count; t++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var tab = teamTabs[t];
                        totalTabsChecked++;

                        SetStatus($"[Shop] Tiến trình [{p + 1}/{targets.Count}] PID {target.ProcessId} — Tab [{t + 1}/{teamTabs.Count}] '{tab.NormalizedName}'...", ThemeColors.Primary);

                        // 1. Chuyển sang tab đội hình hiện tại (chạy ngầm, không chiếm chuột)
                        var (selOk, selMethod, selErr) = await UiAutomationHelper.SelectTabElementAsync(target.Hwnd, tab.Element, tab.NormalizedName, ct);
                        if (!selOk)
                        {
                            errorCount++;
                            DebugLogger.Warn($"[Shop] PID={target.ProcessId} Tab [{t + 1}/{teamTabs.Count}] '{tab.NormalizedName}': Không chuyển được tab -> {selErr}");
                            continue;
                        }

                        await Task.Delay(150, ct);

                        // 2. Mở Thông báo & Chat -> Shop (nếu chưa hiện) và tick "Tự động mua Vé Dị Giới" nếu đang bỏ trống
                        var (st, detail) = await EnsureShopTicketOnCurrentTabAsync(target.Hwnd, targetCheckBoxName, ct);
                        if (st == UiAutomationHelper.CheckBoxEnsureStatus.NewlyChecked)
                        {
                            newlyCheckedCount++;
                            DebugLogger.Info($"[Shop] PID={target.ProcessId} Tab [{t + 1}/{teamTabs.Count}] '{tab.NormalizedName}' ({selMethod}): MỚI TICK -> {detail}");
                        }
                        else if (st == UiAutomationHelper.CheckBoxEnsureStatus.AlreadyChecked)
                        {
                            alreadyCheckedCount++;
                            DebugLogger.Debug($"[Shop] PID={target.ProcessId} Tab [{t + 1}/{teamTabs.Count}] '{tab.NormalizedName}': ĐÃ TICK SẴN -> {detail}");
                        }
                        else
                        {
                            errorCount++;
                            DebugLogger.Warn($"[Shop] PID={target.ProcessId} Tab [{t + 1}/{teamTabs.Count}] '{tab.NormalizedName}': LỖI ({st}) -> {detail}");
                        }

                        if (t < teamTabs.Count - 1)
                            await Task.Delay(100, ct);
                    }
                }

                if (delayMs > 0 && p < targets.Count - 1)
                    await Task.Delay(delayMs, ct);
            }

            DebugLogger.Info($"================ HOÀN TẤT 'SHOP': {targets.Count} tiến trình, {totalTabsChecked} tab (Mới tick: {newlyCheckedCount}, Đã tick sẵn: {alreadyCheckedCount}, Lỗi: {errorCount}) ================");

            if (errorCount == 0)
            {
                SetStatus($"Hoàn tất Shop ({targets.Count} tiến trình / {totalTabsChecked} tab): Mới tick {newlyCheckedCount}, Đã bật sẵn {alreadyCheckedCount}!", ThemeColors.Success);
            }
            else
            {
                SetStatus($"Xong Shop ({targets.Count} tiến trình / {totalTabsChecked} tab): Mới tick {newlyCheckedCount}, Đã bật {alreadyCheckedCount}, {errorCount} lỗi (xem Debug).", ThemeColors.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("[Shop] Đã hủy giữa chừng quy trình Shop.");
            SetStatus("Đã dừng quy trình Shop.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Shop] Lỗi ngoại lệ: {ex.Message}");
            SetStatus($"Lỗi quy trình Shop: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    private static async Task<(UiAutomationHelper.CheckBoxEnsureStatus Status, string Detail)> EnsureShopTicketOnCurrentTabAsync(
        IntPtr windowHwnd,
        string checkBoxName,
        CancellationToken ct)
    {
        // 1. Kiểm tra ngay xem hộp kiểm đã hiển thị sẵn ở tab Shop chưa
        var check1 = await UiAutomationHelper.EnsureCheckBoxCheckedAsync(windowHwnd, checkBoxName, ct);
        if (check1.Status != UiAutomationHelper.CheckBoxEnsureStatus.NotFound)
            return check1;

        // 2. Chưa thấy -> thử chuyển sang sub-tab "Shop"
        var (shopOk, _, _) = await UiAutomationHelper.SelectTabOrClickAsync(windowHwnd, "Shop", ct);
        if (shopOk)
        {
            await Task.Delay(160, ct);
            var check2 = await UiAutomationHelper.EnsureCheckBoxCheckedAsync(windowHwnd, checkBoxName, ct);
            if (check2.Status != UiAutomationHelper.CheckBoxEnsureStatus.NotFound)
                return check2;
        }

        // 3. Nếu vẫn chưa thấy "Shop" (vì tab đội hình này đang mở Nhiệm Vụ / Thùng đồ...) -> chọn "Thông báo & Chat" trước rồi chọn "Shop"
        var (chatOk, _, _) = await UiAutomationHelper.SelectTabOrClickAsync(windowHwnd, "Thông báo & Chat", ct);
        if (chatOk)
        {
            await Task.Delay(140, ct);
            await UiAutomationHelper.SelectTabOrClickAsync(windowHwnd, "Shop", ct);
            await Task.Delay(170, ct);
            return await UiAutomationHelper.EnsureCheckBoxCheckedAsync(windowHwnd, checkBoxName, ct);
        }

        return (UiAutomationHelper.CheckBoxEnsureStatus.NotFound, $"Không tìm thấy tab 'Thông báo & Chat' / 'Shop' hoặc hộp kiểm '{checkBoxName}'.");
    }

    private void ToggleAllaButtons(bool enabled)
    {
        _btnAllaLogAll.Enabled = enabled;
        _btnAllaDisAll.Enabled = enabled;
        _btnAllaStartTrain.Enabled = enabled;
        _btnAllaStopTrain.Enabled = enabled;
        _btnAllaLoadConfig.Enabled = enabled;
        _btnAllaSpecial.Enabled = enabled;
        _btnAllaAllMenu.Enabled = enabled;
        _btnAllaSettingAuto.Enabled = enabled;
        _btnAllaQuickSaveF2.Enabled = enabled;
        _btnAllaShop.Enabled = enabled;
    }

    private async Task CheckUpdateSilentlyOnStartupAsync()
    {
        string? repo = UpdateService.LoadSavedRepo();
        if (string.IsNullOrEmpty(repo))
            return;

        try
        {
            var result = await UpdateService.CheckForUpdateAsync(repo);
            if (IsDisposed)
                return;

            if (string.IsNullOrEmpty(result.ErrorMessage) && result.HasUpdate)
            {
                _lblUpdateNotice.Text = $"• Có phiên bản mới ({result.LatestVersion})";
                _lblUpdateNotice.Visible = true;
            }
        }
        catch
        {
            // Bỏ qua lỗi mạng khi kiểm tra ngầm lúc khởi động
        }
    }

    private async Task CheckAndApplyUpdateAsync()
    {
        string? repo = UpdateService.LoadSavedRepo();
        if (string.IsNullOrEmpty(repo))
        {
            repo = PromptGitHubRepoSlug();
            if (string.IsNullOrEmpty(repo))
                return;
        }

        _btnCheckUpdate.Enabled = false;
        _btnCheckUpdate.Text = "⏳ Đang kiểm tra...";
        SetStatus($"Đang kiểm tra bản cập nhật từ GitHub ({repo})...", ThemeColors.Primary);

        try
        {
            var result = await UpdateService.CheckForUpdateAsync(repo);
            if (!string.IsNullOrEmpty(result.ErrorMessage))
            {
                DebugLogger.Warn($"Kiểm tra cập nhật thất bại ({repo}): {result.ErrorMessage}");
                var retry = MessageBox.Show(
                    this,
                    $"Không kiểm tra được bản cập nhật từ '{repo}':\n{result.ErrorMessage}\n\nBạn có muốn đổi lại tên repo GitHub không?",
                    "Lỗi kiểm tra cập nhật",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (retry == DialogResult.Yes)
                {
                    string? newRepo = PromptGitHubRepoSlug(repo);
                    if (!string.IsNullOrEmpty(newRepo))
                        await CheckAndApplyUpdateAsync();
                }
                return;
            }

            if (!result.HasUpdate)
            {
                _lblUpdateNotice.Visible = false;
                SetStatus($"Bạn đang dùng phiên bản mới nhất ({result.CurrentVersion}).", ThemeColors.Success);
                MessageBox.Show(
                    this,
                    $"Bot Manager hiện tại ({result.CurrentVersion}) đã là phiên bản mới nhất trên GitHub ({result.LatestVersion}).",
                    "Đã cập nhật mới nhất",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            if (string.IsNullOrEmpty(result.DownloadUrl))
            {
                MessageBox.Show(
                    this,
                    $"Đã có phiên bản mới {result.LatestVersion}, nhưng Release trên GitHub chưa đính kèm file .zip!",
                    "Thiếu file cập nhật",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            var confirm = MessageBox.Show(
                this,
                $"Đã có phiên bản mới: {result.LatestVersion} (hiện tại: {result.CurrentVersion}).\n\nBạn có muốn tải về và tự động cập nhật ngay bây giờ không?\n(Các file cấu hình của bạn sẽ được giữ nguyên.)",
                "Có bản cập nhật mới",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);

            if (confirm != DialogResult.Yes)
                return;

            _btnCheckUpdate.Text = "⬇ Đang tải...";
            SetStatus($"Đang tải bản cập nhật {result.LatestVersion}...", ThemeColors.Primary);
            await UpdateService.DownloadAndApplyUpdateAsync(result.DownloadUrl);
            Application.Exit();
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"Lỗi cập nhật: {ex.Message}");
            MessageBox.Show(this, $"Lỗi khi cập nhật: {ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            if (!IsDisposed)
            {
                _btnCheckUpdate.Enabled = true;
                _btnCheckUpdate.Text = "⬆ Cập nhật";
            }
        }
    }

    private string? PromptGitHubRepoSlug(string? current = null)
    {
        using var dlg = new Form
        {
            Text = "Cấu hình GitHub Repo cập nhật",
            Size = new Size(440, 170),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false
        };

        var lbl = new Label
        {
            Text = "Nhập repo GitHub (dạng username/ten-repo hoặc dán link GitHub):",
            Left = 14,
            Top = 14,
            Width = 395
        };
        var txt = new TextBox
        {
            Left = 14,
            Top = 40,
            Width = 395,
            Text = current ?? string.Empty,
            PlaceholderText = "Ví dụ: nguyenvana/BotManager"
        };
        var btnOk = new Button
        {
            Text = "Lưu & Kiểm tra",
            Left = 215,
            Top = 80,
            Width = 105,
            Height = 30,
            DialogResult = DialogResult.OK
        };
        var btnCancel = new Button
        {
            Text = "Hủy",
            Left = 328,
            Top = 80,
            Width = 80,
            Height = 30,
            DialogResult = DialogResult.Cancel
        };

        dlg.Controls.AddRange([lbl, txt, btnOk, btnCancel]);
        dlg.AcceptButton = btnOk;
        dlg.CancelButton = btnCancel;

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return null;

        string? normalized = UpdateService.NormalizeRepoSlug(txt.Text);
        if (string.IsNullOrEmpty(normalized))
        {
            MessageBox.Show(this, "Định dạng repo không hợp lệ! Hãy nhập dạng: username/ten-repo", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        UpdateService.SaveRepo(normalized);
        return normalized;
    }

    private static bool IsRunningAsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}
