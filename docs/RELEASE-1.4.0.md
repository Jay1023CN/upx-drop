<div align="center">

<img src="https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.0/src/Assets/AppIcon.png" width="72" height="72" alt="UPX Drop 图标">

# UPX Drop 1.4.0

**Windows EXE / DLL 批量压缩与解压**

单 EXE 免安装 · 内置官方 UPX 5.2.1 · 多核并发本地处理

[**下载 Windows 版**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.0/UpxDrop.exe)　·　[使用说明](https://github.com/Jay1023CN/upx-drop#readme)　·　[反馈问题](https://github.com/Jay1023CN/upx-drop/issues)

</div>

UPX Drop 把 UPX 命令行做成了可直接操作的图形界面。拖入 EXE、DLL 或整个文件夹，选择压缩强度，就能批量给程序瘦身；也能解压 UPX 压缩过的文件。

![UPX Drop 1.4.0 主界面：批量压缩队列、体积统计与控制面板](https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.0/docs/images/workspace.png)

<p align="center"><sub>主界面 · 图中为原生测试程序的实际处理结果，压缩率取决于文件本身。</sub></p>

## 本次更新

- **全新苹果原生风格界面**：采用双栏工作台布局（纯白主画布 + 银雾灰检查器侧边栏 + 底部细线状态栏），融合 Windows 11 原生标题栏配色，全新陶瓷银与苹果蓝图标、双箭头下拉框、浮影分段控制条、圆角胶囊进度条与极细滚动条。
- **多核并行批处理**：队列处理升级为有界多核并发执行（最多 8 路并行），处理期间追加的新文件会即时唤醒空闲核心加入队列。
- **全链路底层性能提速**：
  - 子进程退出检测改为事件驱动，消除 80ms 轮询等待与取消延迟；
  - 源文件读取改为 `256 KB` 单遍流式拷贝 + 增量 SHA-256 校验，大文件读取 I/O 减半；
  - 启动缓存命中内置 UPX 时跳过内置压缩包解压与重复哈希，启动更快；
  - 目录扫描改为单系统调用遍历，无筛选词时队列行更新不再全表重绘，大队列浏览与处理更流畅。

![UPX Drop 新手教程](https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.0/docs/images/tutorial.png)

<details>
<summary>查看空队列界面</summary>

![UPX Drop 空队列](https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.0/docs/images/workspace-empty.png)

</details>

## 主要功能

| 功能 | 能做什么 |
| :--- | :--- |
| **多核批量处理** | 递归扫描文件夹、自动去重，多核并行压缩与解压，一次最多加入 5000 个文件。 |
| **三档压缩** | 快速、均衡、极致，按速度和体积需求选择，默认使用均衡。 |
| **队列管理** | 自动或手动开始，处理中可追加文件、停止任务，失败或取消后可重试。 |
| **搜索筛选** | 按文件名、路径或状态查找；支持多选移出队列、清理已完成记录。 |
| **结果统计** | 查看前后体积、变化比例、节省空间与详细日志，支持导出 CSV。 |
| **原文件保护** | 先处理副本，压缩校验通过后再替换；失败或取消时保留原文件，可选独立备份。带数字签名、压缩后未变小的文件自动跳过。 |
| **高级设置** | 调整图标、附加数据、导出区段和重定位数据的处理方式，或尝试全部压缩方法。 |
| **新手教程** | 自动展示三步操作，可直接翻页，随时退出。 |
| **自动更新** | 检查 GitHub 新版本，下载并校验后，在退出时完成更新。 |

<details>
<summary><b>查看高级设置截图</b></summary>

![UPX Drop 1.4.0 高级设置：压缩方法、附加数据与图标处理](https://raw.githubusercontent.com/Jay1023CN/upx-drop/v1.4.0/docs/images/workspace-advanced.png)

可根据文件需要调整压缩选项，日常使用选择默认的“均衡”即可。

</details>

## 下载与使用

适用于 **Windows 10 / 11 x64**，需要 **.NET Framework 4.8**。无需安装，也无需另行下载 UPX。

1. 下载 [**UpxDrop.exe**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.0/UpxDrop.exe)，直接运行。
2. 选择压缩或解压，按需开启“保留原文件备份”。
3. 拖入文件或文件夹。默认自动开始，也可关闭自动开始后手动处理。

| 下载文件 | 用途 |
| :--- | :--- |
| [**UpxDrop.exe**](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.0/UpxDrop.exe) | 软件主程序，日常使用只需下载这个文件。 |
| [UpxDrop.exe.sha256](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.0/UpxDrop.exe.sha256) | 主程序的 SHA-256 校验文件。 |
| [UpxDrop-1.4.0-source.zip](https://github.com/Jay1023CN/upx-drop/releases/download/v1.4.0/UpxDrop-1.4.0-source.zip) | 应用完整源码、构建脚本及对应 UPX 源码。 |

文件处理全在本地完成，不上传文件，支持离线使用。压缩校验通过后，发布前仍需要运行原程序确认功能正常。
