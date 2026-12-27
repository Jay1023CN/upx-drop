<div align="center">

<img src="https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.5.0/src/Assets/AppIcon.png" width="72" height="72" alt="UPX Drop 图标">

# UPX Drop 1.5.0

**Windows EXE / DLL 批量处理 · 自动化 CLI · 本地 AI / MCP**

内置官方 UPX 5.2.1 · 两个可独立运行的 Windows EXE · 无额外运行时

[**图形界面下载**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop.exe)　·　[**CLI / MCP 下载**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop-cli.exe)　·　[使用与 AI 接入说明](https://github.com/Jay1023CN/upx-drop#命令行与-ai--mcp可选)

</div>

## 新功能：自动化基座

- **独立 CLI**：支持帮助、版本、许可证、PE 信息检查、只读操作计划、压缩与解压。单行 UTF-8 JSON 结果和固定退出码便于 AI、CI 和构建脚本使用。GUI 仍可单独运行。
- **本地 stdio MCP**：支持现代无状态发现协议与传统初始化协议，提供 `upx_inspect`、`upx_plan`、`upx_compress`、`upx_decompress` 四个工具。无需 Python、Node.js、HTTP 端口、API Key；AI 客户端通过本地命令启动。
- **明确的文件边界**：用户指定本地专用工作目录；必须指定输入和新的独立输出文件，拒绝覆盖原件、已有输出、路径逃逸及目录联接。保留签名文件跳过、ASLR、官方引擎校验等原有保护；不执行输入程序，不提供任意命令行执行或强制压缩接口。
- 中文 README 新增 CLI 示例、JSON、MCP 和本地 Codex 配置。AI 处理前可先检查及计划操作；建议客户端启用写操作确认。

## 性能优化

合并后台队列的高频统计、筛选刷新为最多约 100 毫秒一次，降低密集任务完成时的 UI 重绘开销；用户主动修改筛选、查看详情和处理结束仍正常及时更新。沿用 v1.4.1 的批内游标及线性删除改进。

同机独立性能验证：5,000 条队列、250 次密集完成事件，UI 汇总刷新中位耗时无筛选从 21.823 ms 降至 2.707 ms（约 8.06×），带筛选从 169.418 ms 降至 0.837 ms（约 202.4×）。真实 UPX 端到端测试：24 个原生文件压缩中位 326→326 ms、12 个解压 105→108 ms，差异未超出测量波动。以上加速针对 UI 调度和可重复的指定负载，不代表所有压缩任务具有同样倍率。

CLI 与 MCP 同版本新进程开销对比（7 轮交替、每轮 8 个 222,988 B 的良性原生测试文件，未清空系统文件缓存）：CLI `version` 新进程中位 65.78 ms，MCP 启动、握手与工具列表约 94.34 ms；8 次信息检查，逐次 CLI 启动合计 568.63 ms，持久 MCP 热会话 9.85 ms，含启动 104.02 ms。8 次真实压缩分别为 1,241.19 ms、516.24 ms 与含启动 611.21 ms；全部 56 对压缩输出逐字节一致，输入 SHA-256 保持不变。使用持久 MCP 可复用进程，实际收益取决于工作负载。

## 质量验证

在原有核心、队列、更新、真实 UPX 和界面检查之外，加入 46 项 MCP 协议回归测试、19 项真实 CLI/MCP 处理检查和 8 项高频刷新回归，包括消息格式、初始化与发现、取消、路径权限、Unicode、独立输出、原件不变与 ASLR。

## 下载

| 文件 | 用途 |
| --- | --- |
| [UpxDrop.exe](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop.exe) | 图形界面，正常用户只下载这个文件。 |
| [UpxDrop.exe.sha256](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop.exe.sha256) | GUI 校验。 |
| [UpxDrop-cli.exe](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop-cli.exe) | 可选 CLI 与 stdio MCP，不依赖 GUI。 |
| [UpxDrop-cli.exe.sha256](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop-cli.exe.sha256) | CLI 校验。 |
| [UpxDrop-1.5.0-source.zip](https://github.com/Jay1023CN/upx-drop/releases/download/v1.5.0/UpxDrop-1.5.0-source.zip) | 完整应用及官方 UPX 对应源码。 |

支持 Windows 10 / 11 x64 与 .NET Framework 4.8。GUI 用户可以沿用自动更新；CLI 工具为额外下载项，需手动更新。UPX Drop 不主动上传文件，但 AI 客户端可能将工具结果发送给其模型服务。只授权可信的专用工作目录。
