<div align="center">

  <a href="https://beso1227.github.io/Deltempo/">
    <img src="docs/social-preview.png" alt="Deltempo —— 纯净精准的 Windows 清理器与内存优化器" width="100%" />
  </a>

  <br />

  # Deltempo：开源 Windows 清理器、应用卸载器与内存优化器

  <p align="center">
    <strong>README:</strong>
    <a href="README.md">🇬🇧 English</a> ·
    <a href="README.es.md">🇪🇸 Español</a> ·
    <b>🇨🇳 简体中文</b> ·
    <a href="README.hi.md">🇮🇳 हिन्दी</a> ·
    <a href="README.fr.md">🇫🇷 Français</a> ·
    <a href="README.pt-BR.md">🇧🇷 Português</a> ·
    <a href="README.ar.md">🇸🇦 العربية</a> ·
    <a href="README.ru.md">🇷🇺 Русский</a> ·
    <a href="README.ja.md">🇯🇵 日本語</a>
  </p>

  <p><strong>免费开源的 Windows 清理与内存优化工具 —— 一款为 AI 时代打造、零遥测的 CCleaner 替代品。内置 AI 分析，并可通过 MCP 由编码代理全面控制。包含磁盘地图、扫描历史、已验证卸载/撤销保险库、重复文件、深度卸载器与崩溃诊断。Winget · Scoop · 一行 PowerShell 安装。</strong></p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/Deltempo.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/download-windows.svg"><img alt="下载最新版 Deltempo（Windows）" src="docs/assets/badges/download-windows.svg" height="48" /></picture></a>
    <a href="https://beso1227.github.io/Deltempo/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/official-website.svg"><img alt="访问 Deltempo 官方网站" src="docs/assets/badges/official-website.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/deltempo_cli.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/cli-installer.svg"><img alt="下载 Deltempo 无界面 CLI" src="docs/assets/badges/cli-installer.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/star-repo.svg"><img alt="在 GitHub 上为 Deltempo 点星" src="docs/assets/badges/star-repo.svg" height="48" /></picture></a>
  </p>

  <p>
    <a href="https://beso1227.github.io/Deltempo/downloads/"><picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://beso1227.github.io/Deltempo/downloads-chart-dark.svg">
      <img alt="Deltempo 下载量：每个 GitHub 版本发布后的累计总数" src="https://beso1227.github.io/Deltempo/downloads-chart-light.svg" width="100%">
    </picture></a>
    <br>
    <a href="https://github.com/Beso1227/Deltempo/releases"><img alt="Total downloads (live)" src="https://img.shields.io/github/downloads/Beso1227/Deltempo/total?style=flat&amp;label=DOWNLOADS&amp;color=8B5CF6&amp;labelColor=16212B" height="28" /></a>
    <a href="https://beso1227.github.io/Deltempo/downloads/">实时交互式下载图表 &rarr;</a>
  </p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0&labelColor=16212B"><img alt="最新版本" src="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/actions/workflows/ci.yml"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github&labelColor=16212B"><img alt="CI 构建状态" src="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github" height="28" /></picture></a>
    <a href="docs/TESTING.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/tests-1989_passed-00F2B0?style=flat&label=QUALITY&labelColor=16212B"><img alt="测试：1989 通过，0 失败" src="https://img.shields.io/badge/tests-1989_passed-00F2B0?style=flat&label=QUALITY" height="28" /></picture></a>
    <a href="LICENSE"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github&labelColor=16212B"><img alt="许可证：MIT" src="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github" height="28" /></picture></a>
  </p>

  <p>
    <a href="https://dotnet.microsoft.com/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/.NET-10-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white&labelColor=16212B"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white" height="28" /></picture></a>
    <a href="https://learn.microsoft.com/dotnet/csharp/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white&labelColor=16212B"><img alt="C# 14" src="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white" height="28" /></picture></a>
    <a href="#at-a-glance"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows&labelColor=16212B"><img alt="平台支持" src="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY&labelColor=16212B"><img alt="便携式单文件" src="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#privacy"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY&labelColor=16212B"><img alt="零遥测，100% 离线" src="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY" height="28" /></picture></a>
    <a href="docs/THREAT_MODEL.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY&labelColor=16212B"><img alt="STRIDE 加固" src="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md#safety-pipeline"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY&labelColor=16212B"><img alt="两阶段校验的安全机制" src="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY&labelColor=16212B"><img alt="NT 内核原生内存引擎" src="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#quick-start"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP&labelColor=16212B"><img alt="一行命令安装" src="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github&labelColor=16212B"><img alt="GitHub 星标" src="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/pulls"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING&labelColor=16212B"><img alt="欢迎提交 PR" src="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING" height="28" /></picture></a>
  </p>

  <p>
    <sub>
      <a href="docs/ARCHITECTURE.md">架构</a> &middot;
      <a href="docs/THREAT_MODEL.md">威胁模型</a> &middot;
      <a href="docs/TESTING.md">测试指南</a> &middot;
      <a href="docs/BENCHMARKS.md">基准测试</a> &middot;
      <a href="docs/RELEASES.md">发布工程</a> &middot;
      <a href="SECURITY.md">安全策略</a> &middot;
      <a href="#quick-start">快速开始</a>
    </sub>
  </p>

  <br />

  <video src="docs/deltempo.mp4" poster="docs/deltempo.webp" controls preload="metadata" width="100%"></video>

