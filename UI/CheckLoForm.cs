using System.Diagnostics;
using System.Text;
using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Cửa sổ "Check Lò":
/// - Chọn/sửa/lưu file .ini chứa danh sách Item ID ngăn cách bằng dấu phẩy (mặc định "item checker.ini").
/// - [Check]: Quét siêu tốc Shop -> Lò thường & Lò hoàng kim + kiểm tra Thùng đồ -> Bảng,
///   lưu chính xác vị trí tài khoản phụ (Acc 1..5) và báo trạng thái đã có / chưa có trong thùng đồ.
/// - Sau khi quét xong, nút đổi thành [Mua ngay] kèm animation vệt xanh lướt qua 5 giây.
/// - [Mua ngay]: Đi chính xác vào vị trí Acc 1..5 của các dòng đã tick, gửi Double-Click chuẩn (tôn trọng Z-Order không đè YouTube/Bot Manager) + tự bấm Yes/OK.
/// - Nếu gặp Lỗi mua: dòng lỗi vẫn giữ nguyên khả năng tick chọn để bấm [Mua ngay] thử mua lại bất cứ lúc nào!
/// </summary>
public sealed class CheckLoForm : Form
{
    private sealed class AggregatedGridRow
    {
        public string GroupKey { get; init; } = string.Empty;
        public uint ProcessId { get; init; }
        public string WindowTitle { get; init; } = string.Empty;
        public int AccountSlot { get; init; }
        public string FurnaceShortName { get; init; } = string.Empty;
        public string ItemId { get; init; } = string.Empty;
        public string CleanItemName { get; init; } = string.Empty;
        public FurnaceCheckActionStatus InitialInventoryStatus { get; init; }
        public int RowIndex { get; set; }
        public int TotalCount { get; set; }
        public int PendingCount { get; set; }
        public int BoughtCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> Notes { get; } = [];

        /// <summary>Còn có thể tick chọn để mua hoặc mua lại (chưa mua xong hết).</summary>
        public bool CanBuyOrRetry => PendingCount > 0 || FailedCount > 0;

        public string BuildStatusText()
        {
            if (BoughtCount == 0 && FailedCount == 0)
            {
                return InitialInventoryStatus switch
                {
                    FurnaceCheckActionStatus.NotInInventory => "Chưa có trong thùng",
                    FurnaceCheckActionStatus.OwnedInInventory => "Đã có trong thùng",
                    _ => "Chưa rõ thùng đồ"
                };
            }

            if (BoughtCount == TotalCount)
                return "Đã mua";
            if (FailedCount == TotalCount)
                return "Lỗi mua (chọn để mua lại)";

            var parts = new List<string>();
            if (BoughtCount > 0) parts.Add($"Đã mua {BoughtCount}");
            if (FailedCount > 0) parts.Add($"Lỗi {FailedCount}");
            if (PendingCount > 0) parts.Add($"Chờ {PendingCount}");
            return string.Join(", ", parts);
        }
    }

    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private CancellationTokenSource? _execCts;
    private bool _isExecuting;
    private bool _isBuyNowMode;
    private string _currentIniPath = string.Empty;
    private DateTime _lastLoadedIniWriteUtc = DateTime.MinValue;
    private bool _idsEditedInUi;
    private bool _isLoadingIniText;

    // Lưu tất cả các entry CHƯA mua thành công (kể cả những entry gặp Lỗi mua để cho phép chọn mua lại!)
    private readonly List<(string RowKey, FurnaceCheckReportEntry Entry)> _buyableEntries = [];
    private readonly Dictionary<string, AggregatedGridRow> _gridRowMap = new(StringComparer.OrdinalIgnoreCase);

    private TextBox _txtIniPath = null!;
    private Button _btnBrowseIni = null!;
    private Button _btnSaveAsIni = null!;
    private Button _btnOpenIniExternal = null!;
    private TextBox _txtItemIds = null!;
    private Button _btnSaveIds = null!;
    private Label _lblIdCount = null!;
    private RadioButton _radScanSkillAndSeal = null!;
    private RadioButton _radScanEquipment = null!;
    private CheckBox _chkScanSubAccounts = null!;

    private ModernDataGridView _gridResults = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblStatus = null!;
    private ShimmerHeaderButton _btnCheckOrBuyNow = null!;
    private Button _btnReCheck = null!;
    private Button _btnSelectNotOwned = null!;
    private Button _btnSelectAllRows = null!;
    private Button _btnUnselectAllRows = null!;
    private Button _btnCopyReport = null!;
    private Button _btnStopOrClose = null!;

    public CheckLoForm(
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus)
    {
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;

        InitializeForm();
        BuildLayout();
        LoadInitialIniFile();

        FormClosing += (_, _) =>
        {
            _btnCheckOrBuyNow.StopShimmer();
            _execCts?.Cancel();
        };
    }

    private void InitializeForm()
    {
        Text = $"Check Lò ({_targets.Count} tiến trình)";
        Size = new Size(940, 625);
        MinimumSize = new Size(760, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIconHelper.AppIcon;
    }

    private void BuildLayout()
    {
        // Header gọn gàng: chỉ ghi Check Lò và số tiến trình điều khiển
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 38,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 0, 14, 0)
        };

        header.Controls.Add(new Label
        {
            Text = $"Check Lò ({_targets.Count} tiến trình)",
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        });

