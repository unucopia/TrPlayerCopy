using TModCopy.Core;

namespace TModCopy.App;

internal sealed class ExternalImportDialog : Form
{
    private readonly CharacterFileService _service;
    private readonly string _destination;
    private readonly TextBox _plr = new() { Name = "PlrFile" };
    private readonly TextBox _tplr = new() { Name = "TplrFile" };
    private readonly TextBox _name = new() { Name = "NewName", PlaceholderText = "留空保留游戏内原名和文件名" };
    private readonly Label _hint = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Button _import = new() { Text = "导入", Enabled = false, Dock = DockStyle.Fill };
    private readonly Button _clear = new() { Text = "清除", Enabled = false, Dock = DockStyle.Fill };
    public CopyResult? Imported { get; private set; }
    internal bool Busy { get; private set; }

    public ExternalImportDialog(string game, string destination, CharacterFileService service)
    {
        _service = service;
        _destination = destination;
        Text = "导入外部角色  ·  " + game;
        Font = new Font("Microsoft YaHei UI", 9F);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        ClientSize = new Size(760, 275);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = $"导入到 {game}：{destination}", AutoEllipsis = true, UseMnemonic = false,
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var files = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        files.Controls.Add(FilePicker(_plr, ".plr", "角色本体 .plr  ·  必选"), 0, 0);
        files.Controls.Add(FilePicker(_tplr, ".tplr", "模组数据 .tplr  ·  可选"), 1, 0);
        layout.Controls.Add(files, 0, 1);

        var rename = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2 };
        rename.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        rename.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rename.Controls.Add(new Label { Text = "导入后角色名", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _name.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        rename.Controls.Add(_name, 1, 0);
        layout.Controls.Add(rename, 0, 2);

        var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3 };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        _hint.Text = game == "tModLoader" ? "选择或拖入文件。文件仅在本机复制。" : "原版游戏只读取 .plr。";
        _hint.UseMnemonic = false;
        _hint.ForeColor = Color.DimGray;
        buttons.Controls.Add(_hint, 0, 0);
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Dock = DockStyle.Fill };
        buttons.Controls.Add(cancel, 1, 0);
        buttons.Controls.Add(_import, 2, 0);
        layout.Controls.Add(buttons, 0, 3);
        _import.Click += async (_, _) => await ImportAsync();
        _clear.Click += (_, _) => _tplr.Clear();
        _tplr.TextChanged += (_, _) => _clear.Enabled = _tplr.Text.Length > 0;
        AcceptButton = _import;
        CancelButton = cancel;
        FormClosing += (_, e) => { if (Busy) e.Cancel = true; };
    }

    private GroupBox FilePicker(TextBox path, string extension, string title)
    {
        var box = new GroupBox { Text = title, Dock = DockStyle.Fill, Padding = new Padding(10) };
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, path == _tplr ? 58 : 0));
        path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        path.ReadOnly = true;
        path.BackColor = SystemColors.Window;
        path.PlaceholderText = "可拖入 " + extension + " 文件";
        panel.Controls.Add(path, 0, 0);
        var choose = new Button { Text = "选择文件", AccessibleName = $"选择 {extension} 文件", Anchor = AnchorStyles.Left | AnchorStyles.Right, Height = 32 };
        choose.Click += async (_, _) =>
        {
            using var picker = new OpenFileDialog
            {
                Title = title, Filter = $"角色文件 (*{extension})|*{extension}", CheckFileExists = true,
                RestoreDirectory = true, InitialDirectory = Path.GetDirectoryName(_plr.Text) ?? string.Empty
            };
            if (picker.ShowDialog(this) == DialogResult.OK)
                await SelectFileAsync(path, extension, picker.FileName);
        };
        panel.Controls.Add(choose, 1, 0);
        if (path == _tplr)
        {
            _clear.Dock = DockStyle.None;
            _clear.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _clear.Height = 32;
            panel.Controls.Add(_clear, 2, 0);
        }
        box.Controls.Add(panel);
        string? DroppedPath(DragEventArgs e) => !Busy && (e.AllowedEffect & DragDropEffects.Copy) != 0 &&
            e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths &&
            string.Equals(Path.GetExtension(paths[0]), extension, StringComparison.OrdinalIgnoreCase) ? paths[0] : null;

        void RegisterDrop(Control control)
        {
            // OLE delivers the event to the child window directly under the cursor.
            control.AllowDrop = true;
            control.DragEnter += (_, e) => e.Effect = DroppedPath(e) is null ? DragDropEffects.None : DragDropEffects.Copy;
            control.DragDrop += async (_, e) =>
            {
                if (DroppedPath(e) is { } file) await SelectFileAsync(path, extension, file);
            };
            foreach (Control child in control.Controls) RegisterDrop(child);
        }
        RegisterDrop(box);
        return box;
    }

    private async Task RunBusyAsync(string title, Func<Task> operation)
    {
        if (Busy) return;
        Busy = true;
        Controls[0].Enabled = false;
        UseWaitCursor = true;
        try { await operation(); }
        catch (Exception ex) when (AppErrors.IsExpected(ex))
        {
            MessageBox.Show(this, AppErrors.Describe(ex), title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            UseWaitCursor = false;
            Controls[0].Enabled = true;
            Busy = false;
        }
    }

    private Task SelectFileAsync(TextBox target, string extension, string file) => RunBusyAsync("选择文件失败", async () =>
    {
        var player = target == _plr;
        var name = await Task.Run(() =>
        {
            if (!File.Exists(file) || !string.Equals(Path.GetExtension(file), extension, StringComparison.OrdinalIgnoreCase))
                throw new CharacterFileException($"请选择有效的 {extension} 文件。");
            return player ? PlayerFileFormat.ReadPlayerName(PlayerFileFormat.ReadFile(file)) : null;
        });
        if (player)
        {
            if (_plr.Text.Length > 0 && !_plr.Text.Equals(file, StringComparison.OrdinalIgnoreCase))
            {
                _tplr.Clear();
                _name.Clear();
            }
            _hint.Text = $"游戏内原名：{name}";
            _import.Enabled = true;
        }
        target.Text = file;
        target.SelectionStart = file.Length;
        target.ScrollToCaret();
    });

    private async Task ImportAsync()
    {
        if (Busy) return;
        var file = _plr.Text;
        var name = _name.Text;
        var companion = _tplr.Text.Length > 0 ? _tplr.Text : null;
        if (companion is not null && !string.Equals(Path.GetFileNameWithoutExtension(companion),
            Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase) &&
            MessageBox.Show(this, "两个文件的名称不同。确认它们来自同一个角色并一起导入吗？", "核对角色文件",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        await RunBusyAsync("导入失败", async () =>
        {
            Imported = await Task.Run(() => _service.ImportCharacter(file, companion, _destination, name));
        });
        if (Imported is not null) DialogResult = DialogResult.OK;
    }
}
