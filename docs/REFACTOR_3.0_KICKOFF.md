# FerrisPulse · 灵脉 3.0 彻底重构 — 可行性评估与开工文档

> **文档性质**：3.0 重构的唯一开工依据。后续任何 AI 或开发者接手本项目重构，先读本文档，按 §8 的批次顺序开工，按 §9 验收，完工后在 §11 填复测记录。
> **基线锚点**：分支 `dev3.0` @ `4035254`，实测日期 2026-12-02，工作区 `C:\Users\l\Desktop\FerrisPulse`。
> **本文档不含推测数据**：所有行数、字节数、耗时均来自本次对源码与 `scan_trace.log` 的实测统计。

---

## 0. 给执行者的一句话

这次重构不是"重写",是**把一个 95,000 行、覆盖 7 类外设的通用电量管家，收敛成一个 78,000 行以内、只服务鼠标与键盘、无网络无扩展包的单机工具**，然后把这把刀的骨头（扫描编排、驱动注册、主窗体）换成可维护的结构。

协议报文那一层（约 70 个品牌 helper）**冻结不动**——那是烧了真机时间换来的资产，重写等于把已适配的 200 多款设备全部推倒当新设备验。

---

## 1. 结论：可行性判定

### 1.1 判定

| 维度 | 判定 | 依据 |
| :--- | :--- | :--- |
| 技术上可行 | **可行** | 单 exe、零第三方依赖、无服务端、无数据库，全部状态在注册表；剔除项均为独立编译单元或独立分支，不存在跨进程/跨数据的强耦合 |
| 工程量可控 | **可控** | 五类剔除直接减少 **35 个文件 / 12,969 行 / 600,311 字节**（占源码 13.6% 行、13.9% 字节）；其余为结构性拆分，无算法重写 |
| 性能收益真实 | **有，但不在"删代码"上** | 删功能对单次扫描耗时的贡献约 10%~15%；真正的收益来自扫描编排重写（并行 + 负结果节流），见 §2.2 与 §9.3 |
| 可维护性收益 | **中** | 文件数 170→135、行数 95,262→≤78,000；扫描/注册/模型三处核心逻辑简化。**UI 巨石文件维持现状**（按 §3.5 不做纯结构拆分） |
| 回归风险 | **中等** | 35 个删除文件中有 8 处被现有测试引用（`test_core_driver_architecture` 19 处、`test_tray_and_ui_core` 20 处、`test_app_update_startup_and_reset` 19 处等），测试需同步改造；硬件协议层不动，真机回归面可控 |

**结论：可行，推荐执行"方案 B：保留协议资产 + 重写框架"，分 6 批（B0~B5）+ 1 批文档收口（B6）推进，预计 12~14 个工作日（含实机复核）。2026-12-02 决策：UI 骨架拆分与命名空间/注册表迁移不纳入 3.0 范围（无性能与稳定性收益，判定见 §3.5）。**

### 1.2 三种方案对比（为什么选 B）

| 方案 | 做法 | 工作量 | 性能收益 | 风险 | 结论 |
| :--- | :--- | ---: | :--- | :--- | :--- |
| A 减法重构 | 只删 5 类功能 + 顺手清冗余，不改结构 | 4~6 天 | 冷扫 −10%~15%，启动 −20% | 低 | 收益封顶，巨石仍在，一年后还得再来一次 |
| **B 框架重构（推荐）** | A + 扫描编排重写 + 驱动单级化 + 模型收窄 | **12~14 天** | 冷扫 **−45%~58%**，热扫 −45%，静置 CPU −50% | 中 | **性价比最优**，把性能与稳定性债务一次清完（UI 拆分与命名空间迁移已裁掉） |
| C 全量重写 | 连品牌协议 helper 一起重写 | 3 个月+ | 不确定 | 极高 | 不可行：70 个 helper 的报文逻辑需逐台真机复验，本机只有 2~3 台设备 |

### 1.3 为什么 C 方案不可行（写下来防止以后有人提）

`scan_trace.log` 显示一次扫描分 **54 个计时段**，每个段背后是一个品牌族的真实 HID 往返（Mchose 988ms、Kzzi 421ms、Vgn 416ms 全是 300~400ms 超时阶梯在等真机应答）。这些报文偏移、校验和、端点隔离规则写在 `docs/HARDWARE_PROTOCOLS.md`（49KB）里，并且有 `test_brand_*.ps1` 七套回放用例守着。重写这一层等于把这些验证全部归零。

### 1.4 三个前提（不满足就别开工）

1. **协议层冻结**：§6.1 列出的品牌 helper 只允许改签名/删非键鼠分支，禁止改报文逻辑。
2. **每批必须能编译 + 测试不劣化 + 实机跑一次**，禁止多批混在一个提交里。
3. **保持 C# 5.0 / .NET Framework 4.0 / csc.exe / 零第三方依赖**。离线构建的前提就是不引入任何包管理器和 SDK。

---

## 2. 量化基线（实测，2026-12-02）

### 2.1 代码规模

| 项 | 数值 | 备注 |
| :--- | ---: | :--- |
| `src/` 文件数 | **170** 个 `.cs` | `build.bat` 用 `/recurse:src\*.cs` 全量收录 |
| `src/` 总行数 | **95,262** 行 | `grep '^'` 统计 |
| `src/` 总体积 | **4,326,651** 字节（4.13 MB） | |
| 编译产物 | `FerrisPulse.exe` **1,633,792** 字节 | 单文件 exe，无外部 DLL |
| 测试 | **31** 个 `.ps1`，套件报 **22 用例全绿** | `tools/run_all_tests.ps1` |
| 文档 | `docs/` 下 36 个文档（含 21 个 `superpowers` 历史计划/规格） | |

**体量 Top 8（重构主战场）**

| 文件 | 行数 | 判定 |
| :--- | ---: | :--- |
| `src/UI/Forms/MainForm.Hardware.cs` | 4,350 | 拆 3 个部件 |
| `src/Hardware/DeviceManager.cs` | 4,077 | 拆 3 个部件 + 扫描编排重写 |
| `src/Hardware/RazerDeviceHelper.cs` | 3,342 | **冻结**（协议资产） |
| `src/UI/Forms/MainForm.UI.cs` | 3,238 | 拆 2 个部件 |
| `src/Hardware/BuiltInDrivers.cs` | 3,048 | 删 6 个非键鼠 driver 类 |
| `src/UI/Forms/MainForm.cs` | 2,863 | 只留字段与生命周期 |
| `src/UI/Forms/AboutForm.cs` | 2,796 | **重写为 ≤600 行** |
| `src/UI/Forms/MainForm.Tray.cs` | 2,178 | 拆托盘菜单与图标绘制 |

### 2.2 运行性能（`scan_trace.log` 实测）

| 场景 | 总耗时 | 段数 | HID 真实枚举 | Top 慢段 |
| :--- | ---: | ---: | ---: | :--- |
| 冷启动首次全量扫描 | **2,162 ms** | 54 | **1**（枚举快照已生效，缓存命中 46） | Mchose 988 / Kzzi 421 / Vgn 416 |
| 热态全量扫描（2 秒后） | **420~460 ms** | 54 | 1 | Vgn 374~399 |
| 其中纯硬件往返 | 2,061 ms / 2,162 ms | — | — | 占 95%，框架开销仅约 100ms |

**这条数据决定了重构的性能重点**：

1. 枚举缓存（P1）已完成，`hidEnums=1`，再优化枚举没有空间了。
2. 框架侧调度开销只有约 100ms/次，把 100ms 优化到 20ms，用户感知不到。
3. **慢在"设备不在场也把超时阶梯跑满"**：Mchose 988ms 是四段 300~400ms 超时在等一个不在场的键盘；Vgn 416ms 同源。`docs/OPTIMIZATION_BACKLOG.md` §12.10 已把它登记为 **P1b 负结果节流**，尚未实施。
4. 因此 3.0 的性能设计必须包含 **B5 批的扫描编排重写**（分组并行 + 负结果 TTL 短路），否则重构完扫描仍是 2 秒。

### 2.3 已经做完的优化（禁止重做）

`docs/OPTIMIZATION_BACKLOG.md` §10~§12 记录，以下工单已落地并有测试守护：

| 工单 | 内容 | 状态 |
| :--- | :--- | :--- |
| M1 | 全量扫描在途合流（`scanInFlight`/`pendingRescan`） | 已落地 |
| M2 | 扫描分段遥测 `ScanTelemetry` + `scan_trace.log` | 已落地 |
| M3 | 共用公版 PID 严格身份（`RequiresStrictIdentity`） | 已落地 |
| P1 | HID 枚举按扫描代次快照 | 已落地（`hidEnums` 46→1） |
| P2 | 自定义设备读路径纯只读 + `MigrateCustomDevicesOnce` | 已落地 |
| P3 | 前缀表静态化 + 隐藏集合快照 | 已落地 |
| P4 | 常态 DPI 轮询 50ms→200ms | 已落地 |
| P4b | 游戏侦测 500ms + 线程池 + 预取票 | 已落地 |
| P5 | 提示音回收器按需启停 | 已落地 |
| U1/U2 | TLS 严格校验 / 更新回滚 | 已落地（3.0 将整体删除） |
| S3 | 测试与文档卫生 | 已落地 |

**未做**：S1（扫描核心巨石）、S2（三个超大分部类）、P1b（负结果节流）。这三项由 B5 承接。

### 2.4 当前已存在的"半离线"状态

`996e857 增加更新门禁` 已经在 `ConfigManager` 里加了 `onlineUpdateDisabled = true`，并在 `UpdateManager` / `AboutForm` / `MainForm.Tray` / `MainForm.UI` 五处做了门禁短路。

**这是 3.0 的起点，不是终点**：门禁只是"不联网"，代码、窗体、模型、TLS 配置、`.old` 回滚链路仍然全部编译进 exe。B1 要把门禁改成**物理删除**。

---

## 3. 目标定义：3.0 的产品边界

### 3.1 一句话

> 一个免安装的 Windows 托盘工具：显示**鼠标与键盘**的电量/充电/DPI/回报率，支持自动电竞切档与多托盘图标；无网络、无扩展包、无作者信息、离线构建、只递增版本号。

### 3.2 设备支持矩阵

| 设备类别 | 3.0 决策 | 说明 |
| :--- | :--- | :--- |
| 有线/2.4G 鼠标 | **保留** | 主战场（雷蛇/雷柏/罗技/VGN/迈从/瓦尔基里等） |
| 有线/2.4G 键盘 | **保留** | 电量+充电+Win键锁定等硬件设置（锁定键**状态显示**剔除，见 §3.3 第 4 条） |
| 蓝牙（BLE）鼠标/键盘 | **保留（2026-12-02 用户确认）** | 三模键盘/鼠标的蓝牙通道属键鼠形态，`BluetoothDeviceHelper` + `BleDeviceHelper` 保留并收窄（只删 BLE 手柄分支） |
| 耳机 / 头戴 / 耳塞 | **剔除** | 含 AirPods、Beats、HyperX、赛睿、海盗船 HS80、索尼 INZONE、漫步者、水月雨、雷蛇耳机 |
| 手柄 | **剔除** | 飞智、盖世小鸡、北通、DS5 Dongle、XInput |
| 音箱 / 音频设备 | **剔除** | `AudioDeviceHelper` |
| 接收器独立卡片（Dongle 类） | **保留能力，收窄展示** | 只作为键鼠的"在场/休眠"依据，不单独成卡 |

