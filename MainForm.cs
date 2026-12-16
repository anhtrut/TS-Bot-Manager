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
    private string _configBankFolderPath = string.Empty;
    private bool _isManualConfigSelection;
    private List<string> _selectedManualConfigFiles = [];
    private List<RotationScheduleSlot> _rotationSlots = [];

    // Điều khiển theo nhóm (Nhóm 1, 2, 3...)
    private sealed class ProcessGroup
    {
        public int GroupNumber { get; init; }
        public List<IntPtr> Hwnds { get; set; } = [];
    }
    private readonly List<ProcessGroup> _processGroups = [];
    private int? _activeGroupNumber;
    private readonly ToolTip _groupToolTip = new();
    private bool _isBindingGrid;
    private bool _isBatchLaunching;
    private bool _isControlling;
    private bool _isRotationArmed;
    private bool _isSwapExecuting;
    private bool _antiBanIpEnabled = true; // Mặc định BẬT khi mở app
    private bool _isAntiBanExecuting;
    private DateTime? _lastAntiBanTriggeredDate;
    private bool _maintAnimPhase;
    private bool _wasInMaintenanceWindow;
    private RotationScheduleSlot? _nextRotationSlot;
    private DateTime? _activeScheduleRunAt;
    private string _activeScheduleStepText = string.Empty;
    private readonly Dictionary<IntPtr, ControlOverlayForm> _overlays = [];
    private readonly System.Windows.Forms.Timer _overlayTimer = new() { Interval = 150 };
    private readonly System.Windows.Forms.Timer _scheduleTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _maintenanceTimer = new() { Interval = 500 };

    // Header update & Chống BAN IP controls
    private Button _btnCheckUpdate = null!;
    private Label _lblUpdateNotice = null!;
    private Label _lblMaintenanceCaption = null!;
    private Label _lblThursdayCountdown = null!;
    private ShimmerHeaderButton _btnAntiBanIp = null!;

    // 3 khu vực chính có thể thu nhỏ & quét vệt xanh hướng dẫn khi mở app
    private Panel _mainScrollPanel = null!;
    private SectionCard _cardSection1 = null!;
    private SectionCard _cardSection2 = null!;
    private SectionCard _cardSection3 = null!;
    private readonly List<Control> _section1FixedTopControls = [];
    private bool _isStartupSweepRunning;
    private bool _userToggledSection1Manually;
    private bool _isProgrammaticSectionCollapse;
    private readonly HashSet<SectionCard> _wasAutoCollapsedSections = [];
    private readonly HashSet<SectionCard> _pinnedOpenSections = [];
    private bool _isLayingOutSections;

    // Khu vực 1: Khởi chạy ứng dụng
    private TextBox _txtExePath = null!;
    private Button _btnBrowseExe = null!;
    private Button _btnAutoFindExe = null!;
    private NumericUpDown _numLaunchCount = null!;
    private NumericUpDown _numLaunchDelay = null!;
    private Button _btnStartLaunch = null!;
    private Button _btnStopLaunch = null!;
    private ProgressBar _launchProgress = null!;

    // Khu vực 1: Tiến trình, Tạo Nhóm & Danh sách cửa sổ
    private Button _btnScanProcesses = null!;
    private Button _btnSelectAll = null!;
    private Button _btnUnselectAll = null!;
    private Button _btnToggleControl = null!;
    private Button _btnCreateGroup = null!;
    private CheckBox _chkOnlyAllaAi = null!;
    private Panel _groupBarPanel = null!;
    private FlowLayoutPanel _groupButtonsFlow = null!;
    private Label _lblActiveGroupHint = null!;
    private ModernDataGridView _gridWindows = null!;

    // Khu vực 3: Điều khiển cửa sổ (gọn, hiện đại)
    private ComboBox _cmbWindowSizePreset = null!;
    private NumericUpDown _numCustomW = null!;
    private NumericUpDown _numCustomH = null!;
    private Label _lblCustomSizeX = null!;
    private Button _btnApplyWindowSize = null!;
    private Button _btnArrangeCascade = null!;
    private CheckBox _chkCascadeSpacing = null!;
    private Label _lblCascadeStepX = null!;
    private NumericUpDown _numCascadeStepX = null!;
    private Label _lblCascadeStepY = null!;
    private NumericUpDown _numCascadeStepY = null!;

    private NumericUpDown _numWindowDelayMs = null!;
    private NumericUpDown _numLogAllDelaySec = null!;

    // Config Bank (.ini): hỗ trợ chọn cả thư mục hoặc chọn từng file theo số lượng
    private TextBox _txtConfigBankDir = null!;
    private Button _btnBrowseConfigBank = null!;
    private Button _btnPickConfigFiles = null!;

    // Các nút mô phỏng trọng tâm của Alla AI
    private Button _btnAllaLogAll = null!;
    private Button _btnAllaDisAll = null!;
    private Button _btnAllaStartTrain = null!;
    private Button _btnAllaStopTrain = null!;
    private Button _btnAllaLoadConfig = null!;
    private Button _btnAllaSpecial = null!;
    private Button _btnAllaAllMenu = null!;
    private Button _btnAllaFlow = null!;
    private Button _btnAllaTienIch = null!;
    private Button _btnAllaSettingAuto = null!;
    private Button _btnAllaScriptTrain = null!;
    private Button _btnAllaQuickSaveF2 = null!;
    private Button _btnAllaShop = null!;
    private Button _btnAllaCheckLo = null!;
    private Button _btnAllaAutoSchedule = null!;
    private ContextMenuStrip _flowContextMenu = null!;

    // Khu vực 3: Tự động Thay Team theo lịch trình (Chế độ Luân phiên)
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

        Shown += async (_, _) =>
        {
            WindowController.BotManagerAnchorHwnd = Handle;
            DebugLogger.Info($"Khởi động Bot Manager {AppVersion} | OS={Environment.OSVersion} | Admin={IsRunningAsAdministrator()} | BaseDir={AppContext.BaseDirectory}");
            RefreshProcessGrid();
            TryLoadSavedConfigBankPath();
            TryLoadSavedRotationSlots();
            UpdateMaintenanceCountdownAndAlert();
            _maintenanceTimer.Start();
            // Mặc định Chống BAN IP đang bật -> chạy animation quét vệt sáng trắng-xanh nhạt 5 giây khi mở app
            _btnAntiBanIp.StartShimmer(5.0);
            // Quét vệt xanh ngang tiêu đề các khu vực theo thứ tự 1 -> 2 -> 3 khi mở app lần đầu
            _ = RunStartupSectionGuideSweepAsync();
            _ = CheckUpdateSilentlyOnStartupAsync();
            if (!TryLoadSavedExePath())
            {
                await StartAutoFindExeAsync();
            }
        };

        FormClosing += (_, _) =>
        {
            _mirrorService.Dispose();
            _overlayTimer.Stop();
            _scheduleTimer.Stop();
            _maintenanceTimer.Stop();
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
        Size = new Size(760, 680);
        MinimumSize = new Size(580, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.25f);
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Icon = SystemIcons.Application;
        AutoScroll = false;
    }

    private void BuildLayout()
    {
        var header = BuildHeaderBar();
        var statusBar = BuildStatusBar();

        // Bố cục 1 cột dọc gọn gàng (Khu vực 1 -> Khu vực 2 -> Khu vực 3) thân thiện VPS / điều khiển qua điện thoại.
        // Khi Khu vực 1 mở ra, phần mềm tự tính toán kích thước để Khu vực 2 & 3 luôn nằm gọn ở đáy cửa sổ.
        _mainScrollPanel = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = ThemeColors.PageBackground,
            Padding = new Padding(0)
        };

        var section1Card = BuildCombinedLaunchAndProcessSection();
        var section2Card = BuildWindowControlSection();
        var section3Card = BuildScheduleSectionCard();

        void HandleSectionCollapsedChanged(SectionCard toggled)
        {
            if (_isProgrammaticSectionCollapse)
                return;

            if (_isStartupSweepRunning && toggled == section1Card)
                _userToggledSection1Manually = true;

            if (!toggled.IsCollapsed)
            {
                // Nếu người dùng chủ động mở lại một khu vực từng bị tự đóng -> giữ cố định, không tự đóng khu vực này nữa
                if (_wasAutoCollapsedSections.Contains(toggled))
                {
                    _pinnedOpenSections.Add(toggled);
                }
                else
                {
                    // Thu gọn thông minh toàn bộ các khu vực khác đang mở mà chưa bị ghim (áp dụng cho cả 1, 2 và 3)
                    SectionCard[] allSections = [section1Card, section2Card, section3Card];
                    _isProgrammaticSectionCollapse = true;
                    try
                    {
                        foreach (var other in allSections)
                        {
                            if (other != toggled && !other.IsCollapsed && !_pinnedOpenSections.Contains(other))
                            {
                                other.SetCollapsed(true);
                                _wasAutoCollapsedSections.Add(other);
                            }
                        }
                    }
                    finally
                    {
                        _isProgrammaticSectionCollapse = false;
                    }
                }
            }

            LayoutAccordionSections();
        }

        section1Card.CollapsedChanged += (_, _) => HandleSectionCollapsedChanged(section1Card);
        section2Card.CollapsedChanged += (_, _) => HandleSectionCollapsedChanged(section2Card);
        section3Card.CollapsedChanged += (_, _) => HandleSectionCollapsedChanged(section3Card);

        _mainScrollPanel.Controls.Add(section1Card);
        _mainScrollPanel.Controls.Add(section2Card);
        _mainScrollPanel.Controls.Add(section3Card);
        _mainScrollPanel.Resize += (_, _) => LayoutAccordionSections();

        Controls.Add(_mainScrollPanel);
        Controls.Add(statusBar);
        Controls.Add(header);

        LayoutAccordionSections();
    }

    private void LayoutAccordionSections()
    {
        if (_isLayingOutSections || _mainScrollPanel is null || _cardSection1 is null || _cardSection2 is null || _cardSection3 is null)
            return;

        _isLayingOutSections = true;
        _mainScrollPanel.SuspendLayout();
        try
        {
            const int padX = 10;
            const int padTop = 6;
            const int padBottom = 6;
            const int cardGap = 6;
            const int minGridHeight = 125;

            int clientW = Math.Max(340, _mainScrollPanel.ClientSize.Width);
            int clientH = Math.Max(200, _mainScrollPanel.ClientSize.Height);
            int availW = Math.Max(320, clientW - padX * 2);
            int availTotalH = Math.Max(180, clientH - padTop - padBottom);

            int h2 = GetAccordionCardHeight(_cardSection2, availW);
            int h3 = GetAccordionCardHeight(_cardSection3, availW);

            int h1;
            if (_cardSection1.IsCollapsed)
            {
                h1 = _cardSection1.HeaderHeight + 2;
            }
            else
            {
                int fixedTopH = ComputeSection1FixedTopHeight(availW);
                int minS1H = fixedTopH + minGridHeight;
                int remainingForS1 = availTotalH - h2 - h3 - cardGap * 2;
                h1 = Math.Max(minS1H, remainingForS1);
            }

            int totalNeededH = padTop + h1 + cardGap + h2 + cardGap + h3 + padBottom;
            bool needsVScroll = totalNeededH > clientH;

            _mainScrollPanel.AutoScrollMinSize = needsVScroll ? new Size(0, totalNeededH) : Size.Empty;

            // Tính lại theo chiều rộng thực tế sau khi có/bỏ thanh cuộn dọc
            int effectiveClientW = Math.Max(340, _mainScrollPanel.ClientSize.Width);
            int effectiveW = Math.Max(320, effectiveClientW - padX * 2);
            if (effectiveW != availW)
            {
                availW = effectiveW;
                h2 = GetAccordionCardHeight(_cardSection2, availW);
                h3 = GetAccordionCardHeight(_cardSection3, availW);
                if (!_cardSection1.IsCollapsed)
                {
                    int fixedTopH = ComputeSection1FixedTopHeight(availW);
                    int minS1H = fixedTopH + minGridHeight;
                    int remainingForS1 = availTotalH - h2 - h3 - cardGap * 2;
                    h1 = Math.Max(minS1H, remainingForS1);
                    totalNeededH = padTop + h1 + cardGap + h2 + cardGap + h3 + padBottom;
                    _mainScrollPanel.AutoScrollMinSize = totalNeededH > clientH ? new Size(0, totalNeededH) : Size.Empty;
                }
            }

            int y = padTop + _mainScrollPanel.AutoScrollPosition.Y;
            _cardSection1.SetBounds(padX, y, availW, h1);
            y += h1 + cardGap;

            _cardSection2.SetBounds(padX, y, availW, h2);
            y += h2 + cardGap;

            _cardSection3.SetBounds(padX, y, availW, h3);
        }
        finally
        {
            _mainScrollPanel.ResumeLayout(true);
            _isLayingOutSections = false;
        }
    }

    private int ComputeSection1FixedTopHeight(int cardWidth)
    {
        int innerW = Math.Max(200, cardWidth - 2 - _cardSection1.Body.Padding.Horizontal);
        int height = _cardSection1.HeaderHeight + 2 + _cardSection1.Body.Padding.Vertical;

        foreach (Control child in _section1FixedTopControls)
        {
            if (!child.Visible)
                continue;

            int ch;
            if (child == _groupBarPanel)
            {
                int flowW = Math.Max(120, innerW - _groupBarPanel.Padding.Horizontal);
                ch = _groupButtonsFlow.GetPreferredSize(new Size(flowW, 0)).Height + _groupBarPanel.Padding.Vertical;
            }
            else if (child is FlowLayoutPanel or Label)
            {
                ch = Math.Max(child.MinimumSize.Height, child.GetPreferredSize(new Size(innerW, 0)).Height);
            }
            else
            {
                ch = child.Height;
            }
            height += ch;
        }

        return height;
    }

    private static int GetAccordionCardHeight(SectionCard card, int cardWidth)
    {
        if (card.IsCollapsed)
            return card.HeaderHeight + 2;

        int innerW = Math.Max(200, cardWidth - 2 - card.Body.Padding.Horizontal);
        int bodyH = card.Body.Padding.Vertical;

        foreach (Control child in card.Body.Controls)
        {
            if (!child.Visible)
                continue;

            int ch = child is FlowLayoutPanel or Label
                ? Math.Max(child.MinimumSize.Height, child.GetPreferredSize(new Size(innerW, 0)).Height)
                : child.Height;
            bodyH += ch;
        }

        return card.HeaderHeight + 2 + bodyH;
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

        _lblMaintenanceCaption = new Label
        {
            Text = "VTC Bảo trì sau:",
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(219, 234, 254),
            Font = new Font("Segoe UI", 7.25f, FontStyle.Regular)
        };

        _lblThursdayCountdown = new Label
        {
            Text = string.Empty,
            AutoSize = true,
            BackColor = Color.Transparent,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold)
        };

        _btnAntiBanIp = new ShimmerHeaderButton
        {
            Text = "Chống BAN IP",
            AutoSize = true,
            Height = 25,
            BackColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Padding = new Padding(10, 2, 10, 2)
        };
        _btnAntiBanIp.FlatAppearance.BorderSize = 1;
        _btnAntiBanIp.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
        _btnAntiBanIp.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryHover;

        header.Controls.Add(lblTitle);
        header.Controls.Add(lblVersion);
        header.Controls.Add(_btnCheckUpdate);
        header.Controls.Add(_lblUpdateNotice);
        header.Controls.Add(_lblMaintenanceCaption);
        header.Controls.Add(_lblThursdayCountdown);
        header.Controls.Add(_btnAntiBanIp);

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

            // Bên phải cùng hàng: [VTC Bảo trì sau: / Bộ đếm đến 09:45 Thứ 5] [Nút Chống BAN IP]
            int rightEdge = header.Width - 16;
            rightEdge -= _btnAntiBanIp.Width;
            _btnAntiBanIp.Location = new Point(rightEdge, (header.Height - _btnAntiBanIp.Height) / 2);

            int textRight = rightEdge - 12;
            if (_lblMaintenanceCaption.Visible)
            {
                int totalTextH = _lblMaintenanceCaption.Height + _lblThursdayCountdown.Height - 1;
                int topY = Math.Max(3, (header.Height - totalTextH) / 2);

                int capX = Math.Max(x + 8, textRight - _lblMaintenanceCaption.Width);
                int cntX = Math.Max(x + 8, textRight - _lblThursdayCountdown.Width);
                _lblMaintenanceCaption.Location = new Point(capX, topY);
                _lblThursdayCountdown.Location = new Point(cntX, topY + _lblMaintenanceCaption.Height - 1);
            }
            else
            {
                int cntX = Math.Max(x + 8, textRight - _lblThursdayCountdown.Width);
                _lblThursdayCountdown.Location = new Point(cntX, (header.Height - _lblThursdayCountdown.Height) / 2);
            }
        }

        header.Layout += (_, _) => LayoutHeaderItems();
        header.Resize += (_, _) => LayoutHeaderItems();
        _lblUpdateNotice.TextChanged += (_, _) => LayoutHeaderItems();
        _lblMaintenanceCaption.VisibleChanged += (_, _) => LayoutHeaderItems();
        _lblThursdayCountdown.TextChanged += (_, _) => LayoutHeaderItems();
        _btnAntiBanIp.TextChanged += (_, _) => LayoutHeaderItems();
        return header;
    }

    /// <summary>
    /// Hiệu ứng vệt xanh quét ngang tiêu đề lần lượt qua Khu vực 1 -> 2 -> 3 khi mở app lần đầu.
    /// Sau khi quét xong qua các tiêu đề khu vực sẽ tự động sổ Khu vực 1 ra.
    /// </summary>
    private async Task RunStartupSectionGuideSweepAsync()
    {
        _isStartupSweepRunning = true;
        try
        {
            await Task.Delay(240);
            if (IsDisposed) return;
            await _cardSection1.PlayHeaderSweepAsync(760);

            if (IsDisposed) return;
            await Task.Delay(80);
            if (IsDisposed) return;
            await _cardSection2.PlayHeaderSweepAsync(760);

            if (IsDisposed) return;
            await Task.Delay(80);
            if (IsDisposed) return;
            await _cardSection3.PlayHeaderSweepAsync(760);

            if (IsDisposed) return;
            await Task.Delay(120);
            if (IsDisposed) return;

            if (!_userToggledSection1Manually
                && _cardSection1.IsCollapsed
                && _cardSection2.IsCollapsed
                && _cardSection3.IsCollapsed)
            {
                _isProgrammaticSectionCollapse = true;
                try
                {
                    _cardSection1.SetCollapsed(false);
                }
                finally
                {
                    _isProgrammaticSectionCollapse = false;
                }
                LayoutAccordionSections();
            }
        }
        catch { }
        finally
        {
            _isStartupSweepRunning = false;
        }
    }

    private Panel BuildStatusBar()
    {
        var bar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 30,
            BackColor = Color.White,
            Padding = new Padding(0)
        };

        var topLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.White,
            Padding = new Padding(14, 0, 14, 0),
            Margin = new Padding(0)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _lblStatus = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Trạng thái: Sẵn sàng",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Margin = new Padding(0)
        };

        _lblScheduleCountdown = new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            MaximumSize = new Size(320, 0),
            Padding = new Padding(8, 0, 0, 0),
            Margin = new Padding(0),
            Text = "Lịch hẹn: Không có",
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleRight
        };

        row.Controls.Add(_lblStatus, 0, 0);
        row.Controls.Add(_lblScheduleCountdown, 1, 0);

        bar.Controls.Add(row);
        bar.Controls.Add(topLine);
        return bar;
    }

    private SectionCard BuildScheduleSectionCard()
    {
        // Khu vực 3 mặc định luôn thu nhỏ khi mở ứng dụng
        _cardSection3 = new SectionCard("3. TỰ ĐỘNG THAY TEAM THEO LỊCH TRÌNH", ThemeColors.Primary, fillBody: true, collapsible: true, startCollapsed: true)
        {
            Dock = DockStyle.None,
            AutoSize = false
        };
        var card = _cardSection3;

        // Hàng 1: Đường dẫn thư mục Config Bank (full width gọn cho VPS/Mobile)
        var rotDirRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 3,
            Padding = new Padding(0, 0, 0, 2)
        };
        rotDirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        rotDirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rotDirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 98));

        _txtRotConfigBankDir = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn hoặc kéo thả thư mục Config Bank (các mốc phải khác nhau)...",
            AllowDrop = true,
            Margin = new Padding(4, 2, 5, 0)
        };

        _btnBrowseRotDir = ButtonStyler.CreateSecondary("Chọn thư mục", 25);
        _btnBrowseRotDir.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnBrowseRotDir.Dock = DockStyle.Fill;
        _btnBrowseRotDir.Margin = new Padding(0, 1, 0, 1);

        rotDirRow.Controls.Add(MakeFieldLabel("Config Bank:"), 0, 0);
        rotDirRow.Controls.Add(_txtRotConfigBankDir, 1, 0);
        rotDirRow.Controls.Add(_btnBrowseRotDir, 2, 0);

        // Hàng 2: Chọn Giờ : Phút + các nút Thêm lịch / Xóa / Bật hẹn giờ
        var rotBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 2)
        };

        _cmbRotHour = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 54,
            Margin = new Padding(2, 2, 2, 0)
        };
        for (int h = 0; h <= 24; h++)
            _cmbRotHour.Items.Add(h.ToString("00"));
        _cmbRotHour.SelectedIndex = DateTime.Now.Hour;

        _cmbRotMinute = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 54,
            Margin = new Padding(2, 2, 8, 0)
        };
        for (int m = 0; m <= 60; m++)
            _cmbRotMinute.Items.Add(m.ToString("00"));
        _cmbRotMinute.SelectedIndex = DateTime.Now.Minute;

        _btnAddRotSlot = MakeCompactControlButton("➕ Thêm lịch", ThemeColors.Primary, Color.White, ThemeColors.PrimaryHover);
        _btnRemoveRotSlot = MakeCompactControlButton("🗑 Xóa", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);
        _btnToggleRotation = MakeCompactControlButton("▶ Bật hẹn giờ", ThemeColors.Success, Color.White, ThemeColors.PrimaryHover);

        rotBar.Controls.Add(MakeFieldLabel("Giờ (24h):"));
        rotBar.Controls.Add(_cmbRotHour);
        rotBar.Controls.Add(MakeFieldLabel(":"));
        rotBar.Controls.Add(_cmbRotMinute);
        rotBar.Controls.Add(_btnAddRotSlot);
        rotBar.Controls.Add(_btnRemoveRotSlot);
        rotBar.Controls.Add(_btnToggleRotation);

        // Hàng 3: Tùy chọn Đặc biệt riêng cho từng mốc lịch (mặc định tắt lại sau khi thêm lịch)
        var rotSpecialRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 1, 0, 4)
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
            Margin = new Padding(0, 1, 8, 0)
        };

        rotSpecialRow.Controls.Add(_chkRotUseSpecial);
        rotSpecialRow.Controls.Add(MakeFieldLabel("SL:"));
        rotSpecialRow.Controls.Add(_numRotSpecialCount);
        rotSpecialRow.Controls.Add(new Label
        {
            Text = "(Tự tắt sau khi bấm Thêm lịch)",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Italic),
            Margin = new Padding(0, 5, 0, 0)
        });

        _gridRotationSlots = new ModernDataGridView
        {
            Dock = DockStyle.Top,
            Height = 92
        };
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotOrder",
            HeaderText = "#",
            Width = 30,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotTime",
            HeaderText = "Giờ",
            Width = 62,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotDir",
            HeaderText = "Thư mục Config Bank",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 140,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotCount",
            HeaderText = "File .ini",
            Width = 64,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotSpecial",
            HeaderText = "Đặc biệt",
            Width = 82,
            ReadOnly = true
        });
        _gridRotationSlots.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColRotStatus",
            HeaderText = "Trạng thái",
            Width = 115,
            ReadOnly = true
        });

        // WinForms Dock=Top xếp từ dưới lên theo thứ tự Add
        card.Body.Controls.Add(_gridRotationSlots);
        card.Body.Controls.Add(rotSpecialRow);
        card.Body.Controls.Add(rotBar);
        card.Body.Controls.Add(rotDirRow);
        return card;
    }

    private SectionCard BuildCombinedLaunchAndProcessSection()
    {
        // Mặc định thu gọn lúc mở app; sau hoạt ảnh quét tiêu đề sẽ tự động sổ Khu vực 1 ra
        _cardSection1 = new SectionCard("1. CHỌN TIẾN TRÌNH ĐIỀU KHIỂN", ThemeColors.Primary, fillBody: true, collapsible: true, startCollapsed: true)
        {
            Dock = DockStyle.None,
            AutoSize = false
        };
        var card = _cardSection1;

        // Hàng 1: Đường dẫn file .exe
        var pathRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 4,
            Padding = new Padding(0, 0, 0, 2)
        };
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68));
        pathRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 66));

        _txtExePath = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn hoặc kéo thả file .exe...",
            AllowDrop = true,
            Margin = new Padding(4, 2, 5, 0)
        };
        _btnBrowseExe = ButtonStyler.CreateSecondary("Chọn...", 25);
        _btnBrowseExe.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnBrowseExe.Dock = DockStyle.Fill;
        _btnBrowseExe.Margin = new Padding(0, 1, 4, 1);

        _btnAutoFindExe = ButtonStyler.CreateSecondary("Tìm lại", 25);
        _btnAutoFindExe.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnAutoFindExe.Dock = DockStyle.Fill;
        _btnAutoFindExe.Margin = new Padding(0, 1, 0, 1);

        pathRow.Controls.Add(MakeFieldLabel("File .exe:"), 0, 0);
        pathRow.Controls.Add(_txtExePath, 1, 0);
        pathRow.Controls.Add(_btnBrowseExe, 2, 0);
        pathRow.Controls.Add(_btnAutoFindExe, 3, 0);

        // Hàng 2: Số lượng | Độ trễ | Nút nhỏ Bắt đầu mở | Nút nhỏ Dừng (tắt hàng loạt)
        var launchCtrlRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 2)
        };

        _numLaunchCount = CreateNumeric(1, 100, 10, 52);
        _numLaunchDelay = CreateNumeric(0, 120, 5, 48);

        _btnStartLaunch = MakeCompactControlButton("Bắt đầu mở", ThemeColors.Primary, Color.White, ThemeColors.PrimaryHover);
        _btnStopLaunch = MakeCompactControlButton("■ STOP", ThemeColors.Danger, Color.White, Color.FromArgb(185, 28, 28));
        _btnStopLaunch.Margin = new Padding(2, 1, 0, 2);

        launchCtrlRow.Controls.Add(MakeFieldLabel("SL:"));
        launchCtrlRow.Controls.Add(_numLaunchCount);
        launchCtrlRow.Controls.Add(MakeFieldLabel("Trễ (s):"));
        launchCtrlRow.Controls.Add(_numLaunchDelay);
        launchCtrlRow.Controls.Add(_btnStartLaunch);
        launchCtrlRow.Controls.Add(_btnStopLaunch);

        // Hàng 3: Thanh tiến độ mỏng gọn
        var progressWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 9,
            Padding = new Padding(0, 2, 0, 2)
        };
        _launchProgress = new ProgressBar
        {
            Dock = DockStyle.Fill,
            Style = ProgressBarStyle.Continuous,
            Value = 0
        };
        progressWrap.Controls.Add(_launchProgress);

        // Hàng 4: Kích cỡ & Xếp chồng cửa sổ (loại bỏ hoàn toàn khoảng trắng thừa)
        var sizeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 1, 0, 2)
        };

        _cmbWindowSizePreset = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120,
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

        _numCustomW = CreateNumeric(200, 7680, 1800, 56);
        _numCustomH = CreateNumeric(150, 4320, 800, 56);
        _lblCustomSizeX = MakeFieldLabel("×");
        _numCustomW.Visible = false;
        _numCustomH.Visible = false;
        _lblCustomSizeX.Visible = false;

        _btnApplyWindowSize = MakeCompactControlButton("Áp dụng size", ThemeColors.Primary, Color.White, ThemeColors.PrimaryHover);
        _btnArrangeCascade = MakeCompactControlButton("Xếp chồng", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);

        _chkCascadeSpacing = new CheckBox
        {
            Text = "Giãn cách X, Y",
            Checked = false,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            Margin = new Padding(4, 5, 4, 0)
        };
        _lblCascadeStepX = MakeFieldLabel("X:");
        _numCascadeStepX = CreateNumeric(0, 500, 30, 50);
        _lblCascadeStepY = MakeFieldLabel("Y:");
        _numCascadeStepY = CreateNumeric(0, 500, 32, 50);
        _lblCascadeStepX.Visible = false;
        _numCascadeStepX.Visible = false;
        _lblCascadeStepY.Visible = false;
        _numCascadeStepY.Visible = false;

        sizeRow.Controls.Add(MakeFieldLabel("Kích cỡ:"));
        sizeRow.Controls.Add(_cmbWindowSizePreset);
        sizeRow.Controls.Add(_numCustomW);
        sizeRow.Controls.Add(_lblCustomSizeX);
        sizeRow.Controls.Add(_numCustomH);
        sizeRow.Controls.Add(_btnApplyWindowSize);
        sizeRow.Controls.Add(_btnArrangeCascade);
        sizeRow.Controls.Add(_chkCascadeSpacing);
        sizeRow.Controls.Add(_lblCascadeStepX);
        sizeRow.Controls.Add(_numCascadeStepX);
        sizeRow.Controls.Add(_lblCascadeStepY);
        sizeRow.Controls.Add(_numCascadeStepY);

        var dividerWrap = MakeDivider();

        // PHẦN DƯỚI: Thanh chọn tiến trình + Nhóm + Bảng danh sách cửa sổ
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 4)
        };

        _btnScanProcesses = MakeCompactControlButton("🔍 Quét lại", ThemeColors.Primary, Color.White, ThemeColors.PrimaryHover);
        _btnSelectAll = MakeCompactControlButton("Chọn tất cả", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);
        _btnUnselectAll = MakeCompactControlButton("Bỏ chọn", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary, ThemeColors.SecondaryBtnHover, hasBorder: true);
        _btnToggleControl = MakeCompactControlButton("▶ Điều khiển", ThemeColors.Success, Color.White, ThemeColors.PrimaryHover);
        _btnCreateGroup = MakeCompactControlButton("Tạo Nhóm", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark, Color.FromArgb(219, 234, 254), hasBorder: true);
        _btnCreateGroup.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);

        _chkOnlyAllaAi = new CheckBox
        {
            Text = "Chỉ hiện Alla AI",
            Checked = true,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            Margin = new Padding(4, 5, 0, 0)
        };

        toolbar.Controls.Add(_btnScanProcesses);
        toolbar.Controls.Add(_btnSelectAll);
        toolbar.Controls.Add(_btnUnselectAll);
        toolbar.Controls.Add(_btnToggleControl);
        toolbar.Controls.Add(_btnCreateGroup);
        toolbar.Controls.Add(_chkOnlyAllaAi);

        // Khu vực nhỏ "Điều khiển nhóm" (chỉ hiện sau khi người dùng tạo ít nhất 1 nhóm: 1, 2, 3...)
        _groupBarPanel = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Visible = false,
            BackColor = Color.FromArgb(241, 245, 249),
            Padding = new Padding(8, 4, 8, 6)
        };
        _groupBarPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(191, 219, 254), 1);
            e.Graphics.DrawRectangle(pen, 0, 0, _groupBarPanel.Width - 1, _groupBarPanel.Height - 1);
        };

        _groupButtonsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Color.Transparent,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        _lblActiveGroupHint = new Label
        {
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8f, FontStyle.Italic),
            Margin = new Padding(6, 5, 0, 0)
        };

        _groupBarPanel.Controls.Add(_groupButtonsFlow);

        _gridWindows = new ModernDataGridView
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        _gridWindows.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "ColSelect",
            HeaderText = "Chọn",
            Width = 46,
            Resizable = DataGridViewTriState.False,
            ReadOnly = false
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColProcess",
            HeaderText = "Tiến trình",
            Width = 96,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColPid",
            HeaderText = "PID",
            Width = 54,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColStatus",
            HeaderText = "Trạng thái",
            Width = 104,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColTitle",
            HeaderText = "Tiêu đề cửa sổ",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 110,
            ReadOnly = true
        });
        _gridWindows.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColGeometry",
            HeaderText = "Vị trí / Kích thước",
            Width = 122,
            ReadOnly = true
        });

        _section1FixedTopControls.Clear();
        _section1FixedTopControls.AddRange([pathRow, launchCtrlRow, progressWrap, sizeRow, dividerWrap, toolbar, _groupBarPanel]);

        // Đặt _gridWindows Fill ở đáy (index 0) và xếp các hàng điều khiển Dock=Top từ dưới lên để triệt tiêu hoàn toàn khoảng trống thừa
        card.Body.Controls.Add(_gridWindows);
        card.Body.Controls.Add(_groupBarPanel);
        card.Body.Controls.Add(toolbar);
        card.Body.Controls.Add(dividerWrap);
        card.Body.Controls.Add(sizeRow);
        card.Body.Controls.Add(progressWrap);
        card.Body.Controls.Add(launchCtrlRow);
        card.Body.Controls.Add(pathRow);
        return card;
    }

    private SectionCard BuildWindowControlSection()
    {
        // Khu vực 2 nằm ngay dưới Khu vực 1 và mặc định thu gọn để giao diện gọn gàng cho VPS/Mobile
        _cardSection2 = new SectionCard("2. ĐIỀU KHIỂN BOT", ThemeColors.Primary, fillBody: true, collapsible: true, startCollapsed: true)
        {
            Dock = DockStyle.None,
            AutoSize = false
        };
        var card = _cardSection2;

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

        // VÙNG B: Config Bank — cho phép chọn cả thư mục HOẶC chọn từng file Config theo số lượng
        var configBankRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 4,
            Margin = new Padding(0)
        };
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
        configBankRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));

        _txtConfigBankDir = new TextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Chọn thư mục hoặc từng file .ini...",
            AllowDrop = true,
            Margin = new Padding(4, 2, 5, 0)
        };

        _btnBrowseConfigBank = ButtonStyler.CreateSecondary("Chọn thư mục", 25);
        _btnBrowseConfigBank.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnBrowseConfigBank.Dock = DockStyle.Fill;
        _btnBrowseConfigBank.Margin = new Padding(0, 1, 4, 1);

        _btnPickConfigFiles = ButtonStyler.CreateSecondary("Chọn file", 25);
        _btnPickConfigFiles.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnPickConfigFiles.Dock = DockStyle.Fill;
        _btnPickConfigFiles.Margin = new Padding(0, 1, 0, 1);

        configBankRow.Controls.Add(MakeFieldLabel("Config Bank:"), 0, 0);
        configBankRow.Controls.Add(_txtConfigBankDir, 1, 0);
        configBankRow.Controls.Add(_btnBrowseConfigBank, 2, 0);
        configBankRow.Controls.Add(_btnPickConfigFiles, 3, 0);

        // VÙNG C: Khu vực nút điều khiển Alla AI tối giản (chiều cao cố định 3 hàng x 40px + 4px = 124px)
        var allaControlPanel = BuildAllaAiControlPanel();
        allaControlPanel.AutoSize = false;
        allaControlPanel.Height = 124;

        // Dock=Top xếp từ dưới lên theo thứ tự Add
        card.Body.Controls.Add(allaControlPanel);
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
        var wrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 9,
            BackColor = Color.White,
            Padding = new Padding(0, 4, 0, 4)
        };
        wrap.Controls.Add(new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = ThemeColors.Border
        });
        return wrap;
    }

    private Panel BuildAllaAiControlPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.White,
            Padding = new Padding(0, 2, 0, 2)
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Hàng 1 (5 cột bằng nhau 20%): Log All | Dis All | Chạy Train | Dừng Train | Lưu (F2)
        var mainButtonsGrid = CreateEqualButtonRowGrid(columnCount: 5, rowHeight: 40);

        _btnAllaLogAll = MakeCoreAllaButton("Log All", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaDisAll = MakeCoreAllaButton("Dis All", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaStartTrain = MakeCoreAllaButton("Chạy Train", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaStopTrain = MakeCoreAllaButton("Dừng Train", Color.FromArgb(254, 242, 242), ThemeColors.Danger);
        _btnAllaQuickSaveF2 = MakeCoreAllaButton("Lưu (F2)", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);

        mainButtonsGrid.Controls.Add(_btnAllaLogAll, 0, 0);
        mainButtonsGrid.Controls.Add(_btnAllaDisAll, 1, 0);
        mainButtonsGrid.Controls.Add(_btnAllaStartTrain, 2, 0);
        mainButtonsGrid.Controls.Add(_btnAllaStopTrain, 3, 0);
        mainButtonsGrid.Controls.Add(_btnAllaQuickSaveF2, 4, 0);
        panel.Controls.Add(mainButtonsGrid, 0, 0);

        // Hàng 2 (5 cột bằng nhau 20%): Tải Config Bank | Đặc biệt | Shop | Check Lò | Lịch tự động
        var secondRowGrid = CreateEqualButtonRowGrid(columnCount: 5, rowHeight: 40);

        _btnAllaLoadConfig = MakeCoreAllaButton(
            "Tải Config Bank",
            ThemeColors.Primary,
            Color.White,
            borderColor: ThemeColors.Primary,
            hoverColor: ThemeColors.PrimaryHover);

        _btnAllaSpecial = MakeCoreAllaButton("Đặc biệt", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaShop = MakeCoreAllaButton("Shop", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaCheckLo = MakeCoreAllaButton("Check Lò", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);
        _btnAllaAutoSchedule = MakeCoreAllaButton("Lịch tự động", Color.FromArgb(239, 246, 255), ThemeColors.PrimaryDark);

        secondRowGrid.Controls.Add(_btnAllaLoadConfig, 0, 0);
        secondRowGrid.Controls.Add(_btnAllaSpecial, 1, 0);
        secondRowGrid.Controls.Add(_btnAllaShop, 2, 0);
        secondRowGrid.Controls.Add(_btnAllaCheckLo, 3, 0);
        secondRowGrid.Controls.Add(_btnAllaAutoSchedule, 4, 0);
        panel.Controls.Add(secondRowGrid, 0, 1);

        // Hàng 3 (5 cột bằng nhau 20% thẳng hàng cột với Hàng 2): Tất cả | Flow | Tiện ích | Setting Tự Động | Script Train
        var thirdRowGrid = CreateEqualButtonRowGrid(columnCount: 5, rowHeight: 40);

        _btnAllaAllMenu = MakeCoreAllaButton("Tất cả", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaFlow = MakeCoreAllaButton("Flow", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaTienIch = MakeCoreAllaButton("Tiện ích", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaSettingAuto = MakeCoreAllaButton("Setting Tự Động", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);
        _btnAllaScriptTrain = MakeCoreAllaButton("Script Train", ThemeColors.SecondaryBtnBg, ThemeColors.TextPrimary);

        BuildFlowContextMenu();

        thirdRowGrid.Controls.Add(_btnAllaAllMenu, 0, 0);
        thirdRowGrid.Controls.Add(_btnAllaFlow, 1, 0);
        thirdRowGrid.Controls.Add(_btnAllaTienIch, 2, 0);
        thirdRowGrid.Controls.Add(_btnAllaSettingAuto, 3, 0);
        thirdRowGrid.Controls.Add(_btnAllaScriptTrain, 4, 0);
        panel.Controls.Add(thirdRowGrid, 0, 2);

        return panel;
    }

    private static TableLayoutPanel CreateEqualButtonRowGrid(int columnCount, int rowHeight)
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = rowHeight,
            ColumnCount = columnCount,
            RowCount = 1,
            Margin = new Padding(0)
        };

        float pct = 100f / columnCount;
        for (int i = 0; i < columnCount; i++)
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, pct));

        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        return grid;
    }

    private static Button MakeCoreAllaButton(
        string text,
        Color backColor,
        Color foreColor,
        Color? borderColor = null,
        Color? hoverColor = null)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Fill,
            Margin = new Padding(3),
            Padding = new Padding(2, 0, 2, 0),
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = backColor,
            ForeColor = foreColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            UseVisualStyleBackColor = false
        };
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = borderColor ?? ThemeColors.Border;
        if (hoverColor.HasValue)
            btn.FlatAppearance.MouseOverBackColor = hoverColor.Value;
        return btn;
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
        _btnAntiBanIp.Click += (_, _) => ToggleAntiBanIp();
        _maintenanceTimer.Tick += async (_, _) => await OnMaintenanceTimerTickAsync();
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

        _cmbWindowSizePreset.SelectedIndexChanged += (_, _) =>
        {
            bool isCustom = _cmbWindowSizePreset.SelectedIndex == 5;
            _numCustomW.Visible = isCustom;
            _lblCustomSizeX.Visible = isCustom;
            _numCustomH.Visible = isCustom;
            LayoutAccordionSections();
        };
        _btnApplyWindowSize.Click += (_, _) => ApplySelectedWindowSize();
        _btnArrangeCascade.Click += (_, _) => ArrangeTargets(ArrangeMode.KeepSizeAndCascade);
        _chkCascadeSpacing.CheckedChanged += (_, _) =>
        {
            bool show = _chkCascadeSpacing.Checked;
            _lblCascadeStepX.Visible = show;
            _numCascadeStepX.Visible = show;
            _lblCascadeStepY.Visible = show;
            _numCascadeStepY.Visible = show;
            LayoutAccordionSections();
        };

        _btnScanProcesses.Click += (_, _) => RefreshProcessGrid();
        _btnSelectAll.Click += (_, _) => SetAllFilteredSelection(true);
        _btnUnselectAll.Click += (_, _) => SetAllFilteredSelection(false);
        _btnToggleControl.Click += (_, _) => ToggleControlState();
        _btnCreateGroup.Click += (_, _) => OpenCreateGroupDialog();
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
                var targetWin = _filteredWindows[e.RowIndex];
                _windowController.ExecuteWindowAction([targetWin], WindowAction.BringToFront);
                SetStatus($"Đã đưa cửa sổ '{targetWin.Title}' lên trên.", ThemeColors.Primary);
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
        _btnAllaFlow.Click += (_, _) => ShowFlowDropdownMenu();
        _btnAllaTienIch.Click += (_, _) => OpenTienIchSyncDialog();
        _btnAllaSettingAuto.Click += async (_, _) => await ToggleSettingAutoMirrorAsync();
        _btnAllaScriptTrain.Click += (_, _) => OpenScriptTrainSyncDialog();
        _btnAllaQuickSaveF2.Click += async (_, _) => await ExecuteQuickSaveF2Async();
        _btnAllaShop.Click += async (_, _) => await ExecuteShopAutoTicketAsync();
        _btnAllaCheckLo.Click += (_, _) => OpenCheckLoDialog();
        _btnAllaAutoSchedule.Click += (_, _) => OpenAutoScheduleSyncDialog();

        _btnBrowseConfigBank.Click += (_, _) => BrowseConfigBankFolder();
        _btnPickConfigFiles.Click += (_, _) => PickIndividualConfigFiles();
        _txtConfigBankDir.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
                e.Effect = DragDropEffects.Copy;
        };
        _txtConfigBankDir.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
            {
                var droppedInis = paths
                    .Where(p => File.Exists(p) && p.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
                    .Select(Path.GetFullPath)
                    .ToList();

                if (droppedInis.Count > 0)
                {
                    string? parentDir = Path.GetDirectoryName(droppedInis[0]);
                    SetManualConfigFileSelection(parentDir, droppedInis);
                    return;
                }

                string dropped = paths[0];
                string? dir = Directory.Exists(dropped) ? dropped : Path.GetDirectoryName(dropped);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    SetConfigBankFolder(dir);
                }
            }
        };

        // Khu vực 3: Tự động Thay Team theo lịch trình (Chế độ Luân phiên)
        _chkRotUseSpecial.CheckedChanged += (_, _) => _numRotSpecialCount.Enabled = _chkRotUseSpecial.Checked;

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

        (int stepX, int stepY) = GetCascadeStepOffsets();
        var workArea = Screen.FromControl(this).WorkingArea;
        var res = _windowController.ArrangeWindows(
            targets,
            ArrangeMode.RestoreDefault,
            0,
            0,
            stepX,
            stepY,
            w,
            h,
            workArea);

        BindGridRows();
        SetStatus($"Đã đặt kích cỡ {w} × {h} cho {res.Succeeded}/{targets.Count} cửa sổ.",
            res.Failed > 0 ? ThemeColors.Warning : ThemeColors.Primary);
    }

    #region Bộ đếm Bảo trì Thứ 5 (09:45), Chống BAN IP & Cảnh báo Log All (09:46–12:00)

    private static DateTime ComputeNextThursday0945(DateTime now)
    {
        int daysUntilThu = ((int)DayOfWeek.Thursday - (int)now.DayOfWeek + 7) % 7;
        var candidate = now.Date.AddDays(daysUntilThu).AddHours(9).AddMinutes(45);
        if (candidate <= now)
            candidate = candidate.AddDays(7);
        return candidate;
    }

    private static bool IsVtcMaintenanceDangerWindow(DateTime now)
    {
        return now.DayOfWeek == DayOfWeek.Thursday
            && now.TimeOfDay >= new TimeSpan(9, 46, 0)
            && now.TimeOfDay <= new TimeSpan(12, 0, 0);
    }

    private async Task OnMaintenanceTimerTickAsync()
    {
        if (IsDisposed)
            return;

        UpdateMaintenanceCountdownAndAlert();

        // Nếu đang bật Chống BAN IP -> đúng 09:45 sáng Thứ 5 tự động chọn toàn bộ Alla AI & cưỡng chế Dis All
        DateTime now = DateTime.Now;
        if (_antiBanIpEnabled
            && !_isAntiBanExecuting
            && now.DayOfWeek == DayOfWeek.Thursday
            && now.TimeOfDay >= new TimeSpan(9, 45, 0)
            && now.TimeOfDay <= new TimeSpan(12, 0, 0)
            && _lastAntiBanTriggeredDate?.Date != now.Date)
        {
            _lastAntiBanTriggeredDate = now.Date;
            await ExecuteAntiBanForceDisAllAsync("Tự động kích hoạt bảo trì 09:45 Thứ 5");
        }
    }

    private void UpdateMaintenanceCountdownAndAlert()
    {
        DateTime now = DateTime.Now;
        bool inDangerWindow = IsVtcMaintenanceDangerWindow(now);

        if (inDangerWindow)
        {
            _lblMaintenanceCaption.Visible = false;
            _lblThursdayCountdown.Text = "VTC đang bảo trì (09:46 - 12:00)";
            _lblThursdayCountdown.ForeColor = Color.FromArgb(254, 240, 138);

            // Animation nhấp nháy cảnh báo cho nút Log All từ 09:46 đến 12:00 sáng Thứ 5
            _maintAnimPhase = !_maintAnimPhase;
            _btnAllaLogAll.Text = "Log All\nNguy hiểm, VTC đang bảo trì";
            _btnAllaLogAll.Font = new Font("Segoe UI", 7.1f, FontStyle.Bold);
            if (_maintAnimPhase)
            {
                _btnAllaLogAll.BackColor = Color.FromArgb(220, 38, 38);
                _btnAllaLogAll.ForeColor = Color.White;
                _btnAllaLogAll.FlatAppearance.BorderColor = Color.FromArgb(153, 27, 27);
            }
            else
            {
                _btnAllaLogAll.BackColor = Color.FromArgb(254, 226, 226);
                _btnAllaLogAll.ForeColor = Color.FromArgb(185, 28, 28);
                _btnAllaLogAll.FlatAppearance.BorderColor = Color.FromArgb(220, 38, 38);
            }
            _wasInMaintenanceWindow = true;
        }
        else
        {
            DateTime nextThu = ComputeNextThursday0945(now);
            TimeSpan rem = nextThu - now;

            // Chỉ hiển thị ngày / giờ / phút, không đếm giây, chữ trắng không khung viền
            string countdownText;
            if (rem.Days > 0)
                countdownText = $"{rem.Days} ngày {rem.Hours} giờ {rem.Minutes} phút";
            else if (rem.Hours > 0)
                countdownText = $"{rem.Hours} giờ {rem.Minutes} phút";
            else if (rem.Minutes > 0)
                countdownText = $"{rem.Minutes} phút";
            else
                countdownText = "< 1 phút";

            _lblMaintenanceCaption.Visible = true;
            _lblThursdayCountdown.Text = countdownText;
            _lblThursdayCountdown.ForeColor = Color.White;

            if (_wasInMaintenanceWindow)
            {
                _wasInMaintenanceWindow = false;
                _btnAllaLogAll.Text = "Log All";
                _btnAllaLogAll.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
                _btnAllaLogAll.BackColor = ThemeColors.SecondaryBtnBg;
                _btnAllaLogAll.ForeColor = ThemeColors.TextPrimary;
                _btnAllaLogAll.FlatAppearance.BorderColor = ThemeColors.Border;
            }
        }
    }

    private void ToggleAntiBanIp()
    {
        if (_antiBanIpEnabled)
        {
            // Người dùng bấm Hủy Chống BAN IP -> tới 09:45 Thứ 5 sẽ không tự cưỡng chế tắt
            _antiBanIpEnabled = false;
            _btnAntiBanIp.StopShimmer();
            _btnAntiBanIp.Text = "Chống BAN IP: Tắt";
            _btnAntiBanIp.BackColor = Color.FromArgb(30, 58, 138);
            _btnAntiBanIp.ForeColor = Color.FromArgb(191, 219, 254);
            _btnAntiBanIp.FlatAppearance.BorderSize = 0;
            _btnAntiBanIp.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryDark;
            DebugLogger.Info("[Chống BAN IP] Người dùng đã hủy chế độ Chống BAN IP.");
            SetStatus("Đã hủy Chống BAN IP — hệ thống sẽ không tự cưỡng chế tắt lúc 09:45 Thứ 5.", ThemeColors.Warning);
            return;
        }

        // Kích hoạt lại Chống BAN IP (chỉ kích hoạt chế độ chờ đúng 09:45 Thứ 5, KHÔNG cưỡng chế tắt ngay khi chưa tới giờ!)
        _antiBanIpEnabled = true;
        _btnAntiBanIp.Text = "Chống BAN IP";
        _btnAntiBanIp.BackColor = Color.FromArgb(37, 99, 235);
        _btnAntiBanIp.ForeColor = Color.White;
        _btnAntiBanIp.FlatAppearance.BorderSize = 1;
        _btnAntiBanIp.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
        _btnAntiBanIp.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryHover;
        _btnAntiBanIp.StartShimmer(5.0);
        DebugLogger.Info("[Chống BAN IP] Đã bật lại chế độ Chống BAN IP (sẽ tự cưỡng chế Dis All vào 09:45 Thứ 5).");
        SetStatus("Đã bật Chống BAN IP — tự động chọn toàn bộ Alla AI & cưỡng chế Dis All lúc 09:45 Thứ 5.", ThemeColors.Primary);
    }

    private async Task ExecuteAntiBanForceDisAllAsync(string triggerSource)
    {
        if (_isAntiBanExecuting)
            return;

        _isAntiBanExecuting = true;
        try
        {
            DebugLogger.Warn($"=== [CHỐNG BAN IP] Kích hoạt ({triggerSource}) -> Quét & chọn toàn bộ Alla AI, cưỡng chế Dis All ===");

            // 1. Quét lại và đảm bảo TẤT CẢ các tiến trình Alla AI đều được chọn + đưa vào chế độ Điều khiển
            RefreshProcessGrid();
            var allaWindows = _allWindows.Where(IsAllaAiWindow).ToList();
            if (allaWindows.Count == 0)
            {
                SetStatus("[Chống BAN IP] Đã bật — hiện không tìm thấy tiến trình Alla AI nào đang mở.", ThemeColors.Warning);
                return;
            }

            int autoSelectedCount = 0;
            foreach (var win in allaWindows)
            {
                if (!win.IsSelected)
                {
                    win.IsSelected = true;
                    autoSelectedCount++;
                }
                win.IsControlled = true;
            }

            if (!_isControlling)
            {
                _isControlling = true;
                _btnToggleControl.Text = "⏹ Dừng điều khiển";
                _btnToggleControl.BackColor = ThemeColors.Danger;
                _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
                _overlayTimer.Start();
            }

            SyncOverlaysWithControlledWindows();
            BindGridRows();

            if (autoSelectedCount > 0)
            {
                DebugLogger.Info($"[Chống BAN IP] Đã tự động chọn thêm {autoSelectedCount} tiến trình Alla AI chưa được tick (tổng {allaWindows.Count} tiến trình).");
            }

            // 2. Cưỡng chế hủy mọi tác vụ đang chạy và thực thi Dis All hàng loạt ngay lập tức
            _mirrorService.StopActiveSession(silent: true);
            _inputCts?.Cancel();
            if (_isSwapExecuting)
                _scheduleCts?.Cancel();

            _inputCts = new CancellationTokenSource();
            ToggleAllaButtons(false);

            allaWindows.Sort(ProcessWindowScanner.CompareWindowsNaturally);
            int delayMs = (int)_numWindowDelayMs.Value;

            var progress = new Progress<(int Current, int Total, WindowInfo Target)>(p =>
            {
                SetStatus($"[Chống BAN IP] Cưỡng chế Dis All [{p.Current}/{p.Total}] → PID {p.Target.ProcessId} ({p.Target.Title})...", ThemeColors.Danger);
            });

            var res = await _windowController.SendControlClickAsync(
                allaWindows,
                "Dis All",
                hintRelX: null,
                hintRelY: null,
                ControlClickMethod.UiAutomationInvoke,
                useSendMessage: false,
                delayMs,
                progress,
                _inputCts.Token);

            if (res.Failed == 0)
            {
                DebugLogger.Info($"[Chống BAN IP] Hoàn tất cưỡng chế Dis All trên {res.Succeeded}/{allaWindows.Count} tiến trình Alla AI.");
                SetStatus($"[Chống BAN IP] Đã tự chọn {allaWindows.Count} Alla AI & cưỡng chế Dis All thành công ({res.Succeeded}/{allaWindows.Count})!", ThemeColors.Success);
            }
            else
            {
                DebugLogger.Warn($"[Chống BAN IP] Cưỡng chế Dis All: {res.Succeeded}/{allaWindows.Count} thành công, {res.Failed} lỗi ({res.LastError}).");
                SetStatus($"[Chống BAN IP] Dis All: {res.Succeeded}/{allaWindows.Count} thành công, {res.Failed} lỗi ({res.LastError}).", ThemeColors.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn("[Chống BAN IP] Tác vụ Dis All đã bị hủy.");
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Chống BAN IP] Lỗi ngoại lệ: {ex.Message}");
            SetStatus($"[Chống BAN IP] Lỗi: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
            _isAntiBanExecuting = false;
        }
    }

    #endregion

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
    private static string SavedRotationSlotsFile => Path.Combine(AppContext.BaseDirectory, "botmanager.rotation.json");

    private void TryLoadSavedConfigBankPath()
    {
        try
        {
            if (!File.Exists(SavedConfigBankFile))
                return;

            string savedDir = File.ReadAllText(SavedConfigBankFile).Trim().Trim('"');
            if (!string.IsNullOrEmpty(savedDir) && Directory.Exists(savedDir))
            {
                _configBankFolderPath = savedDir;
                _isManualConfigSelection = false;
                _selectedManualConfigFiles.Clear();
                _txtConfigBankDir.Text = savedDir;
                UpdateConfigFilePickerButtonAppearance();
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
        _configBankFolderPath = fullDir;
        _isManualConfigSelection = false;
        _selectedManualConfigFiles.Clear();
        _txtConfigBankDir.Text = fullDir;
        UpdateConfigFilePickerButtonAppearance();

        try
        {
            File.WriteAllText(SavedConfigBankFile, fullDir);
        }
        catch
        {
            // Bỏ qua lỗi ghi cấu hình
        }

        RefreshConfigBankFiles(logDetails: true);
        SetStatus($"Đã chọn thư mục Config Bank: {fullDir} ({_configBankFiles.Count} file .ini).",
            _configBankFiles.Count > 0 ? ThemeColors.Success : ThemeColors.Warning);
    }

    private void SetManualConfigFileSelection(string? folderPath, List<string> selectedFiles)
    {
        if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath))
        {
            _configBankFolderPath = Path.GetFullPath(folderPath);
            try { File.WriteAllText(SavedConfigBankFile, _configBankFolderPath); } catch { }
        }

        _selectedManualConfigFiles = selectedFiles
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _isManualConfigSelection = _selectedManualConfigFiles.Count > 0;

        if (_isManualConfigSelection)
        {
            string previewNames = string.Join(", ", _selectedManualConfigFiles.Take(4).Select(Path.GetFileName));
            if (_selectedManualConfigFiles.Count > 4)
                previewNames += $", ... (+{_selectedManualConfigFiles.Count - 4})";

            _txtConfigBankDir.Text = $"[Đã chọn {_selectedManualConfigFiles.Count} file] {previewNames}";
            SetStatus($"Đã chọn {_selectedManualConfigFiles.Count} file Config (.ini) để nạp riêng.", ThemeColors.Success);
        }
        else
        {
            _txtConfigBankDir.Text = _configBankFolderPath;
        }

        UpdateConfigFilePickerButtonAppearance();
    }

    private void UpdateConfigFilePickerButtonAppearance()
    {
        if (_btnPickConfigFiles is null)
            return;

        if (_isManualConfigSelection && _selectedManualConfigFiles.Count > 0)
        {
            _btnPickConfigFiles.Text = $"Chọn ({_selectedManualConfigFiles.Count})";
            _btnPickConfigFiles.BackColor = Color.FromArgb(239, 246, 255);
            _btnPickConfigFiles.ForeColor = ThemeColors.PrimaryDark;
            _btnPickConfigFiles.FlatAppearance.BorderColor = ThemeColors.Primary;
        }
        else
        {
            _btnPickConfigFiles.Text = "Chọn file";
            _btnPickConfigFiles.BackColor = ThemeColors.SecondaryBtnBg;
            _btnPickConfigFiles.ForeColor = ThemeColors.TextPrimary;
            _btnPickConfigFiles.FlatAppearance.BorderColor = ThemeColors.Border;
        }
    }

    private void PickIndividualConfigFiles()
    {
        string initialDir = GetEffectiveConfigBankDirectory();
        int controlledCount = _isControlling ? GetControlledWindows().Count : _allWindows.Count(w => w.IsSelected);

        using var dlg = new ConfigFilePickerForm(
            _configBankService,
            initialDir,
            _isManualConfigSelection ? _selectedManualConfigFiles : null,
            controlledCount);

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        if (dlg.UseWholeFolder)
        {
            if (!string.IsNullOrWhiteSpace(dlg.SelectedFolder) && Directory.Exists(dlg.SelectedFolder))
                SetConfigBankFolder(dlg.SelectedFolder);
        }
        else
        {
            SetManualConfigFileSelection(dlg.SelectedFolder, dlg.SelectedFiles);
        }
    }

    private string GetEffectiveConfigBankDirectory()
    {
        if (!string.IsNullOrWhiteSpace(_configBankFolderPath) && Directory.Exists(_configBankFolderPath))
            return _configBankFolderPath;

        string raw = _txtConfigBankDir.Text.Trim().Trim('"');
        if (!string.IsNullOrEmpty(raw) && !raw.StartsWith("[Đã chọn", StringComparison.Ordinal) && Directory.Exists(raw))
            return raw;

        return string.Empty;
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

            string current = GetEffectiveConfigBankDirectory();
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
        string dir = GetEffectiveConfigBankDirectory();
        _configBankFiles = _configBankService.ScanIniFiles(dir);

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

        _isBatchLaunching = true;
        _launchCts?.Cancel();
        _launchCts = new CancellationTokenSource();

        _btnStartLaunch.Enabled = false;
        _launchProgress.Maximum = count;
        _launchProgress.Value = 0;

        var progress = new Progress<int>(i =>
        {
            _launchProgress.Value = Math.Min(i, _launchProgress.Maximum);
            SetStatus($"Đã khởi động: {i}/{count} cửa sổ...", ThemeColors.Primary);
        });

        try
        {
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
        }
        finally
        {
            _isBatchLaunching = false;
            _btnStartLaunch.Enabled = true;
        }
    }

    private void StopBatchLaunch()
    {
        if (_isBatchLaunching)
        {
            _launchCts?.Cancel();
            SetStatus("Đang dừng quá trình mở...", ThemeColors.Warning);
            return;
        }

        // Khi không đang mở hàng loạt -> tắt ứng dụng hàng loạt các tiến trình đang bị điều khiển
        if (!EnsureControllingActive())
            return;

        RunWindowAction(WindowAction.Close, confirmClose: true);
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
                string statusText = FormatWindowStatusWithGroup(win);
                int rowIndex = _gridWindows.Rows.Add(
                    win.IsSelected,
                    win.ProcessName,
                    win.ProcessId,
                    statusText,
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

            if (_activeGroupNumber.HasValue)
            {
                _activeGroupNumber = null;
                RebuildGroupControlBar();
            }

            if (_isControlling)
            {
                win.IsControlled = isChecked;
                _gridWindows.Rows[e.RowIndex].Cells["ColStatus"].Value = FormatWindowStatusWithGroup(win);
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
        if (_activeGroupNumber.HasValue)
        {
            _activeGroupNumber = null;
            RebuildGroupControlBar();
        }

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
        _activeGroupNumber = null;
        foreach (var win in _allWindows)
            win.IsControlled = win.IsSelected;

        _btnToggleControl.Text = "⏹ Dừng điều khiển";
        _btnToggleControl.BackColor = ThemeColors.Danger;
        _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);

        SyncOverlaysWithControlledWindows();
        _overlayTimer.Start();

        RebuildGroupControlBar();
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
        _activeGroupNumber = null;
        _overlayTimer.Stop();
        ClearAllOverlays();

        foreach (var win in _allWindows)
            win.IsControlled = false;

        _btnToggleControl.Text = "▶ Điều khiển";
        _btnToggleControl.BackColor = ThemeColors.Success;
        _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);

        RebuildGroupControlBar();
        BindGridRows();
        UpdateBadges();
        DebugLogger.Info("Đã dừng chế độ điều khiển.");
        SetStatus("Đã dừng điều khiển các ứng dụng.", ThemeColors.Warning);
    }

    #region Điều khiển theo nhóm (Tạo Nhóm / Chuyển nhóm 1, 2, 3...)

    private string FormatWindowStatusWithGroup(WindowInfo win)
    {
        var groupNums = _processGroups
            .Where(g => g.Hwnds.Contains(win.Hwnd))
            .Select(g => g.GroupNumber)
            .OrderBy(n => n)
            .ToList();

        if (win.IsControlled)
        {
            if (_activeGroupNumber.HasValue && groupNums.Contains(_activeGroupNumber.Value))
                return $"● Nhóm {_activeGroupNumber.Value}";
            return groupNums.Count > 0
                ? $"● ĐK (N{string.Join(",", groupNums)})"
                : win.ControlStatusText;
        }

        return groupNums.Count > 0
            ? $"Nhóm {string.Join(", ", groupNums)}"
            : win.ControlStatusText;
    }

    private Dictionary<IntPtr, string> BuildExistingGroupLabelMap()
    {
        var map = new Dictionary<IntPtr, string>();
        foreach (var win in _allWindows)
        {
            var nums = _processGroups
                .Where(g => g.Hwnds.Contains(win.Hwnd))
                .Select(g => g.GroupNumber)
                .OrderBy(n => n)
                .ToList();
            if (nums.Count > 0)
                map[win.Hwnd] = $"Nhóm {string.Join(", ", nums)}";
        }
        return map;
    }

    private void OpenCreateGroupDialog()
    {
        if (_filteredWindows.Count == 0)
            RefreshProcessGrid();

        if (_filteredWindows.Count == 0)
        {
            SetStatus("Không tìm thấy tiến trình nào để tạo nhóm. Hãy mở Alla AI hoặc bấm Quét lại.", ThemeColors.Warning);
            return;
        }

        int nextNumber = 1;
        while (_processGroups.Any(g => g.GroupNumber == nextNumber))
            nextNumber++;

        var existingLabels = BuildExistingGroupLabelMap();

        // Gợi ý tick sẵn các tiến trình người dùng đã tick trên bảng nhưng chưa thuộc nhóm nào
        var preChecked = _filteredWindows
            .Where(w => w.IsSelected && !existingLabels.ContainsKey(w.Hwnd))
            .Select(w => w.Hwnd)
            .ToHashSet();

        using var dlg = new CreateProcessGroupForm(nextNumber, _filteredWindows, existingLabels, preChecked);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedHwnds.Count == 0)
            return;

        _processGroups.Add(new ProcessGroup
        {
            GroupNumber = nextNumber,
            Hwnds = [.. dlg.SelectedHwnds]
        });
        _processGroups.Sort((a, b) => a.GroupNumber.CompareTo(b.GroupNumber));

        RebuildGroupControlBar();
        BindGridRows();
        DebugLogger.Info($"[Nhóm] Đã tạo Nhóm {nextNumber} gồm {dlg.SelectedHwnds.Count} tiến trình.");
        SetStatus($"Đã tạo Nhóm {nextNumber} ({dlg.SelectedHwnds.Count} tiến trình). Bấm số '{nextNumber}' ở thanh Điều khiển nhóm để kích hoạt.", ThemeColors.Success);
    }

    private void EditProcessGroup(int groupNumber)
    {
        var group = _processGroups.FirstOrDefault(g => g.GroupNumber == groupNumber);
        if (group is null)
            return;

        if (_filteredWindows.Count == 0)
            RefreshProcessGrid();

        var existingLabels = BuildExistingGroupLabelMap();
        var preChecked = group.Hwnds.ToHashSet();

        using var dlg = new CreateProcessGroupForm(groupNumber, _filteredWindows, existingLabels, preChecked);
        dlg.Text = $"Chỉnh sửa Nhóm {groupNumber}";
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedHwnds.Count == 0)
            return;

        group.Hwnds = [.. dlg.SelectedHwnds];
        if (_activeGroupNumber == groupNumber)
            ActivateProcessGroup(groupNumber);
        else
        {
            RebuildGroupControlBar();
            BindGridRows();
            SetStatus($"Đã cập nhật Nhóm {groupNumber} ({group.Hwnds.Count} tiến trình).", ThemeColors.Primary);
        }
    }

    private void ActivateProcessGroup(int groupNumber)
    {
        var group = _processGroups.FirstOrDefault(g => g.GroupNumber == groupNumber);
        if (group is null)
            return;

        // Đồng bộ danh sách cửa sổ còn sống
        var liveHwnds = group.Hwnds.Where(h => Native.User32.IsWindow(h)).ToHashSet();
        if (liveHwnds.Count == 0)
        {
            SetStatus($"Các tiến trình trong Nhóm {groupNumber} đã đóng! Hãy xóa hoặc tạo lại nhóm.", ThemeColors.Warning);
            return;
        }

        if (!liveHwnds.All(h => _allWindows.Any(w => w.Hwnd == h)))
            RefreshProcessGrid();

        var matchedWindows = _allWindows.Where(w => liveHwnds.Contains(w.Hwnd)).ToList();
        if (matchedWindows.Count == 0)
        {
            SetStatus($"Không tìm thấy cửa sổ còn mở nào thuộc Nhóm {groupNumber}.", ThemeColors.Warning);
            return;
        }

        // Hủy phiên mirror cũ nếu đang chạy trước khi đổi nhóm
        _mirrorService.StopActiveSession(silent: true);

        int? previousGroup = _activeGroupNumber;
        _activeGroupNumber = groupNumber;
        _isControlling = true;

        // Chuyển điều khiển ĐỘC QUYỀN sang nhóm mới -> bỏ điều khiển hoàn toàn nhóm trước đó
        foreach (var win in _allWindows)
        {
            bool inGroup = liveHwnds.Contains(win.Hwnd);
            win.IsSelected = inGroup;
            win.IsControlled = inGroup;
        }

        _btnToggleControl.Text = "⏹ Dừng điều khiển";
        _btnToggleControl.BackColor = ThemeColors.Danger;
        _btnToggleControl.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);

        SyncOverlaysWithControlledWindows();
        _overlayTimer.Start();

        RebuildGroupControlBar();
        BindGridRows();
        UpdateBadges();

        string switchNote = previousGroup.HasValue && previousGroup.Value != groupNumber
            ? $" (đã ngắt Nhóm {previousGroup.Value})"
            : string.Empty;
        DebugLogger.Info($"[Nhóm] Đang điều khiển Nhóm {groupNumber} ({matchedWindows.Count} tiến trình){switchNote}.");
        SetStatus($"Đang điều khiển Nhóm {groupNumber} ({matchedWindows.Count} tiến trình){switchNote}.", ThemeColors.Success);
    }

    private void DeleteProcessGroup(int groupNumber)
    {
        int removed = _processGroups.RemoveAll(g => g.GroupNumber == groupNumber);
        if (removed == 0)
            return;

        if (_activeGroupNumber == groupNumber)
        {
            _activeGroupNumber = null;
            StopControlling();
        }

        RebuildGroupControlBar();
        BindGridRows();
        SetStatus($"Đã xóa Nhóm {groupNumber}.", ThemeColors.Warning);
    }

    private void ClearAllProcessGroups()
    {
        if (_processGroups.Count == 0)
            return;

        bool wasControllingGroup = _activeGroupNumber.HasValue;
        _processGroups.Clear();
        _activeGroupNumber = null;

        if (wasControllingGroup)
            StopControlling();

        RebuildGroupControlBar();
        BindGridRows();
        SetStatus("Đã xóa toàn bộ các nhóm tiến trình.", ThemeColors.Warning);
    }

    private void RebuildGroupControlBar()
    {
        if (_groupBarPanel is null || _groupButtonsFlow is null)
            return;

        _groupButtonsFlow.SuspendLayout();
        try
        {
            foreach (Control ctrl in _groupButtonsFlow.Controls.Cast<Control>().ToList())
            {
                if (ctrl != _lblActiveGroupHint)
                    ctrl.Dispose();
            }
            _groupButtonsFlow.Controls.Clear();

            if (_processGroups.Count == 0)
            {
                _groupBarPanel.Visible = false;
                return;
            }

            _groupBarPanel.Visible = true;

            var lblTitle = new Label
            {
                Text = "Điều khiển nhóm:",
                AutoSize = true,
                ForeColor = ThemeColors.PrimaryDark,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Margin = new Padding(0, 5, 6, 0)
            };
            _groupButtonsFlow.Controls.Add(lblTitle);

            foreach (var grp in _processGroups)
            {
                int groupNum = grp.GroupNumber;
                bool isActive = _isControlling && _activeGroupNumber == groupNum;
                int liveCount = grp.Hwnds.Count(h => Native.User32.IsWindow(h));

                var btn = new Button
                {
                    Text = groupNum.ToString(),
                    Width = 34,
                    Height = 25,
                    FlatStyle = FlatStyle.Flat,
                    Cursor = Cursors.Hand,
                    Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                    BackColor = isActive ? ThemeColors.Primary : Color.White,
                    ForeColor = isActive ? Color.White : ThemeColors.TextPrimary,
                    Margin = new Padding(0, 1, 4, 1),
                    UseVisualStyleBackColor = false
                };
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = isActive ? ThemeColors.PrimaryDark : Color.FromArgb(147, 197, 253);
                btn.FlatAppearance.MouseOverBackColor = isActive ? ThemeColors.PrimaryHover : Color.FromArgb(219, 234, 254);

                var titles = _allWindows
                    .Where(w => grp.Hwnds.Contains(w.Hwnd))
                    .Select(w => w.Title)
                    .Take(5)
                    .ToList();
                string tip = $"Nhóm {groupNum} ({liveCount} tiến trình)" +
                    (titles.Count > 0 ? $": {string.Join(", ", titles)}" : string.Empty) +
                    "\nChuột trái: Điều khiển nhóm này | Chuột phải: Sửa / Xóa nhóm";
                _groupToolTip.SetToolTip(btn, tip);

                btn.Click += (_, _) => ActivateProcessGroup(groupNum);

                var menu = new ContextMenuStrip { Font = new Font("Segoe UI", 8.75f) };
                var miEdit = new ToolStripMenuItem($"Chỉnh sửa Nhóm {groupNum}");
                miEdit.Click += (_, _) => EditProcessGroup(groupNum);
                var miDelete = new ToolStripMenuItem($"Xóa Nhóm {groupNum}");
                miDelete.Click += (_, _) => DeleteProcessGroup(groupNum);
                menu.Items.Add(miEdit);
                menu.Items.Add(miDelete);
                btn.ContextMenuStrip = menu;

                _groupButtonsFlow.Controls.Add(btn);
            }

            var btnClearGroups = new Button
            {
                Text = "Xóa nhóm",
                AutoSize = true,
                Height = 25,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 8f, FontStyle.Regular),
                BackColor = Color.White,
                ForeColor = ThemeColors.TextSecondary,
                Padding = new Padding(5, 0, 5, 0),
                Margin = new Padding(4, 1, 0, 1),
                UseVisualStyleBackColor = false
            };
            btnClearGroups.FlatAppearance.BorderSize = 1;
            btnClearGroups.FlatAppearance.BorderColor = ThemeColors.Border;
            btnClearGroups.FlatAppearance.MouseOverBackColor = Color.FromArgb(254, 242, 242);
            btnClearGroups.Click += (_, _) => ClearAllProcessGroups();
            _groupButtonsFlow.Controls.Add(btnClearGroups);

            if (_isControlling && _activeGroupNumber.HasValue)
            {
                int activeCount = GetControlledWindows().Count;
                _lblActiveGroupHint.Text = $"Đang điều khiển Nhóm {_activeGroupNumber.Value} ({activeCount} tiến trình)";
                _lblActiveGroupHint.Visible = true;
                _groupButtonsFlow.Controls.Add(_lblActiveGroupHint);
            }
            else
            {
                _lblActiveGroupHint.Visible = false;
            }
        }
        finally
        {
            _groupButtonsFlow.ResumeLayout(true);
            _groupBarPanel.PerformLayout();
            _cardSection1?.PerformLayout();
            LayoutAccordionSections();
        }
    }

    #endregion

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

        // Để chế độ chồng cửa sổ hoàn toàn theo mặc định Windows (không ép Z-Order để tránh lỗi trên VPS);
        // chỉ gỡ cờ WS_EX_TOPMOST nếu vô tình bị dính để các ứng dụng khác luôn nằm trên khi đang sử dụng.
        foreach (IntPtr targetHwnd in _overlays.Keys)
        {
            if (Native.User32.IsWindow(targetHwnd) && Native.User32.HasTopMostStyle(targetHwnd))
            {
                Native.User32.SetWindowPos(
                    targetHwnd,
                    Native.User32.HWND_NOTOPMOST,
                    0, 0, 0, 0,
                    Native.User32.SWP_NOMOVE | Native.User32.SWP_NOSIZE | Native.User32.SWP_NOACTIVATE);
            }
        }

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

        SetStatus("Đang dừng — hãy tick cửa sổ và bấm nút xanh '▶ Điều khiển' ở Khu vực 1.", ThemeColors.Warning);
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

    private (int StepX, int StepY) GetCascadeStepOffsets() =>
        _chkCascadeSpacing.Checked
            ? ((int)_numCascadeStepX.Value, (int)_numCascadeStepY.Value)
            : (0, 0);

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

        (int stepX, int stepY) = GetCascadeStepOffsets();
        var workArea = Screen.FromControl(this).WorkingArea;
        var res = _windowController.ArrangeWindows(
            targets,
            mode,
            0,
            0,
            stepX,
            stepY,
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
            SetStatus("Hãy tick chọn tiến trình và bấm nút xanh '▶ Điều khiển' ở Khu vực 1 trước!", ThemeColors.Warning);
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

        _btnAddRotSlot.Enabled = true;
        _btnRemoveRotSlot.Enabled = true;
        _chkRotUseSpecial.Enabled = true;
        _numRotSpecialCount.Enabled = _chkRotUseSpecial.Checked;

        _btnToggleRotation.Text = "▶ Bật hẹn giờ";
        _btnToggleRotation.BackColor = ThemeColors.Success;
        _btnToggleRotation.FlatAppearance.MouseOverBackColor = ThemeColors.PrimaryHover;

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

        List<string> filesToLoad;
        string sourceLabel;

        if (_isManualConfigSelection && _selectedManualConfigFiles.Count > 0)
        {
            filesToLoad = _selectedManualConfigFiles.Where(File.Exists).ToList();
            if (filesToLoad.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "Các file Config (.ini) bạn đã chọn không còn tồn tại trên máy.\nVui lòng bấm 'Chọn file' để chọn lại.",
                    "Không tìm thấy file Config",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            sourceLabel = $"{filesToLoad.Count} file đã chọn";
        }
        else
        {
            string bankDir = GetEffectiveConfigBankDirectory();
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

                bankDir = GetEffectiveConfigBankDirectory();
            }

            RefreshConfigBankFiles(logDetails: true);
            filesToLoad = _configBankFiles;
            sourceLabel = bankDir;

            if (filesToLoad.Count == 0)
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
        }

        int procCount = targets.Count;
        int fileCount = filesToLoad.Count;

        if (fileCount > procCount)
        {
            string previewList = string.Join(
                Environment.NewLine,
                filesToLoad.Take(Math.Min(procCount, 10)).Select((f, idx) => $"  {idx + 1}. {Path.GetFileName(f)}"));
            if (procCount > 10)
                previewList += $"{Environment.NewLine}  ... (và {procCount - 10} file tiếp theo)";

            DebugLogger.Info($"Config Bank ({sourceLabel}) dư file: {fileCount} file .ini > {procCount} tiến trình.");

            var confirmSurplus = MessageBox.Show(
                this,
                $"Danh sách Config có {fileCount} file .ini (dư {fileCount - procCount} file so với {procCount} tiến trình đang điều khiển).\n\n" +
                $"Hệ thống sẽ tự động nạp {procCount} file đầu tiên theo thứ tự:\n{previewList}\n\n" +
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
                $"Cảnh báo: Chỉ có {fileCount} file .ini nhưng đang điều khiển {procCount} tiến trình (thiếu {missing} file)!\n\n" +
                $"• Bấm OK nếu không thay đổi: vẫn nạp tự động {fileCount} file cho {fileCount} tiến trình đầu tiên ({missing} tiến trình còn dư sẽ bỏ qua không nạp).\n" +
                "• Bấm Cancel để dừng lại và chọn thêm file Config.",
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
                filesToLoad,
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

    private Task ToggleSettingAutoMirrorAsync()
    {
        if (!EnsureControllingActive())
            return Task.CompletedTask;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Setting Tự Động'.", ThemeColors.Warning);
            return Task.CompletedTask;
        }

        _mirrorService.StopActiveSession(silent: true);

        using var dlg = new SettingAutoSyncForm(
            targets,
            () => (int)_numWindowDelayMs.Value,
            (msg, col) => SetStatus(msg, col));

        dlg.ShowDialog(this);
        return Task.CompletedTask;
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
                _btnAllaAllMenu.Text = "Hủy chờ 'Tất cả'";
                _btnAllaAllMenu.BackColor = Color.FromArgb(254, 242, 242);
                _btnAllaAllMenu.ForeColor = ThemeColors.Danger;
                break;

            case ActiveMirrorMode.SettingAuto:
                ToggleAllaButtons(false);
                _btnAllaSettingAuto.Enabled = true;
                _btnAllaSettingAuto.Text = "Dừng Setting";
                _btnAllaSettingAuto.BackColor = Color.FromArgb(254, 242, 242);
                _btnAllaSettingAuto.ForeColor = ThemeColors.Danger;
                break;

            default:
                _btnAllaAllMenu.Text = "Tất cả";
                _btnAllaAllMenu.BackColor = ThemeColors.SecondaryBtnBg;
                _btnAllaAllMenu.ForeColor = ThemeColors.TextPrimary;

                _btnAllaSettingAuto.Text = "Setting Tự Động";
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
                    Native.User32.RestoreWindowSilentlyBelow(target.Hwnd, Handle);
                    await Task.Delay(110, ct);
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

    private void BuildFlowContextMenu()
    {
        _flowContextMenu = new ContextMenuStrip
        {
            Font = new Font("Segoe UI", 9f),
            BackColor = Color.White,
            ShowImageMargin = false
        };

        string?[] flowItems =
        [
            "Cắn phù - dị giới",
            null,
            "Nhặt item CHB BLG",
            "Vào event 2k",
            "Vào 40NPC",
            "Đánh 3 lượt boss đoàn",
            "Đánh boss thế giới 5 lần",
            "Bán đồ",
            "Mua HP",
            "Mua SP",
            "Solo PBĐ 50 + 80",
            "PBĐ tìm kho báu 1 lần",
            "PBĐ tìm kho báu 2 lần liên tiếp",
            null,
            "Chạy PB đội 20 50 80 solo",
            "Chạy PB đội 20 50 80 đội (chủ party)",
            null,
            "Hợp hết lông (tới cấp 5)",
            "Đổi vé & nâng cấp ngựa",
            "Mở - phân giải - vứt hộp 50",
            null,
            "Mở thành cự thú"
        ];

        foreach (string? itemText in flowItems)
        {
            if (itemText is null)
            {
                _flowContextMenu.Items.Add(new ToolStripSeparator());
                continue;
            }

            string captured = itemText;
            var mi = new ToolStripMenuItem(captured);
            mi.Click += async (_, _) => await ExecuteFlowBatchAsync(captured);
            _flowContextMenu.Items.Add(mi);
        }
    }

    private void ShowFlowDropdownMenu()
    {
        if (!EnsureControllingActive())
            return;

        if (GetControlledWindows().Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để sử dụng Flow.", ThemeColors.Warning);
            return;
        }

        _flowContextMenu.Show(_btnAllaFlow, new Point(0, _btnAllaFlow.Height));
    }

    private async Task ExecuteFlowBatchAsync(string flowItemText)
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để chạy Flow.", ThemeColors.Warning);
            return;
        }

        _inputCts?.Cancel();
        _inputCts = new CancellationTokenSource();
        CancellationToken ct = _inputCts.Token;

        ToggleAllaButtons(false);
        int delayMs = (int)_numWindowDelayMs.Value;
        int succeeded = 0;
        int failed = 0;
        string? lastErr = null;

        DebugLogger.Info($"=== Bắt đầu Flow '{flowItemText}' trên {targets.Count} tiến trình (Delay={delayMs}ms) ===");

        try
        {
            for (int i = 0; i < targets.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var target = targets[i];
                SetStatus($"[Flow: {flowItemText}] [{i + 1}/{targets.Count}] → PID {target.ProcessId} ({target.Title})...", ThemeColors.Primary);

                var (ok, method, err) = await UiAutomationHelper.ExecuteFlowMenuItemAsync(target.Hwnd, target.ProcessId, flowItemText, ct);
                if (ok)
                {
                    succeeded++;
                    DebugLogger.Info($"[Flow] [{i + 1}/{targets.Count}] PID={target.ProcessId}: THÀNH CÔNG '{flowItemText}' ({method}).");
                }
                else
                {
                    failed++;
                    lastErr = err;
                    DebugLogger.Warn($"[Flow] [{i + 1}/{targets.Count}] PID={target.ProcessId}: THẤT BẠI '{flowItemText}' -> {err}");
                }

                if (delayMs > 0 && i < targets.Count - 1)
                    await Task.Delay(delayMs, ct);
            }

            if (failed == 0)
                SetStatus($"Hoàn tất Flow '{flowItemText}' trên {succeeded}/{targets.Count} tiến trình!", ThemeColors.Success);
            else
                SetStatus($"Xong Flow '{flowItemText}': {succeeded}/{targets.Count} thành công, {failed} lỗi ({lastErr}).", ThemeColors.Warning);
        }
        catch (OperationCanceledException)
        {
            DebugLogger.Warn($"[Flow] Đã hủy Flow '{flowItemText}' giữa chừng.");
            SetStatus($"Đã dừng Flow '{flowItemText}'.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Flow] Lỗi ngoại lệ: {ex.Message}");
            SetStatus($"Lỗi Flow '{flowItemText}': {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            ToggleAllaButtons(true);
        }
    }

    private void OpenScriptTrainSyncDialog()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Script Train'.", ThemeColors.Warning);
            return;
        }

        _mirrorService.StopActiveSession(silent: true);

        using var dlg = new ScriptTrainSyncForm(
            targets,
            () => (int)_numWindowDelayMs.Value,
            (msg, col) => SetStatus(msg, col));

        dlg.ShowDialog(this);
    }

    private void OpenTienIchSyncDialog()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Tiện ích'.", ThemeColors.Warning);
            return;
        }

        _mirrorService.StopActiveSession(silent: true);

        using var dlg = new TienIchSyncForm(
            targets,
            () => (int)_numWindowDelayMs.Value,
            (msg, col) => SetStatus(msg, col));

        dlg.ShowDialog(this);
    }

    private void OpenCheckLoDialog()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Check Lò'.", ThemeColors.Warning);
            return;
        }

        _mirrorService.StopActiveSession(silent: true);

        using var dlg = new CheckLoForm(
            targets,
            () => (int)_numWindowDelayMs.Value,
            (msg, col) => SetStatus(msg, col));

        dlg.ShowDialog(this);
    }

    private void OpenAutoScheduleSyncDialog()
    {
        if (!EnsureControllingActive())
            return;

        var targets = GetControlledWindows();
        if (targets.Count == 0)
        {
            SetStatus("Hãy tick chọn ít nhất 1 cửa sổ Alla AI để mở 'Lịch tự động'.", ThemeColors.Warning);
            return;
        }

        _mirrorService.StopActiveSession(silent: true);

        using var dlg = new AutoScheduleSyncForm(
            targets,
            () => (int)_numWindowDelayMs.Value,
            (msg, col) => SetStatus(msg, col));

        dlg.ShowDialog(this);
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
        _btnAllaFlow.Enabled = enabled;
        _btnAllaTienIch.Enabled = enabled;
        _btnAllaSettingAuto.Enabled = enabled;
        _btnAllaScriptTrain.Enabled = enabled;
        _btnAllaQuickSaveF2.Enabled = enabled;
        _btnAllaShop.Enabled = enabled;
        _btnAllaCheckLo.Enabled = enabled;
        _btnAllaAutoSchedule.Enabled = enabled;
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
