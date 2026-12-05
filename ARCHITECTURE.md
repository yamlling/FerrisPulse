# FerrisPulse · 灵脉 3.0 系统架构

> 3.0 只服务鼠标与键盘：无网络、无扩展包、单 exe、离线构建。
> 本文件描述当前代码分层与关键链路；协议细节见 `docs/HARDWARE_PROTOCOLS.md`。

---

## 1. 分层

```
src/
├── Core/            Program、单实例、自启动、注册表配置、P/Invoke、缓存清理、重置、扫描遥测
├── Models/          DeviceCategory(Mouse/Keyboard/Generic)、MouseBatteryInfo、DeviceCapabilities、
│                    CustomDeviceAction、CustomDeviceConfig、PriorityItem、GameProfile、ReleaseNoteEntry
├── Hardware/
│   ├── Transport/   HidTransport、VirtualHidFilter、HardwareDiagnosticService
│   ├── Framework/   IHardwareDriver、HardwareDriverBase、HardwareDriverRegistry(单级)、
│   │                HardwareCommandBus、DriverStateStore、BuiltInDrivers
│   ├── Scan/        ProbeThrottle、ScanContext、IHardwareProbe
│   └── Brands/      各品牌 helper（协议冻结）
├── Services/        GameDetector、ChimeSynthesizer、ReleaseNotesService(本地只读)
└── UI/
    ├── Theme/       主题与矢量绘制
    ├── Controls/    自绘控件（HUD/滚动面板/分段条等）
    ├── Tray/        多托盘宿主与槽位规划
    ├── Helpers/     DpiScaleHelper
    └── Forms/       MainForm.* 分部类、各业务弹窗
```

---

## 2. 驱动模型（单级）

```csharp
public interface IHardwareDriver
{
    string DriverId { get; }
    string Brand { get; }
    bool CanHandle(MouseBatteryInfo dev);
    bool MatchesVidPid(int vid, int pid);
    void PopulateCapabilities(MouseBatteryInfo dev);
    List<MouseBatteryInfo> QueryDevices();
    bool FastQueryDpi(...);
    bool SetDpi(...);
    bool UpdateHardwareStages(...);
    bool SetPollingRate(...);
    bool SyncCustomActions(...);
    bool ExecuteCustomAction(...);
}
```

- 注册：`BuiltInDrivers.EnsureRegistered()` 一次性注册全部内置驱动，`HardwareDriverRegistry` 只维护一个列表。
- 解析（`ResolveDriver`）三段式：物理 `VID:PID` 精确匹配 → 显式 `DriverId` → `CanHandle` 兜底。
- 共用公版 PID 的驱动（LogitechMR0097 / KeychronM6 / Kzzi / CompxFa09）走 `RequiresStrictIdentity` 二次 `CanHandle` 复核。
- 所有硬件写操作必须经 `HardwareCommandBus`；UI 只读 `dev.Capabilities`。

---

## 3. 扫描链路

1. `MainForm.RefreshBatteryStatus` → `DeviceManager.QueryAllDevices()`（在途闸门 + 补跑标记）。
2. `QueryAllDevicesCore` 内按品牌顺序调用 helper；每个段由 `ScanTelemetry` 计时。遥测**默认关闭**（不创建任何日志文件），只有用户在「关于」页勾选后才把汇总行写入 exe 所在目录的 `scan_trace.log`。
3. `ProbeThrottle` 对空结果做 30s 短路：命中窗口的探针直接返回空列表，不再跑超时阶梯。
4. `WM_DEVICECHANGE` → `HidTransport.NotifyTopologyChanged()` + `DeviceManager.ResetProbeThrottle()`。
5. 结果合并去重（`GetDeviceIdVariants` / `PhysicalUnitId`）→ 隐藏过滤 → 优先级排序 → UI/托盘。

性能基线（本机，鼠标休眠）：冷扫约 3.07s（Mchose 超时阶梯主导），热扫 141~144ms，`hidEnums=1`。

---

## 4. UI 结构

- `MainForm` 分部类：`MainForm.cs`（字段/生命周期）、`.UI.cs`（装配/布局）、`.Hardware.cs`（扫描/性能卡片）、`.Tray.cs`（托盘菜单）、`.Events.cs`（WndProc/设备事件）、`.RefreshUi.cs`、`.PanelProbe.cs`。
- 弹窗：`AboutForm`（离线关于页）、`AddDeviceWizardForm`、`DevicePriorityForm`、DPI/回报率/灯光/诊断等。
- 动效：DWM 原生展开 + `RecreateHandle()`；禁 `AnimateWindow`。

---

## 5. 数据与持久化

- 设置：`HKCU\Software\FerrisPulse`；设备识别记忆：`HKCU\Software\RazerBatteryTray\DeviceState`（历史路径保留）。
- 自定义设备/隐藏/优先级：同树子键；读取走进程内快照缓存。
- 运行缓存：`%LOCALAPPDATA%\FerrisPulse`；备份：`%LOCALAPPDATA%\FerrisPulse-Backup`。

---

## 6. 构建与验收

`build.bat`（csc 单文件）→ `python tools/ensure_boms_safe.py` → `tools/run_all_tests.ps1`（33 用例）。
