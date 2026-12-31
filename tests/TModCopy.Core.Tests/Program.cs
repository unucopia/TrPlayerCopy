using System.Text;
using System.Security.Cryptography;
using TModCopy.Core;
using static PlayerFixture;

var assertions = 0;
if (args is ["--verify-read-only", .. var directories] && directories.Length > 0)
{
    foreach (var directory in directories)
    {
        var count = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "*.plr"))
        {
            var original = PlayerFileFormat.ReadFile(path);
            var renamed = PlayerFileFormat.RewritePlayerName(original, "验证角色");
            VerifyRename(original, renamed, "验证角色");
            Assert(PlayerFileFormat.ReadFile(path).SequenceEqual(original), "只读验证期间源文件应保持原样");
            count++;
        }
        Assert(count > 0, "只读目录应包含角色文件");
        Console.WriteLine($"Read-only in-memory rename verified: {count} players.");
    }
    return 0;
}

var temporaryDirectory = Path.Combine(Path.GetTempPath(), "TModCopyTests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporaryDirectory);
var vanillaDirectory = Path.Combine(temporaryDirectory, "VanillaPlayers");
var tModLoaderDirectory = Path.Combine(temporaryDirectory, "TModLoaderPlayers");
var externalDirectory = Path.Combine(temporaryDirectory, "External");
Directory.CreateDirectory(vanillaDirectory);
Directory.CreateDirectory(tModLoaderDirectory);
Directory.CreateDirectory(externalDirectory);

try
{
    var sourcePlr = Path.Combine(temporaryDirectory, "勇者.plr");
    var sourceTplr = Path.Combine(temporaryDirectory, "勇者.tplr");
    WriteSyntheticPlayer(sourcePlr, "原始角色", new byte[] { 0x10, 0x20, 0x30, 0x40 });
    File.WriteAllBytes(sourceTplr, new byte[] { 0x54, 0x4D, 0x4C, 0x52 });
    File.WriteAllBytes(Path.Combine(temporaryDirectory, "只有模组数据.tplr"), new byte[] { 0x01 });

    var originalPlrBytes = File.ReadAllBytes(sourcePlr);
    var originalTplrBytes = File.ReadAllBytes(sourceTplr);
    var service = new CharacterFileService(_ => false);
    Assert(PlayerFileFormat.ReadPlayerName(originalPlrBytes) == "原始角色", "现代 .plr 角色名位于 20 字节元数据之后");

    var pairs = service.Scan(temporaryDirectory);
    Assert(pairs.Count == 2, "扫描应按基名合并 .plr/.tplr，并显示孤立 .tplr");
    var sourcePair = pairs.Single(pair => pair.BaseName == "勇者");
    Assert(sourcePair.PlayerName == "原始角色", "文件名与游戏内角色名应独立显示");
    Assert(sourcePair.HasPlayerFile && sourcePair.HasModFile, "同名 .plr 和 .tplr 应属于同一角色");
    Assert(!pairs.Single(pair => pair.BaseName == "只有模组数据").HasPlayerFile, "孤立 .tplr 不应伪装成完整角色");

    var result = service.CopyCharacter(sourcePair, "复制后的角色名");
    Assert(File.Exists(result.NewPlrPath), "复制应生成新的 .plr");
    Assert(result.NewTplrPath is not null && File.Exists(result.NewTplrPath), "复制应同时生成同名 .tplr");
    Assert(PlayerFileFormat.ReadPlayerName(File.ReadAllBytes(result.NewPlrPath)) == "复制后的角色名", "复制应修改 .plr 内的角色名");
    VerifyRename(originalPlrBytes, File.ReadAllBytes(result.NewPlrPath), "复制后的角色名");
    Assert(File.ReadAllBytes(result.NewTplrPath!).SequenceEqual(originalTplrBytes), "复制应保留 .tplr 内容");
    Assert(File.ReadAllBytes(sourcePlr).SequenceEqual(originalPlrBytes), "复制不应修改源 .plr");
    Assert(File.ReadAllBytes(sourceTplr).SequenceEqual(originalTplrBytes), "复制不应修改源 .tplr");

    Expect<IOException>(() => service.CopyCharacter(sourcePair, "复制后的角色名"), "已存在的目标名应被拒绝");
    Expect<IOException>(() => service.CopyCharacter(sourcePair, "原始角色"), "文件名不同时也要避免角色名重复");
    Expect<ArgumentException>(() => service.CopyCharacter(sourcePair, "  "), "复制必须填写新角色名");
    Expect<ArgumentException>(() => CharacterFileService.ValidateCharacterName("bad/name"), "非法文件名字符应被拒绝");
    Expect<ArgumentException>(() => CharacterFileService.ValidateCharacterName("LPT1.a.b"), "拒绝 Windows 保留名称");
    Expect<ArgumentException>(() => CharacterFileService.ValidateCharacterName(new string('中', 21)), "拒绝过长的新角色名");
    Assert(PlayerFileFormat.ReadPlayerName(PlayerFileFormat.RewritePlayerName(originalPlrBytes, "😀新名")) == "😀新名", "UTF-8 多字节角色名应可重写");

    var transfer = service.TransferCharacter(sourcePair, vanillaDirectory);
    Assert(File.Exists(transfer.NewPlrPath), "跨目录传输应生成目标 .plr");
    Assert(!File.Exists(Path.Combine(vanillaDirectory, "勇者.tplr")), "跨目录传输不得复制 .tplr");
    Assert(File.ReadAllBytes(transfer.NewPlrPath).SequenceEqual(originalPlrBytes), "跨目录传输应保留 .plr 内容");
    Assert(transfer.NewTplrPath is null && !transfer.TplrCopied, "传输结果不能包含附加文件");
    Expect<IOException>(() => service.TransferCharacter(sourcePair, vanillaDirectory), "传输不能覆盖已有角色");
    Expect<IOException>(() => service.TransferCharacter(sourcePair, temporaryDirectory), "不能向源目录传输");
    Expect<InvalidOperationException>(() => service.TransferCharacter(pairs.Single(p => !p.HasPlayerFile), vanillaDirectory), "只有 .tplr 的角色不能传输");
    Assert(File.ReadAllBytes(sourceTplr).SequenceEqual(originalTplrBytes) && File.ReadAllBytes(sourcePlr).SequenceEqual(originalPlrBytes), "互传保留源文件");

    var vanillaOnly = service.Scan(vanillaDirectory).Single();
    var localCopy = service.CopyCharacter(vanillaOnly, "原版副本");
    Assert(!localCopy.TplrCopied && File.Exists(localCopy.NewPlrPath), "原版没有模组数据时仍可本地复制");
    File.WriteAllBytes(Path.Combine(vanillaDirectory, "勇者.tplr"), [1, 2]);
    var returnTransfer = service.TransferCharacter(service.Scan(vanillaDirectory).Single(p => p.BaseName == "勇者"), tModLoaderDirectory);
    Assert(File.ReadAllBytes(returnTransfer.NewPlrPath).SequenceEqual(originalPlrBytes), "反向传输保留原版文件的全部字节");
    Assert(!File.Exists(Path.Combine(tModLoaderDirectory, "勇者.tplr")), "反向传输也不能带入 .tplr");
    var orphan = Path.Combine(tModLoaderDirectory, "原版副本.tplr");
    File.WriteAllBytes(orphan, [3, 4]);
    Expect<IOException>(() => service.TransferCharacter(service.Scan(vanillaDirectory).Single(p => p.BaseName == "原版副本"), tModLoaderDirectory), "传输不能与目标孤立 .tplr 错误配对");
    Assert(!File.Exists(Path.ChangeExtension(orphan, ".plr")) && File.ReadAllBytes(orphan).SequenceEqual(new byte[] { 3, 4 }), "冲突时不写入目标文件");

    var externalPlr = Path.Combine(externalDirectory, "外部角色.plr");
    var externalTplr = Path.Combine(externalDirectory, "外部角色.tplr");
    WriteSyntheticPlayer(externalPlr, "外部原名", new byte[] { 0x50, 0x60 }, 326);
    File.WriteAllBytes(externalTplr, new byte[] { 0x45, 0x58, 0x54 });
    var externalBytes = File.ReadAllBytes(externalPlr);
    var imported = service.ImportCharacter(externalPlr, externalTplr, tModLoaderDirectory, "导入后的角色");
    Assert(PlayerFileFormat.ReadPlayerName(File.ReadAllBytes(imported.NewPlrPath)) == "导入后的角色", "外部导入应修改 .plr 内部名称");
    VerifyRename(File.ReadAllBytes(externalPlr), File.ReadAllBytes(imported.NewPlrPath), "导入后的角色");
    Assert(imported.NewTplrPath is not null && File.ReadAllBytes(imported.NewTplrPath).SequenceEqual(File.ReadAllBytes(externalTplr)), "外部导入应复制可选 .tplr");

    var importedWithoutTplr = service.ImportCharacter(externalPlr, null, tModLoaderDirectory, "纯原版导入");
    Assert(importedWithoutTplr.NewTplrPath is null && File.Exists(importedWithoutTplr.NewPlrPath), "不提供 .tplr 时应只导入 .plr");
    Assert(!File.Exists(Path.ChangeExtension(importedWithoutTplr.NewPlrPath, ".tplr")), "不得自动带入未选择的同名模组数据");
    var noRename = service.ImportCharacter(externalPlr, null, vanillaDirectory);
    Assert(noRename.NewBaseName == "外部角色" && File.ReadAllBytes(noRename.NewPlrPath).SequenceEqual(externalBytes), "不改名时保留文件名、游戏内原名和全部存档内容");
    Assert(File.ReadAllBytes(externalPlr).SequenceEqual(externalBytes), "外部角色原文件未改动");
    Expect<InvalidOperationException>(() => service.ImportCharacter("", externalTplr, vanillaDirectory), "必选 .plr");
    Expect<ArgumentException>(() => service.ImportCharacter(externalTplr, null, vanillaDirectory), "不接受 .tplr 充当角色本体");
    Expect<ArgumentException>(() => service.ImportCharacter(externalPlr, externalPlr, vanillaDirectory), "右侧控件只接受 .tplr");
    Expect<FileNotFoundException>(() => service.ImportCharacter(externalPlr, externalTplr + ".missing", vanillaDirectory), "选中的 .tplr 消失时取消整个导入");
    Expect<IOException>(() => service.ImportCharacter(externalPlr, null, vanillaDirectory, "外部原名"), "防止重复导入同名角色");
    Expect<DirectoryNotFoundException>(() => service.ImportCharacter(externalPlr, null, Path.Combine(temporaryDirectory, "找不到")), "不写入不存在的目录");

    var damaged = Path.Combine(externalDirectory, "损坏.plr");
    File.WriteAllBytes(damaged, [1, 2, 3]);
    Expect<InvalidDataException>(() => service.ImportCharacter(damaged, externalTplr, vanillaDirectory, "无效"), "损坏角色不能导入");
    Assert(service.Scan(externalDirectory).Single(p => p.BaseName == "损坏").PlayerName is null, "损坏角色在列表中单独标记");
    WriteSyntheticPlayer(damaged, "错误类型", [1], fileType: 2);
    Expect<InvalidDataException>(() => service.ImportCharacter(damaged, externalTplr, vanillaDirectory, "无效"), "不接受非角色类型的元数据");
    Assert(!Directory.EnumerateFiles(vanillaDirectory, "无效.*").Any(), "无效文件不能留下部分输出");
    Directory.CreateDirectory(Path.Combine(vanillaDirectory, "回滚.plr"));
    Expect<IOException>(() => service.ImportCharacter(externalPlr, externalTplr, vanillaDirectory, "回滚"), "目标 .plr 无法提交时应回滚已写入的 .tplr");
    Assert(!File.Exists(Path.Combine(vanillaDirectory, "回滚.tplr")) && !Directory.EnumerateFiles(vanillaDirectory, "*.tmp").Any(), "回滚清除配对文件和临时文件");
    var legacy = Path.Combine(externalDirectory, "早期版本.plr");
    WriteSyntheticPlayer(legacy, "Old", [1, 2, 3], version: 134);
    var legacyBytes = File.ReadAllBytes(legacy);
    VerifyRename(legacyBytes, PlayerFileFormat.RewritePlayerName(legacyBytes, "旧版"), "旧版");

    var deleteDirectory = Directory.CreateDirectory(Path.Combine(temporaryDirectory, "待删除")).FullName;
    var player = Path.Combine(deleteDirectory, "勇者.plr");
    var modData = Path.Combine(deleteDirectory, "勇者.tplr");
    File.Copy(sourcePlr, player);
    File.Copy(sourceTplr, modData);
    File.WriteAllBytes(player + ".bak", [1]);
    File.WriteAllBytes(modData + ".bak", [2]);
    var map = Path.Combine(Directory.CreateDirectory(Path.Combine(deleteDirectory, "勇者")).FullName, "1.map");
    File.WriteAllBytes(map, [3]);
    var selected = service.Scan(deleteDirectory).Single();
    Expect<IOException>(() => service.DeleteCharacter(sourcePair, deleteDirectory), "拒绝删除另一个目录中的同名角色");
    Expect<IOException>(() => service.DeleteCharacter(selected with { TplrPath = sourceTplr }, deleteDirectory), "不得跨目录删除模组数据");
    File.Move(modData, modData + ".pending");
    var standalone = service.Scan(deleteDirectory).Single();
    Expect<IOException>(() => service.DeleteCharacter(selected, deleteDirectory), "确认后文件缺失时拒绝删除");
    File.Move(modData + ".pending", modData);
    Expect<IOException>(() => service.DeleteCharacter(standalone, deleteDirectory), "不得删除新出现且未经确认的配对文件");
    if (OperatingSystem.IsWindows())
    {
        using (File.Open(modData, FileMode.Open, FileAccess.Read, FileShare.Read))
            Expect<IOException>(() => service.DeleteCharacter(selected, deleteDirectory), "模组数据被占用时撤销本体移动");
        Assert(File.ReadAllBytes(player).SequenceEqual(originalPlrBytes) && File.ReadAllBytes(modData).SequenceEqual(originalTplrBytes), "回滚后保留两个文件全部内容");
    }
    var trash = service.DeleteCharacter(selected, deleteDirectory);
    Assert(!File.Exists(player) && !File.Exists(modData) && service.Scan(deleteDirectory).Count == 0, "删除配对角色后不再显示");
    Assert(Path.GetDirectoryName(trash) == Path.Combine(deleteDirectory, CharacterFileService.TrashFolder), "回收目录位于当前目录下");
    var savedPlr = Path.Combine(trash, "勇者.plr");
    var savedTplr = Path.Combine(trash, "勇者.tplr");
    Assert(File.ReadAllBytes(savedPlr).SequenceEqual(originalPlrBytes) && File.ReadAllBytes(savedTplr).SequenceEqual(originalTplrBytes), "回收的文件可完整找回");
    Assert(File.Exists(player + ".bak") && File.Exists(modData + ".bak") && File.Exists(map), "删除保留备份与地图");
    Assert(File.Exists(sourcePlr) && File.Exists(sourceTplr), "不影响其他目录的同名角色");
    service.ImportCharacter(savedPlr, savedTplr, deleteDirectory);
    Assert(File.ReadAllBytes(player).SequenceEqual(originalPlrBytes) && File.ReadAllBytes(modData).SequenceEqual(originalTplrBytes), "通过导入功能恢复完整角色");
    var secondTrash = service.DeleteCharacter(service.Scan(deleteDirectory).Single(), deleteDirectory);
    Assert(trash != secondTrash && File.Exists(savedPlr) && File.Exists(savedTplr), "重复删除不会覆盖先前回收的角色");
    File.Copy(sourcePlr, player);
    var singleTrash = service.DeleteCharacter(service.Scan(deleteDirectory).Single(), deleteDirectory);
    Assert(!File.Exists(player) && Directory.GetFiles(singleTrash).Length == 1, "可单独删除原版 .plr");
    File.Copy(sourceTplr, modData);
    var modTrash = service.DeleteCharacter(service.Scan(deleteDirectory).Single(), deleteDirectory);
    Assert(!File.Exists(modData) && File.Exists(Path.Combine(modTrash, "勇者.tplr")), "可回收孤立的 .tplr");

    var brokenDir = Directory.CreateDirectory(Path.Combine(temporaryDirectory, "损坏回收")).FullName;
    var brokenPlr = Path.Combine(brokenDir, "Broken.plr");
    var brokenMod = Path.Combine(brokenDir, "bROKEN.TPLR");
    byte[] badBytes = [1, 2, 3];
    File.WriteAllBytes(brokenPlr, badBytes);
    var broken = service.Scan(brokenDir).Single();
    Expect<InvalidDataException>(() => service.CopyCharacter(broken, "损坏副本"), "损坏角色不能复制");
    Expect<InvalidDataException>(() => service.TransferCharacter(broken, vanillaDirectory), "损坏角色不能互传");
    var brokenTrash = service.DeleteCharacter(broken, brokenDir);
    Assert(!File.Exists(brokenPlr) && File.ReadAllBytes(Path.Combine(brokenTrash, "Broken.plr")).SequenceEqual(badBytes),
        "可完整读取但不能解析的单个 .plr 应能原样回收");
    File.WriteAllBytes(brokenPlr, badBytes);
    File.WriteAllBytes(brokenMod, [7, 8]);
    var brokenPair = service.Scan(brokenDir).Single();
    Expect<IOException>(() => service.DeleteCharacter(broken, brokenDir), "损坏角色新出现的配套文件也要重新确认");
    Expect<IOException>(() => service.DeleteCharacter(brokenPair with { TplrPath = externalTplr }, brokenDir), "损坏角色不得使用伪造的配套路径");
    File.WriteAllBytes(brokenPlr, [3, 2, 1]);
    Expect<IOException>(() => service.DeleteCharacter(brokenPair, brokenDir), "同长度的另一份损坏角色也必须重新确认");
    File.WriteAllBytes(brokenPlr, badBytes);
    File.WriteAllBytes(brokenMod, [8, 7]);
    Expect<IOException>(() => service.DeleteCharacter(brokenPair, brokenDir), "损坏角色的配套文件被等长替换时停止回收");
    File.WriteAllBytes(brokenMod, [7, 8]);
    if (OperatingSystem.IsWindows())
    {
        CharacterFilePair lockedPair;
        using (File.Open(brokenMod, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            lockedPair = service.Scan(brokenDir).Single();
            ExpectMessage(() => service.DeleteCharacter(brokenPair, brokenDir), "占用");
        }
        Expect<IOException>(() => service.DeleteCharacter(lockedPair, brokenDir), "未完整读取的配对在解锁后仍需刷新");
    }
    Assert(Directory.GetFiles(brokenDir).Length == 2 && Directory.GetDirectories(Path.GetDirectoryName(brokenTrash)!).Length == 1,
        "拒绝回收损坏角色时不移动文件或创建回收批次");
    var pairTrash = service.DeleteCharacter(brokenPair, brokenDir);
    Assert(service.Scan(brokenDir).Count == 0 && File.ReadAllBytes(Path.Combine(pairTrash, "Broken.plr")).SequenceEqual(badBytes) &&
        File.ReadAllBytes(Path.Combine(pairTrash, "bROKEN.TPLR")).SequenceEqual(new byte[] { 7, 8 }) &&
        Directory.GetFiles(pairTrash).Select(Path.GetFileName).Contains("bROKEN.TPLR"), "损坏角色与同名模组数据按原文件名、原字节成对回收");

    var staleDir = Directory.CreateDirectory(Path.Combine(temporaryDirectory, "stale")).FullName;
    var stalePlayer = Path.Combine(staleDir, "Hero.plr");
    var staleMod = Path.ChangeExtension(stalePlayer, ".tplr");
    File.Copy(sourcePlr, stalePlayer);
    File.Copy(sourceTplr, staleMod);
    var old = service.Scan(staleDir).Single();
    Expect<IOException>(() => service.CopyCharacter(old with { TplrPath = externalTplr }, "错误配对"), "不得信任记录中的其他 .tplr");
    var timestamp = File.GetLastWriteTimeUtc(staleMod);
    File.WriteAllBytes(staleMod, [0, 1, 2, 3]);
    File.SetLastWriteTimeUtc(staleMod, timestamp);
    Expect<IOException>(() => service.CopyCharacter(old, "过期资料"), "拒绝同路径等长替换的模组文件");
    Expect<IOException>(() => service.TransferCharacter(old, externalDirectory), "互传前重新核对整个文件组");
    Expect<IOException>(() => service.DeleteCharacter(old, staleDir), "确认后的模组文件被替换时停止删除");
    Assert(Directory.GetFiles(staleDir).Length == 2 && !File.Exists(Path.Combine(externalDirectory, "Hero.plr")), "拒绝过期记录不产生文件");
    old = service.Scan(staleDir).Single();
    WriteSyntheticPlayer(stalePlayer, "原始角色", [4, 3, 2, 1]);
    Expect<IOException>(() => service.TransferCharacter(old, externalDirectory), "同名角色被替换后不能互传");
    Expect<IOException>(() => service.CopyCharacter(old, "失效"), "同名角色被替换后不能复制");
    var mixed = service.Scan(staleDir).Single() with { BaseName = "hERO" };
    Assert(File.Exists(service.CopyCharacter(mixed, "有效").NewTplrPath), "复制忽略基名大小写");
    Assert(File.Exists(service.TransferCharacter(mixed, externalDirectory).NewPlrPath), "互传忽略基名大小写");
    Assert(Directory.GetFiles(service.DeleteCharacter(mixed, staleDir)).Length == 2, "删除忽略基名大小写");

    foreach (var invalid in new[] { "x\ud800", "\udc00y", "NUL.ext", "COM1", "x.", "a\tb", "\nname", "x?", "  " })
    {
        Expect<ArgumentException>(() => CharacterFileService.ValidateCharacterName(invalid), "非法名字不能通过服务校验");
        Expect<ArgumentException>(() => PlayerFileFormat.RewritePlayerName(originalPlrBytes, invalid), "直接改名也必须校验");
    }
    var future = Path.Combine(externalDirectory, "Future.plr");
    WriteSyntheticPlayer(future, "未来", [1], 327);
    Expect<InvalidDataException>(() => PlayerFileFormat.ReadPlayerName(File.ReadAllBytes(future)), "拒绝读取未来版本");
    Expect<InvalidDataException>(() => PlayerFileFormat.RewritePlayerName(File.ReadAllBytes(future), "改写"), "拒绝改写未来版本");
    Expect<InvalidDataException>(() => service.ImportCharacter(future, externalTplr, vanillaDirectory, "未来"), "未来版本无法导入");
    Assert(!Directory.EnumerateFiles(vanillaDirectory, "未来.*").Any(), "版本门禁发生在任何写入之前");
    Assert(PlayerFileFormat.HighestVerifiedVersion == 326 && PlayerFileFormat.MaxFileBytes == 64 * 1024 * 1024, "版本与大小上限");
    Assert(PlayerFileFormat.ReadPlayerName(legacyBytes) == "Old", "134 直接读取角色名");
    var boundary = Path.Combine(externalDirectory, "Boundary.plr");
    WriteSyntheticPlayer(boundary, "元数据", [5], 135);
    Assert(PlayerFileFormat.ReadPlayerName(PlayerFileFormat.ReadFile(boundary)) == "元数据", "135 开始读取元数据");
    var sample = FrozenHeaderSample();
    Assert(PlayerFileFormat.ReadPlayerName(sample) == "A星", "固定 326 头样本");
    Expect<InvalidDataException>(() => PlayerFileFormat.ReadPlayerName(MissingBodySample()), "名字字段后必须留有角色数据");
    Expect<InvalidDataException>(() => PlayerFileFormat.ReadPlayerName(InvalidLengthSample()), "拒绝超过文件剩余长度的名字字段");
    var longSourceName = new string('星', 43);
    WriteSyntheticPlayer(brokenPlr, longSourceName, [8]);
    Assert(PlayerFileFormat.ReadPlayerName(PlayerFileFormat.ReadFile(brokenPlr)) == longSourceName, "原名的多字节长度前缀仍可读取");
    var truncated = TruncatedNameSample();
    Expect<InvalidDataException>(() => PlayerFileFormat.ReadPlayerName(truncated), "名字末尾不完整的 UTF-8 字符不能被忽略");
    Expect<InvalidDataException>(() => PlayerFileFormat.RewritePlayerName(truncated, "改名"), "不能改写名字编码不完整的文件");
    File.WriteAllBytes(brokenPlr, truncated);
    var truncatedEntry = service.Scan(brokenDir).Single();
    Assert(truncatedEntry is { PlayerName: null, ReadError: InvalidDataException, CanDelete: true }, "名字编码损坏仅允许回收");
    Assert(File.ReadAllBytes(Path.Combine(service.DeleteCharacter(truncatedEntry, brokenDir), "Broken.plr")).SequenceEqual(truncated),
        "回收时保留编码损坏文件的所有原字节");
    WriteSyntheticPlayer(brokenPlr, "版本无效", [1], version: 0);
    Expect<InvalidDataException>(() => service.DeleteCharacter(service.Scan(brokenDir).Single(), brokenDir), "非法版本号也不能回收");
    var longEmoji = string.Concat(Enumerable.Repeat("😀", 20));
    var verified = PlayerFileFormat.RewritePlayerName(sample, $"  {longEmoji}  ");
    VerifyRename(sample, verified, longEmoji);
    Expect<ArgumentException>(() => PlayerFileFormat.RewritePlayerName(sample, longEmoji + "a"), "按 Unicode 码点限制 20 字符");
    Expect<InvalidDataException>(() => PlayerFileFormat.VerifyPlayerName(verified, "错名"), "改名后回读不一致必须拒绝");
    Expect<InvalidDataException>(() => PlayerFileFormat.VerifyPlayerName([1, 2], "错名"), "回读损坏数据必须拒绝");
    var huge = Path.Combine(externalDirectory, "Huge.plr");
    using (var oversized = File.Create(huge)) oversized.SetLength((long)PlayerFileFormat.MaxFileBytes + 1);
    var allocated = GC.GetAllocatedBytesForCurrentThread();
    Expect<InvalidDataException>(() => PlayerFileFormat.ReadFile(huge), "拒绝超大文件");
    Assert(GC.GetAllocatedBytesForCurrentThread() - allocated < 1024 * 1024, "在分配大缓冲区之前拦截");
    var unusual = service.Scan(externalDirectory);
    var over = unusual.Single(p => p.BaseName == "Huge");
    var unsupported = unusual.Single(p => p.BaseName == "Future");
    Assert(over.PlayerName is null && unsupported.PlayerName is null && unsupported.ReadError?.Message.Contains("326") == true,
        "超大和未支持版本仍列出，说明版本限制");
    Expect<InvalidDataException>(() => service.CopyCharacter(over, "超大副本"), "超大文件不能复制");
    Expect<InvalidDataException>(() => service.TransferCharacter(unsupported, vanillaDirectory), "高版本不能互传");
    Expect<InvalidDataException>(() => service.DeleteCharacter(over, externalDirectory), "超大文件不能回收");
    Expect<InvalidDataException>(() => service.DeleteCharacter(unsupported, externalDirectory), "高版本文件不能回收");
    Assert(File.Exists(huge) && File.Exists(future) && !Directory.Exists(Path.Combine(externalDirectory, CharacterFileService.TrashFolder)),
        "受保护的文件留在原位，不创建回收目录");
    Expect<InvalidDataException>(() => service.ImportCharacter(huge, externalTplr, vanillaDirectory), "超大文件不能导入");
    Assert(!File.Exists(Path.Combine(externalDirectory, "超大副本.plr")) && !Directory.EnumerateFiles(vanillaDirectory, "Huge.*").Any()
        && !Directory.EnumerateFiles(vanillaDirectory, "Future.*").Any(), "拒绝操作不留下任何输出");

    var guarded = Directory.CreateDirectory(Path.Combine(temporaryDirectory, "guarded")).FullName;
    foreach (var process in new[] { "Terraria", "tModLoader" })
    {
        var blocked = new CharacterFileService(name => name == process);
        ExpectMessage(() => blocked.CopyCharacter(sourcePair, "拦截"), "退出游戏");
        ExpectMessage(() => blocked.TransferCharacter(sourcePair, guarded), "退出游戏");
        ExpectMessage(() => blocked.ImportCharacter(externalPlr, externalTplr, guarded), "退出游戏");
        ExpectMessage(() => blocked.DeleteCharacter(sourcePair, temporaryDirectory), "退出游戏");
        Assert(blocked.Scan(temporaryDirectory).Any(p => p.BaseName == sourcePair.BaseName), "游戏运行时仍可浏览");
    }
    using (var self = System.Diagnostics.Process.GetCurrentProcess())
        Assert(FileOperations.IsRunning(self.ProcessName), "实际进程查询能找到测试程序");
    ExpectMessage(() => new CharacterFileService(_ => throw new InvalidOperationException()).TransferCharacter(sourcePair, guarded), "无法确认");
    Expect<IOException>(() => service.CopyCharacter(sourcePair, "目录错误", staleDir), "不得从过期活动目录复制");
    Expect<IOException>(() => service.TransferCharacter(sourcePair, guarded, staleDir), "不得从过期活动目录互传");
    if (OperatingSystem.IsWindows())
    {
        using (File.Open(sourcePlr, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ExpectMessage(() => service.CopyCharacter(sourcePair, "占用"), "占用");
            ExpectMessage(() => service.TransferCharacter(sourcePair, guarded), "占用");
            ExpectMessage(() => service.ImportCharacter(sourcePlr, null, guarded), "占用");
            ExpectMessage(() => service.DeleteCharacter(sourcePair, temporaryDirectory), "占用");
        }
        using (File.Open(sourceTplr, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ExpectMessage(() => service.CopyCharacter(sourcePair, "占用"), "占用");
            ExpectMessage(() => service.ImportCharacter(sourcePlr, sourceTplr, guarded), "占用");
        }
    }
    Assert(!Directory.EnumerateFileSystemEntries(guarded).Any() && !File.Exists(Path.Combine(temporaryDirectory, "拦截.plr")) &&
        !Directory.Exists(Path.Combine(temporaryDirectory, CharacterFileService.TrashFolder)), "拦截后不创建目标或回收文件");
    Assert(File.ReadAllBytes(sourcePlr).SequenceEqual(originalPlrBytes) && File.ReadAllBytes(sourceTplr).SequenceEqual(originalTplrBytes), "源角色保持原样");

    Console.WriteLine($"All {assertions} core assertions passed.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 1;
}
finally
{
    try
    {
        if (Directory.Exists(temporaryDirectory))
            Directory.Delete(temporaryDirectory, recursive: true);
    }
    catch
    {
        // Test cleanup is best effort.
    }
}

void VerifyRename(byte[] original, byte[] copied, string expectedName)
{
    // Independent reader: compare the exact serialized bytes on both sides of the name.
    using var aes = Aes.Create();
    aes.Key = Encoding.Unicode.GetBytes("h3y_gUyZ");
    using var before = new BinaryReader(new MemoryStream(aes.DecryptCbc(original, aes.Key)));
    using var after = new BinaryReader(new MemoryStream(aes.DecryptCbc(copied, aes.Key)));
    var version = before.ReadInt32();
    Assert(after.ReadInt32() == version, "版本号应保持不变");
    if (version >= 135)
        Assert(before.ReadBytes(20).SequenceEqual(after.ReadBytes(20)), "完整的文件元数据应保持不变");
    Assert(before.ReadString() == PlayerFileFormat.ReadPlayerName(original), "应准确读取原名");
    Assert(after.ReadString() == expectedName, "独立 BinaryReader 应读到新名");
    Assert(before.ReadBytes(original.Length).SequenceEqual(after.ReadBytes(copied.Length)), "姓名后的角色数据应逐字节保持不变");
}

void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException("Assertion failed: " + message);
    assertions++;
}

void Expect<TException>(Action action, string message) where TException : Exception
{
    try
    {
        action();
    }
    catch (TException)
    {
        assertions++;
        return;
    }
    throw new InvalidOperationException("Assertion failed: " + message);
}

void ExpectMessage(Action action, string text)
{
    try { action(); }
    catch (CharacterFileException ex) when (ex.Message.Contains(text, StringComparison.Ordinal))
    {
        assertions++;
        return;
    }
    throw new InvalidOperationException("未出现预期中文提示：" + text);
}
