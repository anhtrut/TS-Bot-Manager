using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Cửa sổ giả lập điều khiển đồng bộ cho các nút menu thả xuống của Alla AI ("Tất cả" và "Flow"):
/// - Quét trực tiếp danh sách các mục menu từ tiến trình mẫu (không đưa cửa sổ lên trên) và đóng popup ngay sau khi đọc.
/// - Tái hiện toàn bộ danh sách nút chọn để người dùng chọn trước khi thực hiện đồng bộ hàng loạt lên tất cả tiến trình.
/// </summary>
public sealed class MenuActionSyncForm : Form
{
    private readonly string _menuButtonText;
    private readonly IReadOnlyList<string> _fallbackItems;
    private readonly IReadOnlyList<WindowInfo> _targets;
    private readonly Func<int> _getDelayMs;
    private readonly Action<string, Color?> _onMainStatus;

    private CancellationTokenSource? _execCts;
    private bool _isExecuting;
    private string? _selectedItemText;
    private Button? _selectedItemButton;

    private Panel _itemListHost = null!;
    private Label _lblSelectedItem = null!;
    private TextBox _txtLog = null!;
    private ProgressBar _progressBar = null!;
    private Label _lblStatus = null!;
    private Button _btnReload = null!;
    private Button _btnExecute = null!;
    private Button _btnCancel = null!;

    public MenuActionSyncForm(
        string menuButtonText,
        IReadOnlyList<WindowInfo> targets,
        Func<int> getDelayMs,
        Action<string, Color?> onMainStatus,
        IReadOnlyList<string>? fallbackItems = null)
    {
        _menuButtonText = menuButtonText;
        _targets = targets;
        _getDelayMs = getDelayMs;
        _onMainStatus = onMainStatus;
        _fallbackItems = fallbackItems ?? [];

        InitializeForm();
        BuildLayout();

        Shown += async (_, _) => await LoadMenuItemsFromMasterAsync();
        FormClosing += (_, _) => _execCts?.Cancel();
    }

    private void InitializeForm()
    {
        Text = $"{_menuButtonText} ({_targets.Count} tiến trình)";
        Size = new Size(520, 580);
        MinimumSize = new Size(440, 460);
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
            Height = 44,
            StartColor = ThemeColors.PrimaryDark,
            EndColor = ThemeColors.PrimaryLight,
            Padding = new Padding(14, 0, 14, 0)
        };

        header.Controls.Add(new Label
        {
            Text = $"{_menuButtonText} ({_targets.Count} tiến trình)",
            Font = new Font("Segoe UI", 11.25f, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        });

        var footer = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 166,
            BackColor = Color.White,
            Padding = new Padding(12, 8, 12, 10)
        };

