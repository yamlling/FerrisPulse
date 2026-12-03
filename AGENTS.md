# 电量管家 (FerrisPulse) 3.0 Agent Rules

> 3.0 生效版本：本文件是 3.0 重构后的唯一工程规范。与旧文档冲突时以本文件与 `docs/ARCHITECTURE.md` 为准。
> 产品边界：**只支持鼠标与键盘**，无网络、无扩展包、无作者信息、离线单文件构建。

---

## 1. 三条硬约束（违反即不合格）

1. **离线单机**：禁止任何联网能力（更新检查、下载、遥测、崩溃上报、证书回调）。
2. **零外部依赖**：只允许 .NET Framework 4.0 自带程序集；用系统自带 `csc.exe` 编译；禁止 NuGet、第三方 DLL、动态脚本引擎。
3. **协议冻结**：`src/Hardware/` 下品牌 helper 的报文字节、超时值、端点判定条件不得修改；只能改签名或删除非键鼠分支，且必须附真机复验记录。

---

## 2. 八条铁律

1. **语言基线**：C# 5.0 / .NET Framework 4.0，`csc.exe` 编译；禁止 `$"..."`、`?.`、`nameof` 等 C# 6+ 语法。
2. **零依赖**：仅 `System.Drawing` / `System.Windows.Forms` 等核心程序集；系统交互一律 Win32 P/Invoke（唯一出口 `src/Core/NativeMethods.cs`）。
3. **编码**：所有 `.cs/.ps1/.md/.bat` 必须 UTF-8 with BOM + CRLF；改完执行 `python tools/ensure_boms_safe.py`。
4. **文件头**：每个源码文件永久保留 `// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️` 段。
5. **键盘 HID 0 权限**：键盘句柄必须用权限 `0`（`FILE_READ_ATTRIBUTES`）打开；同厂公版 VID（如 CompX `0x3554`）必须用 `VID + PID + UsagePage/Usage + 精确 Input/Output 长度` 四元组隔离，并过滤 `HIDI2C` 内置触控板。
6. **测试加载**：测试必须 `[System.IO.File]::ReadAllBytes` + `Assembly.Load`；禁止 `Add-Type -Path`（会锁文件导致 CS0016）。
7. **托盘自愈**：必须维护双通道自启动与 `WM_TASKBARCREATED` 托盘重建；弹窗用 `RecreateHandle()` + 原生 DWM 动效，禁止 `AnimateWindow`；桌面图标绝不静默创建。
8. **UI 零硬编码**：UI 层禁止 `Brand == "..."` 门禁；能力读 `dev.Capabilities`，写操作全部走 `HardwareCommandBus`。

---

## 3. 扫描与驱动规范

- 驱动注册表是**单级**的（只有 `BuiltInDrivers`），不存在外部包优先级。
- 同一 `VID:PID` 的探针必须串行；不同 `VID:PID` 才允许并行（当前实现为串行 + 负结果节流）。
- 负结果节流：`ProbeThrottle`（TTL 30s）只对空结果生效；任何 `WM_DEVICECHANGE` 必须调用 `DeviceManager.ResetProbeThrottle()`。
- 新增设备支持只走 `GenericHidHelper` / `UniversalGamingDeviceHelper` 兜底，不新写品牌 helper。

---

## 4. 构建、测试与验收

```bat
build.bat                                             :: 单文件编译
python tools/ensure_boms_safe.py                      :: 编码规范
powershell -ExecutionPolicy Bypass -File tools/run_all_tests.ps1
```

- 任何改动必须：编译通过 → 全量测试全绿 → 实机跑一次。
- 版本号只在 `src/Properties/AssemblyInfo.cs` 中递增；不再有 `version.json`。

---

## 5. 按需上下文（保护注意力）

1. 开机必读：本文件 + `docs/AGENT_HANDBOOK.md`。
2. 改协议细节：定点检索 `docs/HARDWARE_PROTOCOLS.md` 对应品牌章节，严禁通读。
3. 改架构/扫描编排：读 `docs/ARCHITECTURE.md` 与 `docs/PROJECT_MAP.md`。
4. 重构批次与验收：读 `docs/REFACTOR_3.0_KICKOFF.md`。

---

## 6. 禁止事项

1. 禁引入联网、扩展包、动态编译、作者/赞赏类内容。
2. 禁改协议报文与超时值；禁为让测试变绿而改生产行为。
3. 禁把两批改动混进一个提交；禁在删除过程中"顺手优化"业务逻辑。
4. 禁提交二进制（`*.exe` / `*.zip`）到仓库。
