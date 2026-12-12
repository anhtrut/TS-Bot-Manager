using BotManager.Models;
using BotManager.Services;

namespace BotManager.UI;

/// <summary>
/// Hộp thoại cho phép người dùng tick chọn các tiến trình để gom thành một Nhóm điều khiển (Nhóm 1, 2, 3...).
/// </summary>
public sealed class CreateProcessGroupForm : Form
{
    private readonly List<WindowInfo> _windows;
    private readonly Dictionary<IntPtr, string> _existingGroupLabels;
    private readonly ModernDataGridView _grid;
    private readonly Label _lblCount;
    private readonly Button _btnConfirm;
    private bool _isBinding;

    public List<IntPtr> SelectedHwnds { get; private set; } = [];

    public CreateProcessGroupForm(
        int groupNumber,
        IReadOnlyList<WindowInfo> availableWindows,
        Dictionary<IntPtr, string> existingGroupLabels,
        HashSet<IntPtr>? preCheckedHwnds = null)
    {
        _windows = availableWindows.ToList();
        _existingGroupLabels = existingGroupLabels;

        Text = $"Tạo Nhóm {groupNumber}";
        Size = new Size(560, 400);
        MinimumSize = new Size(460, 320);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9f);
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;

        var topPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 6)
        };

        var btnSelectUngrouped = ButtonStyler.CreateSecondary("Chọn chưa có nhóm", 26);
        btnSelectUngrouped.AutoSize = true;
        btnSelectUngrouped.Padding = new Padding(8, 0, 8, 0);
        btnSelectUngrouped.Margin = new Padding(0, 0, 6, 0);

        var btnSelectAll = ButtonStyler.CreateSecondary("Chọn tất cả", 26);
        btnSelectAll.AutoSize = true;
        btnSelectAll.Padding = new Padding(8, 0, 8, 0);
        btnSelectAll.Margin = new Padding(0, 0, 6, 0);

        var btnClearAll = ButtonStyler.CreateSecondary("Bỏ chọn", 26);
        btnClearAll.AutoSize = true;
        btnClearAll.Padding = new Padding(8, 0, 8, 0);
        btnClearAll.Margin = new Padding(0, 0, 10, 0);

        _lblCount = new Label
        {
            AutoSize = true,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            Margin = new Padding(0, 5, 0, 0)
        };

        topPanel.Controls.Add(btnSelectUngrouped);
        topPanel.Controls.Add(btnSelectAll);
        topPanel.Controls.Add(btnClearAll);
        topPanel.Controls.Add(_lblCount);

        var gridHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = ThemeColors.PageBackground
        };

        _grid = new ModernDataGridView
        {
            Dock = DockStyle.Fill
        };
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "ColCheck",
            HeaderText = "Chọn",
            Width = 48,
            Resizable = DataGridViewTriState.False,
            ReadOnly = false
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColPid",
            HeaderText = "PID",
            Width = 58,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColTitle",
            HeaderText = "Tiêu đề cửa sổ",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 180,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColGroup",
            HeaderText = "Nhóm hiện tại",
            Width = 104,
            ReadOnly = true
        });

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (!_isBinding && e.RowIndex >= 0 && e.ColumnIndex == 0)
                UpdateSelectionCount();
        };
        _grid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex > 0)
            {
                bool cur = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
                _grid.Rows[e.RowIndex].Cells[0].Value = !cur;
                UpdateSelectionCount();
            }
        };

        gridHost.Controls.Add(_grid);

        var bottomPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8)
        };

        var btnCancel = ButtonStyler.CreateSecondary("Hủy", 30);
        btnCancel.Width = 78;
        btnCancel.Margin = new Padding(6, 0, 0, 0);
        btnCancel.DialogResult = DialogResult.Cancel;

        _btnConfirm = ButtonStyler.CreatePrimary($"Tạo Nhóm {groupNumber}", 30);
        _btnConfirm.AutoSize = true;
        _btnConfirm.Padding = new Padding(14, 0, 14, 0);
        _btnConfirm.Margin = new Padding(0);
        _btnConfirm.Click += (_, _) => ConfirmSelection();

        bottomPanel.Controls.Add(btnCancel);
        bottomPanel.Controls.Add(_btnConfirm);

        Controls.Add(gridHost);
        Controls.Add(bottomPanel);
        Controls.Add(topPanel);

        AcceptButton = _btnConfirm;
        CancelButton = btnCancel;

        btnSelectUngrouped.Click += (_, _) => SetAllRows(onlyUngrouped: true);
        btnSelectAll.Click += (_, _) => SetAllRows(selected: true);
        btnClearAll.Click += (_, _) => SetAllRows(selected: false);

        BindRows(preCheckedHwnds);
    }

    private void BindRows(HashSet<IntPtr>? preCheckedHwnds)
    {
        _isBinding = true;
        try
        {
            _grid.Rows.Clear();
            foreach (var win in _windows)
            {
                string groupText = _existingGroupLabels.TryGetValue(win.Hwnd, out string? g) ? g : "—";
                bool isChecked = preCheckedHwnds is not null && preCheckedHwnds.Contains(win.Hwnd);

                int idx = _grid.Rows.Add(isChecked, win.ProcessId, win.Title, groupText);
                var row = _grid.Rows[idx];
                row.Tag = win;
                if (groupText != "—")
                    row.Cells["ColGroup"].Style.ForeColor = ThemeColors.Primary;
                else
                    row.Cells["ColGroup"].Style.ForeColor = ThemeColors.TextSecondary;
            }
        }
        finally
        {
            _isBinding = false;
        }

        UpdateSelectionCount();
    }

    private void SetAllRows(bool selected = false, bool onlyUngrouped = false)
    {
        _isBinding = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is WindowInfo win)
                {
                    bool shouldCheck = onlyUngrouped
                        ? !_existingGroupLabels.ContainsKey(win.Hwnd)
                        : selected;
                    row.Cells[0].Value = shouldCheck;
                }
            }
        }
        finally
        {
            _isBinding = false;
        }

        UpdateSelectionCount();
    }

    private void UpdateSelectionCount()
    {
        int count = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (Convert.ToBoolean(row.Cells[0].Value))
                count++;
        }

        _lblCount.Text = $"Đã chọn: {count}/{_windows.Count} tiến trình";
        _btnConfirm.Enabled = count > 0;
    }

    private void ConfirmSelection()
    {
        var chosen = new List<IntPtr>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (Convert.ToBoolean(row.Cells[0].Value) && row.Tag is WindowInfo win)
                chosen.Add(win.Hwnd);
        }

        if (chosen.Count == 0)
        {
            MessageBox.Show(this, "Hãy chọn ít nhất 1 tiến trình để tạo nhóm.", "Chưa chọn tiến trình", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SelectedHwnds = chosen;
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>
/// Hộp thoại chọn từng file Config (.ini) theo số lượng mong muốn (phù hợp khi điều khiển theo nhóm)
/// hoặc chuyển nhanh sang chọn file từ thư mục khác / dùng cả thư mục.
/// </summary>
public sealed class ConfigFilePickerForm : Form
{
    private readonly ConfigBankService _configBankService;
    private readonly int _controlledProcessCount;
    private readonly TextBox _txtFolder;
    private readonly NumericUpDown _numQuickCount;
    private readonly ModernDataGridView _grid;
    private readonly Label _lblCount;
    private readonly Button _btnConfirm;
    private readonly List<string> _folderFiles = [];
    private bool _isBinding;

    public string SelectedFolder { get; private set; }
    public List<string> SelectedFiles { get; private set; } = [];
    public bool UseWholeFolder { get; private set; }

    public ConfigFilePickerForm(
        ConfigBankService configBankService,
        string? initialFolder,
        IReadOnlyList<string>? previouslySelectedFiles,
        int controlledProcessCount)
    {
        _configBankService = configBankService;
        _controlledProcessCount = Math.Max(0, controlledProcessCount);
        SelectedFolder = initialFolder ?? string.Empty;

        Text = "Chọn từng Config (.ini) theo số lượng";
        Size = new Size(580, 440);
        MinimumSize = new Size(480, 340);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9f);
        BackColor = ThemeColors.PageBackground;
        ForeColor = ThemeColors.TextPrimary;

        // Hàng trên: thư mục nguồn + đổi thư mục / chọn lẻ từ Windows Explorer
        var topContainer = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 6)
        };
        topContainer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        topContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        topContainer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var folderRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 28,
            ColumnCount = 3,
            Margin = new Padding(0, 0, 0, 6)
        };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));

        var lblDir = new Label
        {
            Text = "Thư mục:",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Margin = new Padding(0, 5, 4, 0)
        };

        _txtFolder = new TextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Color.FromArgb(248, 250, 252),
            Text = SelectedFolder,
            Margin = new Padding(2, 2, 6, 0)
        };

        var btnBrowseFolder = ButtonStyler.CreateSecondary("Đổi thư mục", 25);
        btnBrowseFolder.Dock = DockStyle.Fill;
        btnBrowseFolder.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        btnBrowseFolder.Margin = new Padding(0, 1, 0, 1);

        folderRow.Controls.Add(lblDir, 0, 0);
        folderRow.Controls.Add(_txtFolder, 1, 0);
        folderRow.Controls.Add(btnBrowseFolder, 2, 0);

        // Hàng chọn nhanh theo số lượng
        var quickRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Margin = new Padding(0)
        };

        var lblQuick = new Label
        {
            Text = "Chọn nhanh SL:",
            AutoSize = true,
            ForeColor = ThemeColors.TextSecondary,
            Margin = new Padding(0, 5, 4, 0)
        };

        _numQuickCount = new NumericUpDown
        {
            Minimum = 1,
            Maximum = 200,
            Value = _controlledProcessCount > 0 ? Math.Min(200, _controlledProcessCount) : 1,
            Width = 54,
            Margin = new Padding(0, 2, 6, 0)
        };

        var btnApplyCount = ButtonStyler.CreatePrimary("Chọn theo SL", 25);
        btnApplyCount.AutoSize = true;
        btnApplyCount.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        btnApplyCount.Padding = new Padding(8, 0, 8, 0);
        btnApplyCount.Margin = new Padding(0, 1, 6, 0);

        var btnSelectAll = ButtonStyler.CreateSecondary("Tất cả", 25);
        btnSelectAll.AutoSize = true;
        btnSelectAll.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        btnSelectAll.Padding = new Padding(7, 0, 7, 0);
        btnSelectAll.Margin = new Padding(0, 1, 6, 0);

        var btnClearAll = ButtonStyler.CreateSecondary("Bỏ chọn", 25);
        btnClearAll.AutoSize = true;
        btnClearAll.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        btnClearAll.Padding = new Padding(7, 0, 7, 0);
        btnClearAll.Margin = new Padding(0, 1, 6, 0);

        var btnAddExternalFiles = ButtonStyler.CreateSecondary("Chọn file lẻ...", 25);
        btnAddExternalFiles.AutoSize = true;
        btnAddExternalFiles.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
        btnAddExternalFiles.Padding = new Padding(7, 0, 7, 0);
        btnAddExternalFiles.Margin = new Padding(0, 1, 0, 0);

        quickRow.Controls.Add(lblQuick);
        quickRow.Controls.Add(_numQuickCount);
        quickRow.Controls.Add(btnApplyCount);
        quickRow.Controls.Add(btnSelectAll);
        quickRow.Controls.Add(btnClearAll);
        quickRow.Controls.Add(btnAddExternalFiles);

        topContainer.Controls.Add(folderRow, 0, 0);
        topContainer.Controls.Add(quickRow, 0, 1);

        // Danh sách file .ini
        var gridHost = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = ThemeColors.PageBackground
        };

        _grid = new ModernDataGridView
        {
            Dock = DockStyle.Fill
        };
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "ColPick",
            HeaderText = "Nạp",
            Width = 46,
            Resizable = DataGridViewTriState.False,
            ReadOnly = false
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColIdx",
            HeaderText = "#",
            Width = 36,
            ReadOnly = true
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "ColFile",
            HeaderText = "Tên file Config (.ini)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            MinimumWidth = 200,
            ReadOnly = true
        });

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (!_isBinding && e.RowIndex >= 0 && e.ColumnIndex == 0)
                UpdateSelectionCount();
        };
        _grid.CellClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex > 0)
            {
                bool cur = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
                _grid.Rows[e.RowIndex].Cells[0].Value = !cur;
                UpdateSelectionCount();
            }
        };

        gridHost.Controls.Add(_grid);

        // Thanh dưới
        var bottomPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            BackColor = Color.White,
            Padding = new Padding(10, 8, 10, 8)
        };

        _lblCount = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = ThemeColors.PrimaryDark,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var btnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0)
        };

        var btnWholeFolder = ButtonStyler.CreateSecondary("Dùng cả thư mục", 30);
        btnWholeFolder.AutoSize = true;
        btnWholeFolder.Padding = new Padding(10, 0, 10, 0);
        btnWholeFolder.Margin = new Padding(0, 0, 6, 0);
        btnWholeFolder.Click += (_, _) =>
        {
            UseWholeFolder = true;
            SelectedFiles = [.. _folderFiles];
            DialogResult = DialogResult.OK;
            Close();
        };

        _btnConfirm = ButtonStyler.CreatePrimary("Xác nhận", 30);
        _btnConfirm.AutoSize = true;
        _btnConfirm.Padding = new Padding(12, 0, 12, 0);
        _btnConfirm.Margin = new Padding(0, 0, 6, 0);
        _btnConfirm.Click += (_, _) => ConfirmPickedFiles();

        var btnCancel = ButtonStyler.CreateSecondary("Hủy", 30);
        btnCancel.Width = 66;
        btnCancel.Margin = new Padding(0);
        btnCancel.DialogResult = DialogResult.Cancel;

        btnFlow.Controls.Add(btnWholeFolder);
        btnFlow.Controls.Add(_btnConfirm);
        btnFlow.Controls.Add(btnCancel);

        bottomPanel.Controls.Add(_lblCount);
        bottomPanel.Controls.Add(btnFlow);

        Controls.Add(gridHost);
        Controls.Add(bottomPanel);
        Controls.Add(topContainer);

        AcceptButton = _btnConfirm;
        CancelButton = btnCancel;

        btnBrowseFolder.Click += (_, _) => BrowseFolder();
        btnApplyCount.Click += (_, _) => SelectFirstN((int)_numQuickCount.Value);
        btnSelectAll.Click += (_, _) => SetAllChecks(true);
        btnClearAll.Click += (_, _) => SetAllChecks(false);
        btnAddExternalFiles.Click += (_, _) => PickExternalIniFiles();

        var initialSet = previouslySelectedFiles is not null
            ? new HashSet<string>(previouslySelectedFiles, StringComparer.OrdinalIgnoreCase)
            : null;
        LoadFolderFiles(SelectedFolder, initialSet);
    }

    private void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Chọn thư mục chứa các file Config (.ini)",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (!string.IsNullOrWhiteSpace(SelectedFolder) && Directory.Exists(SelectedFolder))
            dlg.InitialDirectory = SelectedFolder;

        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            SelectedFolder = Path.GetFullPath(dlg.SelectedPath);
            _txtFolder.Text = SelectedFolder;
            LoadFolderFiles(SelectedFolder, preSelected: null);
        }
    }

    private void PickExternalIniFiles()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Chọn từng file Config (.ini)",
            Filter = "Config INI (*.ini)|*.ini|Tất cả (*.*)|*.*",
            Multiselect = true,
            CheckFileExists = true
        };
        if (!string.IsNullOrWhiteSpace(SelectedFolder) && Directory.Exists(SelectedFolder))
            dlg.InitialDirectory = SelectedFolder;

        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.FileNames.Length == 0)
            return;

        string? firstDir = Path.GetDirectoryName(dlg.FileNames[0]);
        if (!string.IsNullOrWhiteSpace(firstDir) && Directory.Exists(firstDir))
        {
            SelectedFolder = Path.GetFullPath(firstDir);
            _txtFolder.Text = SelectedFolder;
        }

        var chosenSet = new HashSet<string>(dlg.FileNames.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        LoadFolderFiles(SelectedFolder, chosenSet, extraFiles: dlg.FileNames);
    }

    private void LoadFolderFiles(string folder, HashSet<string>? preSelected, IEnumerable<string>? extraFiles = null)
    {
        _folderFiles.Clear();
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
            _folderFiles.AddRange(_configBankService.ScanIniFiles(folder));

        if (extraFiles is not null)
        {
            var existing = new HashSet<string>(_folderFiles, StringComparer.OrdinalIgnoreCase);
            foreach (string f in extraFiles)
            {
                string full = Path.GetFullPath(f);
                if (File.Exists(full) && existing.Add(full))
                    _folderFiles.Add(full);
            }
        }

        _isBinding = true;
        try
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _folderFiles.Count; i++)
            {
                string fullPath = _folderFiles[i];
                bool isChecked = preSelected is not null && preSelected.Contains(fullPath);
                int idx = _grid.Rows.Add(isChecked, i + 1, Path.GetFileName(fullPath));
                _grid.Rows[idx].Tag = fullPath;
                _grid.Rows[idx].Cells["ColFile"].ToolTipText = fullPath;
            }
        }
        finally
        {
            _isBinding = false;
        }

        if (_folderFiles.Count > 0)
        {
            _numQuickCount.Maximum = Math.Max(1, _folderFiles.Count);
            int targetDef = _controlledProcessCount > 0 ? Math.Min(_controlledProcessCount, _folderFiles.Count) : Math.Min(1, _folderFiles.Count);
            _numQuickCount.Value = Math.Max(1, targetDef);
        }

        UpdateSelectionCount();
    }

    private void SelectFirstN(int count)
    {
        if (_grid.Rows.Count == 0)
            return;

        // Nếu đang có sẵn một số file được chọn nối tiếp hoặc muốn chọn N file đầu tiên chưa chọn:
        // Chọn đúng N file tính từ dòng đang focus (nếu hợp lý) hoặc từ đầu danh sách
        int startIndex = 0;
        if (_grid.CurrentRow is not null && _grid.CurrentRow.Index > 0 && _grid.CurrentRow.Index + count <= _grid.Rows.Count)
            startIndex = _grid.CurrentRow.Index;

        _isBinding = true;
        try
        {
            for (int i = 0; i < _grid.Rows.Count; i++)
            {
                bool check = i >= startIndex && i < startIndex + count;
                _grid.Rows[i].Cells[0].Value = check;
            }
        }
        finally
        {
            _isBinding = false;
        }

        UpdateSelectionCount();
    }

    private void SetAllChecks(bool selected)
    {
        _isBinding = true;
        try
        {
            foreach (DataGridViewRow row in _grid.Rows)
                row.Cells[0].Value = selected;
        }
        finally
        {
            _isBinding = false;
        }

        UpdateSelectionCount();
    }

    private void UpdateSelectionCount()
    {
        int count = 0;
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (Convert.ToBoolean(row.Cells[0].Value))
                count++;
        }

        string procHint = _controlledProcessCount > 0 ? $" | Đang ĐK: {_controlledProcessCount} tiến trình" : string.Empty;
        _lblCount.Text = $"Đã chọn: {count}/{_folderFiles.Count} file{procHint}";
        _btnConfirm.Text = count > 0 ? $"Xác nhận ({count} file)" : "Xác nhận";
        _btnConfirm.Enabled = count > 0;
    }

    private void ConfirmPickedFiles()
    {
        var chosen = new List<string>();
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (Convert.ToBoolean(row.Cells[0].Value) && row.Tag is string path && File.Exists(path))
                chosen.Add(path);
        }

        if (chosen.Count == 0)
        {
            MessageBox.Show(this, "Hãy chọn ít nhất 1 file Config (.ini).", "Chưa chọn file", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        UseWholeFolder = false;
        SelectedFiles = chosen;
        DialogResult = DialogResult.OK;
        Close();
    }
}
