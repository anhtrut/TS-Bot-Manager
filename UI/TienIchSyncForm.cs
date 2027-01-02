using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Cửa sổ giả lập điều khiển tổng "Tiện ích" (hỗ trợ cả menu cấp 1 lẫn submenu cấp 2 như Nhà trọ, Tiền trang, Sự kiện & MiniGame).
/// Thực hiện tuần tự trên tất cả các tiến trình đang điều khiển và toàn bộ tài khoản phụ trong team.
/// </summary>
public sealed class TienIchSyncForm : Form
{
    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private CancellationTokenSource? _execCts;
    private bool _isExecuting;
    private TienIchActionSpec? _selectedAction;
    private Button? _selectedItemButton;

    private Panel _menuListHost = null!;
    private Label _lblSelectedAction = null!;
    private CheckBox _chkSyncSubAccounts = null!;
    private TextBox _txtLog = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblStatus = null!;
    private Button _btnReload = null!;
    private Button _btnExecute = null!;
    private Button _btnCancel = null!;

    public TienIchSyncForm(
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus)
    {
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;

        InitializeForm();
        BuildLayout();

        Shown += async (_, _) => await LoadMenuTreeFromMasterAsync();
        FormClosing += (_, _) => _execCts?.Cancel();
    }

    private void InitializeForm()
    {
        Text = $"Tiện ích — Đồng bộ hàng loạt ({_targets.Count} tiến trình)";
        Size = new Size(560, 620);
        MinimumSize = new Size(480, 500);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;
        Font = new Font("Segoe UI", 9f);
        Icon = AppIconHelper.AppIcon;
    }

    private void BuildLayout()
    {
        var header = new GradientPanel
        {
            Dock = DockStyle.Top,
            Height = 48,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 6, 14, 6)
        };