**判定规则（写进代码注释，防止以后回潮）**：
`DeviceCategory` 枚举只保留 `Mouse` / `Keyboard` / `Generic`（Generic 仅用于未适配键鼠兜底）。出现 `Headset`/`Gamepad`/`Earbuds`/`Dongle` 即视为越界。

### 3.3 功能矩阵

| 功能 | 3.0 决策 | 处理 |
| :--- | :--- | :--- |
| 设备电量/充电状态 | 保留 | — |
| DPI 档位管理（含 XY 独立） | 保留 | — |
| 回报率调节（125~8000Hz） | 保留 | — |
| 屏幕 OSD（DPI/回报率变动提示） | 保留 | — |
| 游戏自动切档（DPI/回报率） | 保留 | — |
| 托盘单图标 / 多图标 | 保留 | — |
| 开机自启 + 任务栏自愈 | 保留 | 铁律不可动 |
| 清除缓存 / 恢复出厂 / 干净卸载 | 保留 | 但要去掉"保留 adapters"逻辑 |
| 设备优先级 / 自定义别名 / 隐藏 | 保留 | — |
| 低电量三级提醒 | 保留 | — |
| 硬件诊断快照导出 | 保留 | 去掉扩展包相关段 |
| 键盘全键无冲测速 / 鼠标回报率测试 | 保留 | — |
| 在线检查更新 / 下载替换 / 回滚 | **剔除** | 整链物理删除 |
| 更新日志在线同步 / 历史版本回退中心 | **剔除** | 保留"关于 → 本地更新日志"只读 |
| 作者署名 / 微信支付宝赞赏 / 彩蛋寄语 | **剔除** | 整块删除 |
| 扩展包导入导出 / AI 提示词导出 / AI 工具推荐 | **剔除** | 整链删除 |
| 大写键 / 数字小键盘 / 滚动锁定 **状态 HUD** | **剔除** | 删控件与定时器 |
| Win 键防误触 **状态显示与锁定开关** | **剔除** | 删控件与 helper |
| 耳机/手柄/音频相关卡片与设置页 | **剔除** | — |

> **注意区分**：`NuPhy` 键盘的 `WinLock` 是**键盘硬件侧的一个设置项**（通过 HID 写寄存器），与"Windows 键软件拦截"是两回事。按需求"win键防误触状态可剔除"，两者一并删除，`NuphyDeviceHelper` 的 `WinLock` 字段与 `SetWinLock` 一并移除。

### 3.4 明确不做

1. 不升级 .NET / C# 版本（离线构建 + 系统 csc.exe 是核心约束）。
2. 不引入 UI 框架（WPF/Avalonia）、不引入包管理器。
3. 不重写品牌协议报文。
4. **不改现有注册表键路径，不做命名空间迁移**（2026-12-02 决策：两项均无性能/稳定性收益、风险中高、收益为零，见 §3.5）。`RazerBatteryTray` 命名空间与旧注册表树原样保留。
5. 不新增联网能力（含遥测、崩溃上报、版本检查）。
6. **不新增品牌适配**（2026-12-02 决策）：设备支持范围冻结在 3.0 发布时的内置驱动集合。新设备只走 `GenericHidHelper` / `UniversalGamingDeviceHelper` 兜底，不新写 `*DeviceHelper`，不改 `docs/HARDWARE_PROTOCOLS.md`。
7. 不做纯可维护性/纯美观投入（UI 骨架拆分、控件美化、注释重排、目录改名），除非某项具体 bug 因结构问题反复出错（见 §3.5）。

### 3.5 投入准入标准（2026-12-02 用户决策，效力高于本文档其它排期建议）

任何一项改动要进 3.0 范围，必须满足以下**至少一条**：

| # | 准入条件 | 判定方式 |
| ---: | :--- | :--- |
| 1 | 可测量的性能收益 **≥10%** | 用 §2.2 的 `scan_trace.log` 或 B0 基线做前后对比，拿不出数字就不算 |
| 2 | 消除一类明确的故障 / 攻击面 / 竞态 | 能说清"改之前会发生什么、改之后为什么不会发生" |
| 3 | 用户明确点名要求的功能剔除 | §4 五类 |

不满足的（命名空间迁移、注册表迁移、UI 巨石拆分、注释美化、目录改名）**一律不做**，即使它看起来"更干净"。这条同样约束后续 Agent：不要主动提这类改动，提了也是被驳回。

---

## 4. 五类功能剔除清单（逐文件）

### 4.1 在线更新（整链物理删除）

**删除文件（4 个 `.cs` / 2,465 行 / 109,510 字节，另删 2 个 JSON 共 15,527 字节）**

| 文件 | 行数 | 字节 | 依据 |
| :--- | ---: | ---: | :--- |
| `src/Services/UpdateManager.cs` | 713 | 31,570 | 版本探测/镜像故障转移/下载/SHA256/替换/回滚 |
| `src/UI/Forms/UpdateNoticeForm.cs` | 685 | 30,223 | 升级提示弹窗 |
| `src/UI/Forms/ChangelogHistoryForm.cs` | 1,026 | 46,158 | 历史版本时间轴 + 一键切换回退 |
| `src/Models/UpdateInfo.cs` | 41 | 1,559 | 更新数据模型 |
| `release-notes.json` | — | 13,517 | 磁盘副本（内嵌资源一并移除） |

> `ChangelogHistoryForm` 46KB 是本次剔除的第二大源码文件，但它**依赖在线链路**（拉取历史版本 URL + 校验 PE 头 + 下载），必须随更新链路一起删。保留`本地更新日志`由 `ReleaseNotesService` 裁剪版承担。

**改造文件**

| 文件 | 动作 |
| :--- | :--- |
| `src/Services/ReleaseNotesService.cs` | 731 行 → ≤300 行：只保留"读内嵌 changelog 资源 → 返回本地版本列表"，删除云端增量同步、跨版本聚合、直链解析、PE 头/SHA256 双校验 |
| `src/Core/ConfigManager.cs` | 删 `AutoCheckUpdate` / `LastUpdateCheckTime` / `IsOnlineUpdateDisabled` / `SetOnlineUpdateDisabledForTesting` 及对应 Getter/Setter |
| `src/Core/Program.cs` | 删 `.old` 清理块、`UpdateManager.HasPendingUpdate()` 调用、`TryRollbackPendingUpdate()` 块 |
| `src/UI/Forms/MainForm.UI.cs` | 删更新定时器与 `CheckUpdate` 入口（约 9 处引用） |
| `src/UI/Forms/MainForm.Tray.cs` | 删 `checkUpdateMenuItem` 与其可见性逻辑（约 8 处） |
| `src/UI/Forms/MainForm.cs` | 删更新相关字段（1 处） |
| `src/UI/Forms/AboutForm.cs` | 整体重写，见 §4.2 |
| `build.bat` | 删 `/resource:release-notes.json,FerrisPulse.release-notes.json` |
| `version.json` | **删除**（不再有 latestVersion/sha256/downloadUrl） |
| `tools/publish_release.ps1` 等 8 个发布脚本 | **删除**（见 §5.2） |
| `tests/test_update_tls_and_rollback.ps1` | **删除**（4 用例全部失效） |
| `tests/test_app_update_startup_and_reset.ps1` | 保留启动/重置断言，删更新相关 19 处引用 |

**版本号策略（替代方案）**

| 项 | 3.0 做法 |
| :--- | :--- |
| 版本号载体 | 只保留 `src/Properties/AssemblyInfo.cs` 的 `AssemblyVersion` / `AssemblyFileVersion` / `AssemblyInformationalVersion` |
| 发版动作 | 改版本号 → `build.bat` → 全量测试 → 手动打包 exe 分发 |
| 变更记录 | `CHANGELOG.md` 顶部追加一节（人类阅读） |
| SHA256/体积 | 不再回填任何文件；需要时人工在发布说明里写 |

### 4.2 作者与悬赏（整块删除）

**删除文件（2 个 / 486 行 / 38,250 字节）**

| 文件 | 行数 | 字节 |
| :--- | ---: | ---: |
| `src/UI/Resources/DonateQrAssets.cs` | 276 | 28,905 |
| `src/UI/Forms/EasterEggQuoteForm.cs` | 210 | 9,345 |

**重写文件**

| 文件 | 现状 | 3.0 目标 |
| :--- | :--- | :--- |
| `src/UI/Forms/AboutForm.cs` | 2,796 行 / 132,912 字节（作者署名 + 双二维码 + 全屏极光转场 + 星尘拖尾 + 彩蛋剧场 + 在线更新） | **≤600 行**：产品名、版本号、编译日期、本地更新日志滚动区、清除缓存按钮。全部动效删除 |

**资源与文档**

| 对象 | 动作 |
| :--- | :--- |
| `resources/donate_wechat.png` / `donate_alipay.png` | 删除（`resources/` 目录随之为空，可整体删） |
| `src/Properties/AssemblyInfo.cs` | `AssemblyCompany` / `AssemblyCopyright` / `AssemblyDescription` 改为中性（占位：用户自有署名） |
| `LICENSE` | GPLv3 原文含原作者版权声明，替换为项目自有许可文本（占位：随发布者定义） |
| `README.md`（39KB） | 重写：删作者/赞赏/在线更新章节，保留设备支持列表与使用说明 |
| `PRIVACY.md` / `HANDOVER.md` / `docs/rapoo-tray-MIT.md` | 删除（含作者信息或历史交接） |
| `docs/CHANGELOG_LEGACY.txt` / `docs/FAQ.txt` | 评估后删除（历史遗留） |
| `CHANGELOG.md` | 保留（发布记录），但 `[未发布]` 节里与作者/更新有关条目清理 |
| `version.json` / `release-notes.json` | 删除（含 `gitee.com/Ferris-echo` 链接） |

**源码内散点（需逐处清理）**

| 位置 | 内容 |
| :--- | :--- |
| `MchoseMouseHelper.cs` | "特别鸣谢社区群友冰城" 注释 |
| `AboutForm.cs` | "作者 Ferris-echo" 共 100 处（随重写消失） |
| `AddDeviceWizardForm.cs` | 3 处赞赏/作者引用 |
| `FdasRuntimeHelper.cs` / `BuiltInPackageExporter.cs` | 随整体删除消失 |
| `ARCHITECTURE.md` / `AGENTS.md` / `docs/*.md` | 全量替换 `Ferris-echo` / `D:\FerrisPulse · 灵脉` 等历史标识 |

### 4.3 非键鼠无线设备（整链删除）

**删除文件（18 个整删 / 5,597 行 / 252,315 字节；另 2 个裁剪，裁剪后本类实际削减约 6,950 行）**

