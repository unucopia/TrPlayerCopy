using System.Reflection;
using TModCopy.App;
using TModCopy.Core;

internal static class Program
{
    private static int _passed;

    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        Control.CheckForIllegalCrossThreadCalls = true;
        // Keep the WinForms synchronization context installed for every async continuation.
        using var context = new ApplicationContext();
        Exception? failure = null;
        void RunChecks(object? sender, EventArgs e)
        {
            Application.Idle -= RunChecks;
            try { ExerciseForms(args); }
            catch (Exception ex) { failure = ex; }
            finally { context.ExitThread(); }
        }
        Application.Idle += RunChecks;
        Application.Run(context);
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static void ExerciseForms(string[] args)
    {
        var root = Directory.CreateTempSubdirectory("TModCopy-UI-");
        try
        {
            var mod = root.CreateSubdirectory("tModLoader").FullName;
            var vanilla = root.CreateSubdirectory("Vanilla").FullName;
            var external = Path.Combine(root.FullName, "Archer.plr");
            var companion = Path.ChangeExtension(external, ".tplr");
            PlayerFixture.WriteSyntheticPlayer(external, "游侠", [1, 2, 3]);
            File.WriteAllBytes(companion, [7, 8, 9]);
            PlayerFixture.WriteSyntheticPlayer(Path.Combine(mod, "Test.plr"), "探险家", [7]);
            File.WriteAllBytes(Path.Combine(mod, "Test.tplr"), [9]);
            var settings = new SettingsStore(Path.Combine(root.FullName, "portable"), Path.Combine(root.FullName, "local"));
            var initial = new DirectorySettings(mod, vanilla, false);
            CheckSettings(root, initial);
            settings.Save(initial);

            var uiThread = Environment.CurrentManagedThreadId;
            using var release = new ManualResetEventSlim(false);
            using var started = new ManualResetEventSlim(false);
            var operations = 0;
            var service = new CharacterFileService(process =>
            {
                if (uiThread == Environment.CurrentManagedThreadId) throw new Exception("Operation ran on the UI thread");
                if (process == "Terraria") Interlocked.Increment(ref operations);
                started.Set();
                if (!release.Wait(TimeSpan.FromSeconds(8))) throw new TimeoutException("UI did not release worker");
                return false;
            });
            using var form = new MainForm(settings, service);
            form.Show();
            void Ready() => WaitUntil(() => !form.Busy);
            Ready();
            var controls = Children(form).ToArray();
            var grid = controls.OfType<DataGridView>().Single();
            var modPath = controls.OfType<TextBox>().Single(c => c.Name == "TModPath");
            var vanillaPath = controls.OfType<TextBox>().Single(c => c.Name == "VanillaPath");
            var toVanilla = controls.OfType<Button>().Single(b => b.Text == "传到原版");
            var toMod = controls.OfType<Button>().Single(b => b.Text == "传到 tModLoader");
            var delete = controls.OfType<Button>().Single(b => b.Text == "删除选中角色");
            var game = controls.OfType<ComboBox>().Single();
            Check(game.DropDownStyle == ComboBoxStyle.DropDownList && game.Text == "tModLoader" &&
                !controls.OfType<RadioButton>().Any(), "Classic folder selector");
            Check(grid.BorderStyle == BorderStyle.FixedSingle && grid.EnableHeadersVisualStyles, "Native table appearance");
            Check(!grid.AllowUserToOrderColumns && grid.Columns.Cast<DataGridViewColumn>().All(c =>
                c.SortMode == DataGridViewColumnSortMode.NotSortable), "Sorting and column reordering disabled");
            var normalSize = form.Size;
            form.Size = form.MinimumSize;
            CheckLayout(form);
            form.Size = normalSize;
            CheckLayout(form);
            Check(controls.All(c => c.Text != "打开角色目录"), "Redundant action removed");
            Check(grid.Rows.Count == 1 && grid.Rows[0].Cells["Status"].Value?.ToString() == "可复制", "Simple status");
            Check(toVanilla.Enabled && !toMod.Enabled, "Mod to vanilla ready");
            toVanilla.PerformClick();
            WaitUntil(() => started.IsSet);
            Check(form.Busy && !toVanilla.Enabled && !delete.Enabled && !game.Enabled && !modPath.Enabled, "Busy operation locks conflicting controls");
            toVanilla.PerformClick();
            var responded = false;
            form.BeginInvoke(() => responded = true);
            WaitUntil(() => responded);
            release.Set();
            Ready();
            Check(operations == 1 && toVanilla.Enabled && game.Enabled, "UI remained responsive and rejected repeat clicks");
            Check(File.Exists(Path.Combine(vanilla, "Test.plr")) && !File.Exists(Path.Combine(vanilla, "Test.tplr")), "Mod to vanilla only plr");
            game.SelectedItem = "原版 Terraria";
            Ready();
            Check(grid.Rows.Count == 1 && toMod.Enabled && !toVanilla.Enabled, "Switched to vanilla");
            vanillaPath.Text = root.FullName;
            Check(grid.Rows.Count == 0 && !toMod.Enabled && !toVanilla.Enabled && !delete.Enabled && modPath.Text == mod, "Path edits invalidate stale selection");
            vanillaPath.Text = vanilla;
            controls.OfType<Button>().Single(b => b.Text == "刷新列表").PerformClick();
            Ready();
            var import = controls.OfType<Button>().Single(b => b.Text == "导入外部角色");
            void UseImport(bool includeMod, string rename)
            {
                Exception? failure = null;
                form.BeginInvoke(() =>
                {
                    var dialog = Application.OpenForms.OfType<ExternalImportDialog>().Single();
                    try
                    {
                        var parts = Children(dialog).ToArray();
                        var files = parts.OfType<GroupBox>().OrderBy(c => c.Left).ToArray();
                        var accept = parts.OfType<Button>().Single(b => b.Text == "导入");
                        Check(!accept.Enabled && files[0].Text.Contains(".plr") && files[1].Text.Contains(".tplr"), "Required and optional pickers");
                        Check(files[0].Right <= files[1].Left && files[0].Top == files[1].Top, "Pickers side by side");
                        CheckLayout(dialog);
                        var modField = Children(files[1]).OfType<TextBox>().Single();
                        var playerField = Children(files[0]).OfType<TextBox>().Single();
                        foreach (var box in files)
                        {
                            var valid = box == files[0] ? external : companion;
                            var field = box == files[0] ? playerField : modField;
                            foreach (var target in Children(box).Prepend(box))
                            {
                                Check(target.AllowDrop && target.IsHandleCreated, $"Drop enabled on {target.GetType().Name}");
                                Check(DragEnter(target, valid.ToUpperInvariant()) == DragDropEffects.Copy, "Accept extension in either case");
                                Check(DragEnter(target, valid + ".bak") == DragDropEffects.None &&
                                    DragEnter(target, external, companion) == DragDropEffects.None, "Reject backups and multiple files");
                                if (!includeMod) continue;
                                field.Clear();
                                Drop(target, valid);
                                Check(field.Text == valid, $"File accepted by {target.GetType().Name} {target.Text}");
                            }
                        }
                        if (!includeMod)
                        {
                            Check(DragEnter(playerField, companion) == DragDropEffects.None && DragEnter(modField, external) == DragDropEffects.None,
                                "Reject the wrong file type over each nested input");
                        }
                        Drop(modField, companion);
                        Check(modField.Text == companion, "Drop on the mod TextBox must populate the field");
                        if (!includeMod) Check(!accept.Enabled, "Mod data alone cannot import");
                        Drop(playerField, external);
                        Check(playerField.Text == external, "Drop on the player TextBox must populate the field");
                        Check(parts.OfType<Label>().Any(l => l.Text == "游戏内原名：游侠"), "Original name preview");
                        Check(accept.Enabled, "Player file enables import");
                        if (!includeMod) parts.OfType<Button>().Single(b => b.Text == "清除").PerformClick();
                        parts.OfType<TextBox>().Single(t => t.Name == "NewName").Text = rename;
                        if (includeMod && args.Contains("--images")) Capture(dialog, "Import.png");
                        accept.PerformClick();
                    }
                    catch (Exception ex) { failure = ex; dialog.Close(); }
                });
                import.PerformClick();
                if (failure is not null) throw failure;
                Ready();
            }
            UseImport(false, "");
            Check(File.Exists(Path.Combine(vanilla, "Archer.plr")) && !File.Exists(Path.Combine(vanilla, "Archer.tplr")), "Import without mod file");
            Check(grid.SelectedRows[0].Cells["Player"].Value?.ToString() == "游侠", "Original internal name preserved and selected");
            toMod.PerformClick();
            Ready();
            Check(File.Exists(Path.Combine(mod, "Archer.plr")) && !File.Exists(Path.Combine(mod, "Archer.tplr")), "Vanilla to mod only plr");
            game.SelectedItem = "tModLoader";
            Ready();
            UseImport(true, "林中游侠");
            Check(PlayerFileFormat.ReadPlayerName(File.ReadAllBytes(Path.Combine(mod, "林中游侠.plr"))) == "林中游侠", "Renamed import");
            Check(File.ReadAllBytes(Path.Combine(mod, "林中游侠.tplr")).SequenceEqual(File.ReadAllBytes(companion)), "Imported mod file");
            Check(grid.Rows.Count == 3 && vanillaPath.Text == vanilla && modPath.Text == mod, "Independent directories");
            if (args.Contains("--images")) Capture(form, "Main.png");
            form.BeginInvoke(() =>
            {
                var dialog = Application.OpenForms.OfType<NameDialog>().Single();
                Children(dialog).OfType<TextBox>().Single().Text = "测试副本";
                ((Button)dialog.AcceptButton!).PerformClick();
            });
            controls.OfType<Button>().Single(b => b.Text == "复制选中角色").PerformClick();
            Ready();
            Check(File.Exists(Path.Combine(mod, "测试副本.plr")) && File.Exists(Path.Combine(mod, "测试副本.tplr")), "Existing copy dialog keeps pair");
            void UseDelete(bool confirm, string folder, params string[] expectedFiles)
            {
                Check(delete.Enabled, "Deletion available only for selected group");
                Exception? failure = null;
                form.BeginInvoke(() =>
                {
                    var dialog = Application.OpenForms.OfType<DeleteDialog>().Single();
                    try
                    {
                        CheckLayout(dialog);
                        var list = Children(dialog).OfType<TextBox>().Single();
                        Check(list.ReadOnly && list.Lines.SequenceEqual(new[] { folder }.Concat(expectedFiles)), "Exact deletion scope shown");
                        Check(dialog.AcceptButton == dialog.CancelButton && ((Button)dialog.CancelButton!).Text == "取消", "Cancel is the default");
                        if (expectedFiles.Contains("Damaged.plr"))
                            Check(Children(dialog).OfType<Label>().Any(l => l.Text.Contains("手动移回")), "Explain manual recovery for damaged files");
                        Children(dialog).OfType<Button>().Single(b => b.Text == (confirm ? "确认删除" : "取消")).PerformClick();
                    }
                    catch (Exception ex) { failure = ex; dialog.Close(); }
                });
                delete.PerformClick();
                if (failure is not null) throw failure;
                Ready();
            }
            UseDelete(false, mod, "测试副本.plr", "测试副本.tplr");
            Check(File.Exists(Path.Combine(mod, "测试副本.plr")) && File.Exists(Path.Combine(mod, "测试副本.tplr")) &&
                !Directory.Exists(Path.Combine(mod, CharacterFileService.TrashFolder)), "Cancel has no side effects");
            UseDelete(true, mod, "测试副本.plr", "测试副本.tplr");
            Check(grid.Rows.Count == 3 && !delete.Enabled && !File.Exists(Path.Combine(mod, "测试副本.plr")) &&
                !File.Exists(Path.Combine(mod, "测试副本.tplr")), "Delete pair then clear selection");
            game.SelectedItem = "原版 Terraria";
            Ready();
            grid.CurrentCell = grid.Rows.Cast<DataGridViewRow>().Single(r => r.Cells["Base"].Value?.ToString() == "Test").Cells[0];
            UseDelete(true, vanilla, "Test.plr");
            Check(!File.Exists(Path.Combine(vanilla, "Test.plr")) && File.Exists(Path.Combine(mod, "Test.plr")) &&
                File.Exists(Path.Combine(mod, "Test.tplr")), "Vanilla delete leaves mod pair intact");
            var refresh = controls.OfType<Button>().Single(b => b.Text == "刷新列表");
            var copy = controls.OfType<Button>().Single(b => b.Text == "复制选中角色");
            var locate = controls.OfType<Button>().Single(b => b.Text == "定位角色文件");
            void SelectAfterRefresh(string baseName)
            {
                refresh.PerformClick();
                Ready();
                grid.CurrentCell = grid.Rows.Cast<DataGridViewRow>().Single(r => r.Cells["Base"].Value?.ToString() == baseName).Cells[0];
            }
            var lockedMod = Path.Combine(vanilla, "Archer.tplr");
            using (File.Open(lockedMod, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                SelectAfterRefresh("Archer");
                Check(grid.CurrentRow!.Cells["Status"].Value?.ToString() == "无法读取" &&
                    grid.CurrentRow.Cells["Status"].ToolTipText.Contains("占用"), "Locked companion is not shown as copyable");
                Check(locate.Enabled && !copy.Enabled && !toMod.Enabled && !delete.Enabled, "Locked pair allows locating only");
            }
            SelectAfterRefresh("Archer");
            Check(copy.Enabled && toMod.Enabled && delete.Enabled, "Refresh after unlocking restores operations");
            PlayerFixture.WriteSyntheticPlayer(Path.Combine(vanilla, "Future.plr"), "未来", [5], 327);
            SelectAfterRefresh("Future");
            Check(locate.Enabled && !copy.Enabled && !toMod.Enabled && !delete.Enabled &&
                grid.CurrentRow!.Cells["Status"].ToolTipText.Contains("326"), "Unsupported version remains protected");
            File.WriteAllBytes(Path.Combine(vanilla, "Damaged.plr"), [1, 2, 3]);
            File.WriteAllBytes(Path.Combine(vanilla, "Damaged.tplr"), [4, 5, 6]);
            SelectAfterRefresh("Damaged");
            Check(locate.Enabled && !copy.Enabled && !toMod.Enabled && delete.Enabled &&
                grid.CurrentRow!.Cells["Status"].Value?.ToString() == "无法读取", "Damaged pair offers recovery without copy or transfer");
            UseDelete(false, vanilla, "Damaged.plr", "Damaged.tplr");
            Check(File.Exists(Path.Combine(vanilla, "Damaged.plr")) && File.Exists(Path.Combine(vanilla, "Damaged.tplr")),
                "Cancelling removal keeps both damaged files");
            UseDelete(true, vanilla, "Damaged.plr", "Damaged.tplr");
            Check(!File.Exists(Path.Combine(vanilla, "Damaged.plr")) && !File.Exists(Path.Combine(vanilla, "Damaged.tplr")) &&
                File.Exists(Path.Combine(vanilla, "Future.plr")), "Confirmed removal affects only the damaged pair");
            CheckLayout(form);
            form.Close();
            Check(settings.Load() == new DirectorySettings(mod, vanilla, true), "Selection persisted");
            Console.WriteLine($"All {_passed} WinForms checks passed.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static IEnumerable<Control> Children(Control parent) =>
        parent.Controls.Cast<Control>().SelectMany(child => Children(child).Prepend(child));

    private static void CheckLayout(Form form)
    {
        foreach (var c in Children(form).Where(c => c is ButtonBase or TextBox or GroupBox or ComboBox))
        {
            var visible = c.Visible && c.Parent!.ClientRectangle.Contains(c.Bounds);
            var needed = c is TextBox ? Size.Empty : TextRenderer.MeasureText(c.Text, c.Font);
            var left = c is ComboBox ? 18 : 0;
            if (!visible || c.Width < needed.Width + left || c.Height < Math.Max(needed.Height, c.Font.Height))
                throw new InvalidOperationException($"Control clipped: {c.Name} {c.GetType().Name}, size {c.Size}, needs {needed}, visible {visible}");
        }
        _passed++;
    }

    private static void WaitUntil(Func<bool> ready)
    {
        var deadline = Environment.TickCount64 + 10000;
        do
        {
            Application.DoEvents();
            if (ready()) return;
            Thread.Sleep(5);
        } while (Environment.TickCount64 < deadline);
        throw new TimeoutException("Timed out waiting for the WinForms operation");
    }

    private static DragDropEffects DragEnter(Control target, params string[] paths)
    {
        var drag = new DragEventArgs(new DataObject(DataFormats.FileDrop, paths), 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
        typeof(Control).GetMethod("OnDragEnter", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [drag]);
        return drag.Effect;
    }

    private static void Drop(Control target, string file)
    {
        Check(target.AllowDrop && DragEnter(target, file) == DragDropEffects.Copy, "Control accepts the dropped file");
        var dialog = (ExternalImportDialog)target.FindForm()!;
        var data = new DataObject(DataFormats.FileDrop, new[] { file });
        var drag = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy);
        typeof(Control).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [drag]);
        WaitUntil(() => !dialog.Busy);
    }

    private static void CheckSettings(DirectoryInfo root, DirectorySettings first)
    {
        var portable = root.CreateSubdirectory("settings-program").FullName;
        var local = root.CreateSubdirectory("settings-local").FullName;
        var previous = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        try
        {
            Environment.SetEnvironmentVariable("LOCALAPPDATA", local);
            Check(SettingsStore.LocalDirectory == Path.Combine(local, "TModCopy"), "Process-local settings and logs stay in the isolated folder");
        }
        finally { Environment.SetEnvironmentVariable("LOCALAPPDATA", previous); }
        var store = new SettingsStore(portable, local);
        var p = Path.Combine(portable, "directories.json");
        var l = Path.Combine(local, "directories.json");
        store.Save(first);
        Check(File.Exists(p) && !File.Exists(l) && store.Load() == first, "Prefer program directory");
        var other = first with { ShowVanilla = true };
        // Block the final rename regardless of administrator privileges.
        File.Move(p, p + ".old");
        Directory.CreateDirectory(p);
        store.Save(other);
        Check(File.Exists(l) && store.Load() == other && !Directory.EnumerateFiles(portable, "*.tmp").Any(), "Fallback and temp cleanup");
        Directory.Delete(p);
        File.Move(p + ".old", p);
        File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddMinutes(-2));
        Check(store.Load() == other, "Newer local settings win");
        File.SetLastWriteTimeUtc(l, DateTime.UtcNow.AddMinutes(-5));
        Check(store.Load() == first, "Newer portable settings win");
        File.WriteAllText(l, "{broken");
        Check(store.Load() == first, "Corrupt newer file ignored");
        File.WriteAllText(l, File.ReadAllText(p));
        File.WriteAllText(p, "{}");
        Check(store.Load() == first, "Incomplete portable file ignored");
        store.Save(other);
        File.SetLastWriteTimeUtc(l, DateTime.UtcNow.AddMinutes(-1));
        using (File.Open(p, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(store.Load() == first, "Locked settings ignored");
        Check(store.Load() == other && !Directory.EnumerateFiles(local, "*.tmp").Any(), "Atomic replacement readable");
        var privateError = new IOException("RAW_SYSTEM_ERROR");
        Check(!AppErrors.Describe(privateError).Contains(privateError.Message) &&
            !AppErrors.Describe(new InvalidDataException(privateError.Message)).Contains(privateError.Message), "Raw system errors stay out of UI");
        Check(AppErrors.WriteLog(privateError, local) && File.ReadAllText(Directory.GetFiles(Path.Combine(local, "logs")).Single()).Contains(privateError.Message), "Isolated diagnostic log");
        Check(!AppErrors.WriteLog(privateError, p), "Logging failure cannot mask original failure");
    }

    private static void Capture(Form form, string file)
    {
        using var image = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
        image.Save(Path.Combine(AppContext.BaseDirectory, file));
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        _passed++;
    }
}
