<div align="center">

<img src="https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.1/src/Assets/AppIcon.png" width="72" height="72" alt="UPX Drop 图标">

# UPX Drop 1.4.1

**Windows EXE / DLL 批量压缩与解压**

单 EXE 免安装 · 内置官方 UPX 5.2.1 · 多核并发本地处理

[**下载 Windows 版**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.1/UpxDrop.exe)　·　[使用说明](https://github.com/Jay1023CN/upx-drop#readme)　·　[反馈问题](https://github.com/Jay1023CN/upx-drop/issues)

</div>

本次为 1.4 系列的维护更新，保留原有界面、官方 UPX 引擎和文件保护策略，着重改善长队列的处理与结果显示可靠性。

## 本次更新

- **修复结果缓存显示**：重试失败或取消的文件时清除过期的处理后大小与变化比例。更新字节数后，各列不再因读取顺序不同而显示旧结果。
- **优化大队列任务调度**：批内以单向游标领取待处理项，避免每次从头遍历整个队列；批量移除改为按原顺序线性整理。保持处理中追加文件、取消及重试的实际行为。
- **严格校验自动更新版本号**：仅接受 `v主.次.修订` 形式的稳定版本，避免非规范版本标签被误识别为可用升级。
- **增强回归测试**：新增 30,000 次缓存显示属性检查、1,000 组生成队列测试及 6 个非法版本标签回归用例；保留真实 Windows UPX、原文件备份、ASLR、更新替换与回滚、WPF 操作及布局检查。

在 5,000 项队列的独立任务选择微基准中，候选选择器中位耗时由约 56.18 毫秒降至约 0.056 毫秒（同机、同输入、多轮交替测量）。此数字仅针对队列选择，不代表整个文件压缩过程的速度提升；总耗时仍取决于文件、UPX 引擎、磁盘和硬件。

![UPX Drop 1.4 系列主界面](https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.1/docs/images/workspace.png)

<p align="center"><sub>沿用 1.4 系列界面；图中压缩结果为原生测试程序示例。</sub></p>

## 下载与更新

适用于 **Windows 10 / 11 x64**，需要 **.NET Framework 4.8**。已有用户可通过程序自动更新；也可手动下载主程序。

| 下载文件 | 用途 |
| :--- | :--- |
| [**UpxDrop.exe**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.1/UpxDrop.exe) | 单文件主程序，无需安装。 |
| [UpxDrop.exe.sha256](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.1/UpxDrop.exe.sha256) | 主程序的 SHA-256 校验文件。 |
| [UpxDrop-1.4.1-source.zip](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.1/UpxDrop-1.4.1-source.zip) | 应用完整源码、构建脚本及对应 UPX 源码。 |

文件处理全在本地完成，不上传文件。压缩校验通过后，发布用户的软件之前仍应运行原程序确认功能正常。