        var footerBorder = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ThemeColors.Border };

        _lblSelectedItem = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Text = "Đang chọn: (chưa chọn mục nào)",
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        _txtLog = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 60,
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
            Text = $"Đang đọc danh sách '{_menuButtonText}' từ tiến trình mẫu...",
            ForeColor = ThemeColors.Primary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var actionBar = new Panel { Dock = DockStyle.Bottom, Height = 36 };

        _btnReload = ButtonStyler.CreateSecondary("Đọc lại", 28);
        _btnReload.Width = 76;
        _btnReload.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        _btnReload.Location = new Point(0, 4);
        _btnReload.Click += async (_, _) => await LoadMenuItemsFromMasterAsync();

        var rightFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };

        _btnCancel = ButtonStyler.CreateSecondary("Đóng", 29);
        _btnCancel.Width = 76;
        _btnCancel.Margin = new Padding(6, 0, 0, 0);
        _btnCancel.Click += (_, _) => OnCancelOrStopClicked();

        _btnExecute = ButtonStyler.CreatePrimary("Thực hiện đồng bộ", 29);
        _btnExecute.Width = 148;
        _btnExecute.Enabled = false;
        _btnExecute.Click += async (_, _) => await ExecuteSelectedItemAsync();

        rightFlow.Controls.Add(_btnCancel);
        rightFlow.Controls.Add(_btnExecute);

        actionBar.Controls.Add(_btnReload);
        actionBar.Controls.Add(rightFlow);

        footer.Controls.Add(actionBar);
        footer.Controls.Add(_lblStatus);
        footer.Controls.Add(_progressBar);
        footer.Controls.Add(_txtLog);
        footer.Controls.Add(_lblSelectedItem);
        footer.Controls.Add(footerBorder);

        var centerWrapper = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12, 10, 12, 10),
            BackColor = ThemeColors.PageBackground
        };

        var card = new SectionCard($"DANH SÁCH THAO TÁC '{_menuButtonText.ToUpperInvariant()}'", ThemeColors.Primary, fillBody: true)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0)
        };

        _itemListHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Color.White,
            Padding = new Padding(4)
        };

        card.Body.Controls.Add(_itemListHost);
        centerWrapper.Controls.Add(card);

        Controls.Add(centerWrapper);
        Controls.Add(footer);
        Controls.Add(header);
    }

    private async Task LoadMenuItemsFromMasterAsync()
    {
        if (_isExecuting)
            return;

        SetUiBusy(true);
        _selectedItemText = null;
        _selectedItemButton = null;
        _lblSelectedItem.Text = "Đang chọn: (chưa chọn mục nào)";
        _lblStatus.Text = $"Đang quét danh sách '{_menuButtonText}' từ tiến trình mẫu...";
        _lblStatus.ForeColor = ThemeColors.Primary;

        List<string> discovered = [];
        var master = _targets.FirstOrDefault();

        if (master is not null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var (items, err) = await UiAutomationHelper.OpenButtonMenuAndScanItemsAsync(
                    master.Hwnd,
                    master.ProcessId,
                    _menuButtonText,
                    bringToFrontFirst: false,
                    cts.Token);

                await UiAutomationHelper.DismissOpenMenuPopupAsync(master.Hwnd, master.ProcessId, items, CancellationToken.None);

                if (items.Count > 0)
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var it in items)
                    {
                        string display = string.IsNullOrWhiteSpace(it.DisplayName) ? it.NormalizedName : it.DisplayName.Trim();
                        if (!string.IsNullOrWhiteSpace(display) && seen.Add(display))
                            discovered.Add(display);
                    }
                    AppendLog($"✓ Đã quét {discovered.Count} mục '{_menuButtonText}' từ PID={master.ProcessId} ({master.Title}).");
                }
                else
                {
                    AppendLog($"⚠ Không đọc được trực tiếp từ PID={master.ProcessId} ({err ?? "trống"}) -> dùng danh sách mẫu.");
                }
            }
            catch (Exception ex)
            {
                AppendLog($"⚠ Lỗi quét '{_menuButtonText}': {ex.Message} -> dùng danh sách mẫu.");
            }
        }

        if (discovered.Count == 0 && _fallbackItems.Count > 0)
            discovered.AddRange(_fallbackItems);

        RenderItems(discovered);

        if (discovered.Count > 0)
        {
            _lblStatus.Text = _menuButtonText == "Tất cả"
                ? $"Đã tải {discovered.Count} mục. Bấm một mục để thực hiện trên tất cả tiến trình."
                : $"Đã tải {discovered.Count} mục '{_menuButtonText}'. Chọn 1 mục (hoặc double-click) để đồng bộ.";
            _lblStatus.ForeColor = ThemeColors.Primary;
        }
        else
        {
            _lblStatus.Text = $"Không tìm thấy mục nào trong '{_menuButtonText}'. Hãy bấm 'Đọc lại'.";
            _lblStatus.ForeColor = ThemeColors.Warning;
        }

        SetUiBusy(false);
    }

    private void RenderItems(List<string> items)
    {
        _itemListHost.SuspendLayout();
        _itemListHost.Controls.Clear();

        var stack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = Color.White,
            Padding = new Padding(2)
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        int rowIndex = 0;
        foreach (string itemText in items)
        {
            if (string.IsNullOrWhiteSpace(itemText))
            {
                stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 7));
                stack.Controls.Add(new Panel
                {
                    Dock = DockStyle.Fill,
                    Height = 1,
                    BackColor = ThemeColors.Border,
                    Margin = new Padding(4, 3, 4, 3)
                }, 0, rowIndex++);
                continue;
            }

            string captured = itemText;
            var btn = new Button
            {
                Text = captured,
                Dock = DockStyle.Fill,
                Height = 32,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = ThemeColors.TextPrimary,
                Font = new Font("Segoe UI", 9f, FontStyle.Regular),
                Cursor = Cursors.Hand,
                Padding = new Padding(10, 0, 8, 0),
                Margin = new Padding(2, 2, 2, 2),
                UseVisualStyleBackColor = false
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = ThemeColors.Border;
            btn.FlatAppearance.MouseOverBackColor = ThemeColors.SecondaryBtnBg;

            if (_menuButtonText == "Tất cả")
            {
                btn.Click += async (_, _) =>
                {
                    if (_isExecuting) return;
                    SelectItem(captured, btn);
                    await ExecuteSelectedItemAsync();
                };
            }
            else
            {
                btn.Click += (_, _) => SelectItem(captured, btn);
                btn.DoubleClick += async (_, _) =>
                {
                    SelectItem(captured, btn);
                    await ExecuteSelectedItemAsync();
                };
            }

            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            stack.Controls.Add(btn, 0, rowIndex++);
        }

        stack.RowCount = Math.Max(1, rowIndex);
        _itemListHost.Controls.Add(stack);
        _itemListHost.ResumeLayout(true);
    }

    private void SelectItem(string itemText, Button clickedBtn)
    {
        if (_selectedItemButton is not null && !_selectedItemButton.IsDisposed)
        {
            _selectedItemButton.BackColor = Color.White;
            _selectedItemButton.ForeColor = ThemeColors.TextPrimary;
            _selectedItemButton.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            _selectedItemButton.FlatAppearance.BorderColor = ThemeColors.Border;
        }

        _selectedItemText = itemText;
        _selectedItemButton = clickedBtn;

        clickedBtn.BackColor = ThemeColors.AccentSoft;
        clickedBtn.ForeColor = ThemeColors.PrimaryDark;
        clickedBtn.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        clickedBtn.FlatAppearance.BorderColor = ThemeColors.Primary;

        _lblSelectedItem.Text = $"Đang chọn: {itemText}";
        _btnExecute.Enabled = !_isExecuting && _menuButtonText != "Tất cả";
    }

    private async Task ExecuteSelectedItemAsync()
    {
        if (_isExecuting || string.IsNullOrWhiteSpace(_selectedItemText))
            return;

        string chosenItem = _selectedItemText;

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

        AppendLog($"=== Bắt đầu [{_menuButtonText}] '{chosenItem}' trên {_targets.Count} tiến trình ===");
        DebugLogger.Info($"[{_menuButtonText}] Bắt đầu thực hiện '{chosenItem}' trên {_targets.Count} tiến trình (song song tối đa 4 tiến trình)...");

        try
        {
            (succeeded, failed, lastErr) = await ExecuteAllConcurrentlyAsync(chosenItem, ct);

            string finalMsg = failed == 0
                ? $"Hoàn tất [{_menuButtonText}] '{chosenItem}' trên {succeeded}/{_targets.Count} tiến trình!"
                : $"Xong [{_menuButtonText}] '{chosenItem}': {succeeded}/{_targets.Count} thành công, {failed} lỗi ({lastErr}).";

            _lblStatus.Text = finalMsg;
            _lblStatus.ForeColor = failed == 0 ? ThemeColors.Success : ThemeColors.Warning;
            _onMainStatus(finalMsg, failed == 0 ? ThemeColors.Success : ThemeColors.Warning);
            AppendLog("=== " + finalMsg + " ===");
        }
        catch (OperationCanceledException)
        {
            string cancelMsg = $"Đã dừng [{_menuButtonText}] '{chosenItem}' giữa chừng.";
            _lblStatus.Text = cancelMsg;
            _lblStatus.ForeColor = ThemeColors.Warning;
            _onMainStatus(cancelMsg, ThemeColors.Warning);
            AppendLog("⚠ " + cancelMsg);
        }
        catch (Exception ex)
        {
            string errMsg = $"Lỗi [{_menuButtonText}]: {ex.Message}";
            _lblStatus.Text = errMsg;
            _lblStatus.ForeColor = ThemeColors.Danger;
            _onMainStatus(errMsg, ThemeColors.Danger);
            AppendLog("✗ " + errMsg);
        }
        finally
        {
            _isExecuting = false;
            SetUiBusy(false);
        }
    }

    private async Task<(int Succeeded, int Failed, string? Error)> ExecuteAllConcurrentlyAsync(
        string chosenItem, CancellationToken ct)
    {
        // Mỗi tiến trình có menu và hộp thoại riêng. Không mở hai menu cùng PID một lúc.
        using var slots = new SemaphoreSlim(4);
        int completed = 0;
        int succeeded = 0;
        int failed = 0;
        string? lastError = null;

        var workers = _targets.GroupBy(target => target.ProcessId).Select(async group =>
        {
            await slots.WaitAsync(ct);
            try
            {
                foreach (var target in group)
                {
                    ct.ThrowIfCancellationRequested();
                    var (ok, method, error) = await Task.Run(() =>
                        UiAutomationHelper.ExecuteButtonMenuItemAsync(
                            target.Hwnd, target.ProcessId, _menuButtonText, chosenItem, ct), ct);

                    // Tiếp tục trên luồng giao diện để cập nhật trạng thái an toàn.
                    completed++;
                    _progressBar.Value = Math.Min(completed, _progressBar.Maximum);
                    string status = $"[{_menuButtonText}: {chosenItem}] {completed}/{_targets.Count} hoàn tất";
                    _lblStatus.Text = status;
                    _onMainStatus(status, ThemeColors.Primary);
                    if (ok)
                    {
                        succeeded++;
                        AppendLog($"✓ PID={target.ProcessId} ({target.Title}): OK ({method}).");
                        DebugLogger.Info($"[{_menuButtonText}] PID={target.ProcessId}: '{chosenItem}' OK ({method}).");
                    }
                    else
                    {
                        failed++;
                        lastError = error ?? "Thất bại.";
                        AppendLog($"✗ PID={target.ProcessId} ({target.Title}): {lastError}");
                        DebugLogger.Warn($"[{_menuButtonText}] PID={target.ProcessId}: '{chosenItem}' lỗi: {lastError}");
                    }
                }
            }
            finally
            {
                slots.Release();
            }
        }).ToArray();

        await Task.WhenAll(workers);
        return (succeeded, failed, lastError);
    }

    private void OnCancelOrStopClicked()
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
        _itemListHost.Enabled = !busy;
        _btnReload.Enabled = !busy;
        _btnExecute.Enabled = !busy && _menuButtonText != "Tất cả" && !string.IsNullOrWhiteSpace(_selectedItemText);
        _btnCancel.Text = busy ? "Dừng" : "Đóng";
        _btnCancel.ForeColor = busy ? ThemeColors.Danger : ThemeColors.TextPrimary;
    }

    private void AppendLog(string line)
    {
        if (IsDisposed)
            return;

        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
    }
}
