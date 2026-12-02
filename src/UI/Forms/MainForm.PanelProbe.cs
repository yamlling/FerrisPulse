// ============================================================================
// 模块名称: MainForm.PanelProbe.cs
// 所属区域: UI/Forms (主窗体分片 - 控制面板可见期轻量充电态探测)
// 核心职责:
//   1) 【为什么需要】键盘的 USB 充电线只取电、不枚举任何设备节点，Windows 不会发出
//      WM_DEVICECHANGE，事件驱动的即时刷新链 (MainForm.Events.OnDeviceHardwareChange)
//      一次都不会触发；而全局 updateTimer 的合法档位只有 30s / 60s / 300s，默认 60s。
//      结果是插线充电后卡片要等到下一轮定时器才翻转。鼠标插线会枚举出一整套新的
//      PID 设备树，所以鼠标看起来"即时"，键盘不是。
//   2) 【做法】控制面板可见期间每 5 秒只对 CompX 公版 0xFA09 键盘发一帧 0x4A：
//      走 CompxFa09KeyboardHelper.QueryDeviceCore(false)，复用其 SharedEndpointLock /
//      RepeatGuardMs / HealthyThrottleMs / 实例缓存，且不写注册表缓存。
//      绝不调用 DeviceManager.QueryAllDevices（那是 29 个 HID 接口的全量枚举）。
//   3) 【只在真变化时刷新】探测结果与上一轮基线比较，只有充电位 / 在线态 / 休眠态 /
//      电量任一发生真实变化时才触发一次全量刷新，杜绝每 5 秒重绘卡片与托盘图标。
//   4) 【休眠离线自动降频】键盘不应答（休眠 / 关机 / 接收器丢失）时把周期从 5s 放宽到
//      30s：失败态单次查询最坏要占 1.6s（5 × 320ms 读窗口），降频避免无谓线程占用。
// 依赖关系: CompxFa09KeyboardHelper.cs, HardwareCommandBus.cs（仅读沙盒标记）
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [不得改成全量扫描]: 本分片只能调 QueryDeviceCore，严禁把探测实现成
//    QueryAllDevices / RefreshBatteryStatus（后者等于整轮全量扫描，占空比 9~25%）。
// 2. [线程铁律]: HID 读写必须在工作线程完成，Windows.Forms.Timer 的 Tick 只做闸门与派发，
//    否则失败态会把 UI 线程冷冻 1.6 秒。
// 3. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法（禁止 $"..." 插值、禁止 ?. 与 nameof）。
// 4. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// 5. [续航铁律]: 面板不可见 / 已最小化 / 硬件沙盒态必须停表；键盘无声应答时必须降频。
// ============================================================================

using System;
using System.Windows.Forms;

namespace RazerBatteryTray
{
    public partial class MainForm : Form
    {
        /// <summary>面板可见期探测周期：键盘应答正常时 5 秒一次。</summary>
        internal const int PanelProbeActiveIntervalMs = 5000;

        /// <summary>键盘无应答（休眠 / 关机 / 接收器丢失）时的降频周期。</summary>
        internal const int PanelProbeIdleIntervalMs = 30000;

        private System.Windows.Forms.Timer panelProbeTimer;
        private int panelProbeInFlight;
        private bool panelProbeHasBaseline;
        private int panelProbeLastCharging = -1;
        private int panelProbeLastConnected = -1;
        private int panelProbeLastSleeping = -1;
        private int panelProbeLastBattery = int.MinValue;
        private FormWindowState panelProbeLastWindowState = FormWindowState.Normal;

        /// <summary>
        /// 面板当前是否处于"用户看得见"的状态。沙盒态一律不探测：测试用桩不允许碰真实 HID。
        /// </summary>
        internal bool IsPanelProbeAllowed()
        {
            if (this.IsDisposed) return false;
            if (!this.IsHandleCreated) return false;
            if (!this.Visible) return false;
            if (this.WindowState == FormWindowState.Minimized) return false;
            if (HardwareCommandBus.IsHardwareSandboxActive) return false;
            return true;
        }

