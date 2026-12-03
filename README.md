# FerrisPulse · 灵脉 3.0

> 免安装的 Windows 托盘工具：显示**鼠标与键盘**的电量 / 充电 / DPI / 回报率，支持自动电竞切档与多托盘图标。
> 无网络、无扩展包、无作者信息、离线构建、只递增版本号。

---

## 1. 功能边界（3.0）

| 支持 | 说明 |
| :--- | :--- |
| 有线 / 2.4G / 蓝牙 鼠标与键盘 | 电量、充电状态、DPI 档位、回报率 |
| 多设备独立托盘图标 | NIF_GUID 多托盘（Win11 溢出区可用） |
| 游戏自动切档 | 按进程侦测切换 DPI / 回报率 |
| 低电量提醒、隐藏设备、自定义别名、设备优先级 | 本机注册表持久化 |
| 屏幕 OSD、全键无冲测速、回报率测试 | 本机能力 |
| 清除缓存 / 恢复出厂 / 干净卸载 | 含 .reg 备份 |

**不支持（已整链删除）**：联网更新与版本回滚、扩展包（JSON / 脚本驱动）、AI 提示词导出、
耳机 / 手柄 / 音箱、三锁 HUD 与 Win 键防误触、作者署名与赞赏。

---

## 2. 设备支持

- **雷蛇**（鼠标/键盘，90B 私有协议；8K 接收器）、**雷柏**（2.4G/办公系列）、**罗技**（HID++ 1.0/2.0，含 MR0097）、
- **VGN / ATK / VXE**（含 NearLink、N75 PRO、A87 PRO）、**迈从 MCHOSE**（G87/K99/G75/G7/A5 等）、
- **瓦尔基里 / 华硕 ROG**（PELTA、SCOPE II RX、AZOTH）、**NuPhy**、**KZZI**、**LEOBOG**、**GANSS**、**SinoWealth**、
- **Acer OMR 系列**、**Ironcat**、**Endgame Gear**、**Keychron M6**、**京造 JZ M5**、**CompX 公版 0xFA09 键盘族**、
- **Apple Magic 系列**（HID 直读）、BLE 键鼠、以及 `UniversalGamingDeviceHelper` 覆盖的 20+ 通用品牌。

未适配设备由 `GenericHidHelper` 兜底显示（只读标准 HID 电量）。

---

## 3. 从源码构建（离线）

前置：Windows 自带 .NET Framework 4.0（`csc.exe`），Python 3（仅编码规范化脚本）。

```bat
build.bat
python tools/ensure_boms_safe.py
powershell -ExecutionPolicy Bypass -File tools/run_all_tests.ps1
```

产物为单文件 `FerrisPulse.exe`（约 1.2 MB），无外部 DLL。

---

## 4. 使用

1. 双击 `FerrisPulse.exe`，托盘出现图标；右键可管理设备、优先级、多托盘与自启动。
2. 打开主面板查看设备卡片；键盘/鼠标能力差异由驱动能力位决定。
3. 关于页可查看版本、编译日期、本地更新日志（读取同目录 `CHANGELOG.md`）并执行清除缓存/恢复出厂。

---

## 5. 数据位置

- 设置：`HKCU\Software\FerrisPulse`
- 设备识别记忆：`HKCU\Software\RazerBatteryTray\DeviceState`
- 运行缓存：`%LOCALAPPDATA%\FerrisPulse`（清除缓存时整树删除）
- 备份：`%LOCALAPPDATA%\FerrisPulse-Backup`（可双击 .reg 还原）

---

## 6. 许可

见 [LICENSE](LICENSE)。第三方品牌名称与商标归其各自所有者所有。
