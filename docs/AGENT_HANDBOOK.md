# FerrisPulse · 灵脉 — 跨模块手册 (AGENT_HANDBOOK)

> 只记录跨模块共性陷阱，不重复协议细节。协议偏移查 `docs/HARDWARE_PROTOCOLS.md`。

## 1. HID 打开与权限
- 键盘：权限 `0`（`FILE_READ_ATTRIBUTES`）打开，避免 Windows 内核防监听独占锁。
- 鼠标：`GENERIC_READ | GENERIC_WRITE` + `FILE_FLAG_OVERLAPPED`。
- 任何 `CreateFile` 失败都要区分 `ERROR_SHARING_VIOLATION` / `ERROR_ACCESS_DENIED`，不要静默吞掉。

## 2. 公版 PID 隔离
- CompX `0x3554:0xFA09` 被 LEOBOG / KZZI / 迈从等多品牌共用：必须联合校验 `VID + PID + UsagePage/Usage + 精确 Input/Output 长度`。
- 8K 接收器中断端点禁止盲目 `DrainReports`（会打乱握手状态机）。
- 无线跳变位只能作为"疑似在线"，充电必须与充电位联合判定。

## 3. 枚举快照
- `HidTransport` 在一次全量扫描内只枚举一次（`hidEnums=1`）；拓扑变化由 `NotifyTopologyChanged()` 作废。
- 探针里禁止重新枚举 HID；需要端点信息时用扫描代次快照。

## 4. 扫描节流
- `ProbeThrottle` 只对空结果登记 TTL（30s），有结果立即解除。
- `WM_DEVICECHANGE` → `NotifyTopologyChanged()` + `ResetProbeThrottle()`；漏掉后者会导致新设备 30s 内不可见。

## 5. UI 与动效
- 弹窗统一继承 `DpiAwareForm`；呼出用 `RecreateHandle()`，拦截 `WM_ERASEBKGND` 防白闪，禁 `AnimateWindow`。
- 托盘重建监听 `WM_TASKBARCREATED`；多托盘用 NIF_GUID。
- UI 禁止 `Brand == "..."`；能力读 `dev.Capabilities`。

## 6. 测试
- 一律 `ReadAllBytes` + `Assembly.Load`（`tools/TestHarness.ps1`）。
- 用例必须在 `FERRISPULSE_TEST_MODE=1` 沙盒下运行，禁止真实写硬件。
- 期望失败用文件头 `# EXPECTED-FAIL: 原因` 登记，不得静默跳过。

## 7. 编码与提交
- UTF-8 BOM + CRLF；改完跑 `python tools/ensure_boms_safe.py`。
- 一个批次一个提交；禁止混批与顺手优化。
