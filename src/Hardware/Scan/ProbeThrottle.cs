// ============================================================================
// 模块名称: ProbeThrottle.cs
// 所属区域: Hardware/Scan (扫描编排)
// 核心职责:
//   负结果节流（P1b）：某个探针对"当前在线的端点集合"连续探测为空时，
//   在 TTL 窗口（默认 30s）内直接短路，避免把 300~400ms 超时阶梯跑满。
//   WM_DEVICECHANGE / 手动刷新会调用 Reset() 立即解除，保证插拔及时性。
// 依赖关系: 无（纯内存）
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [插拔铁律]: 任何设备变更事件必须调用 Reset()，否则新插入设备会被误短路。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;

namespace RazerBatteryTray
{
    /// <summary>扫描探针负结果节流器。</summary>
    public static class ProbeThrottle
    {
        /// <summary>默认 TTL：30 秒。</summary>
        public const int DefaultTtlMs = 30000;

        private static readonly object sync = new object();
        private static readonly Dictionary<string, int> emptyUntilTick = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private static bool enabled = true;
        private static int skippedCount;

        /// <summary>节流总开关（测试与排障可关）。</summary>
        public static bool Enabled
        {
            get { lock (sync) { return enabled; } }
            set { lock (sync) { enabled = value; if (!value) emptyUntilTick.Clear(); } }
        }

        /// <summary>本次进程内被短路的探针次数（遥测/测试用）。</summary>
        public static int SkippedCount
        {
            get { lock (sync) { return skippedCount; } }
        }

        /// <summary>当前处于负结果窗口内的探针数量。</summary>
        public static int Count
        {
            get { lock (sync) { return emptyUntilTick.Count; } }
        }

        public static bool ShouldSkip(string probeName)
        {
            if (string.IsNullOrEmpty(probeName)) return false;
            lock (sync)
            {
                if (!enabled) return false;
                int until;
                if (!emptyUntilTick.TryGetValue(probeName, out until)) return false;
                if (Environment.TickCount - until < 0)
                {
                    skippedCount++;
                    return true;
                }
                emptyUntilTick.Remove(probeName);
                return false;
            }
        }

        /// <summary>记录一次探测结果：空结果登记 TTL，有结果立刻解除该探针的节流。</summary>
        public static void RecordResult(string probeName, bool empty, int ttlMs)
        {
            if (string.IsNullOrEmpty(probeName)) return;
            lock (sync)
            {
                if (!enabled) return;
                if (empty)
                {
                    int ttl = ttlMs > 0 ? ttlMs : DefaultTtlMs;
                    emptyUntilTick[probeName] = Environment.TickCount + ttl;
                }
                else
                {
                    emptyUntilTick.Remove(probeName);
                }
            }
        }

        /// <summary>解除全部节流（设备插拔、手动刷新、测试注入时调用）。</summary>
        public static void Reset()
        {
            lock (sync)
            {
                emptyUntilTick.Clear();
                skippedCount = 0;
            }
        }
    }
}