</div>

---

  <a id="at-a-glance"></a>

## 首款为 AI 时代打造的 Windows 清理应用

**Deltempo 将精密 Windows 清理工具、深度卸载工具、实时进程/启动管理器、原生 NT 内核内存优化、系统修复工具、经实测的磁盘情报，以及编程智能体控制层整合到一款可移植的开源应用中。**

> **AI 智能体会检查并提出方案。Deltempo 的确定性安全引擎决定什么可以发生。**

只需粘贴一次，即可连接任意兼容 MCP 的编程智能体——设置 → **AI 智能体（MCP）** → **复制智能体提示词**——智能体便能检查你的电脑、解释什么占用了空间、对可回收机会进行排序，并准备试运行清理计划。未经明确的一次性确认码，任何内容都不会被删除。每一个数字都是实测的、由实测数据推导的，或明确标记为不可用。

---

## Deltempo 为何存在

大多数清理工具要求你信任一个黑箱。Deltempo 的构建理念恰恰相反：

- **实测，绝不虚构。** 扫描总计来自实际遍历。未知项会被点名。“已回收”表示执行后已验证——而不是从清理前估算中复制。
- **删除前先安全。** 文件会被分类为不同的风险等级，先制定计划，限定在已授权的根目录内，对近期修改过的文件进行保护，并在删除前立即重新验证。
- **无需安装。** Deltempo 是一款可移植的单文件 GUI，外加一个配套的控制台 CLI。无账户、无广告、无捆绑优惠、无后台服务、无遥测。
- **人类和智能体使用相同的事实。** GUI、JSON CLI、`ask` 命令、健康报告和 MCP 服务器都公开相同的实测状态和安全决策。
- **修复路径保持可见。** 当某个文件或位置不能被触碰时，Deltempo 会解释拒绝原因，而不是悄悄隐藏或猜测。

---

## 全部功能一览

### 🧹 精密存储清理 — 26+ 个范围

> 跨 Windows、浏览器、游戏、开发工具、消息应用和 Microsoft Store 应用的一次性缓存和日志——在提供清理前先进行分类。

- 26+ 个已注册范围，涵盖用户/系统临时文件、浏览器缓存、GPU 和游戏着色器缓存、开发工具包、消息/媒体缓存、日志、转储文件、缩略图、Windows Update 残留、Delivery Optimization 数据等。
- **24 小时安全防护**选项：默认保护近期修改过的文件不被清理。
- 在关键之处**优先试运行**，执行前提供按类别划分的预览。
- **回收站模式**可实现可恢复删除，或仅在明确选择时才永久删除。
- **TOCTOU 重新验证**：在取消链接前立即执行：再次检查规范路径、属性、边界和安全状态。
- 对看似缓存但至关重要的位置**有意拒绝**——MSI 源缓存、每用户 .NET 安装根目录、仅有驱动厂商目录的根目录、Cargo 解压的源文件、Audacity 恢复数据、Defender 回滚数据和 EA Desktop 设置。
- 根据 AppModel 存储库证据检测孤立的 Microsoft Store 应用，保守地报告，从不预先选中。

