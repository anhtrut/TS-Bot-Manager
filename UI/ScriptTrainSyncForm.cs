using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Cửa sổ giả lập điều khiển tổng khu vực "Script Train" (trong tab "Script Train và Quest").
/// Chỉ can thiệp đúng khu vực Script Train, sau khi đồng bộ xong tự động bấm F2 lưu cấu hình tất cả tiến trình.
/// </summary>
public sealed class ScriptTrainSyncForm : Form
{
    private sealed class SpotEditorControls
    {
        public required int SpotNumber { get; init; }
        public required CheckBox ChkApply { get; init; }
        public required TextBox TxtFilterLv { get; init; }
        public required Button BtnFetchByLv { get; init; }
        public required ComboBox CmbSpot { get; init; }
        public required TextBox TxtScriptName { get; init; }
        public required TextBox TxtMap { get; init; }
        public required TextBox TxtTrainPoint { get; init; }
        public required TextBox TxtSafeSpot { get; init; }
        public required TextBox TxtMonsterUid { get; init; }
        public CheckBox? ChkAutoSwitch { get; init; }
        public ComboBox? CmbSwitchSlot { get; init; }
        public TextBox? TxtSwitchLevel { get; init; }
        public required Panel FieldsHost { get; init; }

        public ScriptSpotSpec ToSpec() => new(
            SpotNumber,
            ChkApply.Checked,
            TxtFilterLv.Text.Trim(),
            CmbSpot.Text.Trim(),
            TxtScriptName.Text.Trim(),
            TxtMap.Text.Trim(),
            TxtTrainPoint.Text.Trim(),
            TxtSafeSpot.Text.Trim(),
            TxtMonsterUid.Text.Trim(),
            ChkAutoSwitch?.Checked ?? false,
            CmbSwitchSlot?.Text.Trim() ?? "Slot 1 (Chủ PT)",
            TxtSwitchLevel?.Text.Trim() ?? "30");
    }

    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private CancellationTokenSource? _syncCts;
    private bool _isSyncing;

    private SpotEditorControls _spot1 = null!;
    private SpotEditorControls _spot2 = null!;
    private SpotEditorControls _spot3 = null!;

    private RadioButton _radPartyLead = null!;
    private RadioButton _radSoloAll5 = null!;
    private RadioButton _radSoloSlot = null!;
    private ComboBox _cmbSingleSlot = null!;

    private CheckBox _chkWarpXa = null!;
    private CheckBox _chkWarpCong = null!;
    private CheckBox _chkDungIm = null!;
    private CheckBox _chkChongToCao = null!;
    private CheckBox _chkLapKenh = null!;

    private CheckBox _chkClickSaveScript = null!;
    private CheckBox _chkClickSaveConfig = null!;
    private CheckBox _chkClickRunTrain = null!;

    private Panel _scrollHost = null!;
    private TextBox _txtVerifyLog = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblProgressStatus = null!;
    private Button _btnReloadMaster = null!;
    private Button _btnSyncNow = null!;
    private Button _btnCancel = null!;

    public ScriptTrainSyncForm(
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus)
    {
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;

        InitializeForm();
        BuildLayout();

        Shown += async (_, _) => await LoadSnapshotFromMasterAsync(optionalFilterLv: null, targetSpotEditor: null);
        FormClosing += (_, _) => _syncCts?.Cancel();
    }

    private void InitializeForm()
    {
        Text = $"Script Train — Giả lập đồng bộ tổng ({_targets.Count} tiến trình)";
        Size = new Size(880, 720);
        MinimumSize = new Size(760, 580);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIconHelper.AppIcon;
    }