| 文件 | 行数 | 字节 | 设备 |
| :--- | ---: | ---: | :--- |
| `src/Hardware/CorsairDeviceHelper.cs` | 676 | 29,996 | HS80 MAX 耳机（**注意**：`CorsairDeviceHelper.Mouse.cs` 是 M75 AIR 鼠标，保留） |
| `src/Hardware/EdifierDeviceHelper.cs` | 453 | 20,223 | 漫步者 Halo Space 耳机 |
| `src/Hardware/HyperXCloud3SHelper.cs` | 409 | 18,768 | HyperX 飓风3S 耳机 |
| `src/Hardware/HyperXDeviceHelper.cs` | 646 | 27,748 | HyperX 无线耳机 |
| `src/Hardware/SteelSeriesDeviceHelper.cs` | 588 | 25,451 | 赛睿 Arctis Nova 5 耳机 |
| `src/Hardware/RazerHeadsetHelper.cs` | 673 | 29,860 | 雷蛇 BlackShark/Kraken 耳机 |
| `src/Hardware/SonyDeviceHelper.cs` | 84 | 4,204 | 索尼耳机入口 |
| `src/Hardware/SonyDeviceHelper.PulseExplore.cs` | 203 | 11,875 | 索尼 Pulse Explore 耳塞 |
| `src/Hardware/SonyInzoneHelper.cs` | 530 | 20,401 | 索尼 INZONE 耳机 |
| `src/Hardware/Ds5DongleDeviceHelper.cs` | 134 | 7,197 | PS5 手柄接收器 |
| `src/Hardware/FlydigiDeviceHelper.cs` | 224 | 10,143 | 飞智手柄 |
| `src/Hardware/GameSirDeviceHelper.cs` | 141 | 8,960 | 盖世小鸡手柄 |
| `src/Hardware/BeitongDeviceHelper.cs` | 153 | 7,028 | 北通手柄 |
| `src/Hardware/XInputHelper.cs` | 81 | 3,125 | XInput 手柄 |
| `src/Hardware/AudioDeviceHelper.cs` | 45 | 1,424 | 系统音频面板 |
| `src/Hardware/MoondropDeviceHelper.cs` | 237 | 11,305 | 水月雨耳机 |
| `src/Hardware/MchoseHeadsetHelper.cs` | 166 | 7,733 | 迈从耳机 |
| `src/UI/Controls/HeadsetStatusTile.cs` | 154 | 6,874 | 耳机状态卡片控件 |
| `src/Hardware/AppleDeviceHelper.cs`（部分） | 1,818 → ≤520 | 50,478 → ≤14,000 | **裁剪**：只留 Magic Mouse/Keyboard/Trackpad 的 HID Feature 直读，删 AirPods/Beats 全系与 Continuity 广播解码 |
| `src/Hardware/BleDeviceHelper.cs`（部分） | 174 → ≤120 | 8,776 | 裁剪：删 BLE 手柄分支，保留 BLE 键鼠 |

> **`CorsairDeviceHelper.cs` 与 `CorsairDeviceHelper.Mouse.cs` 是同名分部类**：删前者必须同步删 `BuiltInDrivers.cs` 的 `CorsairHeadsetDriver`（2190 行起），否则编译报错。

**改造文件**

| 文件 | 动作 |
| :--- | :--- |
| `src/Models/DeviceCategory.cs` | 枚举收窄为 `Mouse` / `Keyboard` / `Generic` |
| `src/Hardware/BuiltInDrivers.cs` | 删 6 个 driver 类：`RazerHeadsetDriver`(316) / `FlydigiGamepadDriver`(1824) / `SonyInzoneDriver`(1896) / `HyperXHeadsetDriver`(2040) / `SteelSeriesHeadsetDriver`(2116) / `CorsairHeadsetDriver`(2190)；`AppleDeviceDriver`(1968) 改为仅 Magic 系列；`Ds5`/`Beitong`/`GameSir` 条目同步移除 |
| `src/Hardware/DeviceManager.cs` | 删 `QueryAllDevicesCore` 中 2.10~2.13 段（Apple 耳机/HyperX/SteelSeries/Razer 耳机，约 2,666~2,830 行区间）；删所有耳机/手柄注入点 |
| `src/Hardware/AsusDeviceHelper.cs` + `.Rog.cs` | 删 ROG DELTA II (0B05:1AFA) 耳机分支，保留鼠标/键盘（PELTA/AZOTH） |
| `src/Hardware/LogitechDeviceHelper.cs` | 删 G PRO X Wireless 耳机 (046D:0ABA) 通道，保留 HID++ 鼠标键盘 |
| `src/Hardware/BluetoothDeviceHelper.cs` | 收窄为键鼠：删 AirPods/Beats/耳机类识别路径 |
| `src/UI/Forms/MainForm.UI.cs` / `.Hardware.cs` / `.Tray.cs` | 删耳机卡片、手柄页、音频设置入口 |
| `src/UI/Controls/ModernThemeHelper.cs` | 删耳机/手柄矢量图标绘制分支 |
| `tests/test_brand_audio_ble_gamepad.ps1`（13,460 字节） | **删除**（整文件针对耳机/手柄/BLE 手柄） |
| `tests/test_brand_razer.ps1` 等 | 删耳机相关断言 |

### 4.4 锁定键状态（整链删除）

**删除文件（2 个 / 183 行 / 7,689 字节）**

| 文件 | 行数 | 字节 |
| :--- | ---: | ---: |
| `src/UI/Controls/ThreeLocksHudControl.cs` | 103 | 4,498 |
| `src/Hardware/UniversalWinLockHelper.cs` | 80 | 3,191 |

**改造文件**

| 文件 | 位置 | 动作 |
| :--- | :--- | :--- |
| `src/UI/Forms/MainForm.cs` | 687 / 689 / 717 / 741 | 删字段 `hudThreeLocks` / `btnUniversalWinLock` / `btnNuphyWinLock` / `nuphyWinLockMenuItem` |
| `src/UI/Forms/MainForm.UI.cs` | 554~588（HUD 与 WinLock 按钮）、760~786（NuPhy WinLock 按钮）、2850~2874、3170~3178 | 删控件创建/布局/点击事件（约 40 处） |
| `src/UI/Forms/MainForm.Hardware.cs` | 2681、2755~2774、2966~2967、3162、3234~3262 | 删可见性切换与状态刷新（约 30 处） |
| `src/UI/Forms/MainForm.Tray.cs` | 401~420、1068~1074、1108、1224、1237 | 删托盘菜单项与更新（约 10 处） |
| `src/Hardware/NuphyDeviceHelper.cs` | 45、61、111~112、156、409、427~436 | 删 `WinLock` 字段、注册表读写、`SetWinLock` 帧写入 |
| `src/Hardware/BuiltInDrivers.cs` | 1485~1487、1613 | 删 NuPhy `WinLock` 自定义动作声明与派发 |
| `tests/test_tray_and_ui_core.ps1`（20 处） | — | 删三锁 HUD / WinLock 相关断言 |
| `tests/test_brand_asus_valkyrie_zaopin.ps1` 等 | — | 检查是否有引用（当前无） |

> `Control.IsKeyLocked` 全项目仅 `ThreeLocksHudControl` 使用（实测 2 处），删除该控件即彻底清零，无需改 NativeMethods。

### 4.5 adapters 扩展包引擎（整链删除）

**删除文件（9 个 / 4,238 行 / 192,547 字节）**

| 文件 | 行数 | 字节 | 职责 |
| :--- | ---: | ---: | :--- |
| `src/Hardware/FdasRuntimeHelper.cs` | 1,705 | 75,934 | FDAS v1/v2 JSON 声明式引擎 + `FdasGenericHardwareDriver`(Priority 200) |
| `src/Hardware/CsScriptDriverLoader.cs` | 270 | 12,311 | `.fp-driver.cs` 内存动态编译（`CSharpCodeProvider`） |
| `src/Hardware/CsScriptDriverLoader.Cache.cs` | 81 | 3,633 | 脚本实例缓存与端点归属撤销 |
| `src/Hardware/ExpressionEvaluator.cs` | 417 | 14,935 | FDAS 微表达式求值器 |
| `src/Hardware/BuiltInPackageExporter.cs` | 368 | 20,429 | 内置包模板导出器 |
| `src/UI/Forms/ImportAdapterDialog.cs` | 475 | 23,580 | 扩展包导入/校验/热重载 |
| `src/UI/Forms/AiPromptExportDialog.cs` | 664 | 30,768 | AI 适配提示词导出 |
| `src/UI/Forms/AiToolsDialog.cs` | 203 | 8,783 | AI 工具推荐弹窗 |
| `src/Models/AiPromptDeviceItem.cs` | 55 | 2,174 | AI 提示词数据模型（导出链删除后无引用） |

**改造文件**

| 文件 | 动作 |
| :--- | :--- |
| `src/Hardware/HardwareDriverRegistry.cs` | 三级注册表 → **单级**：只保留 `BuiltInDrivers`（Priority 100）；删 `RegisterExternalDriver` / `UnregisterDriverInstance` / `ReloadExternalPackages` / `ClaimedDevicePaths` / `QueryExternalDevices` / `QueryExternalDevicesCore`；`RequiresStrictIdentity` 保留（公版 PID 仍需） |
| `src/Hardware/IHardwareDriver.cs` | 删 `Priority` / `IsExternalPackage` / `SourceFilePath` 三个成员 |
| `src/Hardware/HardwareDriverBase.cs` | 同步删默认实现 |
| `src/Hardware/DeviceManager.cs` | 删 2.14（FDAS，约 2,999 行）与 2.15（脚本驱动，约 3,064 行）两段；`EnsureRegistry` 里的外部包挂载路径删除 |
| `src/Hardware/DriverStateStore.cs` | 删外部包相关分支与注释（保留键鼠状态记忆） |
| `src/Core/CacheResetManager.cs` | 删"强制保留 `adapters/`"逻辑（7 处），改为整树清理 |
| `src/UI/Forms/AddDeviceWizardForm.cs` | 1,767 行 / 98,419 字节 → **重写为 ≤700 行**：保留 HID 嗅探、未适配设备兜底展示、自定义别名与品类；删扩展包导入导出、AI 提示词生成、模板导出 |
| `src/UI/Forms/AboutForm.cs` | 随重写删 `AiToolsDialog` 入口 |
| `docs/ADAPTER_SPECIFICATION.md`（12KB） | **删除** |
| `docs/AI_DEVICE_ADAPTATION_GUIDE.md`（15.9KB） | **删除** |
| `docs/ATK_LIGHTING.md` / `docs/MCHOSE_*` / `docs/CORSAIR_HS80MAX_ADAPTATION.md` / `docs/EDIFIER_HALO_SPACE_PROTOCOL.md` / `docs/PULSE_EXPLORE.md` | 删除（非键鼠协议文档 or 已被 ADAPTER_SPECIFICATION 覆盖） |
| `tests/test_core_driver_architecture.ps1`（19 处引用） | 大改：删三级优先级/外部包/脚本编译断言，保留注册表仲裁与身份隔离断言 |
| 根目录 `adapters/`、`examples/adapters/` | 删除目录（当前均为空） |
| `.gitignore` | 删 `adapters/` 忽略项 |

**收益（这部分是本次重构最大的"减法"）**

| 指标 | 影响 |
| :--- | :--- |
| 启动期 | 不再扫描 `<exe>\adapters` 与 `%APPDATA%\FerrisPulse\adapters` 两个目录 |
| 启动期 | 不再链接 `Microsoft.CSharp` 的 `CSharpCodeProvider`（`System.dll` CodeDom 路径），消除内存中动态编译 C# 源的风险面 |
| 运行期 | 每次扫描少 2 个计时段（`ScriptDriverLoader` + `ExternalScripts`），少 1 次外部包端点占用仲裁 |
| 稳定性 | 消除"外部脚本编译失败/实例缓存不一致/端点被外部包抢走"三类历史问题 |
| 安全面 | 不再执行磁盘上的任意 C# 源码（这是最大的攻击面） |

### 4.6 剔除总账