### 🗺️ 磁盘地图 — 精确查看每个字节的位置

> 将任意文件夹变成交互式地图：每个文件按字节大小显示，每个文件夹都可深入浏览，每次扫描都会被记录。

- 选择任意文件夹或驱动器。结果会以 **Treemap**、**Sunburst**、**Circles** 或等距 **Disk City** 视图呈现。
- 点击文件夹即可深入浏览；面包屑导航可带你返回上层。
- 按大小、时间/安全背景，或可解释的回收评分着色。
- 尾部会折叠进“其他”分桶，但总计不变——瓷砖更少，绝不会减少所声称的字节数。
- **扫描历史记录：** 每次扫描都会保存。比较任意两次扫描，即可查看新增、删除、增大或缩小了什么。
- **实时监视：** 变化的文件会原位闪烁，并按观察到的增长对写入最频繁的文件进行排名。
- **查询语法：** 使用 `size>500mb ext:mp4 used>1y` 等表达式进行筛选，并会在运行前显示自然语言翻译结果。
- **人类尺度的工具提示：** 仅当存在足够多可比较的文件时，才根据该文件夹自身的照片/视频/音频计算上下文。
- **导出：** CSV 数据、SVG 图表、PNG 快照或平衡卷收据。

### 📊 趋势、预算、预测和缺失 GB 的收据

- **趋势**图表会绘制已保存快照的总字节数，并总结自上次扫描以来的净变化。
- **磁盘已满和预算预测**仅在有足够稳定的历史记录时才使用线性回归。历史不足、时间跨度不足一天、用量正在下降或增长杂乱无章，都会返回诚实的拒绝，而不是捏造的日期。
- **文件夹预算**会显示已用与上限的对比，以及固定文件夹的预计超限日期。
- **卷核算**会将总空间/已用空间/可用空间与实测项对账，这些实测项包括遍历的文件、内核内存文件、回收站、VSS 存储，以及适用时的组件存储。剩余部分被命名为**未核算**——绝不会为了看起来整齐而折入另一行。
- **最新优先的扫描记录**让增长可归因，而不是神秘莫测。

### ♻️ 已验证的转移：卸载转移与撤销保险库

- **Offload** 会将文件复制到另一驱动器，从目标位置读回并逐字节用 SHA-256 验证每个副本，写入清单，失败时回滚整个批次，然后才回收原文件。从不覆盖已有目标位置。
- **Undo Vault** 可选地在批量回收前存储经哈希验证的副本，带大小上限、保留期修剪，并可逐字节一致地恢复（包括时间戳），即使回收站已清空。
- 如果某个文件大到无法保护，就会让它保持未删除，而不是无保护地删除。

### 🔍 大文件、重复文件和回收情报

- **大文件检查器**，带 AI 分类分组、安全等级、排序、可解释的裁决、移至回收站、在资源管理器中显示，以及一次性检查。
- **精确重复文件**分阶段查找——大小分组、文件头哈希，然后完整 SHA-256——这样扫描保持快速，又不削弱证明力。
- **近似重复图像**使用感知 dHash 分组来查找缩放/重新编码的副本。这仅用于报告：感知相似性不会被视为字节完全相同。
- **可解释回收评分**使用大小百分位、时间/上次使用证据、可再生性、是否存在重复文件、Windows 下载标记，以及其他位置可证明的备份来对机会进行排名。未实测的信号会降低置信度并被点名；零分绝不会替代“未知”。评分的作用是排序和解释——安全等级仍然是删除的门槛。
- **卷核算**会公开平衡收据，而不是假装可见文件解释了每一个已用字节。

### 🎮 游戏和应用情报

- **Steam 库：** 真实解析 `libraryfolders.vdf`，在 Steam 报告的大小旁边显示实测安装大小；基础安装、着色器缓存和 Workshop 内容分别实测。只有着色器缓存会被呈现为可回收，因为它会再生。
- **AppData 占用报告：** 只读地按从大到小列出 AppData 消耗，并附带孤立 Store 应用的证据。
- **深度应用卸载器：** 注册表和 Store 清单、静默批量移除、可选还原点、残留的 AppData/ProgramData/注册表/启动项/快捷方式清理，以及针对损坏安装程序的强制清除。
- **错位凭据查找器：** 仅通过名称/位置查找不在其正确归属位置的类密钥文件。从不读取内容；没有删除按钮——只能在确认后重命名到其应有位置。

