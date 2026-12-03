# FerrisPulse · 灵脉 — 工程铁律 (AGENT_RULES.md)

> 3.0 版本。适用于所有 `src/`、`tests/`、`tools/` 改动。

## 一、编译与语言
1. C# 5.0 / .NET Framework 4.0；编译器固定为 `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（回退 32 位）。
2. 编译参数固定：`/target:winexe /optimize+ /codepage:65001 /win32icon:app.ico /win32manifest:app.manifest`。
3. 禁止 C# 6+ 语法与任何语言特性降级补丁。

## 二、依赖与平台
4. 只允许 .NET 4.0 核心程序集；禁止 NuGet、第三方 DLL、COM 注册、脚本引擎。
5. 所有系统调用统一走 `src/Core/NativeMethods.cs`（结构体、常量、P/Invoke）。

## 三、文件与编码
6. UTF-8 with BOM + CRLF；每次改完执行 `python tools/ensure_boms_safe.py`。
7. 文件头保留 `// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️`。
8. 工作区即为仓库根；根目录不允许倾倒临时文件；临时产物放系统临时目录。

## 四、硬件协议
9. **冻结**：品牌 helper 的报文字节、超时、端点判定不可改；只可改签名或删除非键鼠分支。
10. 键盘 HID 用权限 0 打开；公版 PID 用四元组隔离；`HIDI2C` 内置触控板必须过滤。
11. 8K 接收器：禁止盲目 `DrainReports`；无线跳变位必须结合充电位联合判定。
12. 未实测的写指令一律 `SupportsDpi = false` 等关闭能力位。

## 五、扫描与驱动
13. 驱动注册表单级；唯一注册入口 `BuiltInDrivers.EnsureRegistered()`。
14. 同 `VID:PID` 串行；空结果走 `ProbeThrottle`（TTL 30s）；`WM_DEVICECHANGE` 必须 `ResetProbeThrottle()`。
15. UI 能力展示只读 `dev.Capabilities`；硬件写操作只经 `HardwareCommandBus`。

## 六、测试
16. 测试必须 `ReadAllBytes` + `Assembly.Load`；禁止 `Add-Type -Path`。
17. 测试必须开 `FERRISPULSE_TEST_MODE=1`；`run_all_tests.ps1` 已内置注册表快照保护。
18. 新功能必须有守护用例；重构不得降低用例数量。

## 七、发布
19. 只递增 `AssemblyInfo.cs` 版本号 → `build.bat` → 全量测试 → 手动分发 exe。
20. 禁止重新引入联网更新链路与任何 `version.json` / `release-notes.json` 依赖。
