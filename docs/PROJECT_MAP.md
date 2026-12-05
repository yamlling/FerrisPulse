# FerrisPulse · 灵脉 3.0 代码地图 (PROJECT_MAP)

> 3.0 行数基线：137 个 `.cs` / 76,220 行。协议 helper 冻结，只允许改签名或删非键鼠分支。

## 入口与核心
| 文件 | 职责 |
| :--- | :--- |
| `src/Core/Program.cs` | 入口、单实例 Mutex、DPI 感知、异常兜底、旧实例接管 |
| `src/Core/StartupManager.cs` | 双通道自启动 + StartupApproved 自愈 + 快捷方式 |
| `src/Core/ConfigManager.cs` | `HKCU\Software\FerrisPulse` 配置读写 |
| `src/Core/CacheResetManager.cs` | 清除缓存（备份 → 清注册表/缓存整树） |
| `src/Core/AppResetManager.cs` | 恢复出厂、干净卸载、进程接管 |
| `src/Core/NativeMethods.cs` | 全部 Win32 P/Invoke |
| `src/Core/ScanTelemetry.cs` | 扫描分段遥测；默认关闭，关于页开关打开后写 `scan_trace.log` |

## 硬件框架
| 文件 | 职责 |
| :--- | :--- |
| `src/Hardware/IHardwareDriver.cs` | 驱动契约（无 Priority/ExternalPackage） |
| `src/Hardware/HardwareDriverBase.cs` | 默认实现与 VID:PID 提取 |
| `src/Hardware/HardwareDriverRegistry.cs` | 单级注册表与三段仲裁 |
| `src/Hardware/BuiltInDrivers.cs` | 全部内置驱动类 + 注册入口 |
| `src/Hardware/HardwareCommandBus.cs` | UI 硬件写操作唯一出口 |
| `src/Hardware/DriverStateStore.cs` | 设备状态记忆（电量/DPI/回报率） |
| `src/Hardware/HidTransport.cs` | HID 枚举快照与打开/读写 |
| `src/Hardware/Scan/ProbeThrottle.cs` | 负结果节流（TTL 30s） |
| `src/Hardware/Scan/ScanContext.cs` | 扫描代次上下文 |
| `src/Hardware/Scan/IHardwareProbe.cs` | 探针契约（后续品牌迁移点） |

## 品牌协议（冻结）
Razer / Rapoo / VGN+ATK+VXE / Logitech / Mchose / CompX / Valkyrie / Asus / Apple(Magic) / BLE / Bluetooth /
EndgameGear / Ironcat / Keychron / Leobog / Nuphy / Ganss / SinoWealth / Acer / JZ M5 / UniversalGaming / GenericHid。

## 扫描核心
| 文件 | 职责 |
| :--- | :--- |
| `src/Hardware/DeviceManager.cs` | 全量扫描编排、设备身份合并、隐藏/优先级、自定义设备读写 |
| `src/Hardware/GenericHidHelper.cs` | 通用 HID 兜底与大厂未适配设备识别 |

## UI
| 文件 | 职责 |
| :--- | :--- |
| `src/UI/Forms/MainForm*.cs` | 主窗体分部类（字段/装配/硬件/托盘/事件） |
| `src/UI/Forms/AboutForm.cs` | 离线关于页（版本/编译日期/本地日志/清除缓存/恢复出厂） |
| `src/UI/Forms/AddDeviceWizardForm.cs` | 手动添加设备向导（HID 嗅探 + 别名 + 品类） |
| `src/UI/Tray/MultiTrayIconHost.cs` | NIF_GUID 多托盘宿主 |
| `src/UI/Theme/*`、`src/UI/Controls/*` | 自绘主题与控件 |

## 服务
| 文件 | 职责 |
| :--- | :--- |
| `src/Services/GameDetector.cs` | 游戏进程侦测（自动切档） |
| `src/Services/ChimeSynthesizer.cs` | 提示音合成 |
| `src/Services/ReleaseNotesService.cs` | 只读本地 CHANGELOG.md |