    private void BuildLayout()
    {
        // Header xanh dương gradient nhẹ
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 50,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 6, 14, 6)
        };

        header.Controls.Add(new Label
        {
            Text = $"📜 Script Train — Cấu hình chuỗi 3 bãi train ({_targets.Count} tiến trình)",
            Font = new Font("Segoe UI", 11.25f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 6)
        });

        header.Controls.Add(new Label
        {
            Text = "Chọn bãi train, chế độ chạy, tùy chọn di chuyển rồi bấm 'Đồng bộ hóa ngay' — xong tự bấm F2 lưu cấu hình.",
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = ThemeColors.AccentSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 28)
        });

        // Footer cố định
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 160,
            BackColor = Color.White,
            Padding = new Padding(12, 8, 12, 10)
        };

        var footerBorder = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _txtVerifyLog = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 72,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = ThemeColors.SecondaryBtnBg,
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Consolas", 8.5f),
            BorderStyle = BorderStyle.FixedSingle
        };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 8,
            Style = ProgressBarStyle.Continuous
        };

        _lblProgressStatus = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Text = "Đang đọc cấu hình Script Train từ tiến trình mẫu...",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var actionBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };

        var leftTools = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0)
        };

        _btnReloadMaster = ButtonStyler.CreateSecondary("🔄 Đọc lại tiến trình 1", 28);
        _btnReloadMaster.AutoSize = true;
        _btnReloadMaster.Padding = new Padding(8, 0, 8, 0);
        _btnReloadMaster.Margin = new Padding(0, 0, 10, 0);
        _btnReloadMaster.Click += async (_, _) => await LoadSnapshotFromMasterAsync(null, null);

        _chkClickSaveConfig = new SignalCheckBox
        {
            Text = "Bấm 'Lưu cấu hình'",
            Checked = true,
            AutoSize = true,
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 5, 10, 0)
        };

        _chkClickSaveScript = new SignalCheckBox
        {
            Text = "Bấm 'Lưu script'",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f),
            Margin = new Padding(0, 5, 10, 0)
        };

        _chkClickRunTrain = new SignalCheckBox
        {
            Text = "Bấm 'Chạy Train'",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 5, 0, 0)
        };

        leftTools.Controls.Add(_btnReloadMaster);
        leftTools.Controls.Add(_chkClickSaveConfig);
        leftTools.Controls.Add(_chkClickSaveScript);
        leftTools.Controls.Add(_chkClickRunTrain);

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
        footer.Controls.Add(_lblProgressStatus);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(_txtVerifyLog);
        footer.Controls.Add(footerBorder);

        // Vùng cuộn giữa chứa 3 Bãi Train + Chế độ chạy + Di chuyển Train
        _scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = ThemeColors.PageBackground
        };

        var mainStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = ThemeColors.PageBackground
        };
        mainStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // 1. Thẻ Bãi Train 1, 2, 3 (dùng TabControl nhỏ gọn hoặc 3 SectionCard xếp dọc)
        var spotsCard = new SectionCard("1. CHUỖI 3 BÃI TRAIN THEO CẤP", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };

        var spotTabs = new TabControl
        {
            Dock = DockStyle.Top,
            Height = 205,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold)
        };

        var tab1 = new TabPage("1. Bãi Train 1 (Khởi đầu)") { BackColor = Color.White, Padding = new Padding(8, 6, 8, 6) };
        var tab2 = new TabPage("2. Bãi Train 2 (Chuyển tiếp)") { BackColor = Color.White, Padding = new Padding(8, 6, 8, 6) };
        var tab3 = new TabPage("3. Bãi Train 3 (Bãi cuối cùng)") { BackColor = Color.White, Padding = new Padding(8, 6, 8, 6) };

        _spot1 = BuildSpotEditorInto(tab1, spotNumber: 1, defaultApply: true, nextSpotLabel: "Tự chuyển sang Bãi 2 khi:");
        _spot2 = BuildSpotEditorInto(tab2, spotNumber: 2, defaultApply: false, nextSpotLabel: "Tự chuyển sang Bãi 3 khi:");
        _spot3 = BuildSpotEditorInto(tab3, spotNumber: 3, defaultApply: false, nextSpotLabel: null);

        spotTabs.TabPages.Add(tab1);
        spotTabs.TabPages.Add(tab2);
        spotTabs.TabPages.Add(tab3);
        spotsCard.Body.Controls.Add(spotTabs);
        mainStack.Controls.Add(spotsCard, 0, 0);

        // 2. Thẻ Chế độ chạy
        var modeCard = new SectionCard("2. CHẾ ĐỘ CHẠY", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 10)
        };

        var modePanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.White
        };

        _radPartyLead = new RadioButton
        {
            Text = "Chạy chủ party (cả nhóm tạm dừng khi thiếu thành viên)",
            Checked = true,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(2, 2, 0, 4)
        };

        _radSoloAll5 = new RadioButton
        {
            Text = "Chạy đơn cả 5 thành viên",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(2, 2, 0, 4)
        };

        var singleSlotRow = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0)
        };

        _radSoloSlot = new RadioButton
        {
            Text = "Chạy đơn Slot",
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(2, 4, 8, 2)
        };

        _cmbSingleSlot = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 64,
            Enabled = false,
            Margin = new Padding(0, 2, 0, 0)
        };
        _cmbSingleSlot.Items.AddRange(["1", "2", "3", "4", "5"]);
        _cmbSingleSlot.SelectedIndex = 0;

        _radSoloSlot.CheckedChanged += (_, _) => _cmbSingleSlot.Enabled = _radSoloSlot.Checked;

        singleSlotRow.Controls.Add(_radSoloSlot);
        singleSlotRow.Controls.Add(_cmbSingleSlot);

        modePanel.Controls.Add(_radPartyLead);
        modePanel.Controls.Add(_radSoloAll5);
        modePanel.Controls.Add(singleSlotRow);
        modeCard.Body.Controls.Add(modePanel);
        mainStack.Controls.Add(modeCard, 0, 1);

        // 3. Thẻ Di chuyển Train
        var moveCard = new SectionCard("3. DI CHUYỂN TRAIN", ThemeColors.Primary)
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        var moveFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = Color.White
        };

        _chkWarpXa = MakeOptionCheck("Warp xa", false);
        _chkWarpCong = MakeOptionCheck("Warp cổng", false);
        _chkDungIm = MakeOptionCheck("Đứng im", true);
        _chkChongToCao = MakeOptionCheck("Chống tố cáo", false);
        _chkLapKenh = MakeOptionCheck("Chế độ lấp kênh", false);

        moveFlow.Controls.Add(_chkWarpXa);
        moveFlow.Controls.Add(_chkWarpCong);
        moveFlow.Controls.Add(_chkDungIm);
        moveFlow.Controls.Add(_chkChongToCao);
        moveFlow.Controls.Add(_chkLapKenh);
        moveCard.Body.Controls.Add(moveFlow);
        mainStack.Controls.Add(moveCard, 0, 2);

        _scrollHost.Controls.Add(mainStack);

        Controls.Add(_scrollHost);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private SpotEditorControls BuildSpotEditorInto(TabPage page, int spotNumber, bool defaultApply, string? nextSpotLabel)
    {
        var chkApply = new SignalCheckBox
        {
            Text = $"Áp dụng đồng bộ Bãi Train {spotNumber}",
            Checked = defaultApply,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Dock = DockStyle.Top,
            Margin = new Padding(0, 0, 0, 4)
        };

        var fieldsHost = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 5,
            Enabled = defaultApply,
            BackColor = Color.White
        };
        fieldsHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Hàng 1: Lọc Lv bãi quái (±5) + nút lấy danh sách bãi theo Lv
        var r1 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
        var txtFilterLv = new TextBox { Width = 64, Margin = new Padding(4, 2, 6, 0), Font = new Font("Segoe UI", 8.75f) };
        var btnFetchByLv = ButtonStyler.CreateSecondary("🔍 Lọc danh sách bãi từ tiến trình 1", 25);
        btnFetchByLv.AutoSize = true;
        btnFetchByLv.Padding = new Padding(8, 0, 8, 0);
        btnFetchByLv.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);

        r1.Controls.Add(MakeFieldLbl("Lọc Lv bãi quái (±5):"));
        r1.Controls.Add(txtFilterLv);
        r1.Controls.Add(btnFetchByLv);
        fieldsHost.Controls.Add(r1, 0, 0);

        // Hàng 2: ComboBox chọn bãi quái
        var cmbSpot = new ComboBox
        {
            Dock = DockStyle.Top,
            DropDownStyle = ComboBoxStyle.DropDown,
            Font = new Font("Segoe UI", 8.75f),
            Margin = new Padding(0, 0, 0, 5)
        };
        fieldsHost.Controls.Add(cmbSpot, 0, 1);

        // Hàng 3: Tên script
        var r3 = new TableLayoutPanel { Dock = DockStyle.Top, Height = 28, ColumnCount = 2, Margin = new Padding(0, 0, 0, 4) };
        r3.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        r3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var txtScriptName = new TextBox { Dock = DockStyle.Fill, Font = new Font("Segoe UI", 8.75f), Margin = new Padding(4, 2, 0, 0) };
        r3.Controls.Add(MakeFieldLbl("Tên script:"), 0, 0);
        r3.Controls.Add(txtScriptName, 1, 0);
        fieldsHost.Controls.Add(r3, 0, 2);

        // Hàng 4: Map | Điểm train | SafeSpot | UID quái
        var r4 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        var txtMap = new TextBox { Width = 68, Margin = new Padding(2, 2, 10, 0), Font = new Font("Segoe UI", 8.75f) };
        var txtTrainPt = new TextBox { Width = 92, Margin = new Padding(2, 2, 10, 0), Font = new Font("Segoe UI", 8.75f) };
        var txtSafeSpot = new TextBox { Width = 92, Margin = new Padding(2, 2, 10, 0), Font = new Font("Segoe UI", 8.75f) };
        var txtUid = new TextBox { Width = 54, Margin = new Padding(2, 2, 0, 0), Font = new Font("Segoe UI", 8.75f) };

        r4.Controls.Add(MakeFieldLbl("Map:"));
        r4.Controls.Add(txtMap);
        r4.Controls.Add(MakeFieldLbl("Điểm train:"));
        r4.Controls.Add(txtTrainPt);
        r4.Controls.Add(MakeFieldLbl("SafeSpot:"));
        r4.Controls.Add(txtSafeSpot);
        r4.Controls.Add(MakeFieldLbl("UID quái:"));
        r4.Controls.Add(txtUid);
        fieldsHost.Controls.Add(r4, 0, 3);

        // Hàng 5 (Bãi 1 & Bãi 2): Tự chuyển sang Bãi tiếp theo
        CheckBox? chkSwitch = null;
        ComboBox? cmbSwitchSlot = null;
        TextBox? txtSwitchLv = null;

        if (!string.IsNullOrEmpty(nextSpotLabel))
        {
            var r5 = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            chkSwitch = new SignalCheckBox
            {
                Text = nextSpotLabel,
                AutoSize = true,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Regular),
                Margin = new Padding(0, 4, 6, 0)
            };
            cmbSwitchSlot = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 136,
                Enabled = false,
                Margin = new Padding(0, 2, 8, 0),
                Font = new Font("Segoe UI", 8.5f)
            };
            cmbSwitchSlot.Items.AddRange(["Slot 1 (Chủ PT)", "Slot 2", "Slot 3", "Slot 4", "Slot 5", "Tất cả 5 acc"]);
            cmbSwitchSlot.SelectedIndex = 0;

            txtSwitchLv = new TextBox
            {
                Text = "30",
                Width = 54,
                Enabled = false,
                Margin = new Padding(4, 2, 0, 0),
                Font = new Font("Segoe UI", 8.5f)
            };

            chkSwitch.CheckedChanged += (_, _) =>
            {
                cmbSwitchSlot.Enabled = chkSwitch.Checked;
                txtSwitchLv.Enabled = chkSwitch.Checked;
            };

            r5.Controls.Add(chkSwitch);
            r5.Controls.Add(cmbSwitchSlot);
            r5.Controls.Add(MakeFieldLbl("đạt cấp >="));
            r5.Controls.Add(txtSwitchLv);
            fieldsHost.Controls.Add(r5, 0, 4);
        }

        chkApply.CheckedChanged += (_, _) => fieldsHost.Enabled = chkApply.Checked;

        page.Controls.Add(fieldsHost);
        page.Controls.Add(chkApply);

        var editor = new SpotEditorControls
        {
            SpotNumber = spotNumber,
            ChkApply = chkApply,
            TxtFilterLv = txtFilterLv,
            BtnFetchByLv = btnFetchByLv,
            CmbSpot = cmbSpot,
            TxtScriptName = txtScriptName,
            TxtMap = txtMap,
            TxtTrainPoint = txtTrainPt,
            TxtSafeSpot = txtSafeSpot,
            TxtMonsterUid = txtUid,
            ChkAutoSwitch = chkSwitch,
            CmbSwitchSlot = cmbSwitchSlot,
            TxtSwitchLevel = txtSwitchLv,
            FieldsHost = fieldsHost
        };

        btnFetchByLv.Click += async (_, _) => await LoadSnapshotFromMasterAsync(txtFilterLv.Text.Trim(), editor);
        return editor;
    }

    private static Label MakeFieldLbl(string text)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 5, 2, 0)
        };
    }

    private static CheckBox MakeOptionCheck(string text, bool isChecked)
    {
        return new SignalCheckBox
        {
            Text = text,
            Checked = isChecked,
            AutoSize = true,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            ForeColor = ThemeColors.TextPrimary,
            Margin = new Padding(2, 2, 16, 2)
        };
    }

    private async Task LoadSnapshotFromMasterAsync(string? optionalFilterLv, SpotEditorControls? targetSpotEditor)
    {
        if (_isSyncing)
            return;

        var master = _targets.FirstOrDefault();
        if (master is null)
            return;

        SetUiBusy(true);
        _lblProgressStatus.Text = string.IsNullOrWhiteSpace(optionalFilterLv)
            ? $"Đang đọc cấu hình Script Train từ tiến trình mẫu PID {master.ProcessId}..."
            : $"Đang lọc danh sách bãi quái theo Lv {optionalFilterLv} từ PID {master.ProcessId}...";
        _lblProgressStatus.ForeColor = ThemeColors.Primary;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var snap = await UiAutomationHelper.ReadScriptTrainSnapshotAsync(master.Hwnd, optionalFilterLv, cts.Token);

            if (!snap.LoadedOk)
            {
                AppendLog($"⚠ Không đọc được Script Train từ PID={master.ProcessId}: {snap.Error}");
                _lblProgressStatus.Text = "Chưa đọc được dữ liệu mẫu — bạn vẫn có thể tự điền thông tin rồi bấm 'Đồng bộ hóa ngay'.";
                return;
            }

            if (targetSpotEditor is not null)
            {
                // Chỉ cập nhật danh sách bãi cho đúng tab Bãi đang bấm nút Lọc
                PopulateSpotCombo(targetSpotEditor.CmbSpot, snap.AvailableSpotItems, snap.Spot1.SelectedSpotText);
                AppendLog($"✓ Đã nạp {snap.AvailableSpotItems.Count} bãi quái (Lv={optionalFilterLv}) cho Bãi {targetSpotEditor.SpotNumber}.");
                _lblProgressStatus.Text = $"Đã lọc được {snap.AvailableSpotItems.Count} bãi quái cho Bãi {targetSpotEditor.SpotNumber}.";
            }
            else
            {
                // Nạp toàn bộ trạng thái mẫu ban đầu
                PopulateSpotCombo(_spot1.CmbSpot, snap.AvailableSpotItems, snap.Spot1.SelectedSpotText);
                PopulateSpotCombo(_spot2.CmbSpot, snap.AvailableSpotItems, string.Empty);
                PopulateSpotCombo(_spot3.CmbSpot, snap.AvailableSpotItems, string.Empty);

                if (snap.AvailableSwitchSlotItems.Count > 0)
                {
                    PopulateSlotCombo(_spot1.CmbSwitchSlot, snap.AvailableSwitchSlotItems, snap.Spot1.AutoSwitchSlotText);
                    PopulateSlotCombo(_spot2.CmbSwitchSlot, snap.AvailableSwitchSlotItems, snap.Spot1.AutoSwitchSlotText);
                }

                _spot1.TxtFilterLv.Text = snap.Spot1.FilterLv;
                _spot1.TxtScriptName.Text = snap.Spot1.ScriptName;
                _spot1.TxtMap.Text = snap.Spot1.MapId;
                _spot1.TxtTrainPoint.Text = snap.Spot1.TrainPoint;
                _spot1.TxtSafeSpot.Text = snap.Spot1.SafeSpot;
                _spot1.TxtMonsterUid.Text = snap.Spot1.MonsterUid;
                if (_spot1.ChkAutoSwitch is not null)
                    _spot1.ChkAutoSwitch.Checked = snap.Spot1.AutoSwitchEnabled;
                if (_spot1.TxtSwitchLevel is not null)
                    _spot1.TxtSwitchLevel.Text = snap.Spot1.AutoSwitchLevel;

                _radPartyLead.Checked = snap.RunModeIndex == 0;
                _radSoloAll5.Checked = snap.RunModeIndex == 1;
                _radSoloSlot.Checked = snap.RunModeIndex == 2;
                int slotIdx = _cmbSingleSlot.Items.IndexOf(snap.SingleSlotNumber);
                if (slotIdx >= 0) _cmbSingleSlot.SelectedIndex = slotIdx;

                _chkWarpXa.Checked = snap.WarpXa;
                _chkWarpCong.Checked = snap.WarpCong;
                _chkDungIm.Checked = snap.DungIm;
                _chkChongToCao.Checked = snap.ChongToCao;
                _chkLapKenh.Checked = snap.LapKenh;

                AppendLog($"✓ Đã đọc Script Train từ PID={master.ProcessId} ({snap.AvailableSpotItems.Count} bãi quái, Map={snap.Spot1.MapId}).");
                _lblProgressStatus.Text = "Đã nạp cấu hình Script Train mẫu. Chỉnh xong bấm 'Đồng bộ hóa ngay'.";
            }
        }
        catch (Exception ex)
        {
            AppendLog($"⚠ Lỗi đọc mẫu Script Train: {ex.Message}");
            _lblProgressStatus.Text = $"Lỗi đọc mẫu: {ex.Message}";
        }
        finally
        {
            SetUiBusy(false);
        }
    }

    private static void PopulateSpotCombo(ComboBox cmb, List<string> items, string selectedText)
    {
        cmb.BeginUpdate();
        try
        {
            cmb.Items.Clear();
            foreach (string it in items)
                cmb.Items.Add(it);

            if (!string.IsNullOrWhiteSpace(selectedText))
            {
                int idx = cmb.FindStringExact(selectedText);
                if (idx >= 0)
                    cmb.SelectedIndex = idx;
                else
                    cmb.Text = selectedText;
            }
        }
        finally
        {
            cmb.EndUpdate();
        }
    }

    private static void PopulateSlotCombo(ComboBox? cmb, List<string> items, string selectedText)
    {
        if (cmb is null) return;
        cmb.BeginUpdate();
        try
        {
            cmb.Items.Clear();
            foreach (string it in items)
                cmb.Items.Add(it);

            int idx = cmb.FindStringExact(selectedText);
            cmb.SelectedIndex = idx >= 0 ? idx : (cmb.Items.Count > 0 ? 0 : -1);
        }
        finally
        {
            cmb.EndUpdate();
        }
    }

    private void OnCancelOrStopClicked()
    {
        if (_isSyncing)
        {
            _syncCts?.Cancel();
            _lblProgressStatus.Text = "Đang dừng quá trình đồng bộ Script Train...";
            _lblProgressStatus.ForeColor = ThemeColors.Danger;
            return;
        }

        DialogResult = DialogResult.Cancel;
        Close();
    }

    private async Task ExecuteSyncAllAsync()
    {
        if (_isSyncing)
            return;

        int runMode = _radSoloAll5.Checked ? 1 : (_radSoloSlot.Checked ? 2 : 0);
        var spec = new ScriptTrainSyncSpec(
            _spot1.ToSpec(),
            _spot2.ToSpec(),
            _spot3.ToSpec(),
            runMode,
            _cmbSingleSlot.Text,
            _chkWarpXa.Checked,
            _chkWarpCong.Checked,
            _chkDungIm.Checked,
            _chkChongToCao.Checked,
            _chkLapKenh.Checked,
            _chkClickSaveScript.Checked,
            _chkClickSaveConfig.Checked,
            _chkClickRunTrain.Checked);

        _isSyncing = true;
        _syncCts?.Cancel();
        _syncCts = new CancellationTokenSource();
        CancellationToken ct = _syncCts.Token;

        SetUiBusy(true);
        _progressBar.Maximum = _targets.Count * 2;
        _progressBar.Value = 0;
        _txtVerifyLog.Clear();

        AppendLog($"=== Bắt đầu đồng bộ Script Train tới {_targets.Count} tiến trình ===");
        DebugLogger.Info($"[Script Train] Bắt đầu đồng bộ tới {_targets.Count} tiến trình (Bãi1={spec.Spot1.ApplyThisSpot}, Bãi2={spec.Spot2.ApplyThisSpot}, Bãi3={spec.Spot3.ApplyThisSpot}, Mode={runMode}).");

        int okProcesses = 0;
        int errProcesses = 0;
        int completed = 0;

        try
        {
            // Mỗi tiến trình có cửa sổ UIA riêng: chạy song song tối đa 4 tiến trình (không chiếm chuột, không giãn cách giữa các tiến trình độc lập).
            using var slots = new SemaphoreSlim(Math.Min(4, Math.Max(1, _targets.Count)));
            var workers = _targets.Select(async target =>
            {
                await slots.WaitAsync(ct);
                try
                {
                    ct.ThrowIfCancellationRequested();

                    string stepMsg = $"Đang đồng bộ Script Train → PID {target.ProcessId} ({target.Title})...";
                    _lblProgressStatus.Text = stepMsg;
                    _lblProgressStatus.ForeColor = ThemeColors.Primary;
                    _onMainStatus(stepMsg, ThemeColors.Primary);

                    var res = await Task.Run(() => UiAutomationHelper.SyncAndVerifyScriptTrainOnWindowAsync(
                        target.Hwnd,
                        target.ProcessId,
                        spec,
                        ct));

                    completed++;
                    _progressBar.Value = Math.Min(completed, _progressBar.Maximum);

                    if (!res.Ok || !string.IsNullOrEmpty(res.Error))
                    {
                        errProcesses++;
                        string line = $"✗ [{completed}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): LỖI — {res.Error}";
                        AppendLog(line);
                        DebugLogger.Error($"[Script Train] {line}");
                    }
                    else if (res.Mismatches.Count == 0)
                    {
                        okProcesses++;
                        string line = $"✓ [{completed}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): KHỚP 100% ({res.MatchedChecks}/{res.TotalChecks} mục kiểm tra).";
                        AppendLog(line);
                        DebugLogger.Info($"[Script Train] {line}");
                    }
                    else
                    {
                        errProcesses++;
                        string line = $"⚠ [{completed}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): Khớp {res.MatchedChecks}/{res.TotalChecks} — Lệch: {string.Join("; ", res.Mismatches.Take(4))}";
                        AppendLog(line);
                        DebugLogger.Warn($"[Script Train] {line}");
                    }
                }
                finally
                {
                    slots.Release();
                }
            }).ToArray();

            await Task.WhenAll(workers);

            // BƯỚC CUỐI: Bấm F2 (Lưu Nhanh) cho tất cả các tiến trình giống Setting Tự Động
            AppendLog($"--- Đang tự động Lưu Nhanh (F2) cho {_targets.Count} tiến trình... ---");
            int savedOk = 0;
            int f2Completed = 0;

            using var f2Slots = new SemaphoreSlim(Math.Min(4, Math.Max(1, _targets.Count)));
            var f2Workers = _targets.Select(async target =>
            {
                await f2Slots.WaitAsync(ct);
                try
                {
                    ct.ThrowIfCancellationRequested();
                    string f2Msg = $"Đang Lưu Nhanh (F2) → PID {target.ProcessId} ({target.Title})...";
                    _lblProgressStatus.Text = f2Msg;
                    _onMainStatus(f2Msg, ThemeColors.Primary);

                    var (f2Ok, f2Method, f2Err) = await Task.Run(() => UiAutomationHelper.QuickSaveF2WindowAsync(target.Hwnd, target.ProcessId, ct));
                    f2Completed++;
                    _progressBar.Value = Math.Min(_targets.Count + f2Completed, _progressBar.Maximum);

                    if (f2Ok)
                    {
                        savedOk++;
                        DebugLogger.Info($"[Script Train - F2] PID={target.ProcessId}: Đã lưu ({f2Method}).");
                    }
                    else
                    {
                        AppendLog($"⚠ Lưu F2 PID={target.ProcessId} lỗi: {f2Err}");
                        DebugLogger.Warn($"[Script Train - F2] PID={target.ProcessId}: Lỗi ({f2Err}).");
                    }
                }
                finally
                {
                    f2Slots.Release();
                }
            }).ToArray();

            await Task.WhenAll(f2Workers);

            AppendLog($"✓ Đã bấm Lưu Nhanh (F2) xong cho {savedOk}/{_targets.Count} tiến trình.");

            string finalMsg = errProcesses == 0
                ? $"Hoàn tất Script Train & Lưu F2: {okProcesses}/{_targets.Count} tiến trình KHỚP 100% (F2: {savedOk}/{_targets.Count})!"
                : $"Hoàn tất Script Train: {okProcesses}/{_targets.Count} khớp 100%, {errProcesses} lệch/lỗi (F2: {savedOk}/{_targets.Count}).";

            _lblProgressStatus.Text = finalMsg;
            _lblProgressStatus.ForeColor = errProcesses == 0 ? ThemeColors.Primary : ThemeColors.Danger;
            _onMainStatus(finalMsg, errProcesses == 0 ? ThemeColors.Primary : ThemeColors.Warning);
            AppendLog("=== " + finalMsg + " ===");
        }
        catch (OperationCanceledException)
        {
            string cancelMsg = "Đã dừng đồng bộ Script Train giữa chừng.";
            _lblProgressStatus.Text = cancelMsg;
            _lblProgressStatus.ForeColor = ThemeColors.Warning;
            _onMainStatus(cancelMsg, ThemeColors.Warning);
            AppendLog("⚠ " + cancelMsg);
        }
        catch (Exception ex)
        {
            string errMsg = $"Lỗi đồng bộ Script Train: {ex.Message}";
            _lblProgressStatus.Text = errMsg;
            _lblProgressStatus.ForeColor = ThemeColors.Danger;
            _onMainStatus(errMsg, ThemeColors.Danger);
            AppendLog("✗ " + errMsg);
        }
        finally
        {
            _isSyncing = false;
            SetUiBusy(false);
        }
    }

    private void SetUiBusy(bool busy)
    {
        _scrollHost.Enabled = !busy;
        _btnReloadMaster.Enabled = !busy;
        _chkClickSaveConfig.Enabled = !busy;
        _chkClickSaveScript.Enabled = !busy;
        _chkClickRunTrain.Enabled = !busy;
        _btnSyncNow.Enabled = !busy;

        if (busy && _isSyncing)
        {
            _btnCancel.Text = "⏹ Dừng";
            _btnCancel.BackColor = ThemeColors.Danger;
            _btnCancel.ForeColor = Color.White;
            _btnCancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
        }
        else
        {
            _btnCancel.Text = "✕ Hủy";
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
