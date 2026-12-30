<div align="center">

<img src="docs/images/banner.svg" width="100%" alt="UPX Drop：Windows EXE / DLL 批量压缩与解压，一个 EXE，拖入文件就能用，内嵌官方 UPX 5.2.1">

# UPX Drop

**Windows EXE / DLL 批量压缩与解压**

一个 EXE，拖入文件就能用。内嵌官方 UPX 5.2.1。

[**下载 Windows 版**](https://github.com/Jay1023CN/upx-drop/releases/latest/download/UpxDrop.exe)　·　[版本记录](https://github.com/Jay1023CN/upx-drop/releases)　·　[反馈问题](https://github.com/Jay1023CN/upx-drop/issues)

[![Windows 构建](https://github.com/Jay1023CN/upx-drop/actions/workflows/build.yml/badge.svg)](https://github.com/Jay1023CN/upx-drop/actions/workflows/build.yml)

</div>

![UPX Drop 主界面](docs/images/workspace.png)

<p align="center"><sub>1.4.0 界面 · 图中为官方 UPX 处理原生测试程序的实际结果，压缩率取决于文件本身。</sub></p>

---

## 它能做什么

UPX Drop 用来缩小 Windows EXE 和 DLL 文件的体积，把 UPX 命令行做成了可直接操作的图形界面。拖入文件、选择压缩强度，就能批量处理，适合开发者在发布软件前给程序瘦身。

| 功能 | 使用方式 |
| :--- | :--- |
| **批量压缩与解压** | 添加文件或拖入整个文件夹，自动扫描子目录、去除重复项；也能解压 UPX 压缩过的文件。 |
| **三档压缩强度** | 快速、均衡、极致，按处理速度和体积需求选择，默认使用均衡。 |
| **队列管理** | 自动或手动开始，处理中可继续追加文件、停止任务；失败或取消的文件可以重试。一次最多加入 5000 个文件。 |
| **搜索与状态筛选** | 按文件名、路径或处理状态查找，支持多选移出队列、清理已完成记录。 |
| **结果统计与导出** | 查看每个文件处理前后的大小、变化比例和详细日志，统计整个队列节省的空间；处理记录可导出为 Excel 能打开的 CSV。 |
| **原文件保护** | 先处理临时副本，压缩校验通过后再替换；失败或取消时保留原文件。自动跳过带数字签名、压缩后没有变小的文件，也可开启原文件备份。 |
| **高级压缩设置** | 调整图标、附加数据、导出区段和重定位数据的处理方式，或尝试全部压缩方法。 |
| **新手教程** | 查看添加文件、选择强度、查看结果三个步骤。演示自动播放，可直接翻页，随时退出。 |
| **自动更新** | 检查 GitHub 上的新版本，下载并校验后，在退出时完成更新。 |

文件处理全在本地完成，不上传文件。实际能缩小多少取决于程序本身；压缩校验通过后，发布前仍需要运行原程序确认功能正常。

## 开始使用

1. 下载 [UpxDrop.exe](https://github.com/Jay1023CN/upx-drop/releases/latest/download/UpxDrop.exe)，直接运行。
2. 选择压缩或解压，按需开启“保留原文件备份”。
3. 拖入 EXE、DLL 或文件夹。默认自动开始，也可以关闭自动开始后手动处理。

适用于 **Windows 10 / 11 x64**，需要 **.NET Framework 4.8**。无需安装包，也无需在 EXE 旁附带 DLL、配置或 UPX 文件。首次启动会校验并释放内嵌引擎，之后可离线处理文件。

| 快捷键 | 操作 |
| --- | --- |
| `Ctrl+O` | 添加文件 |
| `Ctrl+F` | 搜索文件名或路径 |
| `Delete` | 移除选中项，磁盘文件保留 |
| 双击文件行 | 在资源管理器中定位 |

## 新手教程与界面

第一次使用，可以点击底部或空队列中的“新手教程”。教程自动展示添加文件、压缩和查看结果的过程，点“下一步”即可翻页；关闭或按 `Esc` 返回工作区。

![新手教程](docs/images/tutorial.png)

界面的字体、字重和间距保持一致。处理方式和压缩强度的选中底板会随点击滑动，拖入文件时会提示松手，展开设置与进度变化也有过渡。关闭 Windows 客户区动画后，软件会直接显示最终状态。

仓库还提供 [交互预览页源码](docs/preview/index.html)，下载完整源码后可直接用浏览器打开。页面使用示例数据展示操作，不执行真实压缩。

## 队列操作

| 功能 | 行为 |
| --- | --- |
| 后台扫描 | 递归扫描文件夹，跳过文件与目录链接，自动去重。队列最多 5000 个文件；扫描可取消。 |
| 搜索与筛选 | 按文件名、完整路径或状态筛选。筛选只改变显示，不影响整个待处理队列。 |
| 重试未完成 | 重新处理失败和已取消的文件，使用当前设置，不重复处理已成功文件。 |
| 移除选中 | 支持多选，只移出队列，不删除磁盘文件。 |
| 清理已完成 | 清理已压缩、已解压和已跳过的记录，保留失败及取消项。 |
| 导出 CSV | 导出整个队列，包括隐藏项的路径、操作、状态、前后字节数、变化比例和日志。 |

进度按文件数计算；体积与完成数量按整个队列统计。解压后体积增大时显示“净增加”。CSV 使用带 BOM 的 UTF-8 编码，可直接用 Excel 打开中文内容。

## 压缩与原文件保护

默认使用均衡压缩 `-7`，还可选快速 `-1`、极致 `--best` 和解压 `-d`。

每个文件先在同目录创建临时副本，完成 UPX 压缩及 `upx -t` 校验后，再核对原文件是否变化，最后原子替换。失败或取消保留原文件；已完成项不随取消回滚。带数字签名的文件自动跳过，压缩后没有变小也保留原文件。

<details>
<summary><b>高级选项与备份说明</b></summary>

- 创建备份：默认关闭；开启后，成功替换时，在原文件旁生成独立命名的 `.upxdrop-<随机值>.bak`，不覆盖历史备份。需要还原时，关闭占用文件的程序，将备份复制回原文件名。
- 尝试全部压缩方法：`--all-methods`，耗时较长。
- 压缩导出区段；重定位数据默认保留，以兼容启用 ASLR 的现代 EXE 和 DLL。可选择为兼容的非 ASLR EXE 移除重定位；不会自动关闭 ASLR。
- 强制压缩可疑文件：`--force`，默认关闭，可能影响程序兼容性；签名文件仍然跳过。
- 附加数据：保留、丢弃或跳过含附加数据的文件。官方 UPX 没有单独压缩附加数据的选项；丢弃后不能靠解压恢复。
- 图标：不压缩、保留第一个图标、保留第一个图标目录或压缩全部。

不修改 UPX 标志，以保持官方格式、校验和解压能力；不提供旧版 UPX 切换。压缩流程为：同目录临时副本 → UPX → `upx -t` → 核对原文件未变化 → 原子替换。失败或取消保留原文件；已完成的文件不随取消回滚。UPX 校验不能代替原程序的功能测试。


</details>

<details>
<summary><b>自动更新与运行目录</b></summary>

默认启动时通过 GitHub API 检查本仓库最新正式 Release。新版本采用北京时间日期编号 `vYYYY.MMDD.N`（当日从 1 开始）；更新只接受更高的规范正式版本、名为 `UpxDrop.exe` 的附件和对应 SHA-256；忽略草稿、预发布版和旧版本。优先使用 GitHub 提供的附件 digest，否则使用同一 Release 的 `UpxDrop.exe.sha256`。没有 Release、离线或校验失败均不会替换当前程序。

下载并校验完成后，底部显示版本，按钮变为“退出并更新”。正常退出后，由 Windows PowerShell 等待主进程结束，重新验证并原子替换 EXE，然后重启。安装目录必须对当前用户可写，不请求管理员权限。安装后必须等新版本 GUI 报告启动就绪；若新程序提前退出、超时或无法启动，会校验并尝试原子恢复旧版，关闭本次启动的自动更新后重启旧版。实际替换后的失败版本会被记录，自动与手动检查均不重复安装它；更高版本仍可检查。若回滚本身失败会保留备份以便恢复，并记录到 `%LOCALAPPDATA%\UpxDrop\updates\last-update.log`。GitHub 仓库和 Release 发布权限是更新的信任来源；SHA-256 不是独立的代码签名。

取消勾选“自动更新”会停止本次自动检查或下载，并丢弃尚未安装的自动更新；手动点击“检查更新”发起的更新不受影响。也可使用 `UpxDrop.exe --no-update-check` 本次离线启动。更新状态不会覆盖压缩队列日志。运行时联网只用于检查/下载版本；不会上传待处理文件。


引擎缓存位于 `%LOCALAPPDATA%\UpxDrop\engine`，用户设置和更新缓存也位于 `%LOCALAPPDATA%\UpxDrop`。单文件分发不代表运行时不产生缓存。

</details>

<details>
<summary><b>展开高级设置界面</b></summary>

![高级压缩选项](docs/images/workspace-advanced.png)

</details>

## 命令行与 AI / MCP（可选）

额外提供独立的 `UpxDrop-cli.exe`，适合构建脚本与支持 MCP 的 AI 客户端。仍内置同一官方 UPX 引擎，不需要 Python、Node.js、SDK 或后台服务；只使用 Windows 自带的 .NET Framework 4.8。日常图形界面用户仍只需原来的 `UpxDrop.exe`。

### CLI：结构化 JSON

下载 [UpxDrop-cli.exe](https://github.com/Jay1023CN/upx-drop/releases/latest/download/UpxDrop-cli.exe) 与对应的 [SHA-256](https://github.com/Jay1023CN/upx-drop/releases/latest/download/UpxDrop-cli.exe.sha256)。先创建专用于处理发布产物的目录，例如 `D:\ReleaseWork`，将需要处理的文件放入其中。

```powershell
.\UpxDrop-cli.exe version
.\UpxDrop-cli.exe help
.\UpxDrop-cli.exe inspect --root "D:\ReleaseWork" --input "My App.exe"
.\UpxDrop-cli.exe plan --root "D:\ReleaseWork" --operation compress --input "My App.exe" --output "My App-small.exe"
.\UpxDrop-cli.exe compress --root "D:\ReleaseWork" --input "My App.exe" --output "My App-small.exe" --preset balanced
.\UpxDrop-cli.exe decompress --root "D:\ReleaseWork" --input "My App-small.exe" --output "My App-restored.exe"
```

`inspect` 只返回 PE 格式、字节数及证书表存在情况（不验证数字签名有效性）；`plan` 检查参数和输出路径，不创建文件，也不猜测压缩率；`compress` / `decompress` 只创建明确指定的新文件，保留原文件。压缩可用 `fast`、`balanced`（默认）和 `best` 三种预设，解压不接受预设。`license` 输出完整开源许可文本。

标准输出为单行 UTF-8 JSON，可由脚本直接解析。退出码：`0` 成功；`1` 文件/引擎处理失败；`2` 参数、路径或文件格式不合法；`3` 跳过（例如签名文件或压缩没有变小，未创建输出文件）；`130` 取消。处理成功后可读取 `outputCreated`、`inputBytes`、`outputBytes`、`savedBytes` 和 `status`，不要仅依赖日志文字判断。

### 本地 MCP

AI 客户端启动可执行文件作为 stdio MCP server 无需本地端口、HTTP 服务、API Key 或账号。以下为支持 `mcpServers` JSON 配置的客户端示例，请替换实际路径，重启或刷新客户端：

```json
{
  "mcpServers": {
    "upx-drop": {
      "command": "C:\\Tools\\UpxDrop-cli.exe",
      "args": ["mcp", "--root", "D:\\ReleaseWork"]
    }
  }
}
```

本机 Windows 上运行的 Codex CLI / IDE 扩展可按其 [配置参考](https://developers.openai.com/codex/config-reference/) 在 `~/.codex/config.toml` 中设置 stdio 命令及参数：

```toml
[mcp_servers.upx-drop]
command = 'C:\Tools\UpxDrop-cli.exe'
args = ['mcp', '--root', 'D:\ReleaseWork']
```

仅支持本机 Windows 执行环境，不是远程 ChatGPT HTTP 插件。服务器支持 [2025-11-25 及较早的初始化协议](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle)（2024-11-05、2025-03-26、2025-06-18、2025-11-25），也支持 [2026-07-28 发现及无状态协议](https://modelcontextprotocol.io/specification/2026-07-28/basic/versioning)。只声明 tools 能力。

| MCP 工具 | 参数 | 行为 |
| :--- | :--- | :--- |
| `upx_inspect` | `input` | 只读 PE 基本信息 |
| `upx_plan` | `input`, `output`, `operation`, 可选 `preset`（仅压缩） | 只读检查操作是否合法 |
| `upx_compress` | `input`, `output`, 可选 `preset` | 创建独立压缩输出 |
| `upx_decompress` | `input`, `output` | 创建独立解压输出 |

可让 AI 先检查 `My App.exe`、计划压缩为一个新文件、经你确认后执行。建议客户端启用写操作确认。工具一次只处理明确指定的一份文件；大任务由你的构建脚本或客户端组织，不自动遍历文件夹。

**权限边界**：`--root` 为必填的本地专用目录，拒绝磁盘根目录、UNC、设备路径、备用数据流、目录穿越及符号链接/目录联接；输入仍须为有效 PE `.exe` / `.dll`（每份输入最大 512 MiB），输出须为同扩展名且尚不存在的路径。没有强制压缩、去签名、移除重定位、任意命令行执行能力。不会执行用户输入的 EXE/DLL，也不主动上传任何文件。元数据及工具结果可能由你的 AI 客户端传给其模型服务，请仅授权你愿意处理的目录。该路径限制不等同于操作系统沙盒；应使用可信、非共享且不会被不可信进程同时改动的工作目录。取消/失败清理临时副本，正式输出是一次不覆盖现有文件的移动操作。

## Windows 构建、测试和发布

无需 Node.js、Python、SDK 或 NuGet 包。使用 Windows 自带的 .NET Framework 4.8 编译器和 Windows PowerShell：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
powershell -ExecutionPolicy Bypass -File .\package.ps1
```

构建脚本在需要时从 UPX 官方 Release 下载固定版本，并验证仓库固定的 SHA-256。应用输出：`dist/UpxDrop/UpxDrop.exe` 和可选的 `dist/UpxDrop/UpxDrop-cli.exe`。打包输出：

- `outputs/UpxDrop.exe`：图形界面用户唯一需要下载的程序。
- `outputs/UpxDrop.exe.sha256`：自动更新校验附件。
- `outputs/UpxDrop-cli.exe` 与 `outputs/UpxDrop-cli.exe.sha256`：可选 CLI/MCP 工具及校验附件；不影响 GUI 自动更新。
- `outputs/UpxDrop-2026.1230.1-source.zip`：应用完整源码、构建脚本和 UPX 对应完整源码归档；与 EXE 在同一 Release 发布，运行程序不依赖它。

现有核心测试使用本地 fixture 子进程，覆盖备份、取消、原文件保护、签名检测和选项传递，不等同于真实 UPX 对所有软件的兼容性验证。另有更新元数据/完整性测试、内嵌引擎释放与缓存修复测试、两种窗口大小的 XAML 渲染检查，以及隔离目录只放一个 EXE 的离线启动检查。Windows 更新测试使用独立的旧/新 EXE fixture，验证退出后替换与重启、含中文/空格/单引号的路径，以及新 EXE 无法启动时还原旧程序。压缩文件备份默认关闭；自更新回滚仅在更新安装期间临时保留旧程序，两者相互独立。

可选的 `test-native.ps1` 使用 Visual C++ 开发者命令行或 PATH 中的 MinGW GCC 编译原生 PE fixture，使用内嵌官方 Windows UPX 验证实际压缩、解压、备份和压缩后程序行为；它不影响普通应用构建所需的依赖。

Windows CI 会运行上述真实引擎检查、构建、测试和上传 EXE、校验文件、源码包及界面截图。发布新版本时，同时修改 `src/Updater.cs` 的 `CurrentVersion`、`src/AssemblyInfo.cs` 和 `app.manifest` 的版本，新增对应的发布说明，再推送匹配的日期标签（例如 `v2026.1230.1`）；CI 通过后自动创建正式 GitHub Release。普通分支推送仅生成构建产物，不发布版本。

新增队列测试覆盖扫描去重、容量限制、取消、搜索和 CSV 转义；WPF 交互测试覆盖重试、筛选、移除、模式切换、处理中追加文件与取消扫描、进度与过滤批量刷新。MCP 协议测试覆盖初始化、发现、工具调用、错误、取消与请求限制；原生验证还通过真实 CLI 和 stdio MCP 处理良性 fixture（新输出、原文件保护、Unicode 和路径权限）。新增交互测试使用隔离的设置目录，不覆盖日常配置。

界面接入约定见 [UI-INTEGRATION.md](docs/UI-INTEGRATION.md)。

## 开源与许可

Copyright (C) 2026 Jay1023CN and contributors. GPL-2.0-or-later，见 [LICENSE](LICENSE)。项目地址：https://github.com/Jay1023CN/upx-drop ，界面底部也可打开该地址及许可文本。

程序内嵌并运行未修改的官方 UPX。原始许可见 [tools/UPX-LICENSE](tools/UPX-LICENSE) 和 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。每次发布同时提供对应源码包；许可和源码归档无需放在用户 EXE 旁才能运行。