        header.Controls.Add(new Label
        {
            Text = $"Tiện ích ({_targets.Count} tiến trình)",
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 6)
        });

        header.Controls.Add(new Label
        {
            Text = "Chọn 1 thao tác bên dưới (click hoặc double-click) để thực hiện đồng bộ cho cả team.",
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = ThemeColors.AccentSoft,
            BackColor = Color.Transparent,
            AutoSize = true,
            Location = new Point(14, 27)
        });

        // Footer
        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 178,
            BackColor = Color.White,
            Padding = new Padding(12, 8, 12, 10)
        };

        var footerBorder = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _lblSelectedAction = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = "Đang chọn: (chưa chọn thao tác)",
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _txtLog = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 66,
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
            Height = 7,
            Style = ProgressBarStyle.Continuous
        };

        _lblStatus = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = "Đang đọc danh sách Tiện ích từ tiến trình mẫu...",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var actionBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };

        var leftFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0)
        };

        _chkSyncSubAccounts = new SignalCheckBox
        {
            Text = "Đồng bộ cả tài khoản phụ trong team",
            Checked = true,
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 3, 8, 0)
        };

        _btnReload = ButtonStyler.CreateSecondary("Đọc lại", 26);
        _btnReload.AutoSize = true;
        _btnReload.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnReload.Padding = new Padding(6, 0, 6, 0);
        _btnReload.Click += async (_, _) => await LoadMenuTreeFromMasterAsync();

        leftFlow.Controls.Add(_chkSyncSubAccounts);
        leftFlow.Controls.Add(_btnReload);

        var rightFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };

        _btnCancel = ButtonStyler.CreateSecondary("Hủy", 29);
        _btnCancel.Width = 76;
        _btnCancel.Margin = new Padding(6, 0, 0, 0);
        _btnCancel.Click += (_, _) => OnCancelOrStopClicked();

        _btnExecute = ButtonStyler.CreatePrimary("Thực hiện đồng bộ", 29);
        _btnExecute.Width = 148;
        _btnExecute.Enabled = false;
        _btnExecute.Click += async (_, _) => await ExecuteSelectedActionAsync();

        rightFlow.Controls.Add(_btnCancel);
        rightFlow.Controls.Add(_btnExecute);

        actionBar.Controls.Add(leftFlow);
        actionBar.Controls.Add(rightFlow);

        footer.Controls.Add(actionBar);
        footer.Controls.Add(_lblStatus);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(_txtLog);
        footer.Controls.Add(_lblSelectedAction);
        footer.Controls.Add(footerBorder);

        // Khung giữa giả lập danh sách menu Tiện ích giống ảnh
        var centerWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = ThemeColors.PageBackground
        };

        var card = new SectionCard("DANH SÁCH THAO TÁC TIỆN ÍCH", ThemeColors.Primary, fillBody: true)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        _menuListHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(4)
        };

        card.Body.Controls.Add(_menuListHost);
        centerWrapper.Controls.Add(card);

        Controls.Add(centerWrapper);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private async Task LoadMenuTreeFromMasterAsync()
    {
        if (_isExecuting)
            return;

        SetUiBusy(true);
        _lblStatus.Text = "Đang quét danh sách Tiện ích (kèm menu con) từ tiến trình mẫu...";
        _lblStatus.ForeColor = ThemeColors.Primary;

        List<UiaTienIchNode> nodes = [];
        var master = _targets.FirstOrDefault();

        if (master is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                var (scanned, err) = await UiAutomationHelper.ScanTienIchMenuTreeAsync(master.Hwnd, master.ProcessId, cts.Token);
                if (scanned.Count > 0)
                {
                    nodes = scanned;
                    int subCount = nodes.Sum(n => n.Children.Count);
                    AppendLog($"Đã đọc {nodes.Count} mục chính và {subCount} mục con từ PID={master.ProcessId} ({master.Title}).");
                }
                else
                {
                    AppendLog($"Không đọc được từ PID={master.ProcessId} ({err}) -> hiển thị danh sách mặc định.");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"Lỗi đọc mẫu Tiện ích: {ex.Message} -> hiển thị danh sách mặc định.");
            }
        }

        if (nodes.Count == 0)
            nodes = BuildDefaultFallbackNodes();

        RenderMenuNodes(nodes);
        _lblStatus.Text = "Hãy chọn 1 thao tác rồi bấm 'Thực hiện đồng bộ' (hoặc double-click trực tiếp).";
        SetUiBusy(false);
    }

    private static List<UiaTienIchNode> BuildDefaultFallbackNodes()
    {
        static UiaTienIchNode Make(string name) => new(name, ProcessWindowScanner.NormalizeControlText(name), []);

        return
        [
            Make("Nhà trọ"),
            Make("Tiền trang"),
            Make("Mở thêm 5 ô thùng đồ"),
            Make("Sự kiện & MiniGame"),
            Make("Luyện triệu gọi (Nhân vật)"),
            Make("Luyện TG pet (Võ tướng)"),
            Make("Chuyển sinh hết tướng"),
            Make("Đối thoại chuyển sinh"),
            Make("Cộng max skill võ tướng")
        ];
    }

    private void RenderMenuNodes(List<UiaTienIchNode> nodes)
    {
        _menuListHost.SuspendLayout();
        _menuListHost.Controls.Clear();
        _selectedAction = null;
        _selectedItemButton = null;
        _lblSelectedAction.Text = "Đang chọn: (chưa chọn thao tác)";
        _btnExecute.Enabled = false;

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Color.White
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        int row = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];

            // Thêm đường ngăn cách trực quan giống menu gốc Alla AI trước các nhóm chính
            if (i > 0 && ShouldInsertSeparatorBefore(node.NormalizedName))
            {
                stack.Controls.Add(new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 1,
                    BackColor = ThemeColors.Border,
                    Margin = new Padding(4, 4, 4, 4)
                }, 0, row++);
            }

            if (node.Children.Count > 0)
            {
                // Tiêu đề nhóm có submenu (vd: Nhà trọ, Tiền trang, Sự kiện & MiniGame)
                var grpHeader = new Label
                {
                    Text = $"{node.NormalizedName} ▸",
                    Dock = DockStyle.Top,
                    Height = 24,
                    ForeColor = ThemeColors.PrimaryDark,
                    BackColor = ThemeColors.SecondaryBtnBg,
                    Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(8, 0, 0, 0),
                    Margin = new Padding(0, 2, 0, 1)
                };
                stack.Controls.Add(grpHeader, 0, row++);

                foreach (var child in node.Children)
                {
                    var spec = new TienIchActionSpec(
                        node.NormalizedName,
                        child.NormalizedName,
                        $"{node.NormalizedName} → {child.NormalizedName}");
                    stack.Controls.Add(CreateMenuOptionButton($"    • {child.NormalizedName}", spec), 0, row++);
                }
            }
            else
            {
                var spec = new TienIchActionSpec(null, node.NormalizedName, node.NormalizedName);
                stack.Controls.Add(CreateMenuOptionButton(node.NormalizedName, spec), 0, row++);
            }
        }

        _menuListHost.Controls.Add(stack);
        _menuListHost.ResumeLayout();
    }

    private static bool ShouldInsertSeparatorBefore(string norm)
    {
        return norm.Contains("Sự kiện", StringComparison.OrdinalIgnoreCase)
            || norm.Contains("Luyện triệu gọi", StringComparison.OrdinalIgnoreCase)
            || norm.Contains("Chuyển sinh hết tướng", StringComparison.OrdinalIgnoreCase);
    }

    private Button CreateMenuOptionButton(string text, TienIchActionSpec spec)
    {
        var btn = new Button
        {
            Text = text,
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 8, 0),
            Margin = new Padding(0, 1, 0, 1),
            BackColor = Color.White,
            ForeColor = ThemeColors.TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Regular),
            UseVisualStyleBackColor = false
        };
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = ThemeColors.SecondaryBtnHover;
        btn.FlatAppearance.MouseOverBackColor = ThemeColors.SecondaryBtnBg;

        btn.Click += (_, _) => SelectMenuOption(btn, spec);
        btn.DoubleClick += async (_, _) =>
        {
            SelectMenuOption(btn, spec);
            await ExecuteSelectedActionAsync();
        };
        return btn;
    }

    private void SelectMenuOption(Button clickedBtn, TienIchActionSpec spec)
    {
        if (_selectedItemButton is not null)
        {
            _selectedItemButton.BackColor = Color.White;
            _selectedItemButton.ForeColor = ThemeColors.TextPrimary;
            _selectedItemButton.Font = new Font("Segoe UI", 8.75f, FontStyle.Regular);
            _selectedItemButton.FlatAppearance.BorderColor = ThemeColors.SecondaryBtnHover;
        }

        _selectedItemButton = clickedBtn;
        _selectedAction = spec;

        clickedBtn.BackColor = ThemeColors.AccentSoft;
        clickedBtn.ForeColor = ThemeColors.PrimaryDark;
        clickedBtn.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
        clickedBtn.FlatAppearance.BorderColor = ThemeColors.Primary;

        _lblSelectedAction.Text = $"Đang chọn: {spec.FullDisplayLabel}";
        _btnExecute.Enabled = !_isExecuting;
    }

    private void OnCancelOrStopClicked()
    {
        if (_isExecuting)
        {
            _execCts?.Cancel();
            _lblStatus.Text = "Đang dừng thao tác Tiện ích...";
            _lblStatus.ForeColor = ThemeColors.Danger;
            return;
        }

        DialogResult = DialogResult.Cancel;
        Close();
    }

    private async Task ExecuteSelectedActionAsync()
    {
        if (_isExecuting || _selectedAction is null)
            return;

        var action = _selectedAction;
        bool syncSub = _chkSyncSubAccounts.Checked;

        _isExecuting = true;
        _execCts?.Cancel();
        _execCts = new CancellationTokenSource();
        CancellationToken ct = _execCts.Token;

        SetUiBusy(true);
        _progressBar.Maximum = _targets.Count;
        _progressBar.Value = 0;
        _txtLog.Clear();

        AppendLog($"=== Bắt đầu '{action.FullDisplayLabel}' trên {_targets.Count} tiến trình (TK phụ={(syncSub ? "Có" : "Không")}) ===");
        DebugLogger.Info($"[Tiện ích] Bắt đầu '{action.FullDisplayLabel}' trên {_targets.Count} tiến trình (SubAcc={syncSub}).");

        int okProcesses = 0;
        int errProcesses = 0;
        int totalAccountsOk = 0;
        int totalAccountsSkipped = 0;
        int totalAccounts = 0;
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

                    string stepMsg = $"[Tiện ích: {action.FullDisplayLabel}] → PID {target.ProcessId} ({target.Title})...";
                    _lblStatus.Text = stepMsg;
                    _lblStatus.ForeColor = ThemeColors.Primary;
                    _onMainStatus(stepMsg, ThemeColors.Primary);

                    var res = await Task.Run(() => UiAutomationHelper.ExecuteTienIchActionOnWindowAsync(
                        target.Hwnd,
                        target.ProcessId,
                        action,
                        syncSub,
                        ct));

                    completed++;
                    _progressBar.Value = Math.Min(completed, _progressBar.Maximum);
                    totalAccountsOk += res.AccountsSucceeded;
                    totalAccountsSkipped += res.AccountsSkipped;
                    totalAccounts += res.AccountsTotal;

                    string skipPart = res.AccountsSkipped > 0 ? $", Bỏ qua {res.AccountsSkipped} TK (trống >20 ô)" : string.Empty;

                    if (res.Ok)
                    {
                        okProcesses++;
                        string line = $"OK [{completed}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): Mở/chạy {res.AccountsSucceeded}/{res.AccountsTotal} TK{skipPart}.";
                        AppendLog(line);
                        DebugLogger.Info($"[Tiện ích] {line}");
                    }
                    else
                    {
                        errProcesses++;
                        string line = $"LỖI [{completed}/{_targets.Count}] PID={target.ProcessId} ({target.Title}): {res.AccountsSucceeded}/{res.AccountsTotal} TK{skipPart} — {res.Error}";
                        AppendLog(line);
                        DebugLogger.Warn($"[Tiện ích] {line}");
                    }
                }
                finally
                {
                    slots.Release();
                }
            }).ToArray();

            await Task.WhenAll(workers);

            string totalSkipNote = totalAccountsSkipped > 0 ? $", bỏ qua {totalAccountsSkipped} TK" : string.Empty;
            string finalMsg = errProcesses == 0
                ? $"Hoàn tất '{action.FullDisplayLabel}': {okProcesses}/{_targets.Count} tiến trình (Thực hiện: {totalAccountsOk}/{totalAccounts} TK{totalSkipNote})!"
                : $"Xong '{action.FullDisplayLabel}': {okProcesses}/{_targets.Count} tiến trình sạch lỗi (Thực hiện: {totalAccountsOk}/{totalAccounts} TK{totalSkipNote}).";

            _lblStatus.Text = finalMsg;
            _lblStatus.ForeColor = errProcesses == 0 ? ThemeColors.Primary : ThemeColors.Danger;
            _onMainStatus(finalMsg, errProcesses == 0 ? ThemeColors.Primary : ThemeColors.Warning);
            AppendLog("=== " + finalMsg + " ===");
        }
        catch (OperationCanceledException)
        {
            string cancelMsg = $"Đã dừng thao tác '{action.FullDisplayLabel}' giữa chừng.";
            _lblStatus.Text = cancelMsg;
            _lblStatus.ForeColor = ThemeColors.Warning;
            _onMainStatus(cancelMsg, ThemeColors.Warning);
            AppendLog(cancelMsg);
        }
        catch (Exception ex)
        {
            string errMsg = $"Lỗi thao tác Tiện ích: {ex.Message}";
            _lblStatus.Text = errMsg;
            _lblStatus.ForeColor = ThemeColors.Danger;
            _onMainStatus(errMsg, ThemeColors.Danger);
            AppendLog(errMsg);
        }
        finally
        {
            _isExecuting = false;
            SetUiBusy(false);
        }
    }

    private void SetUiBusy(bool busy)
    {
        _menuListHost.Enabled = !busy;
        _chkSyncSubAccounts.Enabled = !busy;
        _btnReload.Enabled = !busy;
        _btnExecute.Enabled = !busy && _selectedAction is not null;

        if (busy && _isExecuting)
        {
            _btnCancel.Text = "Dừng";
            _btnCancel.BackColor = ThemeColors.Danger;
            _btnCancel.ForeColor = Color.White;
            _btnCancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(185, 28, 28);
        }
        else
        {
            _btnCancel.Text = "Hủy";
            _btnCancel.BackColor = ThemeColors.SecondaryBtnBg;
            _btnCancel.ForeColor = ThemeColors.TextPrimary;
            _btnCancel.FlatAppearance.MouseOverBackColor = ThemeColors.SecondaryBtnHover;
        }
    }

    private void AppendLog(string line)
    {
        if (IsDisposed)
            return;
        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
    }
}
