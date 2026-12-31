using TModCopy.Core;

namespace TModCopy.App;

internal sealed class DeleteDialog : Form
{
    public DeleteDialog(string game, string directory, CharacterFilePair character)
    {
        Text = "确认删除角色";
        Font = new Font("Microsoft YaHei UI", 9F);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ShowInTaskbar = MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(540, 256);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = $"从 {game} 删除“{character.PlayerName ?? character.BaseName}”的以下文件？",
            Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false
        }, 0, 0);
        layout.Controls.Add(new TextBox
        {
            Multiline = true, ReadOnly = true, TabStop = false, ScrollBars = ScrollBars.Both, WordWrap = false,
            Dock = DockStyle.Fill, BackColor = SystemColors.Window,
            Text = Path.GetFullPath(directory) + Environment.NewLine + string.Join(Environment.NewLine, character.Files.Select(Path.GetFileName))
        }, 0, 1);
        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Text = $"文件会移到当前目录的 {CharacterFileService.TrashFolder} 子文件夹，" +
                (character.PlayerName is null ? "恢复时请手动移回原目录。" : "可通过“导入外部角色”恢复。") + "地图和备份会保留。"
        }, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var cancel = new Button { Text = "取消", DialogResult = DialogResult.Cancel, Size = new Size(95, 32) };
        var delete = new Button { Text = "确认删除", DialogResult = DialogResult.OK, Size = new Size(95, 32) };
        actions.Controls.Add(cancel);
        actions.Controls.Add(delete);
        layout.Controls.Add(actions, 0, 3);
        AcceptButton = CancelButton = cancel;
        Shown += (_, _) => cancel.Focus();
    }
}