### ⚡ 启动、进程和系统情报

- 启动管理器，带影响评级和三级“禁用后会出问题吗？”裁决。
- 通过 Deltempo 自有的注册表备份区实现可逆的启动项禁用。
- 实时进程管理器，带内存占用、图标、发布者/路径上下文、工作集修剪和受保护的终止。
- 使用确定性本地证据的服务/启动情报，仅在启用时才可选进行在线 AI 增强。
- 应用描述和身份证据有助于区分真正的系统组件和可弃的启动器。

### 🧠 原生 Windows 内存优化

- 使用有据可查的 Windows/NT 机制，例如备用列表处理、工作集修剪、系统缓存处理、已修改页面处理和相关内存区域。
- **修剪排除项：** 在设置 → 内存中固定那些绝不能被 RAM 引擎、Smart Clean 或 CLI 加速路径修剪工作集的进程。
- 受保护进程的拒绝仍然居于核心；用户排除项是在安全规则之上增加一层，而不是取代安全规则。
- **系统托盘中键点击**会立即清除备用内存。
- 按压力触发和计划触发的优化选项都是实测的且感知权限。

### 🛠️ 系统修复和维护

- SFC、DISM 组件存储分析/修复、WinSxS 清理、CHKDSK、Windows Update/BITS 重置、网络重置，以及还原点/VSS 管理。
- Chris Titus Tech WinUtil 启动器集成（第三方；已链接并致谢，不作为 Deltempo 代码捆绑）。
- 计划访问/任务和 AutoClean 在已配置时，受首次运行预览、滚动周上限、单次运行上限和先询问阈值的保护。
- 带分阶段完整性检查、实测报告和面向恢复的事务处理的已签名更新流程。

### 🤖 会解释的 AI——不会凌驾于安全之上

- 可选的多提供商 AI 分析，针对大文件、启动项和已安装应用。
- 提供商包括内置本地情报，以及用户配置的在线/本地端点（例如 Ollama），并进行验证和凭据处理。
- AI 输出是咨询性上下文。它不能把受保护文件提升为可删除文件；确定性安全引擎仍然具有权威性。
- 缓存的 AI 报告会根据保留设置过期，以免过时的裁决冒充最新证据。
- **回收评分**刻意不是预言机：每一个贡献项和缺失信号都可以被检查。

### 🔌 编程智能体控制：CLI + MCP

> 一个可移植的 CLI 二进制程序可供人类、脚本、CI 和兼容 MCP 的编程智能体使用。无需单独安装服务器，也无网络监听器。

#### 一次粘贴连接智能体

1. 在 Deltempo 中打开**设置 → AI 智能体（MCP）**。
2. 点击**复制智能体提示词**。
3. 将其粘贴到 Claude、Cursor、Copilot 或其他兼容 MCP 的智能体中。
4. 让智能体注册 Deltempo、重新加载其工具，并运行健康报告。

兼容服务器命令就是：

```text
<path-to-deltempo_cli.exe> mcp
```

#### MCP 工具

| 工具 | 用途 |
| :--- | :--- |
| `get_health_report` | 实测的电脑档案；`deep=true` 会添加重复文件和 Steam |
| `get_drive_status` | 实测的系统驱动器容量和可用空间 |
| `get_recent_errors` | 近期本地崩溃事件元数据 |
| `list_scan_history` | 某个文件夹的已保存快照 |
| `diff_scan_history` | 新增/删除/变化的文件和净字节变化 |
| `find_duplicates` | 精确重复文件分组和浪费的字节 |
| `find_near_duplicate_images` | 感知图像重复文件分组（仅用于报告） |
| `get_volume_accounting` | 平衡已用空间的收据 |
| `list_steam_libraries` | 库/游戏和着色器缓存总计 |
| `get_reclaim_opportunities` | 已排名、可解释的可回收候选 |
| `plan_cleanup` | 创建试运行清理计划和确认码 |
| `execute_plan` | 仅凭该计划有效、未过期的一次性确认码执行 |

#### 智能体安全保证

