// ============================================================================
// 模块名称: KeyboardActivity.cs
// 所属区域: Core (系统级事实采集)
// 核心职责:
//   记录「最近一次键盘按键输入」的UTC时刻，供硬件层做物理事实优先判定。
//
//   【为什么需要它】
//   实测（2026-12-01，LEOBOG Hi98 Pro / CompX 公版 0x3554:0xFA09）：
//   键盘在 2.4G 下打字完全正常、按键通道持续上报，但接收器的厂商命令通道
//   （UsagePage 0xFF02 / Usage 0x0002）会长时间不回 0x4A 电量帧；此时若只按
//   「查询是否成功」判定设备状态，就会把正在使用的键盘误标成「休眠待机」甚至
//   「已离线」。按键能送达 Windows 本身即是设备在线的铁证，必须优先于查询结果。
//
//   本类只做一件事：由 UI 层在 WM_INPUT（RIM_TYPEKEYBOARD）里调用 RecordActivity()，
//   硬件层读取 SecondsSinceActivity。无任何硬件 I/O，可在高频热路径调用。
// 依赖关系: 仅 .NET 4.0 核心程序集
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [契约同步更新]: 修改语义（如增加「最后一次按键的虚拟键码」）时必须同步更新上方说明。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法（禁止字符串插值、空条件运算符、nameof）。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Threading;

namespace RazerBatteryTray
{
    /// <summary>
    /// 键盘输入活动时间戳。静态构造时以「进程启动时刻」为初值，
    /// 使冷启动后存在一个宽限窗口，避免程序刚起来就被判定为「长时间无输入」。
    /// </summary>
    public static class KeyboardActivity
    {
        private static long lastActivityUtcTicks = DateTime.UtcNow.Ticks;

        /// <summary>仅记录 O(1) 操作，可在 WM_INPUT 热路径安全调用。</summary>
        public static void RecordActivity()
        {
            Interlocked.Exchange(ref lastActivityUtcTicks, DateTime.UtcNow.Ticks);
        }

        /// <summary>距最近一次键盘输入的秒数；从未记录时返回 <see cref="double.MaxValue"/>。</summary>
        public static double SecondsSinceActivity
        {
            get
            {
                long ticks = Interlocked.Read(ref lastActivityUtcTicks);
                if (ticks <= 0) return double.MaxValue;
                return (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalSeconds;
            }
        }
    }
}