        /// <summary>
        /// 可见性 / 窗口状态变化后的统一开关入口（幂等）。
        /// 只在"从停到启"的那一刻重建基线：面板打开本身已由 RequestRefreshOnPanelOpen
        /// 做过一次完整刷新，首轮探测只需记录基线，不重复触发全量扫描。
        /// </summary>
        internal void UpdatePanelProbe()
        {
            if (!IsPanelProbeAllowed())
            {
                StopPanelProbe();
                return;
            }

            if (panelProbeTimer == null)
            {
                panelProbeTimer = new System.Windows.Forms.Timer();
                panelProbeTimer.Interval = PanelProbeActiveIntervalMs;
                panelProbeTimer.Tick += (s, e) => RunPanelProbeTick();
            }

            if (!panelProbeTimer.Enabled)
            {
                panelProbeHasBaseline = false;
                panelProbeTimer.Interval = PanelProbeActiveIntervalMs;
                panelProbeTimer.Start();
            }
        }

        internal void StopPanelProbe()
        {
            if (panelProbeTimer != null && panelProbeTimer.Enabled) panelProbeTimer.Stop();
        }

        /// <summary>
        /// UI 线程 Tick：只做可用性自检与在途闸门，真正的 HID 读写全部丢给工作线程。
        /// 最小化 / 隐藏后即使没有事件通知，也会在这里自愈停表。
        /// </summary>
        private void RunPanelProbeTick()
        {
            if (!IsPanelProbeAllowed())
            {
                StopPanelProbe();
                return;
            }
            if (System.Threading.Interlocked.CompareExchange(ref panelProbeInFlight, 1, 0) != 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate { RunPanelProbeWorker(); });
        }

        /// <summary>工作线程：一次 0x4A 轻查询 + 基线比对。除 inFlight 外不写任何 UI 字段。</summary>
        private void RunPanelProbeWorker()
        {
            MouseBatteryInfo kb = null;
            bool failed = false;
            try
            {
                kb = CompxFa09KeyboardHelper.QueryDeviceCore(false);
            }
            catch
            {
                failed = true;
            }

            int charging = (kb != null && kb.IsCharging) ? 1 : 0;
            int connected = (kb != null && kb.IsConnected) ? 1 : 0;
            int sleeping = (kb != null && kb.IsSleeping) ? 1 : 0;
            int battery = (kb == null) ? int.MinValue : kb.BatteryPercent;

            bool changed = panelProbeHasBaseline &&
                (charging != panelProbeLastCharging ||
                 connected != panelProbeLastConnected ||
                 sleeping != panelProbeLastSleeping ||
                 battery != panelProbeLastBattery);

            panelProbeLastCharging = charging;
            panelProbeLastConnected = connected;
            panelProbeLastSleeping = sleeping;
            panelProbeLastBattery = battery;
            panelProbeHasBaseline = true;

            bool unresponsive = failed || kb == null || !kb.IsConnected || kb.IsSleeping;

            System.Threading.Interlocked.Exchange(ref panelProbeInFlight, 0);

            try
            {
                if (this.IsDisposed) return;
                this.BeginInvoke(new Action(() => ApplyPanelProbeResult(changed, unresponsive)));
            }
            catch { }
        }

        /// <summary>UI 线程落地：调整探测周期；只有状态真变化才发起一次全量刷新。</summary>
        private void ApplyPanelProbeResult(bool changed, bool unresponsive)
        {
            if (panelProbeTimer != null && panelProbeTimer.Enabled && IsPanelProbeAllowed())
            {
                int want = unresponsive ? PanelProbeIdleIntervalMs : PanelProbeActiveIntervalMs;
                if (panelProbeTimer.Interval != want) panelProbeTimer.Interval = want;
            }
            if (!changed) return;
            RefreshBatteryStatus(false);
        }
    }
}
