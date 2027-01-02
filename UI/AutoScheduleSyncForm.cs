using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Cửa sổ giả lập tương tác cho khu vực "Lịch tự động"
/// (Hẹn riêng từng Acc, Hẹn giờ dị giới tổ đội, Hẹn giờ PB đội 20 50 80, 40NPC, Tự Động Toàn Team).
/// Lựa chọn áp dụng cho các tài khoản phụ mặc định luôn TẮT.
/// </summary>
public sealed class AutoScheduleSyncForm : Form
{
    private sealed class TabBindingState
    {
        public required AutoScheduleSubTabSnapshot Snapshot { get; init; }
        public required CheckBox ChkIncludeTab { get; init; }
        public required Dictionary<string, Control> ControlMap { get; init; }
        public required HashSet<string> DirtyControlIds { get; init; }
    }

    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private readonly List<TabBindingState> _tabStates = [];
    private CancellationTokenSource? _execCts;
    private bool _isExecuting;

    private TabControl _tabControl = null!;
    private CheckBox _chkApplySubAccounts = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblStatus = null!;
    private Button _btnReload = null!;
    private Button _btnSyncNow = null!;
    private Button _btnClose = null!;

    public AutoScheduleSyncForm(
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus)
    {
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;

        InitializeForm();
        BuildLayout();

        Shown += async (_, _) => await LoadTabsFromMasterAsync();
        FormClosing += (_, _) => _execCts?.Cancel();
    }

    private void InitializeForm()
    {
        Text = "Lịch tự động";
        Size = new Size(700, 520);
        MinimumSize = new Size(540, 420);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIconHelper.AppIcon;
    }