- 智能体可以检查并提出方案。
- 破坏性执行需要计划 ID 加上其一次性确认码。
- 确认码会过期、一次性使用，并且仅以哈希形式存储。
- 每条路径都会在执行时由 GUI 和 CLI 所使用的同一确定性安全引擎重新验证。
- 计划、拒绝、执行和失败都会在本地记录。
- MCP 仅使用本地 stdio；Deltempo 不会为智能体打开网络监听器。

#### 没有 MCP 客户端？直接使用同一引擎

```powershell
deltempo report --json
deltempo report --deep --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo ask "clean old temp files" --json
```

`ask` 会先显示其本地翻译。清理意图会创建试运行计划；它绝不会直接删除。

### 🩺 诊断和崩溃报告

Deltempo 的设计使失败产生证据，而不是死胡同。

- 本地事件包会捕获异常类型/消息、内部异常、已清理的堆栈证据、错误码、应用/OS/运行时详情、实测的驱动器状态、操作上下文，以及脱敏后的近期日志尾部。
- 机密、令牌、用户名、精确的配置文件前缀和文件内容默认都会脱敏。
- 崩溃对话框提供**复制诊断信息**、**复制日志文件**、**打开诊断文件夹**和**在 GitHub 上报告**。
- GitHub 按钮会在固定的 Deltempo 存储库主机上打开一个预填的崩溃报告表单。不会自动提交任何内容。
- 终端事件可以使用以下命令检查：

```powershell
deltempo diagnostics list
deltempo diagnostics show <incident-id>
deltempo diagnostics open
```

- 除非用户明确复制、附加或提交报告，否则诊断信息只保留在本地。

### 🎨 体验和无障碍

- Deltempo GUI 和 CLI 共享同一安全和测量引擎。
- 全产品支持深色/浅色主题、高对比度状态、键盘焦点和感知 RTL 的布局。
- CLI 在交互式终端上有动画 Slant/Ocean 横幅，而 JSON、管道、静默、`NO_COLOR` 和 `--no-anim` 输出保持干净且对机器安全。
- 系统托盘集成无需打开主窗口即可提供快速内存操作。

---

## 🧭 Deltempo 的对比

| 能力 | **Deltempo** | 典型清理工具 | BleachBit | Bulk Crap Uninstaller | Windows Storage Sense |
| :--- | :---: | :---: | :---: | :---: | :---: |
| 许可证与代码库 | **MIT 开源** | 专有 | GPLv3 | Apache 2.0 | 专有 |
| 遥测 | **零；默认离线** | 不一 | 零 | 最少 | Windows 诊断 |
| 广告/捆绑优惠 | **从不** | 经常 | 无 | 无 | 无 |
| 精密缓存范围 | **26+ 个实测范围** | 基本 | 有限 | 不适用 | 基本 |
| 交互式磁盘情报 | **磁盘地图 + 历史记录 + 预测** | 有限 | 有限 | 无 | 基本细分 |
| 重复文件发现 | **精确 + 感知** | 基本 | 有限 | 无 | 无 |
| 已验证的卸载转移/撤销保险库 | **是** | 无 | 无 | 无 | 无 |
| 原生内存区域 | **是** | 有限/付费 | 无 | 无 | 进程基础功能 |
| 启动情报 | **三级裁决** | 开关列表 | 无 | 注册表列表 | 基本指标 |
| 深度卸载 + 残留 | **是** | 付费/部分 | 无 | 是 | 基本 |
| 系统修复 | **集成 SFC/DISM/CHKDSK** | 付费/部分 | 无 | 无 | 手动 |
| AI 分析 | **可选、咨询性、受安全门控** | 不一 | 无 | 无 | 无 |
| 编程智能体 | **MCP + JSON CLI + ask** | 有限 CLI | 基本 CLI | 基本 CLI | 无 |
| 计划/确认智能体安全 | **一次性且会过期的计划** | 无 | 无 | 无 | 无 |
| 崩溃诊断 | **本地包 + 一键 GitHub 报告** | 不一 | Issue/日志 | 日志 | Windows 反馈 |
| 分发 | **可移植单文件 GUI + CLI** | 安装程序/服务 | 安装程序/可移植版 | 安装程序/运行时 | 内置 |

---

## 💻 CLI 要点

日常命令：

