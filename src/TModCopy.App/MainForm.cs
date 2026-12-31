using System.ComponentModel;
using System.Diagnostics;
using TModCopy.Core;

namespace TModCopy.App;

internal sealed class MainForm : Form
{
    private readonly CharacterFileService _service;
    private readonly SettingsStore _settings;
    private readonly DirectorySettings _initial;
    private readonly TextBox _modPath = new() { Name = "TModPath" };
    private readonly TextBox _vanillaPath = new() { Name = "VanillaPath" };
    private const string ModGame = "tModLoader";
    private const string VanillaGame = "原版 Terraria";
    private readonly ComboBox _game = new() { DropDownStyle = ComboBoxStyle.DropDownList, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly DataGridView _grid = new();
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Button _locate = new() { Text = "定位角色文件" };
    private readonly Button _copy = new() { Text = "复制选中角色" };
    private readonly Button _import = new() { Text = "导入外部角色" };
    private readonly Button _toVanilla = new() { Text = "传到原版" };
    private readonly Button _toMod = new() { Text = "传到 tModLoader" };
    private readonly Button _delete = new() { Text = "删除选中角色" };
    private bool _loaded;
    private bool _otherReady;
    internal bool Busy { get; private set; }

    private bool IsVanilla => _game.SelectedIndex == 1;
    private TextBox ActivePath => IsVanilla ? _vanillaPath : _modPath;
    private string CurrentFolder => ActivePath.Text.Trim();
    private string OtherFolder => (IsVanilla ? _modPath : _vanillaPath).Text.Trim();
    private string CurrentGame => IsVanilla ? VanillaGame : ModGame;
    private string OtherGame => IsVanilla ? ModGame : VanillaGame;
    private CharacterFilePair? Selected => _grid.SelectedRows.Count == 1 ? _grid.SelectedRows[0].Tag as CharacterFilePair : null;

    public MainForm() : this(SettingsStore.Default, new CharacterFileService()) { }

    internal MainForm(SettingsStore settings, CharacterFileService service)
    {
        _service = service;
        _settings = settings;
        _initial = settings.Load();
        Text = "Terraria 角色复制工具";
        Font = new Font("Microsoft YaHei UI", 9F);
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(1060, 550);
        Size = new Size(1160, 760);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        var paths = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2 };
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        paths.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        paths.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        paths.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        layout.Controls.Add(paths, 0, 0);
        _modPath.Text = _initial.TModLoader;
        _vanillaPath.Text = _initial.Vanilla;
        AddFolder(paths, 0, ModGame, _modPath);
        AddFolder(paths, 1, VanillaGame, _vanillaPath);

        var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1 };
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        toolbar.Controls.Add(new Label { Text = "当前浏览目录：", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _game.Items.AddRange([ModGame, VanillaGame]);
        toolbar.Controls.Add(_game, 1, 0);
        toolbar.Controls.Add(new Label { Text = "切换目录查看角色。互传只复制 .plr，保留源角色。", AutoSize = true,
            Anchor = AnchorStyles.Left, ForeColor = Color.DimGray }, 2, 0);
        AddButton(toolbar, 3, new Button { Text = "刷新列表" }, RefreshCharactersAsync);
        layout.Controls.Add(toolbar, 0, 1);
        layout.Controls.Add(new Label
        {
            Text = "双击角色文件可在资源管理器中定位。复制和删除会一起处理同名 .plr 与 .tplr。",
            ForeColor = Color.DimGray, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
        }, 0, 2);

        ConfigureGrid();
        layout.Controls.Add(_grid, 0, 3);
        var actions = Bar(116, 116, 116, 100, 145, 125);
        actions.Controls.Add(_status, 0, 0);
        AddButton(actions, 1, _locate, () => { LocateFile(); return Task.CompletedTask; });
        AddButton(actions, 2, _import, ImportCharacter);
        AddButton(actions, 3, _copy, CopyCharacter);
        AddButton(actions, 4, _toVanilla, TransferCharacter);
        AddButton(actions, 5, _toMod, TransferCharacter);
        AddButton(actions, 6, _delete, DeleteCharacter);
        layout.Controls.Add(actions, 0, 4);

        _game.SelectedIndex = _initial.ShowVanilla ? 1 : 0;
        UpdateActions();
        _game.SelectedIndexChanged += async (_, _) => await RefreshCharactersAsync();
        Load += async (_, _) => await RefreshCharactersAsync();
        FormClosing += (_, e) =>
        {
            if (Busy) { e.Cancel = true; return; }
            SaveDirectories();
        };
    }

    private static TableLayoutPanel Bar(params int[] widths)
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = widths.Length + 1, RowCount = 1 };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var width in widths)
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
        return bar;
    }

    private static void AddButton(TableLayoutPanel bar, int column, Button button, Func<Task> action)
    {
        button.Dock = DockStyle.Fill;
        button.Click += async (_, _) => await action();
        bar.Controls.Add(button, column, 0);
    }

    private void AddFolder(TableLayoutPanel panel, int row, string game, TextBox path)
    {
        panel.Controls.Add(new Label { Text = game == ModGame ? "tModLoader 目录：" : "原版目录：",
            AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        path.PlaceholderText = "输入 Players 目录，按回车加载";
        path.TextChanged += async (_, _) =>
        {
            if (path == ActivePath)
            {
                _loaded = false;
                _grid.Rows.Clear();
                _status.Text = "按回车或点击“刷新列表”加载目录。";
            }
            else
            {
                _otherReady = false;
                UpdateActions();
                var other = OtherFolder;
                var valid = await Task.Run(() => Directory.Exists(other));
                if (IsDisposed || path == ActivePath || other != OtherFolder) return;
                _otherReady = valid;
            }
            UpdateActions();
        };
        path.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            if (path == ActivePath) await RefreshCharactersAsync();
            else _game.SelectedIndex = row;
        };
        panel.Controls.Add(path, 1, row);
        var browse = new Button { Text = "浏览…", Dock = DockStyle.Fill, AccessibleName = "浏览 " + game + " 目录" };
        browse.Click += async (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = $"选择 {game} 的 Players 目录",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(path.Text.Trim()) ? path.Text.Trim() : string.Empty
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            path.Text = dialog.SelectedPath;
            if (path == ActivePath) await RefreshCharactersAsync();
        };
        panel.Controls.Add(browse, 2, row);
    }

    private void SaveDirectories()
    {
        var settings = new DirectorySettings(_modPath.Text.Trim(), _vanillaPath.Text.Trim(), IsVanilla);
        if (settings == _initial) return;
        try { _settings.Save(settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "无法保存目录设置，请检查程序目录与本地应用数据目录的写入权限。", "保存设置失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.MultiSelect = false;
        _grid.AllowUserToOrderColumns = false;
        _grid.AllowUserToAddRows = _grid.AllowUserToDeleteRows = _grid.AllowUserToResizeRows = false;
        _grid.RowHeadersVisible = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.BackgroundColor = SystemColors.Window;
        _grid.BorderStyle = BorderStyle.FixedSingle;
        foreach (var (key, label) in new[] { ("Player", "角色名"), ("Base", "角色文件名"),
            ("Plr", ".plr"), ("Tplr", ".tplr"), ("Status", "状态") })
        {
            var column = new DataGridViewTextBoxColumn
            {
                Name = key, HeaderText = label, SortMode = DataGridViewColumnSortMode.NotSortable
            };
            if (key is "Base" or "Player")
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            else
            {
                column.Width = 130;
                column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            _grid.Columns.Add(column);
        }
        _grid.SelectionChanged += (_, _) => UpdateActions();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) LocateFile(); };
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        if (Busy) return;
        Busy = true;
        Controls[0].Enabled = false;
        UseWaitCursor = true;
        try { await action(); }
        finally
        {
            Busy = false;
            UseWaitCursor = false;
            Controls[0].Enabled = true;
            UpdateActions();
        }
    }

    private Task RefreshCharactersAsync() => RunBusyAsync(() => ReloadAsync());

    private async Task ReloadAsync(string? selectBaseName = null, string? success = null)
    {
        _loaded = false;
        _grid.Rows.Clear();
        _status.Text = "正在读取角色列表…";
        var folder = CurrentFolder;
        var other = OtherFolder;
        try
        {
            var (pairs, otherReady) = await Task.Run(() => (_service.Scan(folder), Directory.Exists(other)));
            _otherReady = otherReady;
            foreach (var pair in pairs)
            {
                var status = pair.ReadError is not null ? "无法读取" : !pair.HasPlayerFile ? "缺少 .plr" : "可复制";
                var row = _grid.Rows[_grid.Rows.Add(pair.PlayerName ?? "—", pair.BaseName,
                    pair.HasPlayerFile ? "已找到" : "缺失", pair.HasModFile ? "已找到" : "—", status)];
                row.Tag = pair;
                if (pair.ReadError is { } error)
                    row.Cells["Status"].ToolTipText = AppErrors.Describe(error);
                if (pair.BaseName.Equals(selectBaseName, StringComparison.OrdinalIgnoreCase))
                    _grid.CurrentCell = row.Cells[0];
            }
            _loaded = true;
            _status.Text = success ?? (pairs.Count == 0 ? "当前目录为空，可导入外部角色。" : $"当前为 {CurrentGame}，共 {pairs.Count} 个文件组。");
        }
        catch (Exception ex) when (AppErrors.IsExpected(ex))
        {
            _status.Text = AppErrors.Describe(ex);
        }
    }

    private void UpdateActions()
    {
        var source = Selected;
        _locate.Enabled = _loaded && source is not null;
        _delete.Enabled = _loaded && source is { CanDelete: true };
        _import.Enabled = _loaded;
        _copy.Enabled = _loaded && source is { PlayerName: not null, ReadError: null };
        var canTransfer = _copy.Enabled && _otherReady &&
            !Path.TrimEndingDirectorySeparator(Path.GetFullPath(CurrentFolder)).Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(OtherFolder)), StringComparison.OrdinalIgnoreCase);
        _toMod.Enabled = canTransfer && IsVanilla;
        _toVanilla.Enabled = canTransfer && !IsVanilla;
    }

    private async Task DeleteCharacter()
    {
        if (!_loaded || Selected is not { } source) return;
        using var dialog = new DeleteDialog(CurrentGame, CurrentFolder, source);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var folder = CurrentFolder;
        await RunBusyAsync(async () =>
        {
            try
            {
                await Task.Run(() => _service.DeleteCharacter(source, folder));
                await ReloadAsync(success: $"已将“{source.BaseName}”移到 {CharacterFileService.TrashFolder}。");
            }
            catch (Exception ex) when (AppErrors.IsExpected(ex))
            {
                await ReloadAsync();
                MessageBox.Show(this, AppErrors.Describe(ex), "删除失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            _grid.ClearSelection();
        });
    }

    private async Task CopyCharacter()
    {
        if (Selected is not { PlayerName: not null } source) return;
        var folder = CurrentFolder;
        if (NameDialog.TryShow(this, source.PlayerName, out var name))
            await RunOperationAsync("复制", () => _service.CopyCharacter(source, name, folder));
    }

    private async Task TransferCharacter()
    {
        if (Selected is not { PlayerName: not null } source) return;
        var folder = CurrentFolder;
        var destination = OtherFolder;
        await RunOperationAsync("传输", () => _service.TransferCharacter(source, destination, folder), transfer: true);
    }

    private async Task ImportCharacter()
    {
        using var dialog = new ExternalImportDialog(CurrentGame, CurrentFolder, _service);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.Imported is { } result)
            await RunBusyAsync(() => ReloadAsync(result.NewBaseName, $"已导入 {result.NewBaseName}。"));
    }

    private Task RunOperationAsync(string action, Func<CopyResult> operation, bool transfer = false) => RunBusyAsync(async () =>
    {
        try
        {
            var result = await Task.Run(operation);
            if (transfer)
                _status.Text = $"已将 {result.NewBaseName}.plr 复制到 {OtherGame}。" +
                    (IsVanilla ? "旧版可能无法读取新版存档。" : string.Empty);
            else
                await ReloadAsync(result.NewBaseName, $"已复制为 {result.NewBaseName}。");
        }
        catch (Exception ex) when (AppErrors.IsExpected(ex))
        {
            MessageBox.Show(this, AppErrors.Describe(ex), action + "失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    });

    private void LocateFile()
    {
        var source = Selected;
        var path = _grid.CurrentCell?.OwningColumn.Name == "Tplr" && source?.TplrPath is not null
            ? source.TplrPath : source?.PlrPath ?? source?.TplrPath;
        if (path is null || !File.Exists(path))
        {
            _status.Text = "找不到所选文件，请刷新列表。";
            return;
        }
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Win32Exception) { _status.Text = "无法启动资源管理器，请检查系统设置。"; }
    }
}