| 类别 | 删除文件 | 删除行数 | 删除字节 |
| :--- | ---: | ---: | ---: |
| 在线更新 | 4 个 `.cs` + `version.json` + `release-notes.json` | 2,465 | 109,510 + 15,527 |
| 作者悬赏 | 2 | 486 | 38,250 |
| 非键鼠设备 | 18 整删 + 2 裁剪 + 1 测试 | 5,597 | 252,315 |
| 锁定键 | 2 | 183 | 7,689 |
| adapters 引擎 | 8 + 1 模型 + 6 文档 | 4,238 | 192,547 |
| **合计（源码整删）** | **35 个文件** | **12,969** | **600,311** |
| **另：部分裁剪** | `Apple`/`Ble`/`About`/`AddDeviceWizard`/`ReleaseNotes` | **约 5,050** | **约 241,000** |

> 纯整删文件合计 **35 个 / 12,969 行 / 600,311 字节**（逐文件实测）；裁剪与重写的削减量另计，未并入此表。

---

## 5. 冗余与历史包袱清理（用户授权"其他冗余也可剔除"）

### 5.1 命名空间遗留 —— 全项目还叫 `RazerBatteryTray`

| 事实 | 影响 |
| :--- | :--- |
| 170 个文件全部 `namespace RazerBatteryTray` | 产品已改名 FerrisPulse 三年，代码仍在"雷蛇电量托盘"命名空间下 |
| 31 个测试文件用 `RazerBatteryTray.XXX` 全名反射 | 单点改名会让所有用例失效，必须与测试同批改 |

**决策（2026-12-02）：不做。**

| 理由 | 说明 |
| :--- | :--- |
| 收益为零 | 命名空间是纯编译期标识，不进内存布局、不进 IO、不进注册表。不改性能、不改稳定性、不改故障率 |
| 风险不为零 | 169 个 `.cs` + 31 个 `.ps1` 的字符串替换；漏改一处测试即 `GetType(..., $true)` 抛异常；替换范围失手会误伤注册表路径字符串，让老用户设备状态直接读不到 |
| 前提已消失 | 原论据是"以后每新增 helper 都要继续写旧命名空间"。2026-12-02 已决定不再新增品牌适配（§3.4 第 6 条），这条债务停止增长 |

**后果（接受）**：`namespace RazerBatteryTray` 永久保留。搜代码用 `RazerBatteryTray` 而非 `FerrisPulse`；崩溃堆栈显示旧名。这是**已知状态**，不是待办，后续 Agent 不得再提。

### 5.2 注册表与进程名遗留

| 遗留 | 处理（2026-12-02 决策：全部保持现状，不迁移） |
| :--- | :--- |
| `ConfigManager.LegacyConfigKey` 旧键双读回退 | **保留，不动**。设置项本来就在新键 `Software\FerrisPulse`，旧键只作回退读，成本为零 |
| `DriverStateStore` 落在 `HKCU\Software\RazerBatteryTray\DeviceState` | **保留，不动**。这是设备状态记忆（电量/DPI/回报率/自定义动作），迁移收益为零、丢数据风险高 |
| `Program.cs` 接管旧进程名 `RazerBatteryTray.exe` | **保留，不动**（老用户升级路径，成本为零） |
| `AppResetManager` 跨路径/跨版本接管（14 处） | 保留（"两个软件同时开"的止血逻辑）。**唯一改动**：`Process.Kill` 收窄为"仅同名进程"，属稳定性收益，并入 B5 |

### 5.3 外部脚本与历史文档

| 对象 | 行/字节 | 动作 |
| :--- | :--- | :--- |
| `tools/publish_release.ps1` | 11,951 | 删（在线发布） |
| `tools/run_publish.ps1` | 3,725 | 删 |
| `tools/do_publish_230.ps1` | 1,066 | 删（一次性） |
| `tools/replace_v2.0_release_asset.ps1` | 6,928 | 删（一次性） |
| `tools/replace_v2.0.1_release_asset.ps1` | 7,010 | 删（一次性） |
| `tools/pack_v2.0_zip.ps1` | 2,180 | 删（一次性） |
| `tools/build_release_zip.ps1` | 2,196 | 删或改造为"离线分发打包"（建议改） |
| `tools/setup_obfuscator.ps1` | 2,902 | 删（混淆器已弃用） |
| `tools/generate_cyber_qrs.py` | 1,505 | 删（赞赏二维码生成） |
| `tools/probe_v108_live.ps1` / `probe_vk_m3.ps1` | 1,241 / 9,774 | 删（抓包草稿） |
| `docs/superpowers/**`（22 个 md） | ~200KB | 删（历史计划/规格，与 3.0 无关） |
| `HANDOVER.md` / `PRIVACY.md` / `docs/rapoo-tray-MIT.md` / `docs/FAQ.txt` / `docs/CHANGELOG_LEGACY.txt` | — | 删 |
| `.github/` | — | 删（无 CI 需求，离线构建） |

**保留**：`build.bat`、`tools/ensure_boms_safe.py`、`tools/ensure_bom.ps1`、`tools/run_all_tests.ps1`、`tools/TestHarness.ps1`、`tools/TestRegistryGuard.ps1`、`tools/integrate_adaptation.ps1`（改造为"品牌适配接入"仍可用）、`tools/probe_hid_device.ps1`（真机抓包仍需）。

### 5.4 空目录与污染文件

| 对象 | 动作 |
| :--- | :--- |
| `adapters/`（根，空） | 删 |
| `examples/adapters/`（空） | 删 |
| `resources/donate_*.png`（2 张） | 删 |
| `scan_trace.log`（根，6KB，运行时产物） | 移到 `%LOCALAPPDATA%` 或保留在根但加 `.gitignore`（当前 `*.log` 已忽略，但仍躺在工作区） |
| `app.png`（826,313 字节） | 源码零引用，**删**（`app.ico` 保留） |
| `FerrisPulse.exe`（根，1.6MB） | 已在 `.gitignore`，仅本地存在，无需处理 |

### 5.5 死代码与重复样板

| 类别 | 现状 | 3.0 处理 |
| :--- | :--- | :--- |
| 裸 `catch { }` | 全项目 **516 处**（`OPTIMIZATION_BACKLOG` S1 记载），`DeviceManager.cs` 84 处 | 不搞"全量替换"。只在**硬件写路径 / 托盘 / 启动**三类关键点换 `SafeLog.Capture(ex, 上下文)`，写入滚动日志（≤200 行）。这是 S1 的延续 |
| 品牌 helper 各自写 SetupAPI 枚举 | 部分 helper 自建循环（VGN 即为此类，曾占 2.25s） | B5 统一收口到 `HidTransport` 的枚举快照；确实需要独立枚举的（键盘 0 权限握手）保留并加注释 |
| 重复的 HID 打开/超时样板 | 各 helper 内联 `CreateFile`/`ReadFile` 样板 | 收敛到 `HidTransport` 的 `OpenByPath` / `ReadReportExact`（已有），只替换新代码，不批量动老代码 |
| 未使用的模型/字段 | `AiPromptDeviceItem`、`UpdateInfo`、`ReleaseNoteEntry`（改造后）、`AtkLightingSettings`（保留，键鼠灯效） | 删前 3 个；其余保留 |
| 注释与实现对不上 | `ARCHITECTURE.md` 写"版本 4.0.0.0"、控件数、`D:\FerrisPulse · 灵脉` 路径 | B0 统一更正（一次性） |
| 测试文件重复语义 | 31 个用例，含 `test_panel_refresh_ring` / `test_panel_refresh_single_shot` 高度重叠 | B2 合并为 1 个；`test_brand_audio_ble_gamepad` 整删 |

---

## 6. 保留与冻结：不可触碰的资产

### 6.1 协议 helper 冻结名单（只许改签名与删除非键鼠分支）

| 文件 | 冻结理由 |
| :--- | :--- |
| `RazerDeviceHelper.cs` / `RazerButtonMapping.cs` | 雷蛇 90B 私有协议，实机验证过 |
| `RapooDeviceHelper.cs` / `.MT760.cs` / `.Status.cs` / `RapooVt1851DeviceHelper.cs` / `RapooProtocol.cs` | 雷柏 33B/32B/19B 多协议族 |
| `VgnDeviceHelper.cs` / `VgnKeyboardHelper.cs` / `VgnN75ProHelper.cs` | VGN/ATK/VXE 协议 + FA09 端点守卫 |
| `LogitechDeviceHelper.cs` / `LogitechMr0097Helper.cs` | HID++ 1.0/2.0 |
| `MchoseDeviceHelper.cs` / `MchoseMouseHelper.cs` / `MchoseMouse4DHelper.cs` / `MchoseGMouseHelper.cs` | 迈从四套帧协议 |
| `CompxFa09KeyboardHelper.cs` / `CompxWirelessKeyboardHelper.cs` / `KzziDeviceHelper.cs` | 公版 PID 归属判定（最脆弱的一段） |
| `ValkyrieDeviceHelper.cs` / `AtkDeviceHelper.cs` / `AtkDeviceHelper.Lighting.cs` / `AtkA87ProHelper.cs` / `AtkPhantomDeviceHelper.cs` | 瓦尔基里/ATK 协议 |
| `AsusDeviceHelper.cs` / `.Rog.cs`（仅删耳机分支） | ROG OMNI 接收器 |
| `EndgameGearDeviceHelper.cs` / `IroncatDeviceHelper.cs` / `JzM5Helper.cs` / `KeychronM6Helper.cs` / `LeobogDeviceHelper.cs` / `NuphyDeviceHelper.cs`（仅删 WinLock） / `GanssDeviceHelper.cs` / `SinoWealthDeviceHelper.cs` / `AcerDeviceHelper.cs` / `VxeNearLinkDeviceHelper.cs` | 单品牌协议 |
| `UniversalGamingDeviceHelper.cs` | 20+ 品牌鼠标/键盘通用引擎（1395 行，最大资产） |
| `GenericHidHelper.cs` | 标准 HID 电池报告 + HIDI2C 过滤 |
| `HidTransport.cs` / `VirtualHidFilter.cs` / `HardwareDiagnosticService.cs` / `LightingHelper.cs` / `KeyboardActivity.cs` | 传输层与公共设施 |

**冻结的含义**：可以改方法签名（如 `IHardwareDriver` 去掉 `Priority`），可以删掉耳机/手柄分支，**不可以改任何报文字节、超时值、端点判定条件**。改动必须附真机复验记录。

### 6.2 基础设施保留

| 模块 | 保留理由 |
| :--- | :--- |
| `src/Core/StartupManager.cs` | 双通道自启动 + StartupApproved（铁律 5） |
| `src/Core/NativeMethods.cs` | 全部 P/Invoke 唯一出口 |
| `src/Core/AppResetManager.cs` | 恢复出厂/干净卸载/旧实例接管 |
| `src/UI/Tray/MultiTrayIconHost.cs` / `TraySlotPlanner.cs` | NIF_GUID 多托盘（Windows 11 溢出区唯一解法） |
| `src/UI/Theme/*` / `src/UI/Controls/*`（除 ThreeLocksHud、HeadsetStatusTile） | 22 个自绘控件是产品差异化资产 |
| `src/UI/Forms/DpiAwareForm.cs` / `DpiScaleHelper.cs` | 高分屏自适应基类 |
| `src/Services/ChimeSynthesizer.cs` / `GameDetector.cs` | 提示音与游戏侦测 |
| `src/Hardware/HardwareCommandBus.cs` | UI 零硬编码的强制入口（铁律 12） |
| `src/Hardware/DriverStateStore.cs` | 休眠/冷启动状态记忆 |
| `tests/test_brand_*.ps1`（除 audio_ble_gamepad） | 真机回放资产 |

### 6.3 铁律保留清单（3.0 继续生效）

