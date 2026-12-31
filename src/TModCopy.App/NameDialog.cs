using TModCopy.Core;
using System.Text;

namespace TModCopy.App;

internal sealed class NameDialog : Form
{
    private readonly TextBox _nameTextBox = new();

    private NameDialog(string oldName)
    {
        Text = "输入复制后的角色名";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(450, 165);
        Font = new Font("Microsoft YaHei UI", 9F);

        var label = new Label
        {
            AutoSize = false,
            Text = $"源角色：{oldName}\n新名字同时用于游戏内角色名和文件名，最多 20 个字符。",
            UseMnemonic = false,
            Location = new Point(16, 14),
            Size = new Size(415, 44),
        };
        Controls.Add(label);

        _nameTextBox.Location = new Point(16, 66);
        _nameTextBox.Size = new Size(415, 27);
        _nameTextBox.Text = oldName.EnumerateRunes().Count() <= CharacterName.MaxLength - 3 ? oldName + " 副本" : string.Empty;
        _nameTextBox.SelectAll();
        Controls.Add(_nameTextBox);

        var okButton = new Button
        {
            Text = "确定",
            Location = new Point(255, 112),
            Size = new Size(82, 30),
        };
        okButton.Click += (_, _) =>
        {
            try
            {
                CharacterFileService.ValidateCharacterName(_nameTextBox.Text);
                DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, AppErrors.Describe(ex), "请检查角色名", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _nameTextBox.Focus();
            }
        };
        var cancelButton = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(349, 112),
            Size = new Size(82, 30),
        };
        Controls.Add(okButton);
        Controls.Add(cancelButton);
        AcceptButton = okButton;
        CancelButton = cancelButton;
    }

    public static bool TryShow(IWin32Window owner, string oldName, out string newName)
    {
        using var dialog = new NameDialog(oldName);
        if (dialog.ShowDialog(owner) == DialogResult.OK)
        {
            newName = dialog._nameTextBox.Text;
            return true;
        }

        newName = string.Empty;
        return false;
    }
}