    private void BuildLayout()
    {
        // Header tối giản: chỉ ghi "Lịch tự động", không mô tả rườm rà
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 0, 14, 0)
        };

        var lblHeader = new Label
        {
            Text = "Lịch tự động",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 12f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft
        };
        header.Controls.Add(lblHeader);

        // Footer
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            BackColor = Color.White,
            Padding = new Padding(12, 6, 12, 8)
        };

        var footerBorder = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _progressBar = new ProgressBar
        {
            Dock = DockStyle.Top,
            Height = 6,
            Style = ProgressBarStyle.Continuous
        };

        _lblStatus = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = "Đang đọc các tab Lịch tự động...",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var actionBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 36
        };

        // Lựa chọn phụ: luôn TẮT theo mặc định
        _chkApplySubAccounts = new SignalCheckBox
        {
            Text = "Áp dụng cho các tài khoản phụ trong team",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Location = new Point(0, 8)
        };

        var rightFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };

        _btnClose = ButtonStyler.CreateSecondary("Đóng", 29);
        _btnClose.Width = 72;
        _btnClose.Margin = new Padding(6, 0, 0, 0);
        _btnClose.Click += (_, _) => OnCancelOrClose();

        _btnSyncNow = ButtonStyler.CreatePrimary("Đồng bộ", 29);
        _btnSyncNow.Width = 104;
        _btnSyncNow.Margin = new Padding(6, 0, 0, 0);
        _btnSyncNow.Enabled = false;
        _btnSyncNow.Click += async (_, _) => await ExecuteSyncTouchedTabsAsync();

        _btnReload = ButtonStyler.CreateSecondary("Đọc lại", 29);
        _btnReload.Width = 76;
        _btnReload.Margin = new Padding(0);
        _btnReload.Click += async (_, _) => await LoadTabsFromMasterAsync();

        rightFlow.Controls.Add(_btnClose);
        rightFlow.Controls.Add(_btnSyncNow);
        rightFlow.Controls.Add(_btnReload);

        actionBar.Controls.Add(_chkApplySubAccounts);
        actionBar.Controls.Add(rightFlow);

        footer.Controls.Add(actionBar);
        footer.Controls.Add(_lblStatus);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(footerBorder);

        // Vùng giữa chứa TabControl các sub-tab của Lịch tự động
        var bodyHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = ThemeColors.PageBackground
        };

        _tabControl = new TabControl
        {
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Regular)
        };

        bodyHost.Controls.Add(_tabControl);

        Controls.Add(bodyHost);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private async Task LoadTabsFromMasterAsync()
    {
        if (_isExecuting)
            return;

        SetUiBusy(true);
        _btnSyncNow.Enabled = false;
        _tabStates.Clear();
        _tabControl.TabPages.Clear();

        var master = _targets.FirstOrDefault();
        if (master is null)
        {
            _lblStatus.Text = "Không có tiến trình mẫu để đọc.";
            _lblStatus.ForeColor = ThemeColors.Danger;
            SetUiBusy(false);
            return;
        }

        _lblStatus.Text = $"Đang kiểm tra các tab Lịch tự động từ PID {master.ProcessId}...";
        _lblStatus.ForeColor = ThemeColors.Primary;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var snapshot = await UiAutomationHelper.ScanAutoScheduleSnapshotAsync(master.Hwnd, cts.Token);

            if (!snapshot.Success || snapshot.Tabs.Count == 0)
            {
                _lblStatus.Text = snapshot.Error ?? "Không đọc được tab Lịch tự động.";
                _lblStatus.ForeColor = ThemeColors.Danger;
                return;
            }

            foreach (var tabSnap in snapshot.Tabs)
            {
                BuildSimulatedTabPage(tabSnap);
            }

            _btnSyncNow.Enabled = _tabStates.Count > 0;
            _lblStatus.Text = $"Đã tải {snapshot.Tabs.Count} tab ({_targets.Count} tiến trình).";
            _lblStatus.ForeColor = ThemeColors.Success;
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi đọc Lịch tự động: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
        }
        finally
        {
            SetUiBusy(false);
        }
    }

    private void BuildSimulatedTabPage(AutoScheduleSubTabSnapshot tabSnap)
    {
        var page = new TabPage(tabSnap.TabTitle)
        {
            BackColor = Color.White,
            Padding = new Padding(6)
        };

        var topIncludeStrip = new Panel
        {
            Dock = DockStyle.Top,
            Height = 28,
            BackColor = ThemeColors.SecondaryBtnBg,
            Padding = new Padding(8, 3, 8, 3)
        };
        topIncludeStrip.Paint += (_, e) =>
        {
            using var pen = new Pen(ThemeColors.Border, 1);
            e.Graphics.DrawLine(pen, 0, topIncludeStrip.Height - 1, topIncludeStrip.Width, topIncludeStrip.Height - 1);
        };

        var chkInclude = new SignalCheckBox
        {
            Text = $"Đồng bộ tab '{tabSnap.TabTitle}'",
            Checked = false,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            Location = new Point(8, 5)
        };
        topIncludeStrip.Controls.Add(chkInclude);

        var canvas = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(10)
        };

        var state = new TabBindingState
        {
            Snapshot = tabSnap,
            ChkIncludeTab = chkInclude,
            ControlMap = [],
            DirtyControlIds = []
        };
        _tabStates.Add(state);

        if (!string.IsNullOrWhiteSpace(tabSnap.Error))
        {
            canvas.Controls.Add(new Label
            {
                Text = $"Không đọc được nội dung tab: {tabSnap.Error}",
                ForeColor = ThemeColors.Danger,
                AutoSize = true,
                Location = new Point(12, 12)
            });
        }
        else
        {
            const int padX = 12;
            const int padY = 10;

            // 1. Dựng các nhãn mô tả/ghi chú đúng vị trí tương đối từ UI gốc
            foreach (var note in tabSnap.Notes)
            {
                var lbl = new Label
                {
                    Text = note.Text,
                    AutoSize = true,
                    ForeColor = note.IsBlue ? ThemeColors.PrimaryDark : ThemeColors.TextPrimary,
                    Font = new Font("Segoe UI", 8.75f, note.IsBlue ? FontStyle.Bold : FontStyle.Regular),
                    Location = new Point(padX + (int)Math.Round(note.RelX), padY + (int)Math.Round(note.RelY) + 2)
                };
                canvas.Controls.Add(lbl);
            }

            // 2. Dựng các control tương tác (CheckBox, RadioButton, ComboBox, Edit, Button)
            foreach (var ctrlSnap in tabSnap.Controls)
            {
                int x = padX + (int)Math.Round(ctrlSnap.RelX);
                int y = padY + (int)Math.Round(ctrlSnap.RelY);

                void MarkDirty()
                {
                    state.DirtyControlIds.Add(ctrlSnap.Id);
                    if (!chkInclude.Checked)
                        chkInclude.Checked = true;
                }

                switch (ctrlSnap.Kind)
                {
                    case AutoScheduleControlKind.CheckBox:
                    {
                        var cb = new SignalCheckBox
                        {
                            Text = string.IsNullOrWhiteSpace(ctrlSnap.DisplayText)
                                ? ctrlSnap.PrefixLabel
                                : ctrlSnap.DisplayText,
                            Checked = ctrlSnap.IsChecked,
                            AutoSize = true,
                            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                            ForeColor = ThemeColors.TextPrimary,
                            Location = new Point(x, y)
                        };
                        cb.CheckedChanged += (_, _) => MarkDirty();
                        state.ControlMap[ctrlSnap.Id] = cb;
                        canvas.Controls.Add(cb);
                        cb.BringToFront();
                        break;
                    }

                    case AutoScheduleControlKind.RadioButton:
                    {
                        var rb = new RadioButton
                        {
                            Text = string.IsNullOrWhiteSpace(ctrlSnap.DisplayText)
                                ? ctrlSnap.PrefixLabel
                                : ctrlSnap.DisplayText,
                            Checked = ctrlSnap.IsChecked,
                            AutoSize = true,
                            Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                            ForeColor = ThemeColors.TextPrimary,
                            Location = new Point(x, y)
                        };
                        rb.CheckedChanged += (_, _) =>
                        {
                            if (rb.Checked)
                                MarkDirty();
                        };
                        state.ControlMap[ctrlSnap.Id] = rb;
                        canvas.Controls.Add(rb);
                        rb.BringToFront();
                        break;
                    }

                    case AutoScheduleControlKind.ComboBox:
                    {
                        int w = Math.Max(56, (int)Math.Round(ctrlSnap.Width) + 8);
                        var cmb = new ComboBox
                        {
                            DropDownStyle = ctrlSnap.ComboItems.Count > 0 ? ComboBoxStyle.DropDownList : ComboBoxStyle.DropDown,
                            Font = new Font("Segoe UI", 9f),
                            Width = w,
                            Location = new Point(x, Math.Max(0, y - 2))
                        };
                        if (ctrlSnap.ComboItems.Count > 0)
                        {
                            cmb.Items.AddRange([.. ctrlSnap.ComboItems]);
                            int idx = ctrlSnap.ComboItems.FindIndex(item =>
                                string.Equals(item, ctrlSnap.TextValue, StringComparison.OrdinalIgnoreCase));
                            if (idx >= 0)
                                cmb.SelectedIndex = idx;
                            else if (cmb.Items.Count > 0)
                                cmb.SelectedIndex = 0;
                        }
                        else
                        {
                            cmb.Text = ctrlSnap.TextValue;
                        }

                        cmb.SelectedIndexChanged += (_, _) => MarkDirty();
                        cmb.TextChanged += (_, _) => MarkDirty();
                        state.ControlMap[ctrlSnap.Id] = cmb;
                        canvas.Controls.Add(cmb);
                        cmb.BringToFront();
                        break;
                    }

                    case AutoScheduleControlKind.Edit:
                    {
                        int w = Math.Max(54, (int)Math.Round(ctrlSnap.Width));
                        int h = Math.Max(22, (int)Math.Round(ctrlSnap.Height));
                        var txt = new TextBox
                        {
                            Text = ctrlSnap.TextValue,
                            Font = new Font("Segoe UI", 9f),
                            Size = new Size(w, h),
                            Location = new Point(x, Math.Max(0, y - 1))
                        };
                        txt.TextChanged += (_, _) => MarkDirty();
                        state.ControlMap[ctrlSnap.Id] = txt;
                        canvas.Controls.Add(txt);
                        txt.BringToFront();
                        break;
                    }

                    case AutoScheduleControlKind.Button:
                    {
                        string btnText = string.IsNullOrWhiteSpace(ctrlSnap.DisplayText) ? "Thực hiện" : ctrlSnap.DisplayText;
                        int w = Math.Max(82, (int)Math.Round(ctrlSnap.Width) + 8);
                        int h = Math.Max(26, (int)Math.Round(ctrlSnap.Height) + 2);
                        var btn = ButtonStyler.CreateSecondary(btnText, h);
                        btn.Width = w;
                        btn.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                        btn.Location = new Point(x, Math.Max(0, y - 2));
                        var capturedSnap = ctrlSnap;
                        var capturedState = state;
                        btn.Click += async (_, _) => await ExecuteSingleButtonClickAcrossTargetsAsync(capturedState, capturedSnap);
                        state.ControlMap[ctrlSnap.Id] = btn;
                        canvas.Controls.Add(btn);
                        btn.BringToFront();
                        break;
                    }
                }
            }

            if (tabSnap.Controls.Count == 0 && tabSnap.Notes.Count == 0)
            {
                canvas.Controls.Add(new Label
                {
                    Text = "(Tab này không có mục điều khiển nào đang hiển thị)",
                    ForeColor = ThemeColors.TextSecondary,
                    AutoSize = true,
                    Location = new Point(12, 12)
                });
            }
        }

        page.Controls.Add(canvas);
        page.Controls.Add(topIncludeStrip);
        _tabControl.TabPages.Add(page);
    }

    private AutoScheduleTabSyncSpec BuildTabSyncSpec(
        TabBindingState state,
        AutoScheduleControlSnapshot? triggerButtonSnap = null)
    {
        var actions = new List<AutoScheduleActionSpec>();

        foreach (var ctrlSnap in state.Snapshot.Controls)
        {
            if (ctrlSnap.Kind == AutoScheduleControlKind.Button)
            {
                if (triggerButtonSnap is not null && ctrlSnap.Id == triggerButtonSnap.Id)
                {
                    actions.Add(new AutoScheduleActionSpec(
                        ctrlSnap.Kind,
                        ctrlSnap.DisplayText,
                        ctrlSnap.NormalizedText,
                        ctrlSnap.AutomationId,
                        ctrlSnap.OrdinalWithinKind,
                        TargetChecked: null,
                        TargetText: null,
                        TriggerButton: true));
                }
                continue;
            }

            if (!state.ControlMap.TryGetValue(ctrlSnap.Id, out Control? winCtrl))
                continue;

            switch (ctrlSnap.Kind)
            {
                case AutoScheduleControlKind.CheckBox when winCtrl is CheckBox cb:
                    actions.Add(new AutoScheduleActionSpec(
                        ctrlSnap.Kind,
                        ctrlSnap.DisplayText,
                        ctrlSnap.NormalizedText,
                        ctrlSnap.AutomationId,
                        ctrlSnap.OrdinalWithinKind,
                        TargetChecked: cb.Checked,
                        TargetText: null,
                        TriggerButton: false));
                    break;

                case AutoScheduleControlKind.RadioButton when winCtrl is RadioButton rb:
                    actions.Add(new AutoScheduleActionSpec(
                        ctrlSnap.Kind,
                        ctrlSnap.DisplayText,
                        ctrlSnap.NormalizedText,
                        ctrlSnap.AutomationId,
                        ctrlSnap.OrdinalWithinKind,
                        TargetChecked: rb.Checked,
                        TargetText: null,
                        TriggerButton: false));
                    break;

                case AutoScheduleControlKind.ComboBox when winCtrl is ComboBox cmb:
                    actions.Add(new AutoScheduleActionSpec(
                        ctrlSnap.Kind,
                        ctrlSnap.DisplayText,
                        ctrlSnap.NormalizedText,
                        ctrlSnap.AutomationId,
                        ctrlSnap.OrdinalWithinKind,
                        TargetChecked: null,
                        TargetText: cmb.Text.Trim(),
                        TriggerButton: false));
                    break;

                case AutoScheduleControlKind.Edit when winCtrl is TextBox txt:
                    actions.Add(new AutoScheduleActionSpec(
                        ctrlSnap.Kind,
                        ctrlSnap.DisplayText,
                        ctrlSnap.NormalizedText,
                        ctrlSnap.AutomationId,
                        ctrlSnap.OrdinalWithinKind,
                        TargetChecked: null,
                        TargetText: txt.Text,
                        TriggerButton: false));
                    break;
            }
        }

        return new AutoScheduleTabSyncSpec(state.Snapshot.TabTitle, actions);
    }

    private async Task ExecuteSingleButtonClickAcrossTargetsAsync(
        TabBindingState tabState,
        AutoScheduleControlSnapshot buttonSnap)
    {
        if (_isExecuting)
            return;

        string btnLabel = string.IsNullOrWhiteSpace(buttonSnap.DisplayText) ? "nút thao tác" : buttonSnap.DisplayText;
        var spec = BuildTabSyncSpec(tabState, triggerButtonSnap: buttonSnap);
        await RunSyncSpecsAcrossTargetsAsync([spec], $"Đang thực hiện '{btnLabel}' ({tabState.Snapshot.TabTitle})");
    }

    private async Task ExecuteSyncTouchedTabsAsync()
    {
        if (_isExecuting)
            return;

        var selectedTabs = _tabStates.Where(t => t.ChkIncludeTab.Checked).ToList();
        if (selectedTabs.Count == 0 && _tabControl.SelectedIndex >= 0 && _tabControl.SelectedIndex < _tabStates.Count)
        {
            // Nếu người dùng chưa sửa ô nào nhưng bấm Đồng bộ -> áp dụng tab đang mở hiện tại
            selectedTabs.Add(_tabStates[_tabControl.SelectedIndex]);
        }

        var specs = selectedTabs
            .Select(t => BuildTabSyncSpec(t))
            .Where(s => s.Actions.Count > 0)
            .ToList();

        if (specs.Count == 0)
        {
            MessageBox.Show(this, "Tab đang chọn không có mục nào để đồng bộ.", "Lịch tự động", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await RunSyncSpecsAcrossTargetsAsync(specs, $"Đang đồng bộ {specs.Count} tab Lịch tự động");
    }

    private async Task RunSyncSpecsAcrossTargetsAsync(
        IReadOnlyList<AutoScheduleTabSyncSpec> specs,
        string actionDescription)
    {
        bool applySubAccounts = _chkApplySubAccounts.Checked;

        _isExecuting = true;
        _execCts?.Cancel();
        _execCts = new CancellationTokenSource();
        CancellationToken ct = _execCts.Token;

        SetUiBusy(true);
        _progressBar.Maximum = Math.Max(1, _targets.Count);
        _progressBar.Value = 0;

        int succeeded = 0;
        int failed = 0;
        string? lastErr = null;
        int completed = 0;

        DebugLogger.Info($"[Lịch tự động] {actionDescription} tới {_targets.Count} tiến trình (TK phụ={applySubAccounts}).");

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

                    string stepMsg = $"{actionDescription} → PID {target.ProcessId} ({target.Title})...";
                    _lblStatus.Text = stepMsg;
                    _lblStatus.ForeColor = ThemeColors.Primary;
                    _onMainStatus(stepMsg, ThemeColors.Primary);

                    var res = await Task.Run(() => UiAutomationHelper.SyncAutoScheduleOnWindowAsync(
                        target.Hwnd,
                        target.ProcessId,
                        specs,
                        applySubAccounts,
                        ct));

                    completed++;
                    _progressBar.Value = Math.Min(completed, _progressBar.Maximum);

                    if (res.Success)
                    {
                        succeeded++;
                        DebugLogger.Info($"[Lịch tự động] [{completed}/{_targets.Count}] PID={target.ProcessId}: OK ({res.AccountsSynced} TK, {res.AppliedCount} mục).");
                    }
                    else
                    {
                        failed++;
                        lastErr = res.Error ?? "Thao tác thất bại.";
                        DebugLogger.Warn($"[Lịch tự động] [{completed}/{_targets.Count}] PID={target.ProcessId}: LỖI -> {lastErr}");
                    }
                }
                finally
                {
                    slots.Release();
                }
            }).ToArray();

            await Task.WhenAll(workers);

            if (failed == 0)
            {
                string okMsg = $"Hoàn tất Lịch tự động trên {succeeded}/{_targets.Count} tiến trình{(applySubAccounts ? " (cả TK phụ)" : "")}!";
                _lblStatus.Text = okMsg;
                _lblStatus.ForeColor = ThemeColors.Success;
                _onMainStatus(okMsg, ThemeColors.Success);
            }
            else
            {
                string warnMsg = $"Lịch tự động: {succeeded}/{_targets.Count} xong, {failed} lỗi ({lastErr}).";
                _lblStatus.Text = warnMsg;
                _lblStatus.ForeColor = ThemeColors.Warning;
                _onMainStatus(warnMsg, ThemeColors.Warning);
            }
        }
        catch (OperationCanceledException)
        {
            _lblStatus.Text = "Đã dừng thao tác Lịch tự động.";
            _lblStatus.ForeColor = ThemeColors.Warning;
            _onMainStatus("Đã dừng thao tác Lịch tự động.", ThemeColors.Warning);
        }
        catch (Exception ex)
        {
            _lblStatus.Text = $"Lỗi: {ex.Message}";
            _lblStatus.ForeColor = ThemeColors.Danger;
            _onMainStatus($"Lỗi Lịch tự động: {ex.Message}", ThemeColors.Danger);
        }
        finally
        {
            _isExecuting = false;
            SetUiBusy(false);
        }
    }

    private void OnCancelOrClose()
    {
        if (_isExecuting)
        {
            _execCts?.Cancel();
            _lblStatus.Text = "Đang dừng...";
            _lblStatus.ForeColor = ThemeColors.Danger;
            return;
        }

        Close();
    }

    private void SetUiBusy(bool busy)
    {
        _tabControl.Enabled = !busy;
        _chkApplySubAccounts.Enabled = !busy;
        _btnReload.Enabled = !busy;
        _btnSyncNow.Enabled = !busy && _tabStates.Count > 0;
        _btnClose.Text = busy ? "Dừng" : "Đóng";
    }
}