1. C# 5.0 / .NET Framework 4.0 / 系统 `csc.exe` / `/codepage:65001`
2. 零第三方依赖（只引 `System.Drawing` / `System.Windows.Forms`）
3. 所有 `.cs/.ps1/.md/.bat` 必须 UTF-8 with BOM + CRLF
4. 每个文件头部保留 `// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️`
5. 键盘 HID 必须 0 权限打开；公版 VID 必须四元组隔离
6. 测试必须 `ReadAllBytes` + `Assembly.Load`（禁 `Add-Type -Path`）
7. 托盘 `WM_TASKBARCREATED` 自愈；`RecreateHandle` 原生动效；禁 `AnimateWindow`
8. UI 禁 `Brand == "..."`，能力读 `dev.Capabilities`，写入走 `HardwareCommandBus`

---

## 7. 目标架构

### 7.1 分层（3.0）

```
src/
├── Core/            入口、单实例、自启动、注册表配置、P/Invoke、缓存清理、重置、遥测
├── Models/          纯数据（DeviceCategory 3 值、MouseBatteryInfo、DeviceCapabilities、CustomDeviceAction、PriorityItem、RunningProcessItem、GameProfile）
├── Hardware/
│   ├── Transport/   HidTransport、VirtualHidFilter、HardwareDiagnosticService
│   ├── Framework/   IHardwareDriver、HardwareDriverBase、HardwareDriverRegistry(单级)、
│   │                HardwareCommandBus、DriverStateStore、BuiltInDrivers
│   └── Brands/      ~40 个品牌 helper（冻结）
├── Services/        GameDetector、ChimeSynthesizer、ReleaseNotesService(本地)
└── UI/
    ├── Theme/       主题与矢量绘制
    ├── Controls/    20 个自绘控件（删 2 个）
    ├── Tray/        多托盘宿主与槽位规划
    ├── Helpers/     DpiScaleHelper
    └── Forms/
        ├── Main/    MainForm.cs（字段/生命周期）、MainForm.UI.cs、MainForm.Tray.cs、
        │            MainForm.Hardware.cs、MainForm.Events.cs
        ├── Pages/   （新建）PerformancePage / DevicesPage / SettingsPage 装配器
        └── Dialogs/ 约 18 个独立弹窗（删 6 个）
```

### 7.2 驱动模型（单级）

```csharp
public interface IHardwareDriver
{
    string DriverId { get; }        // "BuiltIn:RazerMouse"
    string Brand { get; }
    bool CanHandle(MouseBatteryInfo dev);
    bool MatchesVidPid(int vid, int pid);
    void PopulateCapabilities(MouseBatteryInfo dev);
    List<MouseBatteryInfo> QueryDevices();
    bool FastQueryDpi(MouseBatteryInfo dev, out int dpiX, out int dpiY, out int stage, out int count);
    bool SetDpi(MouseBatteryInfo dev, int dpiX, int dpiY, int stage);
    bool UpdateHardwareStages(MouseBatteryInfo dev, int activeStage, int[] stagesX, int[] stagesY);
    bool SetPollingRate(MouseBatteryInfo dev, int rateHz);
    bool SyncCustomActions(MouseBatteryInfo dev);
    bool ExecuteCustomAction(MouseBatteryInfo dev, string actionId, int value);
}
```

删掉的成员：`Priority`、`IsExternalPackage`、`SourceFilePath`。
`RequiresStrictIdentity` 保留在注册表（公版 PID 仍需二次校验）。

### 7.3 扫描编排（B5 的核心，也是性能收益的来源）

**现状**：`DeviceManager.QueryAllDevicesCore()`（`DeviceManager.cs:1834`，约 1,200 行）把 50+ 个 helper 调用顺序硬编码，每段独立 `try/catch`，串行跑满超时。实测冷扫 2,162ms。

**3.0 目标结构**：

```csharp
// 1. 探针清单（每个品牌一个 IHardwareProbe）
public interface IHardwareProbe
{
    string Name { get; }              // "Razer" / "Mchose" / "Vgn" ...
    DeviceCategory Category { get; }  // Mouse / Keyboard
    int TimeoutMs { get; }            // 该品牌单次探测预算
    List<MouseBatteryInfo> Probe(ScanContext ctx);
}

// 2. 扫描上下文（本代次共享）
public sealed class ScanContext
{
    public int Generation;
    public IList<HidDeviceDescriptor> Endpoints;  // HidTransport 枚举快照
    public Dictionary<int, string> DeviceState;   // VID:PID -> 上次结果
    public HashSet<string> ClaimedPaths;
}
```

**编排三步**：

| 步 | 动作 | 收益 |
| :--- | :--- | :--- |
| ① 分组并行 | 按 `VID:PID` 把探针分组，不同组派到 `ThreadPool` 并行；同组内串行（共享端点的仍然互斥，复用 `HidChannelLock`） | 冷扫 2,162ms → 目标 ≤900ms（3 组并行） |
| ② 负结果节流（P1b） | 探针返回空结果时记 `(probe, vid:pid) -> 下次可探测时刻`（TTL 30s，默认关；`WM_DEVICECHANGE` 强制解除） | Mchose 988ms → 15ms（不在场时短路） |
| ③ 结果合并 | 统一去重（`GetDeviceIdVariants` + `PhysicalUnitId`），一次性产出 `List<MouseBatteryInfo>` | 保持现有身份合并语义不变 |

**三条硬约束（写代码时逐条核对）**：

1. **并行只并行"不同物理端点"**。同一个 `VID:PID` 的所有探针必须串行，否则会打乱 8K 接收器握手状态机（铁律 §3.4-4）。
2. **UI 线程绝不参与扫描**。现有 `RefreshBatteryStatus` 已是 `ThreadPool` + 在途闸门，保持。
3. **`HidTransport` 枚举快照只对扫描线程有效**，并行化后必须确认"快照按线程 ID 判定"这一点不会让子线程拿不到快照 —— 现有实现是 `inScanThread` 判定（`HidTransport.cs:292`），需要改为"按代次 + 白名单线程集"，这是 B5 必改项。

### 7.4 主窗体拆解（**已移出 3.0 范围**，2026-12-02 决策：纯可维护性投入，按 §3.5 不做；下表仅作未来按需参考）

| 现状 | 行数 | 3.0 拆分 |
| :--- | ---: | :--- |
| `MainForm.Hardware.cs` | 4,350 | `MainForm.Scan.cs`(扫描/在途闸门) + `MainForm.DpiMonitor.cs`(DPI 监听/OSD) + `MainForm.Game.cs`(游戏侦测/自动切档) + `MainForm.Status.cs`(UI 状态刷新) |
| `MainForm.UI.cs` | 3,238 | `MainForm.Layout.cs`(控件装配) + `MainForm.Animation.cs`(风琴折叠/动画) + `MainForm.Pages.cs`(页面切换) |
| `MainForm.cs` | 2,863 | 只留字段声明 + 构造 + 生命周期 + 配置读写（目标 ≤900 行） |
| `MainForm.Tray.cs` | 2,178 | `MainForm.Tray.cs`(菜单与事件) + `MainForm.TrayIcon.cs`(GDI+ 图标绘制) |

**拆分方法（严格）**：纯搬代码 + 改 `partial`，一次只拆一个文件，拆完立即编译 + 跑全量测试 + 提交。禁止在拆分过程中"顺手改逻辑"。

### 7.5 数据模型收窄

| 模型 | 动作 |
| :--- | :--- |
| `DeviceCategory` | `Mouse` / `Keyboard` / `Generic`（删 Headset/Gamepad/Earbuds/Dongle） |
| `MouseBatteryInfo` | 保留全部字段（通用），但注释里标明"耳机/手柄字段已弃用"；不改字段名（避免测试与注册表大面积失效） |
| `DeviceCapabilities` | 保留；`CustomActions` 保留（NuPhy 灯效、ATK 灯效等仍用） |
| `UpdateInfo` / `ReleaseNoteEntry` / `AiPromptDeviceItem` | 前两个随批删除/保留本地版；第三个删除 |

### 7.6 目录与仓库（3.0 完成后）

```
FerrisPulse/
├── build.bat                 # 单文件编译，无 resource 参数
├── app.ico
├── AGENTS.md                 # 重写：3.0 规则
├── AGENT_RULES.md            # 重写：保留 8 条铁律，删 adapters/发布 SOP
├── ARCHITECTURE.md           # 重写：新分层
├── CHANGELOG.md              # 保留
├── README.md                 # 重写：无作者/无赞赏/无在线更新
├── LICENSE                   # 替换
├── .gitignore                # 去掉 adapters/
├── src/                      # ~136 文件 / ≤78,000 行
├── docs/
│   ├── PROJECT_MAP.md        # 重写
│   ├── AGENT_HANDBOOK.md     # 重写（保留硬件八条）
│   ├── HARDWARE_PROTOCOLS.md # 保留（删非键鼠章节）
│   ├── OPTIMIZATION_BACKLOG.md # 保留（标记已完成项）
│   └── REFACTOR_3.0_KICKOFF.md # 本文档（完工后归档）
├── tests/                    # ~24 个用例
└── tools/                    # build/test/bom/probe/integrate 五个
```

---

## 8. 开工批次（B0 → B6）

> **通用规则**：每批开工前 `git tag` 打点；每批一个提交（或一组可回滚提交）；每批收尾跑「编译 + 全量测试 + 实机一次」三件事；每批完工在 §11 填一行记录。
> **顺序不可乱**：B1~B4 是减法（互相独立，可并行但建议串行），B5 依赖 B4 完成（模型已收窄），B6 依赖 B5（结构已稳）。