        // VÙNG TRÊN: Chọn file .ini & danh sách ID
        var topWrapper = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            BackColor = ThemeColors.PageBackground,
            Padding = new Padding(12, 10, 12, 6)
        };

        var cfgCard = new SectionCard("1. FILE DANH SÁCH ITEM (.INI)", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0)
        };

        var cfgLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4
        };
        cfgLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Hàng 1: Đường dẫn file .ini + nút Chọn file / Lưu mới / Mở file
        var fileRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 30,
            ColumnCount = 5,
            Margin = new Padding(0, 0, 0, 6)
        };
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 94));
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));

        var lblFile = new Label
        {
            Text = "File .ini:",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(0, 6, 6, 0)
        };

        _txtIniPath = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = ThemeColors.SecondaryBtnBg,
            Margin = new Padding(0, 3, 6, 0)
        };

        _btnBrowseIni = ButtonStyler.CreateSecondary("Chọn file .ini", 26);
        _btnBrowseIni.Dock = DockStyle.Fill;
        _btnBrowseIni.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnBrowseIni.Margin = new Padding(0, 1, 4, 1);
        _btnBrowseIni.Click += (_, _) => BrowseIniFile();

        _btnSaveAsIni = ButtonStyler.CreateSecondary("Lưu file mới", 26);
        _btnSaveAsIni.Dock = DockStyle.Fill;
        _btnSaveAsIni.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnSaveAsIni.Margin = new Padding(0, 1, 4, 1);
        _btnSaveAsIni.Click += (_, _) => SaveAsNewIniFile();

        _btnOpenIniExternal = ButtonStyler.CreateSecondary("Mở file", 26);
        _btnOpenIniExternal.Dock = DockStyle.Fill;
        _btnOpenIniExternal.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnOpenIniExternal.Margin = new Padding(0, 1, 0, 1);
        _btnOpenIniExternal.Click += (_, _) => OpenIniInNotepad();

        fileRow.Controls.Add(lblFile, 0, 0);
        fileRow.Controls.Add(_txtIniPath, 1, 0);
        fileRow.Controls.Add(_btnBrowseIni, 2, 0);
        fileRow.Controls.Add(_btnSaveAsIni, 3, 0);
        fileRow.Controls.Add(_btnOpenIniExternal, 4, 0);

        // Hàng 2: Danh sách ID ngăn cách bởi dấu phẩy
        var idsRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            ColumnCount = 2,
            Margin = new Padding(0, 0, 0, 4)
        };
        idsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        idsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));

        _txtItemIds = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9f),
            PlaceholderText = "Chọn file danh sách item cách nhau bằng dấu phẩy...",
            Margin = new Padding(0, 0, 6, 0)
        };
        _txtItemIds.TextChanged += (_, _) =>
        {
            if (!_isLoadingIniText)
            {
                _idsEditedInUi = true;
                ResetToCheckMode();
            }
            UpdateParsedIdCountLabel();
        };

        _btnSaveIds = ButtonStyler.CreateSecondary("Lưu vào file", 28);
        _btnSaveIds.Dock = DockStyle.Fill;
        _btnSaveIds.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _btnSaveIds.Margin = new Padding(0);
        _btnSaveIds.Click += (_, _) => SaveCurrentIdsToIni();

        idsRow.Controls.Add(_txtItemIds, 0, 0);
        idsRow.Controls.Add(_btnSaveIds, 1, 0);

        // Hàng 3: Số ID hợp lệ + tùy chọn quét tài khoản phụ
        var metaRow = new Panel
        {
            Dock = DockStyle.Top,
            Height = 24
        };

        _lblIdCount = new Label
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            Text = "Chọn file danh sách item cách nhau bằng dấu phẩy (0 ID)",
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(0, 3, 0, 0)
        };

        _chkScanSubAccounts = new SignalCheckBox
        {
            Dock = DockStyle.Right,
            Text = "Quét cả tài khoản phụ trong team (1-5)",
            Checked = true,
            AutoSize = true,
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Padding = new Padding(0, 2, 0, 0)
        };

        metaRow.Controls.Add(_lblIdCount);
        metaRow.Controls.Add(_chkScanSubAccounts);

        // Hàng 4: Chỉ chọn 1 trong 2 chế độ quét để tăng tốc và tránh xung đột:
        // (1) Lò Bí cấp - Kim tỏa  HOẶC  (2) Lò Trang bị (giá 1.340)
        var furnaceTypeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 0),
            Margin = new Padding(0)
        };

        var lblFurnaceMode = new Label
        {
            Text = "Chế độ quét (chọn 1):",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 4, 8, 0)
        };

        _radScanSkillAndSeal = new RadioButton
        {
            Text = "1. Lò Bí cấp - Kim tỏa",
            Checked = true,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(0, 2, 16, 0)
        };
        _radScanSkillAndSeal.CheckedChanged += (_, _) =>
        {
            if (_radScanSkillAndSeal.Checked)
            {
                ResetToCheckMode();
                UpdateParsedIdCountLabel();
            }
        };

        _radScanEquipment = new RadioButton
        {
            Text = "2. Lò Trang bị (giá 1.340)",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 0)
        };
        _radScanEquipment.CheckedChanged += (_, _) =>
        {
            if (_radScanEquipment.Checked)
            {
                ResetToCheckMode();
                UpdateParsedIdCountLabel();
            }
        };

        furnaceTypeRow.Controls.Add(lblFurnaceMode);
        furnaceTypeRow.Controls.Add(_radScanSkillAndSeal);
        furnaceTypeRow.Controls.Add(_radScanEquipment);

        cfgLayout.Controls.Add(fileRow, 0, 0);
        cfgLayout.Controls.Add(idsRow, 0, 1);
        cfgLayout.Controls.Add(metaRow, 0, 2);
        cfgLayout.Controls.Add(furnaceTypeRow, 0, 3);
        cfgCard.Body.Controls.Add(cfgLayout);
        topWrapper.Controls.Add(cfgCard);

        // VÙNG DƯỚI: Tiến trình + nút chọn dòng + nút [Check / Mua ngay]
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            BackColor = Color.White,
            Padding = new Padding(12, 6, 12, 10)
        };
        var footerTopLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 7,
            Style = ProgressBarStyle.Continuous
        };

        _lblStatus = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = "Sẵn sàng",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var actionBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };

        var leftActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0)
        };

        _btnSelectNotOwned = ButtonStyler.CreateSecondary("Chọn chưa có", 29);
        _btnSelectNotOwned.Width = 100;
        _btnSelectNotOwned.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnSelectNotOwned.Margin = new Padding(0, 0, 4, 0);
        _btnSelectNotOwned.Enabled = false;
        _btnSelectNotOwned.Click += (_, _) => SetSelectionByMode(onlyNotOwned: true, selectAll: false);

        _btnSelectAllRows = ButtonStyler.CreateSecondary("Chọn tất cả", 29);
        _btnSelectAllRows.Width = 86;
        _btnSelectAllRows.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnSelectAllRows.Margin = new Padding(0, 0, 4, 0);
        _btnSelectAllRows.Enabled = false;
        _btnSelectAllRows.Click += (_, _) => SetSelectionByMode(onlyNotOwned: false, selectAll: true);

        _btnUnselectAllRows = ButtonStyler.CreateSecondary("Bỏ chọn", 29);
        _btnUnselectAllRows.Width = 70;
        _btnUnselectAllRows.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnUnselectAllRows.Margin = new Padding(0, 0, 6, 0);
        _btnUnselectAllRows.Enabled = false;
        _btnUnselectAllRows.Click += (_, _) => SetSelectionByMode(onlyNotOwned: false, selectAll: false);

        _btnCopyReport = ButtonStyler.CreateSecondary("Copy báo cáo", 29);
        _btnCopyReport.Width = 100;
        _btnCopyReport.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnCopyReport.Enabled = false;
        _btnCopyReport.Click += (_, _) => CopyReportToClipboard();

        leftActions.Controls.Add(_btnSelectNotOwned);
        leftActions.Controls.Add(_btnSelectAllRows);
        leftActions.Controls.Add(_btnUnselectAllRows);
        leftActions.Controls.Add(_btnCopyReport);

        var rightActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0)
        };

        _btnStopOrClose = ButtonStyler.CreateSecondary("Đóng", 30);
        _btnStopOrClose.Width = 82;
        _btnStopOrClose.Margin = new Padding(6, 0, 0, 0);
        _btnStopOrClose.Click += (_, _) => OnStopOrCloseClicked();

        _btnReCheck = ButtonStyler.CreateSecondary("Check lại", 30);
        _btnReCheck.Width = 86;
        _btnReCheck.Visible = false;
        _btnReCheck.Margin = new Padding(0);
        _btnReCheck.Click += async (_, _) => await RunCheckScanAsync();

        _btnCheckOrBuyNow = new ShimmerHeaderButton
        {
            Text = "Check",
            Width = 128,
            Height = 30,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Margin = new Padding(6, 0, 0, 0)
        };
        ApplyCheckButtonStyle();
        _btnCheckOrBuyNow.Click += async (_, _) => await OnCheckOrBuyNowClickedAsync();

        rightActions.Controls.Add(_btnStopOrClose);
        rightActions.Controls.Add(_btnCheckOrBuyNow);
        rightActions.Controls.Add(_btnReCheck);

        actionBar.Controls.Add(leftActions);
        actionBar.Controls.Add(rightActions);

        footer.Controls.Add(actionBar);
        footer.Controls.Add(_lblStatus);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(footerTopLine);

        // VÙNG GIỮA: Bảng kết quả (Mua | Tiến trình | Acc (1-5) | Lò | ID | Tên vật phẩm | SL | Trạng thái)
        var centerWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 0, 12, 8),
            BackColor = ThemeColors.PageBackground
        };

        var resultCard = new SectionCard("2. KẾT QUẢ CHECK THÙNG ĐỒ & LÒ", ThemeColors.Primary, fillBody: true)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        _gridResults = new ModernDataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = false
        };
        _gridResults.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_gridResults.IsCurrentCellDirty)
                _gridResults.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };

        _gridResults.Columns.Add(new SignalGridCheckBoxColumn
        {
            Name = "ColSelect",
            HeaderText = "Mua",
            Width = 44,
            Resizable = DataGridViewTriState.False,
            ReadOnly = false
        });
        _gridResults.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColProcess",
            HeaderText = "Tiến trình",
            Width = 180,
            ReadOnly = true
        });

        var colAccSlot = new DataGridViewTextBoxColumn
        {
            Name = "ColAccSlot",
            HeaderText = "Acc",
            Width = 44,
            ReadOnly = true
        };
        colAccSlot.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        colAccSlot.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        colAccSlot.DefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _gridResults.Columns.Add(colAccSlot);

        _gridResults.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColFurnace",
            HeaderText = "Lò",
            Width = 118,
            ReadOnly = true
        });
        _gridResults.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColId",
            HeaderText = "ID",
            Width = 60,
            ReadOnly = true
        });
        _gridResults.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColItemName",
            HeaderText = "Tên vật phẩm",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 155,
            ReadOnly = true
        });

        var colQty = new DataGridViewTextBoxColumn
        {
            Name = "ColQty",
            HeaderText = "SL",
            Width = 42,
            ReadOnly = true
        };
        colQty.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        colQty.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _gridResults.Columns.Add(colQty);

        _gridResults.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColStatus",
            HeaderText = "Trạng thái",
            Width = 175,
            ReadOnly = true
        });

        resultCard.Body.Controls.Add(_gridResults);
        centerWrapper.Controls.Add(resultCard);

        Controls.Add(centerWrapper);
        Controls.Add(footer);
        Controls.Add(topWrapper);
        Controls.Add(header);
    }

    private void ApplyCheckButtonStyle()
    {
        _btnCheckOrBuyNow.StopShimmer();
        _btnCheckOrBuyNow.Text = "Check";
        _btnCheckOrBuyNow.BackColor = ThemeColors.Accent;
        _btnCheckOrBuyNow.ForeColor = ThemeColors.TextPrimary;
        _btnCheckOrBuyNow.FlatAppearance.BorderSize = 0;
        _btnCheckOrBuyNow.FlatAppearance.MouseOverBackColor = ThemeColors.AccentHover;
        if (_btnReCheck is not null)
            _btnReCheck.Visible = false;
    }

    private void ApplyBuyNowShimmerStyle(bool playShimmer = true)
    {
        _btnCheckOrBuyNow.Text = "Mua ngay";
        _btnCheckOrBuyNow.BackColor = ThemeColors.Accent;
        _btnCheckOrBuyNow.ForeColor = ThemeColors.TextPrimary;
        _btnCheckOrBuyNow.FlatAppearance.BorderSize = 0;
        _btnCheckOrBuyNow.FlatAppearance.MouseOverBackColor = ThemeColors.AccentHover;
        _btnCheckOrBuyNow.ShimmerTintColor = ThemeColors.AccentSoft;
        _btnCheckOrBuyNow.ShimmerCoreColor = Color.White;
        if (playShimmer)
            _btnCheckOrBuyNow.StartShimmer();
        if (_btnReCheck is not null)
            _btnReCheck.Visible = true;
    }

    private void ResetToCheckMode()
    {
        if (_isExecuting)
            return;

        _isBuyNowMode = false;
        _buyableEntries.Clear();
        ApplyCheckButtonStyle();
    }

    private void LoadInitialIniFile()
    {
        string path = ItemCheckerConfigService.LoadLastOrDefaultFilePath();
        LoadIniFile(path, saveAsLast: false);
    }

    private void LoadIniFile(string filePath, bool saveAsLast)
    {
        try
        {
            _currentIniPath = Path.GetFullPath(filePath);
            _txtIniPath.Text = _currentIniPath;

            _isLoadingIniText = true;
            try
            {
                if (File.Exists(_currentIniPath))
                {
                    _txtItemIds.Text = ItemCheckerConfigService.ReadRawText(_currentIniPath).Trim();
                    _lastLoadedIniWriteUtc = File.GetLastWriteTimeUtc(_currentIniPath);
                }
                else
                {
                    _txtItemIds.Text = ItemCheckerConfigService.DefaultSampleItemsCsv;
                    _lastLoadedIniWriteUtc = DateTime.MinValue;
                }
                _idsEditedInUi = false;
            }
            finally
            {
                _isLoadingIniText = false;
            }

            if (saveAsLast)
                ItemCheckerConfigService.SaveLastFilePath(_currentIniPath);

            UpdateParsedIdCountLabel();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không đọc được file '{filePath}':\n{ex.Message}", "Lỗi đọc file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void UpdateParsedIdCountLabel()
    {
        var (ordered, _) = ItemCheckerConfigService.ParseItemIds(_txtItemIds.Text);
        if (_radScanEquipment is not null && _radScanEquipment.Checked)
        {
            _lblIdCount.Text = "Chế độ Lò Trang bị: tự động quét trang bị giá 1.340 (không cần file ID)";
            _lblIdCount.ForeColor = ThemeColors.PrimaryDark;
            return;
        }

        _lblIdCount.Text = $"Chọn file danh sách item cách nhau bằng dấu phẩy ({ordered.Count} ID)";
        _lblIdCount.ForeColor = ordered.Count > 0 ? ThemeColors.PrimaryDark : ThemeColors.Danger;
    }

    private void BrowseIniFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Chọn file danh sách item (.ini)",
            Filter = "INI / Text Files (*.ini;*.txt)|*.ini;*.txt|Tất cả (*.*)|*.*",
            InitialDirectory = Directory.Exists(Path.GetDirectoryName(_currentIniPath))
                ? Path.GetDirectoryName(_currentIniPath)
                : AppContext.BaseDirectory,
            FileName = Path.GetFileName(_currentIniPath)
        };

        if (ofd.ShowDialog(this) == DialogResult.OK)
        {
            LoadIniFile(ofd.FileName, saveAsLast: true);
            ResetToCheckMode();
            SetLocalStatus($"Đã nạp file: {Path.GetFileName(ofd.FileName)}", ThemeColors.Primary);
        }
    }

    private void SaveAsNewIniFile()
    {
        using var sfd = new SaveFileDialog
        {
            Title = "Lưu danh sách item vào file .ini",
            Filter = "INI Files (*.ini)|*.ini|Text Files (*.txt)|*.txt",
            DefaultExt = "ini",
            FileName = string.IsNullOrWhiteSpace(_currentIniPath)
                ? ItemCheckerConfigService.DefaultSampleFileName
                : Path.GetFileName(_currentIniPath),
            InitialDirectory = Directory.Exists(Path.GetDirectoryName(_currentIniPath))
                ? Path.GetDirectoryName(_currentIniPath)
                : AppContext.BaseDirectory
        };

        if (sfd.ShowDialog(this) == DialogResult.OK)
        {
            try
            {
                ItemCheckerConfigService.WriteRawText(sfd.FileName, _txtItemIds.Text.Trim() + Environment.NewLine);
                _currentIniPath = Path.GetFullPath(sfd.FileName);
                _txtIniPath.Text = _currentIniPath;
                _lastLoadedIniWriteUtc = File.GetLastWriteTimeUtc(_currentIniPath);
                _idsEditedInUi = false;
                ItemCheckerConfigService.SaveLastFilePath(_currentIniPath);
                SetLocalStatus($"Đã lưu file mới: {_currentIniPath}", ThemeColors.Success);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Lỗi lưu file:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    private void SaveCurrentIdsToIni()
    {
        if (string.IsNullOrWhiteSpace(_currentIniPath))
        {
            SaveAsNewIniFile();
            return;
        }

        try
        {
            ItemCheckerConfigService.WriteRawText(_currentIniPath, _txtItemIds.Text.Trim() + Environment.NewLine);
            _lastLoadedIniWriteUtc = File.GetLastWriteTimeUtc(_currentIniPath);
            _idsEditedInUi = false;
            ItemCheckerConfigService.SaveLastFilePath(_currentIniPath);
            SetLocalStatus($"Đã lưu danh sách ID vào '{Path.GetFileName(_currentIniPath)}'.", ThemeColors.Success);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không lưu được file:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void OpenIniInNotepad()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_currentIniPath) || !File.Exists(_currentIniPath))
                ItemCheckerConfigService.EnsureDefaultSampleFileExists();

            if (File.Exists(_currentIniPath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = _currentIniPath,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Không mở được file:\n{ex.Message}", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task OnCheckOrBuyNowClickedAsync()
    {
        if (_isExecuting)
            return;

        if (_isBuyNowMode)
        {
            await RunBuySelectedRowsAsync();
            return;
        }

        await RunCheckScanAsync();
    }

    private HashSet<string>? PrepareItemIdSet()
    {
        if (!_idsEditedInUi && !string.IsNullOrWhiteSpace(_currentIniPath) && File.Exists(_currentIniPath))
        {
            DateTime curWrite = File.GetLastWriteTimeUtc(_currentIniPath);
            if (curWrite > _lastLoadedIniWriteUtc)
            {
                LoadIniFile(_currentIniPath, saveAsLast: false);
            }
        }

        var (_, idSet) = ItemCheckerConfigService.ParseItemIds(_txtItemIds.Text);
        if (idSet.Count == 0)
        {
            MessageBox.Show(
                this,
                "Danh sách Item ID đang trống hoặc không hợp lệ.\nHãy nhập các ID cách nhau bằng dấu phẩy hoặc chọn file .ini hợp lệ.",
                "Chưa có Item ID",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return null;
        }

        return idSet;
    }

    /// <summary>
    /// Bước 1 [Check]: Quét siêu tốc Lò + đối chiếu Thùng đồ -> Bảng, ghi nhận chính xác vị trí tài khoản phụ (1..5).
    /// Sau khi quét xong đổi nút thành "Mua ngay" kèm animation vệt xanh 5 giây.
    /// </summary>
    private async Task RunCheckScanAsync()
    {
        bool scanSkillAndSeal = _radScanSkillAndSeal.Checked;
        bool scanEquipment = _radScanEquipment.Checked;

        HashSet<string> idSet;
        if (scanSkillAndSeal)
        {
            var parsed = PrepareItemIdSet();
            if (parsed is null)
                return;
            idSet = parsed;
        }
        else
        {
            // Chế độ Lò Trang bị (giá 1.340) -> không cần danh sách ID từ file .ini
            idSet = new HashSet<string>(StringComparer.Ordinal);
        }

        var scanOptions = new FurnaceScanOptions(
            ScanSkillAndSealFurnace: scanSkillAndSeal,
            ScanEquipmentFurnace: scanEquipment,
            TargetEquipmentPriceDigits: "1340",
            BypassEquipmentPriceFilter: false);

        _btnCheckOrBuyNow.StopShimmer();
        ClearResultsGrid();
        _buyableEntries.Clear();

        _execCts?.Cancel();
        _execCts = new CancellationTokenSource();
        CancellationToken ct = _execCts.Token;

        SetExecutingUi(true);
        _progressBar.Maximum = Math.Max(1, _targets.Count);
        _progressBar.Value = 0;

        bool scanSubs = _chkScanSubAccounts.Checked;
        IntPtr anchorHwnd = Owner is { IsDisposed: false, IsHandleCreated: true } ? Owner.Handle : Handle;
        int totalAccountsScanned = 0;
        int errorProcesses = 0;
        int finishedProcesses = 0;
        bool completedNormally = false;
        var swTotal = Stopwatch.StartNew();

        string modeLabel = scanEquipment ? "Lò Trang bị (1.340)" : "Lò Bí cấp - Kim tỏa";
        DebugLogger.Info($"=== Bắt đầu Check Lò siêu tốc [{modeLabel}] trên {_targets.Count} tiến trình ({idSet.Count} ID, SubAccounts={scanSubs}) ===");
        SetLocalStatus($"[Check - {modeLabel}] Đang quét song song {_targets.Count} tiến trình...", ThemeColors.Primary);
        _onMainStatus($"[Check Lò] Đang quét nhanh {modeLabel} trên {_targets.Count} tiến trình...", ThemeColors.Primary);

        try
        {
            // Quét song song tối đa 4 tiến trình độc lập cùng lúc (chỉ đọc UIA nền, không chiếm chuột) để tăng tốc gấp 3-4 lần
            using var gate = new SemaphoreSlim(Math.Min(4, Math.Max(1, _targets.Count)));
            var tasks = new List<Task>(_targets.Count);

            for (int i = 0; i < _targets.Count; i++)
            {
                var target = _targets[i];
                string procDisplay = string.IsNullOrWhiteSpace(target.Title)
                    ? $"PID {target.ProcessId}"
                    : target.Title;

                tasks.Add(Task.Run(async () =>
                {
                    await gate.WaitAsync(ct);
                    try
                    {
                        ct.ThrowIfCancellationRequested();

                        var res = await UiAutomationHelper.CheckFurnaceWithInventoryFirstOnWindowAsync(
                            target.Hwnd,
                            target.ProcessId,
                            procDisplay,
                            idSet,
                            scanOptions,
                            scanSubs,
                            anchorHwnd,
                            onEntryFound: entry => RecordCheckResultThreadSafe(entry),
                            onProgressText: msg =>
                            {
                                int doneNow = Volatile.Read(ref finishedProcesses);
                                SetLocalStatusThreadSafe($"[Check {doneNow}/{_targets.Count}] {msg}", ThemeColors.Primary);
                            },
                            ct);

                        Interlocked.Add(ref totalAccountsScanned, res.AccountsScanned);
                        if (!res.Success && !string.IsNullOrWhiteSpace(res.Error))
                        {
                            Interlocked.Increment(ref errorProcesses);
                            DebugLogger.Warn($"[Check Lò] PID={target.ProcessId} ({procDisplay}): {res.Error}");
                        }

                        int doneCount = Interlocked.Increment(ref finishedProcesses);
                        if (!IsDisposed)
                        {
                            try
                            {
                                BeginInvoke(() =>
                                {
                                    if (!IsDisposed)
                                        _progressBar.Value = Math.Min(doneCount, _progressBar.Maximum);
                                });
                            }
                            catch { }
                        }
                    }
                    finally
                    {
                        gate.Release();
                    }
                }, ct));
            }

            await Task.WhenAll(tasks);

            completedNormally = true;

            int totalFound = _buyableEntries.Count;
            int notInBag = _buyableEntries.Count(x => x.Entry.Status == FurnaceCheckActionStatus.NotInInventory);
            int inBag = _buyableEntries.Count(x => x.Entry.Status == FurnaceCheckActionStatus.OwnedInInventory);
            string elapsed = $"{swTotal.Elapsed.TotalSeconds:0.0}s";

            string summary = totalFound == 0
                ? $"Quét xong {modeLabel} — {_targets.Count} tiến trình ({totalAccountsScanned} acc) trong {elapsed}: Không có item khớp."
                : $"Quét xong {modeLabel} ({elapsed}): Chưa có trong thùng {notInBag} | Đã có trong thùng {inBag}. Tick chọn rồi bấm 'Mua ngay'!";

            if (errorProcesses > 0)
                summary += $" ({errorProcesses} cảnh báo)";

            Color finalColor = errorProcesses > 0
                ? ThemeColors.Warning
                : (totalFound > 0 ? ThemeColors.Success : ThemeColors.Primary);

            SetLocalStatus(summary, finalColor);
            _onMainStatus(summary, finalColor);
            _btnCopyReport.Enabled = totalFound > 0;
        }
        catch (OperationCanceledException)
        {
            SetLocalStatus($"Đã dừng Check giữa chừng ({_buyableEntries.Count} item đã quét).", ThemeColors.Warning);
            _onMainStatus("Đã dừng Check Lò.", ThemeColors.Warning);
            _btnCopyReport.Enabled = _buyableEntries.Count > 0;
        }
        catch (Exception ex)
        {
            DebugLogger.Error($"[Check Lò] Lỗi ngoại lệ: {ex.Message}");
            SetLocalStatus($"Lỗi Check Lò: {ex.Message}", ThemeColors.Danger);
            _onMainStatus($"Lỗi Check Lò: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            SetExecutingUi(false);

            if (completedNormally || _buyableEntries.Count > 0)
            {
                _isBuyNowMode = true;
                ApplyBuyNowShimmerStyle(playShimmer: true);
            }
            else
            {
                _isBuyNowMode = false;
                ApplyCheckButtonStyle();
            }
        }
    }

    /// <summary>
    /// Bước 2 [Mua ngay]: Chỉ mua những dòng đang được tick (bao gồm cả các dòng Lỗi mua trước đó cho phép mua lại!),
    /// đi chính xác tới vị trí tài khoản phụ (Acc 1..5) và giữ nguyên Z-Order YouTube > Bot Manager > Alla AI.
    /// </summary>
    private async Task RunBuySelectedRowsAsync()
    {
        if (_buyableEntries.Count == 0)
        {
            SetLocalStatus("Không còn vật phẩm nào cần mua. Chuyển lại nút Check để quét mới.", ThemeColors.Warning);
            ResetToCheckMode();
            return;
        }

        _gridResults.EndEdit();

        // Thu thập tất cả các dòng đang được tick và vẫn có thể mua / mua lại (kể cả dòng Lỗi mua!)
        var selectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var agg in _gridRowMap.Values)
        {
            if (agg.RowIndex < 0 || agg.RowIndex >= _gridResults.RowCount)
                continue;

            bool isChecked = _gridResults.Rows[agg.RowIndex].Cells["ColSelect"].Value is bool b && b;
            if (isChecked && agg.CanBuyOrRetry)
                selectedKeys.Add(agg.GroupKey);
        }

        if (selectedKeys.Count == 0)
        {
            SetLocalStatus("Hãy tick chọn ít nhất 1 dòng/tiến trình muốn mua (hoặc mua lại).", ThemeColors.Warning);
            return;
        }

        var selectedPairs = _buyableEntries
            .Where(x => selectedKeys.Contains(x.RowKey))
            .ToList();

        if (selectedPairs.Count == 0)
        {
            SetLocalStatus("Các dòng đang chọn đều đã mua thành công trước đó.", ThemeColors.Warning);
            return;
        }

        _btnCheckOrBuyNow.StopShimmer();

        // Đặt trạng thái tạm "Đang mua..." cho riêng các dòng được chọn (giữ nguyên các dòng không chọn!)
        foreach (string key in selectedKeys)
        {
            if (_gridRowMap.TryGetValue(key, out var agg))
            {
                agg.PendingCount = 0;
                agg.FailedCount = 0;
                agg.Notes.Clear();
                var r = _gridResults.Rows[agg.RowIndex];
                r.Cells["ColStatus"].Value = "Đang mua...";
                r.Cells["ColStatus"].Style.ForeColor = ThemeColors.Primary;
            }
        }

        var windowGroups = selectedPairs
            .GroupBy(x => x.Entry.ProcessId)
            .ToList();

        _execCts?.Cancel();
        _execCts = new CancellationTokenSource();
        CancellationToken ct = _execCts.Token;

        SetExecutingUi(true);
        _progressBar.Maximum = Math.Max(1, windowGroups.Count);
        _progressBar.Value = 0;

        IntPtr botTopHwnd = Handle;
        int errorProcesses = 0;
        int sessionBought = 0;
        int sessionFailed = 0;

        // Chỉ loại khỏi _buyableEntries những món ĐÃ MUA THÀNH CÔNG; món bị lỗi vẫn giữ lại để người dùng chọn mua lại!
        var boughtEntriesToRemove = new List<(string RowKey, FurnaceCheckReportEntry Entry)>();
        object buyLock = new();

        DebugLogger.Info($"=== Bắt đầu [Mua ngay] cho {selectedPairs.Count} item trên {windowGroups.Count} tiến trình ===");

        try
        {
            // Mỗi tiến trình có cửa sổ UIA riêng: mua song song tối đa 4 tiến trình
            // (cổng chuột ngắn được xếp hàng tuần tự bên trong RespectfulZOrderDoubleClickElementAsync nên không giành nhau).
            using var slots = new SemaphoreSlim(Math.Min(4, Math.Max(1, windowGroups.Count)));
            int started = 0;
            int completed = 0;

            var workers = windowGroups.Select(async grp =>
            {
                await slots.WaitAsync(ct);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    uint pid = grp.Key;
                    var pairsForProc = grp.ToList();
                    var entriesForProc = pairsForProc.Select(p => p.Entry).ToList();
                    var target = _targets.FirstOrDefault(t => t.ProcessId == pid);
                    int order = Interlocked.Increment(ref started);

                    if (target is null)
                    {
                        errorProcesses++;
                        lock (buyLock)
                        {
                            foreach (var pair in pairsForProc)
                            {
                                sessionFailed++;
                                ApplyBuyUpdateByKeyThreadSafe(pair.RowKey, pair.Entry with { Status = FurnaceCheckActionStatus.BuyFailed, Note = "Không tìm thấy cửa sổ tiến trình." });
                            }
                        }
                        return;
                    }

                    string procDisplay = string.IsNullOrWhiteSpace(target.Title) ? $"PID {pid}" : target.Title;
                    SetLocalStatus($"[Mua ngay] [{order}/{windowGroups.Count}] {procDisplay} ({entriesForProc.Count} item)...", ThemeColors.Primary);
                    _onMainStatus($"[Check Lò - Mua ngay] [{order}/{windowGroups.Count}] {procDisplay}...", ThemeColors.Primary);

                    var res = await Task.Run(() => UiAutomationHelper.ExecuteBuyFromCheckedEntriesOnWindowAsync(
                        target.Hwnd,
                        target.ProcessId,
                        procDisplay,
                        entriesForProc,
                        botTopHwnd,
                        onEntryProcessed: processedEntry =>
                        {
                            string rowKey;
                            lock (buyLock)
                            {
                                var matchedPair = pairsForProc.FirstOrDefault(p =>
                                    p.Entry.ProcessId == processedEntry.ProcessId
                                    && p.Entry.AccountSlot == processedEntry.AccountSlot
                                    && string.Equals(p.Entry.FurnaceShortName, processedEntry.FurnaceShortName, StringComparison.OrdinalIgnoreCase)
                                    && string.Equals(p.Entry.ItemId, processedEntry.ItemId, StringComparison.Ordinal)
                                    && !boughtEntriesToRemove.Contains(p));

                                rowKey = matchedPair.RowKey ?? FindFallbackRowKey(processedEntry, selectedKeys);

                                if (processedEntry.Status == FurnaceCheckActionStatus.AutoBought)
                                {
                                    sessionBought++;
                                    if (matchedPair.RowKey is not null)
                                        boughtEntriesToRemove.Add(matchedPair);
                                }
                                else
                                {
                                    sessionFailed++;
                                }
                            }

                            ApplyBuyUpdateByKeyThreadSafe(rowKey, processedEntry);
                        },
                        onProgressText: msg => SetLocalStatusThreadSafe($"[Mua ngay] {msg}", ThemeColors.Primary),
                        ct));

                    if (!res.Success && !string.IsNullOrWhiteSpace(res.Error))
                    {
                        errorProcesses++;
                        DebugLogger.Warn($"[Check Lò - Mua ngay] PID={pid}: {res.Error}");
                    }

                    completed++;
                    _progressBar.Value = Math.Min(completed, _progressBar.Maximum);
                }
                finally
                {
                    slots.Release();
                }
            }).ToArray();

            await Task.WhenAll(workers);

            foreach (var bought in boughtEntriesToRemove)
                _buyableEntries.Remove(bought);

            int remaining = _buyableEntries.Count;
            string summary = $"Hoàn tất [Mua ngay]: Đã mua {sessionBought}" +
                             (sessionFailed > 0 ? $" | Lỗi {sessionFailed} (có thể tick chọn để mua lại)" : string.Empty) +
                             (remaining > 0 && sessionFailed == 0 ? $" (Còn {remaining} item chưa chọn)" : ".");

            Color col = sessionFailed > 0 || errorProcesses > 0 ? ThemeColors.Warning : ThemeColors.Success;
            SetLocalStatus(summary, col);
            _onMainStatus(summary, col);
        }
        catch (OperationCanceledException)
        {
            foreach (var bought in boughtEntriesToRemove)
                _buyableEntries.Remove(bought);

            // Khôi phục lại PendingCount cho các dòng chưa kịp chạy khi bị bấm Dừng
            RestoreInterruptedRowCounts(selectedKeys);
            SetLocalStatus("Đã dừng Mua ngay giữa chừng — có thể tick chọn để tiếp tục mua.", ThemeColors.Warning);
            _onMainStatus("Đã dừng Mua ngay.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            foreach (var bought in boughtEntriesToRemove)
                _buyableEntries.Remove(bought);

            RestoreInterruptedRowCounts(selectedKeys);
            DebugLogger.Error($"[Check Lò - Mua ngay] Lỗi ngoại lệ: {ex.Message}");
            SetLocalStatus($"Lỗi Mua ngay: {ex.Message}", ThemeColors.Danger);
            _onMainStatus($"Lỗi Mua ngay: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            if (_buyableEntries.Count == 0)
            {
                _isBuyNowMode = false;
                ApplyCheckButtonStyle();
            }
            else
            {
                _isBuyNowMode = true;
                ApplyBuyNowShimmerStyle(playShimmer: false);
            }

            SetExecutingUi(false);
        }
    }

    private void RestoreInterruptedRowCounts(HashSet<string> touchedKeys)
    {
        foreach (string key in touchedKeys)
        {
            if (!_gridRowMap.TryGetValue(key, out var agg))
                continue;

            int stillLeft = _buyableEntries.Count(x => string.Equals(x.RowKey, key, StringComparison.OrdinalIgnoreCase));
            int accountedFailed = agg.FailedCount;
            agg.PendingCount = Math.Max(0, stillLeft - accountedFailed);

            if (agg.RowIndex >= 0 && agg.RowIndex < _gridResults.RowCount)
            {
                var row = _gridResults.Rows[agg.RowIndex];
                row.Cells["ColStatus"].Value = agg.BuildStatusText();
                row.Cells["ColSelect"].Value = agg.CanBuyOrRetry;
                StyleAggregatedRow(row, agg);
            }
        }
    }

    private string FindFallbackRowKey(FurnaceCheckReportEntry entry, HashSet<string> selectedKeys)
    {
        FurnaceCheckActionStatus[] candidates =
        [
            FurnaceCheckActionStatus.NotInInventory,
            FurnaceCheckActionStatus.OwnedInInventory,
            FurnaceCheckActionStatus.UnknownInventory,
            FurnaceCheckActionStatus.BuyFailed
        ];

        foreach (var st in candidates)
        {
            string k = MakeGroupKeyFromParts(entry.ProcessId, entry.AccountSlot, entry.FurnaceShortName, entry.ItemId, st);
            if (selectedKeys.Contains(k))
                return k;
        }

        return MakeGroupKey(entry);
    }

    private static string MakeGroupKey(FurnaceCheckReportEntry entry) =>
        MakeGroupKeyFromParts(entry.ProcessId, entry.AccountSlot, entry.FurnaceShortName, entry.ItemId, entry.Status);

    private static string MakeGroupKeyFromParts(uint pid, int accountSlot, string furnaceShort, string itemId, FurnaceCheckActionStatus status) =>
        $"{pid}|{accountSlot}|{furnaceShort}|{itemId}|{status}";

    private void ClearResultsGrid()
    {
        _gridRowMap.Clear();
        _gridResults.Rows.Clear();
        _btnCopyReport.Enabled = false;
        _btnSelectNotOwned.Enabled = false;
        _btnSelectAllRows.Enabled = false;
        _btnUnselectAllRows.Enabled = false;
    }

    private void SetSelectionByMode(bool onlyNotOwned, bool selectAll)
    {
        _gridResults.EndEdit();
        foreach (var agg in _gridRowMap.Values)
        {
            if (agg.RowIndex < 0 || agg.RowIndex >= _gridResults.RowCount)
                continue;

            bool checkVal;
            if (!agg.CanBuyOrRetry)
                checkVal = false;
            else if (onlyNotOwned)
                checkVal = agg.InitialInventoryStatus == FurnaceCheckActionStatus.NotInInventory;
            else
                checkVal = selectAll;

            _gridResults.Rows[agg.RowIndex].Cells["ColSelect"].Value = checkVal;
        }
    }

    private void ApplyBuyUpdateByKeyThreadSafe(string groupKey, FurnaceCheckReportEntry processedEntry)
    {
        if (IsDisposed)
            return;

        if (InvokeRequired)
        {
            try { BeginInvoke(() => ApplyBuyUpdateByKey(groupKey, processedEntry)); } catch { }
            return;
        }

        ApplyBuyUpdateByKey(groupKey, processedEntry);
    }

    private void ApplyBuyUpdateByKey(string groupKey, FurnaceCheckReportEntry processedEntry)
    {
        if (!_gridRowMap.TryGetValue(groupKey, out var agg))
            return;

        if (processedEntry.Status == FurnaceCheckActionStatus.AutoBought)
            agg.BoughtCount++;
        else
            agg.FailedCount++;

        agg.Notes.Add($"[Acc {processedEntry.AccountSlotLabel}] {processedEntry.Note}");

        var row = _gridResults.Rows[agg.RowIndex];
        // Nếu mua thành công hết -> bỏ tick; nếu còn lỗi mua -> giữ tick để người dùng dễ bấm mua lại!
        row.Cells["ColSelect"].Value = agg.FailedCount > 0;
        row.Cells["ColStatus"].Value = agg.BuildStatusText();
        row.Cells["ColStatus"].ToolTipText = string.Join(Environment.NewLine, agg.Notes);
        StyleAggregatedRow(row, agg);
    }

    private void RecordCheckResultThreadSafe(FurnaceCheckReportEntry entry)
    {
        if (IsDisposed)
            return;

        if (InvokeRequired)
        {
            try { BeginInvoke(() => RecordCheckResult(entry)); } catch { }
            return;
        }

        RecordCheckResult(entry);
    }

    private void RecordCheckResult(FurnaceCheckReportEntry entry)
    {
        string key = MakeGroupKey(entry);
        _buyableEntries.Add((key, entry));

        _btnCopyReport.Enabled = true;
        _btnSelectNotOwned.Enabled = true;
        _btnSelectAllRows.Enabled = true;
        _btnUnselectAllRows.Enabled = true;

        if (!_gridRowMap.TryGetValue(key, out var agg))
        {
            bool defaultChecked = entry.Status == FurnaceCheckActionStatus.NotInInventory;
            int idx = _gridResults.Rows.Add(
                defaultChecked,
                entry.WindowTitle,
                entry.AccountSlotLabel,
                entry.FurnaceShortName,
                entry.ItemId,
                entry.CleanItemName,
                1,
                entry.StatusLabel);

            agg = new AggregatedGridRow
            {
                GroupKey = key,
                ProcessId = entry.ProcessId,
                WindowTitle = entry.WindowTitle,
                AccountSlot = entry.AccountSlot,
                FurnaceShortName = entry.FurnaceShortName,
                ItemId = entry.ItemId,
                CleanItemName = entry.CleanItemName,
                InitialInventoryStatus = entry.Status,
                RowIndex = idx
            };
            _gridRowMap[key] = agg;
        }

        agg.TotalCount++;
        agg.PendingCount++;
        agg.Notes.Add($"[Acc {entry.AccountSlotLabel} - {entry.AccountName}] {entry.Note}");

        var row = _gridResults.Rows[agg.RowIndex];
        row.Cells["ColQty"].Value = agg.TotalCount;
        row.Cells["ColStatus"].Value = agg.BuildStatusText();
        row.Cells["ColStatus"].ToolTipText = string.Join(Environment.NewLine, agg.Notes);

        StyleAggregatedRow(row, agg);

        if (_gridResults.RowCount > 0)
            _gridResults.FirstDisplayedScrollingRowIndex = _gridResults.RowCount - 1;
    }

    private static void StyleAggregatedRow(DataGridViewRow row, AggregatedGridRow agg)
    {
        if (agg.FailedCount > 0)
        {
            row.DefaultCellStyle.BackColor = Color.FromArgb(254, 242, 242);
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.Danger;
        }
        else if (agg.BoughtCount > 0)
        {
            row.DefaultCellStyle.BackColor = ThemeColors.GridAltRow;
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.Primary;
        }
        else if (agg.InitialInventoryStatus == FurnaceCheckActionStatus.OwnedInInventory)
        {
            row.DefaultCellStyle.BackColor = Color.FromArgb(255, 251, 235);
            row.Cells["ColStatus"].Style.ForeColor = Color.FromArgb(180, 83, 9);
        }
        else if (agg.InitialInventoryStatus == FurnaceCheckActionStatus.NotInInventory)
        {
            row.DefaultCellStyle.BackColor = ThemeColors.SecondaryBtnBg;
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.PrimaryDark;
        }
        else
        {
            row.DefaultCellStyle.BackColor = ThemeColors.SecondaryBtnBg;
            row.Cells["ColStatus"].Style.ForeColor = ThemeColors.TextSecondary;
        }

        row.Cells["ColStatus"].Style.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
    }

    private void CopyReportToClipboard()
    {
        if (_gridRowMap.Count == 0)
            return;

        var sb = new StringBuilder();
        sb.AppendLine($"=== BÁO CÁO CHECK LÒ ({DateTime.Now:dd/MM/yyyy HH:mm:ss}) ===");
        foreach (var agg in _gridRowMap.Values)
        {
            sb.AppendLine($"- {agg.WindowTitle} | Acc {agg.AccountSlot} | {agg.FurnaceShortName} | [{agg.ItemId}] {agg.CleanItemName} | SL: {agg.TotalCount} => {agg.BuildStatusText()}");
        }

        try
        {
            Clipboard.SetText(sb.ToString());
            SetLocalStatus($"Đã copy {_gridRowMap.Count} dòng báo cáo vào Clipboard.", ThemeColors.Success);
        }
        catch { }
    }

    private void OnStopOrCloseClicked()
    {
        if (_isExecuting)
        {
            _execCts?.Cancel();
            return;
        }

        Close();
    }

    private void SetExecutingUi(bool executing)
    {
        _isExecuting = executing;
        _btnCheckOrBuyNow.Enabled = !executing;
        _btnReCheck.Enabled = !executing;
        _btnBrowseIni.Enabled = !executing;
        _btnSaveAsIni.Enabled = !executing;
        _btnSaveIds.Enabled = !executing;
        _txtItemIds.ReadOnly = executing;
        _radScanSkillAndSeal.Enabled = !executing;
        _radScanEquipment.Enabled = !executing;
        _chkScanSubAccounts.Enabled = !executing;
        _gridResults.Columns["ColSelect"].ReadOnly = executing;
        bool hasSelectable = !executing && _buyableEntries.Count > 0;
        _btnSelectNotOwned.Enabled = hasSelectable;
        _btnSelectAllRows.Enabled = hasSelectable;
        _btnUnselectAllRows.Enabled = hasSelectable;
        _btnStopOrClose.Text = executing ? "Dừng" : "Đóng";
        _btnStopOrClose.ForeColor = executing ? ThemeColors.Danger : ThemeColors.TextPrimary;
    }

    private void SetLocalStatusThreadSafe(string text, Color color)
    {
        if (IsDisposed)
            return;

        if (InvokeRequired)
        {
            try { BeginInvoke(() => SetLocalStatus(text, color)); } catch { }
            return;
        }

        SetLocalStatus(text, color);
    }

    private void SetLocalStatus(string text, Color color)
    {
        _lblStatus.Text = text;
        _lblStatus.ForeColor = color;
    }
}