```powershell
deltempo scan
deltempo clean --dry-run
deltempo smart-clean --dry-run
deltempo deep-clean --dry-run
deltempo boost
deltempo large
deltempo appdata-report --top 15
deltempo duplicates --perceptual
deltempo status
deltempo report --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo mcp
```

有用的标志包括 `--json`、`--dry-run`、`--recycle-bin`、`--safe`、`--yes`、`--silent`、`--deep`、`--root`、`--top` 和 `--no-anim`。运行 `deltempo help` 查看完整参考。

---

## 🛡️ 安全与隐私模型

Deltempo 的核心承诺刻意非常狭窄：

1. **先计划，后行动。** 试运行输出会显示与执行时相同的确定性计划。
2. **先分类，后提供。** 用户文档、凭据、活动会话、受保护的系统路径、重解析点逃逸，以及至关重要的“看似缓存”的位置都会保守处理。
3. **先重新验证，后删除。** 状态可能在扫描和执行之间变化；Deltempo 会在操作时点再次检查。
4. **行动后测量。** 报告的释放字节数基于已完成的操作，而不是乐观估算。
5. **默认本地。** 诊断信息、扫描历史记录、日志和设置都保留在用户电脑上。网络功能是明确且自愿启用的。
6. **智能体提出方案；引擎作出决定。** MCP 和 AI 永不会绕过 ProtectionPolicy、根目录约束、重解析点检查或确认要求。

---

## ❓ 常见问题

**Deltempo 真的是免费且开源的吗？**
是的。Deltempo 使用 MIT 许可证，没有广告或捆绑优惠，并且无需安装即可便携使用。

**它会发送遥测数据吗？**
不会。核心扫描、清理、内存、卸载和诊断报告都在本地运行。在线 AI 和更新检查是单独的、明确的功能。

**AI 智能体会自行删除文件吗？**
不会。智能体清理从试运行计划开始。执行需要其一次性确认码，而且 Deltempo 会在执行时重新验证每条路径。

**如果 Deltempo 崩溃，会发生什么？**
它会尽可能捕获脱敏的本地事件包。崩溃对话框允许你复制诊断信息/日志文件，或打开预填的 GitHub 报告。不会自动提交任何内容。

**支持哪些 Windows 版本？**
在受支持的 64 位/ARM64 构建上支持 Windows 10 和 Windows 11。

**我需要保持终端打开吗？**
不需要。GUI、CLI、计划维护和 MCP 会话都只在启动时运行。

---

## 🤖 致 AI 智能体和集成商

Deltempo 为答案引擎和自动化发布结构化上下文：

| 资源 | 用途 |
| :--- | :--- |
| `docs/llms.txt` | 简明的产品概述和能力 |
| `docs/llms-full.txt` | 完整的上下文、CLI 参考、对比和常见问题 |
| `docs/ai-catalog.json` | 结构化元数据、版本、能力和下载端点 |
| `deltempo report --json` | 实时实测的机器档案 |
| `deltempo mcp` | 面向编程智能体的交互式本地 MCP 工具 |

---

  <a id="quick-start"></a>

## 🚀 快速开始

