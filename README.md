# TModCopy · Terraria / tModLoader 角色复制工具

TModCopy 是一款基于 .NET 8 WinForms 的 Windows 桌面工具。可以在原版 Terraria 与 tModLoader 之间切换角色目录，复制并重命名角色、导入外部角色、互传 `.plr`，也可以将角色移入可恢复的回收目录。

## 快速开始

- **使用已编译的程序**：在 Windows x64 上安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)，运行 `TModCopy.exe`。
- **从源码生成 EXE**：安装 [.NET 8 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/8.0)，在 `TModCopy.sln` 所在目录打开 PowerShell，执行以下命令。源码包不含预编译程序。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\publish.ps1
```

生成的程序位于 `publish\TModCopy.exe`。**发布脚本会清空 `publish` 目录**，请先将需要保留的文件移出。首次操作前，建议另行备份角色文件。

## 使用

请先退出游戏并等待云同步完成。浏览不受影响；复制、互传、导入和删除在执行前检查 `Terraria`、`tModLoader` 两个进程名，发现游戏运行时会停止并提示。其他名称的宿主进程（如 `dotnet`）和云同步工具可能无法识别。

1. 分别填写原版 `Terraria\Players`、模组版 `Terraria\tModLoader\Players` 的路径，也可点击各自的“浏览…”。手动填写后按回车加载。
2. 从“当前浏览目录”下拉框切换版本。两个路径和上次选中的版本在更改后退出时保存。没有有效配置时使用系统文档目录下的默认路径。
3. 对照“角色名”和“角色文件名”选择角色。列表按文件名固定显示，点击表头不会排序，也不能拖动列调整顺序。双击角色行的任意单元格可在资源管理器中定位文件：双击 `.tplr` 列优先定位模组数据，其他列优先定位 `.plr`，只存在一个文件时定位该文件。

| 操作 | 保存位置 | 处理方式 |
| --- | --- | --- |
| 复制选中角色 | 当前目录 | 输入新名字，同时修改游戏中显示的角色名和文件名；同名 `.tplr` 随角色复制。 |
| 传到原版 Terraria / 传到 tModLoader | 另一个目录 | 只复制 `.plr`，保留原文件、原名和存档版本。目标目录已有同名文件时停止。 |
| 导入外部角色 | 弹窗顶部显示的当前目录 | 左侧选择或拖入 `.plr`（必选），右侧选择 `.tplr`（可选，可清除）。留空保留原名和文件名，填写新名字可在导入时改名。 |
| 删除选中角色 | 当前目录的 `.TModCopy-Trash` 子文件夹 | 核对确认框中的目录和文件名，点击“确认删除”。同名的 `.plr` 和 `.tplr` 一起移出列表，只有一个文件时仅移动该文件。默认操作是取消。 |

**恢复误删：** 每次删除都会在当前 `Players\.TModCopy-Trash` 下创建独立的时间戳子目录。通过“导入外部角色”选择其中的 `.plr` 和配套的 `.tplr`，留空名字即可恢复原名。也可将文件直接移回原目录，避免覆盖已有文件。回收文件不会自动清理。地图、`.bak` 备份以及另一目录中的同名角色保持不变。

如果 `.plr` 能完整读取，但文件头、角色名编码或数据损坏，工具会显示“无法读取”。只有在本体及配套文件都读完、再次核对路径和内容一致后，才能确认回收。回收保留原文件名和字节，不会修复损坏。损坏文件和孤立的 `.tplr` 请手动移回原目录。版本号超出支持范围、`.plr` 超过大小上限、文件是链接或无法完整读取时，工具会阻止回收。解除占用后请刷新列表。

导入时可以将一个文件拖到对应框内的文本框、按钮或空白处。选择 `.plr` 后会显示游戏内原名，更换已选本体会清空旧的附加文件和新名字。读取和文件操作在后台执行，期间会暂时禁用相关控件，请等待操作完成后再关闭窗口。

新名字最多 20 个 Unicode 码点，单个补充平面 emoji 算一个，组合 emoji 可能占多个。会去掉首尾空白，拒绝无效代理项、控制字符、结尾英文句点、Windows 非法文件名字符和保留设备名。目标目录内已有同名 `.plr`、`.tplr` 或读到同一游戏内角色名时，工具会阻止覆盖。复制、导入和互传保留源文件，且不复制地图目录、备份或云存档。

复制、互传和删除前会在当前目录重新查找角色，按不区分大小写的文件基名配对，并核对文件路径和内容摘要。文件组发生变化时请刷新后重新选择。遇到文件占用，请关闭占用程序后重试。列表中无法读取的文件可将鼠标移到状态单元格查看原因。

**版本兼容性：** `.plr` 上限为 64 MiB。版本号大于 326 或小于 1 时拒绝解析和改写。版本 134 及以前紧跟版本号读取名字，135 起先校验角色文件元数据。上限依据之前检查过的 tModLoader 279 和原版 326 格式；不保证每个中间版本均可加载。改名后会在内存中回读角色名，校验通过才写入文件。互传保留版本，新版原版角色可能无法被较旧的 tModLoader 读取。原版游戏只读取 `.plr`。明确选择的 `.tplr` 按原始字节复制，工具不会修改模组另存的名字或标识。

## 设置与错误日志

- 优先写入程序旁的 `directories.json`，失败时回退到 `%LOCALAPPDATA%\TModCopy\directories.json`。配置回退和日志都使用当前进程的 `%LOCALAPPDATA%`，未设置或不是绝对路径时采用 Windows 本地应用数据目录。写入采用同目录临时文件和原子替换。启动读取两处可读且有效的配置，优先采用最后修改时间更新的一份，同一时间优先程序目录。
- 未处理异常会显示中文提示，并尝试写入 `%LOCALAPPDATA%\TModCopy\logs\`。日志可能含路径和错误详情，分享前请检查隐私信息。

## 源码结构与构建

| 目录 | 内容 |
| --- | --- |
| [`src/TModCopy.App`](src/TModCopy.App) | WinForms 主窗口、对话框、目录设置和错误提示 |
| [`src/TModCopy.Core`](src/TModCopy.Core) | 角色文件解析、改名、配对、复制和回收 |
| [`tests/TModCopy.Core.Tests`](tests/TModCopy.Core.Tests) | 模拟角色数据及文件操作测试 |
| [`tests/TModCopy.Ui.Tests`](tests/TModCopy.Ui.Tests) | Windows 窗体交互和设置测试 |

在项目根目录执行：

```powershell
dotnet build .\TModCopy.sln -c Release --nologo
dotnet run --project .\src\TModCopy.App\TModCopy.App.csproj -c Release
```

项目通过 `Directory.Build.props` 将编译警告视为错误。发布前请关闭工具。[`publish.ps1`](publish.ps1) 清理旧配置和 PDB，遇到子目录、链接或角色存档时会停下。脚本使用 `DebugType=None`、`DebugSymbols=false` 发布依赖 .NET 8 Desktop Runtime 的 Windows x64 单文件程序，最后检查目录内仅有 `TModCopy.exe`。启动后修改目录设置可能重新生成用户自己的配置文件。

## 测试

两个测试项目都是独立的控制台程序，使用 `dotnet run` 执行。WinForms 测试需要可交互的 Windows 桌面会话。

```powershell
dotnet run --project .\tests\TModCopy.Core.Tests -c Release
dotnet run --project .\tests\TModCopy.Ui.Tests -c Release
```

上述测试在隔离临时目录使用模拟角色、独立写出的固定格式头样本及临时配置。WinForms 测试在 STA 消息循环内触发各控件的拖放事件和按钮操作。测试不会启动游戏，也不代表游戏内加载验证。可选的 `--verify-read-only` 模式仅供手动核对另备的样本目录，不属于上述测试流程。