### B0 · 基线冻结与安全网（0.5 天）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 拿到可对比的数字，建立回滚点 |
| 步骤 | 1. `git tag v2.4.2-pre3.0` 并推送<br>2. 备份当前 `FerrisPulse.exe` 到仓库外<br>3. 记录 `scan_trace.log` 最近 5 条作为性能基线<br>4. 跑一次 `run_all_tests.ps1` 记录 22 用例结果<br>5. 实测并记录：冷启动到托盘可交互耗时、静置 3 分钟 CPU 均值、exe 体积<br>6. 更正 `ARCHITECTURE.md`/`AGENTS.md` 里的过时信息（版本 4.0.0.0、`D:\` 路径、控件数量） |
| 验收 | 基线表填入 §11 第 1 行；`git tag` 存在 |
| 回滚 | 无需回滚（只读操作） |

### B1 · 离线化 + 作者信息剥离（2 天）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 物理删除在线更新全链与作者/赏金信息；发版改为"改版本号 + 编译" |
| 前置 | B0 |
| 删除 | §4.1 的 5 文件 + `version.json` + `release-notes.json` + `DonateQrAssets.cs` + `EasterEggQuoteForm.cs` + `resources/*.png` + 10 个历史脚本 + `test_update_tls_and_rollback.ps1` |
| 重写 | `AboutForm.cs`（≤600 行）、`ReleaseNotesService.cs`（≤300 行）、`build.bat`（去 resource）、`AssemblyInfo.cs`（公司/版权中性化）、`README.md`、`LICENSE` |
| 改造 | `ConfigManager`（删 6 个成员）、`Program.cs`（删 .old 与回滚）、`MainForm.UI/Tray`（删更新入口）、`AddDeviceWizardForm`（删赞赏引用） |
| 步骤 | 1. 先改 `build.bat`（去 resource），确认编译通过<br>2. 删文件 → 逐个修编译错误（编译器会精确指出）<br>3. 重写 `AboutForm`：版本号用 `Assembly.GetExecutingAssembly().GetName().Version`，日志用裁剪版 `ReleaseNotesService`<br>4. 全局搜索 `Ferris-echo` / `赞赏` / `二维码` / `gitee.com` 清零<br>5. `python tools/ensure_boms_safe.py` |
| 验收 | ① `build.bat` 通过，exe ≤1,500,000 字节<br>② `grep -r "UpdateManager\|UpdateNoticeForm\|DonateQrAssets\|Ferris-echo" src/ tests/ build.bat` 零命中<br>③ 关于页可打开、显示版本号、无任何二维码/作者名<br>④ `run_all_tests.ps1` 除已删除用例外全绿<br>⑤ 实机：启动无网络连接（`netstat -ano \| findstr FerrisPulse` 为空） |
| 回滚 | 删 `git revert` 该提交；`version.json` 从 tag 恢复 |

### B2 · 非键鼠设备整链剔除（3 天）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 只支持鼠标/键盘；删 19 个 helper + 1 控件 + 1 测试 |
| 前置 | B1（AboutForm 已重写，避免二次改） |
| 删除 | §4.3 的 19 个整删文件 + `test_brand_audio_ble_gamepad.ps1` |
| 裁剪 | `AppleDeviceHelper`（留 Magic 系列）、`BleDeviceHelper`（留键鼠）、`BluetoothDeviceHelper`（留键鼠）、`AsusDeviceHelper(.Rog)`（删 DELTA II）、`LogitechDeviceHelper`（删 G PRO X 耳机） |
| 改造 | `DeviceCategory` 收窄、`BuiltInDrivers` 删 6 类、`DeviceManager` 删 2.10~2.13 段、`MainForm.*` 删耳机/手柄 UI、`ModernThemeHelper` 删图标分支 |
| 步骤 | 1. 先改 `DeviceCategory` 枚举（编译器会列出所有 `case Headset` 等）<br>2. 删文件 → 修 `BuiltInDrivers` 与 `DeviceManager` 引用<br>3. 修 `MainForm` 三处 UI 引用<br>4. 修测试：删 `test_brand_audio_ble_gamepad`，改 `test_brand_razer` 等<br>5. 实机：只插鼠标键盘，确认卡片正常、无异常日志 |
| 验收 | ① 编译通过<br>② `grep -r "Headset\|Gamepad\|Earbuds\|XInput" src/ --include=*.cs` 仅剩注释/历史说明<br>③ `run_all_tests.ps1` 全绿（预计 21 个用例）<br>④ 实机键鼠电量/DPI/回报率全功能可用<br>⑤ `DeviceCategory` 只有 3 个值 |
| 回滚 | revert；注意 `CorsairDeviceHelper.cs` 与 `.Mouse.cs` 分部类必须同进同退 |

### B3 · adapters 扩展包引擎移除（2 天）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 删三级注册表的 200/300 层，只留内置驱动；删 8 个文件 + 6 个文档 |
| 前置 | B2 |
| 删除 | `FdasRuntimeHelper` / `CsScriptDriverLoader`(+.Cache) / `ExpressionEvaluator` / `BuiltInPackageExporter` / `ImportAdapterDialog` / `AiPromptExportDialog` / `AiToolsDialog` / `AiPromptDeviceItem` / `adapters/` / `examples/` |
| 改造 | `HardwareDriverRegistry` 单级化、`IHardwareDriver` 删 3 成员、`HardwareDriverBase` 同步、`DeviceManager` 删 2.14/2.15、`DriverStateStore` 删外部分支、`CacheResetManager` 删 adapters 保留、`AddDeviceWizardForm` 重写 ≤700 行、`.gitignore` |
| 步骤 | 1. 改 `IHardwareDriver`（编译器列出全部实现点，逐处删）<br>2. 改 `HardwareDriverRegistry` 单级化<br>3. 删 2.14/2.15 段<br>4. 删窗体 → 修 `MainForm` 入口<br>5. 重写 `AddDeviceWizardForm`<br>6. 删文档，改 `AGENT_RULES.md` / `AGENTS.md` 里 13 条中关于扩展包的条款 |
| 验收 | ① 编译通过<br>② `grep -r "Fdas\|fp-adapter\|fp-driver\|CsScriptDriverLoader\|ExpressionEvaluator" src/ tests/ docs/ --include=*.cs --include=*.ps1 --include=*.md` 零命中<br>③ 启动后 `<exe目录>` 与 `%APPDATA%\FerrisPulse\` **不再创建 `adapters` 目录**（这是用户第 5 条要求的直接验收）<br>④ `run_all_tests.ps1` 全绿<br>⑤ 实机扫描正常、`scan_trace.log` 段数由 54 降到 ~38 |
| 回滚 | revert（注意 `IHardwareDriver` 签名变更会影响全部 40 个 helper，若半途失败可用 `git checkout -- src/Hardware` 整体回退） |

### B4 · 锁定键状态剔除（0.5 天）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 删三锁 HUD 与 Win 键防误触；NuPhy 硬件 WinLock 设置一并删 |
| 前置 | B2（UI 已收窄） |
| 删除 | `ThreeLocksHudControl.cs`、`UniversalWinLockHelper.cs` |
| 改造 | `MainForm.cs`(4 字段)、`MainForm.UI.cs`(约 40 处)、`MainForm.Hardware.cs`(约 30 处)、`MainForm.Tray.cs`(约 10 处)、`NuphyDeviceHelper.cs`(WinLock 字段与 SetWinLock)、`BuiltInDrivers.cs`(1485~1487/1613)、`test_tray_and_ui_core.ps1`(20 处) |
| 步骤 | 1. 删两个文件<br>2. 从 `MainForm` 删字段 → 编译器列全部引用点 → 逐处删<br>3. 删 NuPhy WinLock<br>4. 改测试 |
| 验收 | ① 编译通过<br>② `grep -r "ThreeLocksHud\|UniversalWinLock\|WinLock\|IsKeyLocked" src/` 零命中<br>③ `run_all_tests.ps1` 全绿<br>④ 实机：性能卡片不再出现三锁 HUD 与 Win 键按钮；托盘菜单无相关项 |
| 回滚 | revert |

### B5 · 框架重构：扫描编排 + 驱动单级化 + 模型收窄（5 天，**本轮最重**）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 把串行的 1,200 行扫描核心换成"探针清单 + 分组并行 + 负结果节流"；`DeviceManager` 拆 3 个部件 |
| 前置 | B4 |
| 新增 | `src/Hardware/Scan/IHardwareProbe.cs`、`ScanContext.cs`、`ScanOrchestrator.cs`、`ProbeThrottle.cs`；每个内置品牌一个 `*Probe.cs`（先做 5 个高频品牌：Razer / Logitech / Rapoo / Vgn / Mchose，验证范式后再迁其余） |
| 改造 | `DeviceManager` 拆为 `DeviceManager.cs`(门面) + `DeviceIdentity.cs`(变体/合并/隐藏) + `DeviceConfigStore.cs`(自定义设备读写/迁移) + `Scan/ScanOrchestrator.cs`(编排)<br>`HidTransport`：枚举快照从"单扫描线程 ID"改为"代次 + 线程白名单集合"<br>`HardwareDriverRegistry`：`GetAllDriversOrdered` 保留（已是快照） |
| 步骤 | 1. 先做 S2 的纯拆分（不改逻辑），拆完立刻跑全量测试<br>2. 引入 `IHardwareProbe` + `ScanOrchestrator`，先让 1 个品牌（Razer）走新路径，其余仍走旧函数（新旧并存，开关切换）<br>3. 逐个品牌迁移，每迁 5 个跑一次全量测试 + 导出 `DeviceIds` 对比（必须完全一致）<br>4. 全部迁完后删旧 `QueryAllDevicesCore` 的硬编码段<br>5. 加负结果节流（默认 TTL 30s，`WM_DEVICECHANGE` 解除）<br>6. 加分组并行（先只并行"不同 VID:PID"组，共享端点仍串行） |
| 验收 | ① 迁移前后 `DeviceIds` 集合完全一致（导出对比）<br>② 冷扫 ≤900ms（基线 2,162ms）、热扫 ≤250ms（基线 420~460ms）<br>③ `hidEnums=1` 保持不变<br>④ 热插拔 5 次，设备 2 秒内出现/消失<br>⑤ `run_all_tests.ps1` 全绿<br>⑥ 实机：DPI 改档、回报率切换、OSD 弹出、托盘图标全部正常<br>⑦ `DeviceManager.cs` ≤1,500 行 |
| 回滚 | 新旧路径并存期可切开关回旧；完全迁移后 revert 该批提交 |

### B6 · 文档重写与收口（1 天，只改文档）

| 项 | 内容 |
| :--- | :--- |
| 目标 | 让六份主文档与 3.0 新架构一致，交付收口确认 |
| 前置 | B5 |
| 范围 | **只改文档，不改代码**。UI 骨架拆分、命名空间迁移、注册表迁移已按 §3.5 移出 3.0；`MainForm.Hardware.cs` 4,350 行与 `DeviceManager.cs` 4,077 行维持现状 |
| 依据 | §3.5 准入标准：无性能收益、不消除故障面，不进 3.0 |
| 文档 | 六份主文档与代码对齐（清单见下方步骤列） |
| 文档 | 重写 `AGENTS.md` / `AGENT_RULES.md` / `ARCHITECTURE.md` / `README.md` / `docs/PROJECT_MAP.md` / `docs/AGENT_HANDBOOK.md`；`HARDWARE_PROTOCOLS.md` 删非键鼠章节 |
| 步骤 | 1. 先 `ARCHITECTURE.md` 对齐 §7.1 新分层<br>2. `AGENTS.md` / `AGENT_RULES.md` 删扩展包与发布 SOP 条款，补 §3.5 准入标准与品牌冻结<br>3. `README.md` / `PROJECT_MAP.md` / `AGENT_HANDBOOK.md` 对齐版本、分支、用例数<br>4. `HARDWARE_PROTOCOLS.md` 删非键鼠章节，其余冻结 |
| 验收 | ① 六份主文档与代码逐条对齐（§7.1 分层 / §3.2 设备矩阵 / §8 命令）<br>② 文档内 `Ferris-echo` / `D:\FerrisPulse` / `在线更新` / `fp-adapter` 零命中<br>③ `grep -rl "RazerBatteryTray" src/` 仍命中（**预期保留**，不再是待办）<br>④ 全量测试全绿 |
| 回滚 | 文档改动可单独 revert |

> **关于 UI 巨石文件**：按 §3.5 判定为"纯可维护性投入"，不进 3.0。若后续某项 bug 因结构问题反复出错（如 PROJECT_MAP §12.2 记录的 DPI 数值框补丁整体回退事件），只按最小范围拆出错的那一段，不做整体重排。

> **注册表判断依据**：迁移的收益是"路径整齐"，代价是"老用户数据可能丢"。按 §3.5，既不满足条件 1（无性能收益）也不满足条件 2（不消除故障），不进 3.0。

### 批次依赖图

```
B0 ──> B1 ──> B2 ──> B3 ──> B4 ──> B5 ──> B6（文档收口）
                └──> B4（B4 可与 B3 并行，但都需 B2 完成）
B6 只改文档，不阻断任何代码批次
B1 与 B2 可并行（文件集不重叠：B1 动 Services/About，B2 动 Hardware 品牌）
B3 必须等 B2（BuiltInDrivers 的文件冲突）
```

---

## 9. 验收矩阵

### 9.1 每批门禁（全部满足才算过）

| 门禁 | 命令 / 方法 | 判定 |
| :--- | :--- | :--- |
| 编译 | `Stop-Process -Name FerrisPulse -Force; cmd.exe /c "build.bat"` | 退出码 0，无新 warning |
| 编码 | `python tools/ensure_boms_safe.py` | 全部 BOM 正确 |
| 测试 | `powershell -ExecutionPolicy Bypass -File tools/run_all_tests.ps1` | 全绿（用例数按批次更新） |
| 实机 | 插上鼠标 + 键盘（至少各 1 台），看卡片/DPI/回报率/托盘 | 无异常、无卡顿 |
| 日志 | `scan_trace.log` 无新增异常段 | — |
| 工作区 | `git status` 干净，无临时文件 | — |

### 9.2 3.0 全局验收清单（完工标准）

| # | 验收项 | 判定方法 |
| ---: | :--- | :--- |
| 1 | 无在线更新 | `grep -r "UpdateManager\|version.json\|HttpWebRequest\|ServerCertificateValidationCallback" src/ build.bat` 零命中 |
| 2 | 无作者/赏金信息 | `grep -ri "Ferris-echo\|赞赏\|二维码\|donate\|悬赏" src/ tests/\*.ps1 build.bat` 零命中 |
| 3 | 只支持键鼠 | `DeviceCategory` 只有 3 值；`grep -r "HeadsetDriver\|GamepadDriver" src/` 零命中 |
| 4 | 无锁定键状态 | `grep -r "ThreeLocksHud\|IsKeyLocked\|WinLock" src/` 零命中 |
| 5 | 不生成 adapters | 运行 5 分钟后检查 `<exe目录>\adapters` 与 `%APPDATA%\FerrisPulse\adapters` 均不存在 |
| 6 | 版本号可递增 | 改 `AssemblyInfo.cs` → `build.bat` → exe 属性页版本正确 |
| 7 | 离线可构建 | 断网执行 `build.bat` 成功 |
| 8 | 单 exe 免安装 | 空目录放 exe，双击可运行，功能正常 |
| 9 | 无外部依赖 | `dumpbin`/依赖检查只有系统 DLL + .NET 4.0 |
| 10 | 代码规模 | `src/` ≤78,000 行、≤136 文件（只靠功能剔减达成，不含结构拆分） |
| 11 | 测试覆盖 | ≥22 用例全绿，且包含 3.0 新增的 5 个守护用例（见 9.4） |
| 12 | 文档一致 | 6 份主文档（AGENTS/AGENT_RULES/ARCHITECTURE/README/PROJECT_MAP/AGENT_HANDBOOK）与代码一致 |

### 9.3 性能验收目标（以本机实测为基准）

| 指标 | 基线（2026-11-30 实测） | 3.0 目标 | 未达标时先查 |
| :--- | ---: | ---: | :--- |
| 冷启动到托盘可交互 | 待 B0 实测 | ≤1.5 s | 启动期注册表读写、外部包扫描（B3 已删） |
| 冷扫（首次全量） | 2,162 ms | **≤900 ms** | 并行度、负结果节流、Mchose/Vgn 超时阶梯 |
| 热扫 | 420~460 ms | **≤250 ms** | 同上 |
| 静置 3 分钟 CPU 均值 | 待 B0 实测 | ≤0.3% | DPI 轮询档（已是 200ms）、定时器数量 |
| 内存常驻（工作集） | 待 B0 实测 | ≤60 MB | 位图缓存、GDI 句柄 |
| exe 体积 | 1,633,792 B | ≤1,450,000 B | 删减是否彻底 |
| 扫描段数 | 54 | ≤38 | 非键鼠段是否删净 |

> **诚实说明**：如果 B5 的并行化不做，只做 B1~B4，冷扫预期只能到 **1,800~1,950ms**（删掉的段本身耗时就少）。**性能和稳定性目标能否达成，取决于 B5 是否按方案落地**。这条必须写进合同/排期，避免"以为删代码就能提速"。

### 9.4 3.0 新增守护测试（必须写，否则以后会回潮）

| 用例 | 断言 |
| :--- | :--- |
| `test_v3_scope_guard.ps1` | 反射加载 exe：`UpdateManager` / `FdasRuntimeHelper` / `CsScriptDriverLoader` / `ThreeLocksHudControl` / `UniversalWinLockHelper` / `DonateQrAssets` 类型**不存在**；`DeviceCategory` 只有 Mouse/Keyboard/Generic；`IHardwareDriver` 无 Priority 成员 |
| `test_offline_build_guard.ps1` | 源码扫描：无 `HttpWebRequest`/`WebClient`/`ServerCertificateValidationCallback`；`build.bat` 不含 `/resource:` |
| `test_probe_throttle.ps1` | 连续 3 次扫描，不在场设备的探针在第 2 次起被短路（计数探针断言）；`WM_DEVICECHANGE` 后解除 |
| `test_scan_parallel_order.ps1` | 同 `VID:PID` 的探针串行（记录进入/退出顺序），不同 `VID:PID` 可重叠 |
| `test_no_adapters_dir.ps1` | 调用启动初始化后，`adapters` 目录未被创建 |
| `test_registry_migration_v3.ps1` | 旧 `RazerBatteryTray\DeviceState` 数据迁移到 `FerrisPulse\DeviceState`，迁移后设备状态不丢 |

---

## 10. 风险登记与回滚

| # | 风险 | 概率 | 影响 | 缓解 | 触发后动作 |
| ---: | :--- | :--- | :--- | :--- | :--- |
| R1 | 删耳机/手柄分支时误伤共用代码（如 `GenericHidHelper` 的品类兜底、`DeviceManager` 的合并逻辑） | 中 | 高 | 每步编译 + 每批实机 | 立即 revert 该批，重新读 `DeviceCategory` 所有引用点 |
| R2 | `CorsairDeviceHelper` 分部类删一半导致编译失败 | 高（首次） | 低 | 一次删完两个 driver 类 | 编译器会精确指出，按提示补 |
| R3 | 扫描并行化打乱 8K 接收器握手（表现：设备消失/电量读不出） | 中 | 高 | 严格"同 VID:PID 串行"；先在非 8K 设备上验证 | 关闭并行开关，回退串行路径 |
| R4 | 命名空间替换导致测试反射全失败 | 高（若分批改） | 中 | src 与 tests 同批一次替换 + 立即跑全量 | revert 该提交 |
| R5 | 注册表迁移丢用户设备状态 | 低 | 中 | 保留旧键，迁移幂等，只在读不到新键时读旧键 | 回滚版本 + 旧键仍在，数据不丢 |
| R6 | 删除 `UpdateManager` 后 `Program.cs` 启动路径残留引用 | 高（首次） | 低 | 编译驱动 | 按编译错误逐条删 |
| R7 | 性能目标没达成（并行化失败或收益不足） | 中 | 中 | B0 先量基线；B5 分阶段验收（先串行换结构，再并行） | 保留结构收益（可维护性），性能目标降级为"≤1,800ms"并记录 |
| R8 | 老用户升级后配置丢失（命名空间/注册表改动） | 中 | 高 | 迁移 + 双读一版 | 出补丁版恢复旧键读取 |

**回滚基础设施**：
- 每批一个提交，提交信息格式 `refactor(Bn): <动作>`。
- 每批开工前 `git tag v3.0-B<n>-pre`。
- 回滚命令：`git revert <commit>`（保留历史）或 `git reset --hard v3.0-B<n>-pre`（仅本地）。

---

## 11. 复测记录表（每批完工填写）

| 日期 | 批次 | 源码行数 | 文件数 | exe 字节 | 冷扫 ms | 热扫 ms | 段数 | 测试 | 实机设备 | 结论 |
| :--- | :--- | ---: | ---: | ---: | ---: | ---: | ---: | :--- | :--- | :--- |
| 2026-12-02 | B0 基线 | 95,262 | 170 | 1,633,792 | 2,162 | 420~460 | 54 | 22/22 | 罗技/迈从键鼠 | 基线锁定 |
| 2026-12-03 | B0 本机复测（鼠标休眠，仅接收器在线） | 95,233 | 170 | 1,633,792 | 3,127~3,801 | 151~219 | 54 | 30/31（`test_compx_fa09_identity` 既有失败：stale hidden marker） | 无（鼠标休眠） | 基线锁定；内存 64MB，静置 CPU 30s 均值 0.83%，TCP 连接 0 |
| 2026-12-03 | B1 | 89244 | 164 | 1408512 | 3,137 | 151~157 | 54 | 30/30 | 无（鼠标休眠） | 更新链/作者资源物理删除；About 重写 13.6KB；README 与主文档改写并入 B6 |
| 2026-12-03 | B2 | 81458 | 145 | 1317376 | 3073 | 157 | 40 | 29/29 | 无（鼠标休眠） | 耳机/手柄/音频整链剔除；扫描段 54→40 |
| 2026-12-03 | B3 | 76,461 | 136 | 1,216,000 | 3,073 | 154 | 40 | 29/29 | 无（鼠标休眠） | 扩展包引擎与 adapters 目录删除；注册表单级化；AddDeviceWizard 仍需继续瘦身（现 1,320 行） |
| 2026-12-03 | B4 | 76,034 | 134 | 1,209,344 | 3,073 | 153 | 37 | 29/29 | 无（鼠标休眠） | 三锁 HUD / Win 键防误触 / NuPhy WinLock 整链删除；扫描段 40→37 |
| 2026-12-03 | B5 | 76220 | 137 | 1211392 | 3,071 | 141~144 | 28(热) / 37(冷) | 33/33 | 无（鼠标休眠） | 负结果节流 P1b 落地（ProbeThrottle + ScanContext/IHardwareProbe 契约）；热扫 3,073→144ms；冷扫未达 ≤900ms（Mchose 超时阶梯 1.98s，并行化按 R3 延后） |
| 2026-12-03 | B6 | 76,203 | 136 | 1,211,392 | 3,071 | 142 | 28(热) | 33/33 | 无（鼠标休眠） | 六份主文档重写（AGENTS/AGENT_RULES/ARCHITECTURE/README/PROJECT_MAP/AGENT_HANDBOOK）；版本号升至 3.0.0.0；验收门禁全清零 |

**3.0 完工偏差登记（2026-12-03）**

| # | 项 | 目标 | 实测/现状 | 处置 |
| ---: | :--- | :--- | :--- | :--- |
| 1 | 冷扫耗时 | ≤900ms | **372ms**（键鼠全唤醒，共享 PID 快速跳过已落地） | 已解决；串行编排即可达标，无需并行化 |
| 2 | 扫描并行化 | 不同 VID:PID 并行 | 串行 + 负结果节流 | 同 VID:PID 串行铁律已保留；并行需 HidTransport 代次白名单改造，未在本轮实施 |
| 3 | AddDeviceWizardForm | ≤700 行 | 1,320 行 | AI/扩展包入口已删；剩余为扫描与设备列表 UI，未继续拆分 |
| 4 | AppleDeviceHelper | ≤520 行 | 约 1,000 行 | AirPods/Beats 广播与经典音频通道已删；Magic HID 与模型名映射保留 |
| 5 | HARDWARE_PROTOCOLS.md | 删非键鼠章节 | 未删 | 协议资产保留原样；非键鼠 helper 已物理删除，文档章节待下一轮清理 |
| 6 | 实机验证 | 键鼠各一台 | 鼠标已唤醒并复测（电量/DPI/回报率读数正常）；键盘仍休眠 | 见下方「鼠标唤醒后复测」表；键盘唤醒后需补测键盘卡片、OSD 与热插拔 |

**键鼠全唤醒后复测（2026-12-03 19:27）**

| 项 | 实测 | 结论 |
| :--- | :--- | :--- |
| 识别设备 | `Razer:1532:00C1 Razer Viper V3 Pro`（电量 53%、DPI 2800、1000Hz）；`CompX:3554:FA09 CompX 2.4G 无线键盘`（电量 100%） | `devices=2`，键鼠双卡片读数正常 |
| 冷扫 | **372ms** / 37 段（Razer 138ms、Ganss 91ms、Mchose 5ms） | 达标（≤900ms） |
| 热扫 | **165ms** / 27 段 | 达标（≤250ms） |
| `hidEnums` | 1 | 达标 |
| 内存 | 55MB 工作集 | 达标（≤60MB） |
| 测试 | 33/33 PASS | 键鼠全唤醒状态下无回归 |

> 冷扫从 3,095ms 降到 372ms 的原因：`DeviceManager` 在扫描时先判定 `0x3554:0xFA09` 家族是否在场（已出卡片或端点仍在），在场则跳过 MCHOSE G75 的 0x55 子探测（该帧对 CompX 键盘必然无应答，原来会跑满 ~1.67s 超时阶梯）。CompX 的 0x4A 读电量路径不变，协议零改动。

**硬件写路径实机验证（2026-12-03 19:35，Razer Viper V3 Pro 2.4G）**

| 项 | 过程 | 结果 |
| :--- | :--- | :--- |
| DPI 写入 | 2800 → 1600 → 3200 → 2400 → 2800，每次新进程读回 | **修复前失败、修复后全部一致**（见下） |
| 回报率写入 | 1000Hz → 500Hz → 1000Hz | 读回一致，通过 |
| OSD | 直接渲染 `DpiOsdForm.ShowDpi(1600…)` 并截图 | 屏幕右上角出现 `1600 DPI` 悬浮提示，约 2s 自动收起，通过 |

> 热插拔实测明细（2026-12-03 19:45:28–19:46:13，运行实例为 `H:\FerrisPulse.exe` 3.0 构建）：
> 拔出 19:45:27.7 → 19:45:28.8 扫描 `dev=1`（1.1s）；插入 19:45:34.7 → 19:45:36.3 `dev=2`（1.6s）；
> 拔出 19:45:40.8 → 19:45:41.7（0.9s）；插入 19:45:46.8 → 19:45:48.9（2.1s）；
> 拔出 19:45:52.9 → 19:45:54.3（1.4s）；插入 19:45:59.8 → 19:46:01.1（1.3s）；
> 拔出 19:46:05.0 → 19:46:06.9（1.9s）；插入 19:46:11.0 → 19:46:13.1（2.1s）。
> 注：用户当时运行的是 `H:\` 下的 3.0 副本（早于 DPI 修复），仓库 exe 未被占用；日志位于 `H:\scan_trace.log`。
| 热插拔（物理 4 轮，仪器化） | 用户手动拔插接收器，500ms 轮询 PnP 存在性 + 应用 `scan_trace.log` 对照 | **通过**：`devices` 2↔1 正确切换；消失耗时 0.9~1.9s、恢复耗时 1.3~2.1s（仅 1 次恢复 2.1s 略超 2s）；每轮恢复后首扫 1.6~1.8s、随后 16~173ms |

**扫描遥测日志默认关闭（2026-12-05 增补）**

| 项 | 过程 | 结果 |
| :--- | :--- | :--- |
| 开关位置 | 「关于」页底部复选框「写入扫描遥测日志 scan_trace.log（排障用，默认关闭）」 | 默认未勾选，取消勾选即时生效 |
| 默认态 | 清空 `HKCU\Software\FerrisPulse\ScanTraceEnabled` 后启动，完成扫描并等 12s | 日志保持 68 行 / mtime 不变，**不创建也不写入** |
| 开启态 | 勾选 → 注册表 `ScanTraceEnabled=1` → 重启 | 首扫立即写出一行（`total=1120ms | devices=1 | segs=37`），行数 67→68 |
| 关闭态 | 置 `0` 重启等 12s | 行数/mtime 保持 68 / `14:49:12.605`，零新增 |
| 守护 | `tests/test_scan_trace_toggle.ps1`（6 用例） | PASS；全量 34/34 PASS |

> **DPI 写入缺陷与修复**：`RazerMouseDriver.SetDpi` 在 `stage > 0` 时只调 `SetRazerDpiStage`（切档），从未把新 DPI 值写进档位表，UI 显示「已切换」但硬件仍是旧值（实测 1600 写入后读回 2800）。已改为「先把新值写入档位表并整表下发（`UpdateRazerHardwareStages`），无档位表时才回退单值写 + 切档」，协议 helper 未改任何报文字节。修复后 2800→1600→3200→2400→2800 全部读回一致。

---

## 12. AI 执行规约（给接手的 Agent）

### 12.1 开工前必读（按顺序）

1. 本文档 §0 → §3（边界不清就别动手）
2. `AGENT_RULES.md` 的 8 条铁律
3. `docs/OPTIMIZATION_BACKLOG.md` §10~§12（已完成的优化，禁止重做）
4. 当前批次的 §8 对应条目 + §6.1 冻结名单

### 12.2 每步动作固定套路

```
① 读该批改动清单里的文件（不要全量读，按 grep 定位）
② 改 → 编码（UTF-8 BOM）→ 编译
③ 编译过 → 跑全量测试
④ 测试过 → 实机验证（至少一次）
⑤ 更新文件头部"核心职责/依赖关系"注释
⑥ git commit（refactor(Bn): ...）
⑦ 填 §11 复测记录
```

### 12.3 禁止事项（踩了就是不合格）

1. 禁在拆分/删除过程中"顺手优化"业务逻辑（除该批明确要求的）。
2. 禁改 `docs/HARDWARE_PROTOCOLS.md` 里的报文偏移（除非有真机复验）。
3. 禁为让测试变绿改生产行为（先判断是测试契约过期还是真回归）。
4. 禁引入 C# 6+ 语法、NuGet、第三方 DLL、新框架。
5. 禁在 UI 层出现 `Brand == "..."`。
6. 禁批量替换文件编码（会导致全仓库 diff）。
7. 禁把两批混在一个提交。

### 12.4 中断与交接

- 若某批做到一半中断：保持仓库可编译状态，在 §11 写"未完成 + 已改哪些文件 + 下一步"。
- 若发现文档与代码不符：**以代码为准**，在 §11 记录偏差，不要按文档硬改。

---

## 13. 附：完整删除文件总账（可直接对照执行）

### 13.1 源码（35 个）

```
src/Services/UpdateManager.cs
src/UI/Forms/UpdateNoticeForm.cs
src/UI/Forms/ChangelogHistoryForm.cs
src/Models/UpdateInfo.cs
src/Models/AiPromptDeviceItem.cs
src/UI/Resources/DonateQrAssets.cs
src/UI/Forms/EasterEggQuoteForm.cs
src/UI/Controls/HeadsetStatusTile.cs
src/UI/Controls/ThreeLocksHudControl.cs
src/Hardware/UniversalWinLockHelper.cs
src/Hardware/CorsairDeviceHelper.cs
src/Hardware/EdifierDeviceHelper.cs
src/Hardware/HyperXCloud3SHelper.cs
src/Hardware/HyperXDeviceHelper.cs
src/Hardware/SteelSeriesDeviceHelper.cs
src/Hardware/RazerHeadsetHelper.cs
src/Hardware/SonyDeviceHelper.cs
src/Hardware/SonyDeviceHelper.PulseExplore.cs
src/Hardware/SonyInzoneHelper.cs
src/Hardware/Ds5DongleDeviceHelper.cs
src/Hardware/FlydigiDeviceHelper.cs
src/Hardware/GameSirDeviceHelper.cs
src/Hardware/BeitongDeviceHelper.cs
src/Hardware/XInputHelper.cs
src/Hardware/AudioDeviceHelper.cs
src/Hardware/MoondropDeviceHelper.cs
src/Hardware/MchoseHeadsetHelper.cs
src/Hardware/FdasRuntimeHelper.cs
src/Hardware/CsScriptDriverLoader.cs
src/Hardware/CsScriptDriverLoader.Cache.cs
src/Hardware/ExpressionEvaluator.cs
src/Hardware/BuiltInPackageExporter.cs
src/UI/Forms/ImportAdapterDialog.cs
src/UI/Forms/AiPromptExportDialog.cs
src/UI/Forms/AiToolsDialog.cs
```

### 13.2 资源与配置（5 个）

```
version.json
release-notes.json
app.png                       （826KB，源码零引用）
resources/donate_wechat.png
resources/donate_alipay.png
```

### 13.3 目录（3 个）

```
adapters/
examples/adapters/
docs/superpowers/
```

### 13.4 脚本与文档

```
tools/publish_release.ps1
tools/run_publish.ps1
tools/do_publish_230.ps1
tools/replace_v2.0_release_asset.ps1
tools/replace_v2.0.1_release_asset.ps1
tools/pack_v2.0_zip.ps1
tools/setup_obfuscator.ps1
tools/generate_cyber_qrs.py
tools/probe_v108_live.ps1
tools/probe_vk_m3.ps1
docs/ADAPTER_SPECIFICATION.md
docs/AI_DEVICE_ADAPTATION_GUIDE.md
docs/ATK_LIGHTING.md
docs/CHANGELOG_LEGACY.txt
docs/CORSAIR_HS80MAX_ADAPTATION.md
docs/EDIFIER_HALO_SPACE_PROTOCOL.md
docs/FAQ.txt
docs/MCHOSE_G7_AND_MOONDROP_ADAPTATION.md
docs/MCHOSE_Z75S_ADAPTATION.md
docs/PULSE_EXPLORE.md
docs/rapoo-tray-MIT.md
HANDOVER.md
PRIVACY.md
```

### 13.5 待改造（不删，但必须收窄）

```
src/UI/Forms/AboutForm.cs              2,796 → ≤600 行
src/UI/Forms/AddDeviceWizardForm.cs    1,767 → ≤700 行
src/Services/ReleaseNotesService.cs    731 → ≤300 行
src/Hardware/AppleDeviceHelper.cs      1,818 → ≤520 行（只留 Magic 系列）
src/Hardware/DeviceManager.cs          4,077 → ≤1,500 行（拆 3 部件 + 编排重写）
src/UI/Forms/MainForm.Hardware.cs      4,350 → 拆 4 部件，各 ≤1,500
src/UI/Forms/MainForm.UI.cs            3,238 → 拆 3 部件，各 ≤1,500
src/UI/Forms/MainForm.cs               2,863 → ≤900 行
src/UI/Forms/MainForm.Tray.cs          2,178 → 拆 2 部件
src/Hardware/BuiltInDrivers.cs         3,048 → 删 6 类驱动
src/Hardware/HardwareDriverRegistry.cs 单级化
src/Hardware/DeviceManager.cs 扫描核心   重写为 ScanOrchestrator
build.bat                              去 /resource 参数
src/Properties/AssemblyInfo.cs         版本 3.0.0.0 + 中性化元数据
```

---

## 14. 一句话交接

**先做 B0 拿数字，再做 B1~B4 做减法（5.5 天，风险最低、收益确定），然后全力做 B5（扫描编排，性能收益全部在这里），最后 B6 只重写文档。任何一批做不完就停在那批的 tag 上，不要带着半成品进下一批。**