> ### ⚡ 一行命令即可运行
>
> ```powershell
> irm https://beso1227.github.io/Deltempo/win | iex
> ```
>
> 下载最新版本，校验其 SHA-256，缓存到 `%LOCALAPPDATA%\Deltempo\bin`，然后启动它。
> 更想要无界面控制台二进制？把 `win` 换成 [`win-cli`](https://beso1227.github.io/Deltempo/)。
>
> ### 💻 ……CLI 也已就绪
>
> 首次启动会为你安装 `deltempo` 命令 —— `cmd.exe`、PowerShell 与 <kbd>Win</kbd>+<kbd>R</kbd> 全都可用。
> 之后请打开一个**新的**终端窗口，然后：
>
> ```powershell
> deltempo test        # 自检引擎
> deltempo status      # 实时磁盘 + RAM 遥测
> deltempo register --status
> ```

### 方式一：便携式独立可执行程序（推荐）

1. 从 [最新发布](https://github.com/Beso1227/Deltempo/releases/latest) 页面下载 **`Deltempo.exe`**。
2. 直接运行 `Deltempo.exe`（无需安装程序，自包含单文件）。
3. 点击**立即扫描**或**一键深度清理**即可回收空间。

### 方式二：终端单行命令（PowerShell）

直接从终端启动最新版本 —— 无需浏览器，无需安装程序：

```powershell
irm https://beso1227.github.io/Deltempo/win | iex
```

引导脚本会下载最新的 `Deltempo.exe`，将其 SHA-256 与已发布的 `checksums.sha256` 进行比对校验，缓存到 `%LOCALAPPDATA%\Deltempo\bin`，然后启动它。如需无界面 CLI 二进制，请使用 `win-cli` 入口：

```powershell
irm https://beso1227.github.io/Deltempo/win-cli | iex
```

如果清单无法读取，或哈希值不匹配，安装程序会中止并不运行任何已下载的内容 —— 校验绝不会被跳过。请注意 `iex` 不接受任何参数，因此目标由入口点选择，而不是通过 `-Cli` 开关。

### 方式三：`deltempo` 命令

你完全不必手动配置。首次启动 Deltempo 时，它会创建一个控制台子系统 CLI
二进制，将其加入你的用户 `PATH`，注册 <kbd>Win</kbd>+<kbd>R</kbd> 别名，并向
你的 PowerShell 配置文件中安装一个 `deltempo` 函数 —— 如果发现旧版本安装留下的
过期注册，还会将其修复。

有两点值得了解：

- **打开一个新的终端窗口。** 已打开的 shell 会保持其启动时的 `PATH`。
- **首次离线运行？** 如果无法创建控制台二进制，则不会注册任何内容，也不会留下
  装了一半的命令。桌面应用完全不受影响 ——
  下次成功启动时会自动重试。

想自己管理？`deltempo register` 可按需完成同样的操作，而
`deltempo unregister` 会移除它创建的所有产物。使用 `deltempo register --status`
可以准确查看已安装了什么以及它指向哪个二进制。

> 涉及受保护系统状态的命令（`restore-points`、`deep-clean` 的 DISM 阶段）
> 在标准非提权终端中运行时会返回清晰的错误信息与非零退出码。
> 请从管理员 shell 运行它们，或使用桌面应用。

---

<a id="privacy"></a>

## 🔒 隐私与安全保障

Deltempo 的架构将安全与用户隐私作为不可妥协的基本原则：

1. **零遥测保证**：Deltempo 不含**任何遥测**、分析库、广告 SDK 或后台 ping 追踪器。日常扫描、清理、内存优化与卸载操作 **100% 离线**运行。
2. **确定性安全管线**：

   ```text
   ┌────────┐     ┌────────┐     ┌─────────┐     ┌────────────┐     ┌─────────┐
   │  SCAN  │ ──► │  PLAN  │ ──► │ PROTECT │ ──► │ REVALIDATE │ ──► │  CLEAN  │
   └────────┘     └────────┘     └─────────┘     └────────────┘     └─────────┘
   ```

   候选文件会先经过规划，再对照受保护的目录边界（文档、桌面、代码仓库、SSH 密钥、凭据）逐一校验，并在删除前即时重新验证。
3. **重解析点与遍历防御**：NTFS 目录联接点、符号链接与卷挂载点会被自动拒绝，以防止越过目标边界的遍历攻击。
4. **本地磁盘边界**：仅限本地固定磁盘；远程网络共享与 UNC 路径被阻止。
5. **AppData 持久状态保护**：Deltempo 拒绝删除仅仅"存放在 `AppData` 之下"的应用*状态*。OneDrive 同步数据库、Office 与 Outlook 凭据、Windows 凭据管理器中的凭据、最近文件跳转列表、SSH 与 GnuPG 密钥材料，以及 `NTUSER.DAT` / `UsrClass.dat` 外壳配置单元均被拒绝。这一强制执行是**按目录而非仅仅按文件**进行的：递归的 `Directory.Delete` 会在一次系统调用中移除整棵子树，不会走逐文件防护逻辑，因此残留清除操作会先遍历查找受保护的后代目录，将该遍历限制在 5,000 个目录之内，跳过重解析点，并在超出上限时**中止操作并返回失败**。
6. **发布产物的密码学校验**：自动更新检查强制使用 HTTPS，并对照已签名的 GitHub 发布清单校验二进制的 SHA-256 摘要。

> 清单签名校验器采用 ECDSA P-256 并内嵌了一个占位密钥，它与 Authenticode 检查均尚未接入实际更新流程。而针对发布资产的 SHA-256 摘要校验*是*被强制执行的。`docs/THREAT_MODEL.md` 将这些列为已知缺口，而非已实施的缓解措施。

---

## 🛠️ 从源码构建

### 环境要求

* Windows 10 或 11（64 位 / x64）
* [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* PowerShell 7+ 或 Windows PowerShell 5.1

### 编译与测试

```powershell
# 克隆仓库
git clone https://github.com/Beso1227/Deltempo.git
cd Deltempo

# 以 Release 配置编译整个解决方案
dotnet build deltempo.sln -c Release

# 像 CI 一样校验代码风格。请始终对 deltempo.sln 运行，切勿只针对
# 某一个项目：解决方案包含 WPF 应用、Core、CLI 以及测试项目，
# 因此按单个项目检查只会静默地漏掉解决方案的其余部分。
dotnet format deltempo.sln --verify-no-changes --no-restore

# 执行自动化测试套件（1989 个通过的单元与集成测试）
# xunit.v3 运行在 Microsoft.Testing.Platform 上，.NET 10 SDK 的 `dotnet test` 无法驱动它
#（"Testing with VSTest target is no longer supported"）。请先构建一次，
# 然后直接调用测试可执行文件。
dotnet build tests/Deltempo.Tests/Deltempo.Tests.csproj -c Release
./tests/Deltempo.Tests/bin/Release/net10.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark"

# 打包独立的单文件发布二进制（GUI 与 CLI）
pwsh -ExecutionPolicy Bypass -File scripts/build_release_exe.ps1
```

生成的单文件可执行程序将发布到：

* `publish\Deltempo.exe`（GUI）
* `publish\deltempo_cli.exe`（CLI）

---

## 🙏 致谢与第三方工具

Deltempo 由 Deltempo 的贡献者构建与维护。其中一项功能内置了他人的成果，该项目在此完整署名：

| 项目 | 作者 | Deltempo 对它的处理方式 |
|---|---|---|
| **[Chris Titus Tech Windows Utility (WinUtil)](https://christitus.com/win)** | **[Chris Titus](https://christitus.com)** | 系统修复中的 **CTT WinUtil** 按钮会下载该脚本，并严格按照其官方文档的说明，在一个**已提权**的新 PowerShell 窗口中运行它 |

### 请注意

- WinUtil **并非采用 MIT 许可**，也**不属于** Deltempo。Deltempo 不会重新分发它、不会为其建立镜像、不会锁定其版本、也不会校验它，而且也无法这样做。
- 由于脚本的获取与执行在同一步骤内完成，**该 URL 返回的任何内容都会以管理员权限在你的机器上运行**。如果要用它，请先阅读脚本内容：<https://christitus.com/win>
- Deltempo 的安全引擎、删除前的重新校验以及发布产物签名校验，**仅覆盖 Deltempo 自身的代码**——绝不覆盖它从未见过的代码。
- 如果 WinUtil 对你有所帮助，请直接支持 [Chris Titus](https://christitus.com)。

完整细节（包括 Deltempo 实际执行的命令）见
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

## 📜 许可证

Deltempo 是自由开源软件，遵循 **[MIT 许可证](LICENSE)** 授权。

```text
Copyright (c) 2026 Deltempo Contributors
```

---

## 🌐 社区与资源

| 资源 | 链接 |
| :--- | :--- |
| **官方网站** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **对比（对比 CCleaner、BleachBit、BCU）** | [Deltempo 对比](https://beso1227.github.io/Deltempo/compare/) |
| **CCleaner 最佳免费替代品** | [替代品指南](https://beso1227.github.io/Deltempo/alternatives/) |
| **最新发布** | [GitHub 发布页](https://github.com/Beso1227/Deltempo/releases) |
| **架构规范** | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| **威胁模型与安全** | [docs/THREAT_MODEL.md](docs/THREAT_MODEL.md) |
| **测试指南** | [docs/TESTING.md](docs/TESTING.md) |
| **贡献指南** | [CONTRIBUTING.md](CONTRIBUTING.md) |
| **行为准则** | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |
| **安全策略** | [SECURITY.md](SECURITY.md) |
| **Bug 报告与 Issue** | [GitHub Issues](https://github.com/Beso1227/Deltempo/issues) |
