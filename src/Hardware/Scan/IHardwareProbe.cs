// ============================================================================
// 模块名称: IHardwareProbe.cs
// 所属区域: Hardware/Scan (扫描编排)
// 核心职责:
//   扫描探针契约：每个品牌一个探针，声明名称、品类与单次探测预算。
//   3.0 先把 ProbeThrottle 接进现有 DeviceManager 编排；后续品牌逐个迁移到本契约。
// 依赖关系: ScanContext.cs, MouseBatteryInfo.cs
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [报文冻结]: 探针只负责调度，报文仍由各品牌 helper 负责，禁止在此重写报文。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System.Collections.Generic;

namespace RazerBatteryTray
{
    public interface IHardwareProbe
    {
        string Name { get; }
        DeviceCategory Category { get; }
        int TimeoutMs { get; }
        List<MouseBatteryInfo> Probe(ScanContext ctx);
    }
}
