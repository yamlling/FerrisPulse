// ============================================================================
// 模块名称: ScanContext.cs
// 所属区域: Hardware/Scan (扫描编排)
// 核心职责:
//   一代扫描的共享上下文：代次号、端点快照、已认领路径与探针键。
//   3.0 的探针迁移以此为边界；当前由 DeviceManager 在每次全量扫描时创建。
// 依赖关系: 无
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [代次铁律]: 同一代扫描内端点快照只取一次，禁止在探针里重新枚举 HID。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;

namespace RazerBatteryTray
{
    /// <summary>扫描探针契约：每个品牌一个探针（3.0 迁移点，报文仍由品牌 helper 负责）。</summary>
    public interface IHardwareProbe
    {
        string Name { get; }
        DeviceCategory Category { get; }
        int TimeoutMs { get; }
        List<MouseBatteryInfo> Probe(ScanContext ctx);
    }

    public sealed class ScanContext
    {
        public int Generation;
        public readonly HashSet<string> ClaimedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, string> DeviceState = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public readonly DateTime StartedAt = DateTime.Now;

        public string BuildProbeKey(string probeName, int vid, int pid)
        {
            return probeName + "@" + vid.ToString("X4") + ":" + pid.ToString("X4");
        }
    }
}
