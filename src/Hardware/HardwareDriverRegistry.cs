// ============================================================================
// 模块名称: HardwareDriverRegistry.cs
// 所属区域: Hardware (硬件驱动注册与仲裁层)
// 核心职责:
//   3.0 单级注册表：只管理内置驱动（BuiltInDrivers 注册的 IHardwareDriver 实例）。
//   提供按 VID:PID 精确仲裁、DriverId 绑定、CanHandle 兜底三段解析，
//   以及共用公版 VID:PID 的严格身份复核（RequiresStrictIdentity）。
//   扩展包（FDAS JSON / .fp-driver.cs 脚本）引擎已物理删除。
// 依赖关系: IHardwareDriver.cs, HardwareDriverBase.cs, MouseBatteryInfo.cs
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [单级铁律]: 严禁重新引入外部包注册、优先级三级仲裁或磁盘脚本加载。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;

namespace RazerBatteryTray
{
    public static class HardwareDriverRegistry
    {
        private static readonly object syncRoot = new object();
        internal static readonly object ScanSyncRoot = new object();
        private static readonly List<IHardwareDriver> drivers = new List<IHardwareDriver>();

        // 顺序快照：任何注册/卸载都作废；单级注册表下顺序即 BuiltInDrivers 的注册顺序。
        private static List<IHardwareDriver> orderedSnapshot;

        private static void InvalidateDriverCaches()
        {
            orderedSnapshot = null;
        }

        internal static bool RequiresStrictIdentity(IHardwareDriver drv)
        {
            if (drv == null) return false;
            // KZZI K75 与 CompX 公版族共用 0x3554:0xFA09 的 MatchesVidPid，
            // 若不走严格身份校验，KZZI 驱动会把 LEOBOG Hi98 Pro 等公版键盘卡片一并吞掉。
            // 两者的 CanHandle 都能凭品牌 / DriverId / DeviceId 前缀唯一确认，因此可以安全收紧。
            return string.Equals(drv.DriverId, "BuiltIn:LogitechMR0097", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(drv.DriverId, "BuiltIn:KeychronM6", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(drv.DriverId, "BuiltIn:KzziKeyboard", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(drv.DriverId, "BuiltIn:CompxFa09Keyboard", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>[3.0] 扩展包引擎已删除：外部端点占用判定恒为 false（仅冻结协议 helper 保留调用签名）。</summary>
        public static bool IsExternallyOwnedPath(string path)
        {
            return false;
        }

        public static void RegisterDriver(IHardwareDriver driver)
        {
            if (driver == null || string.IsNullOrEmpty(driver.DriverId)) return;
            lock (syncRoot)
            {
                InvalidateDriverCaches();
                for (int i = drivers.Count - 1; i >= 0; i--)
                {
                    if (string.Equals(drivers[i].DriverId, driver.DriverId, StringComparison.OrdinalIgnoreCase))
                    {
                        drivers.RemoveAt(i);
                    }
                }
                drivers.Add(driver);
            }
        }

        public static bool UnregisterDriver(string driverId)
        {
            if (string.IsNullOrEmpty(driverId)) return false;
            lock (syncRoot)
            {
                InvalidateDriverCaches();
                bool removed = false;
                for (int i = drivers.Count - 1; i >= 0; i--)
                {
                    if (drivers[i] != null && string.Equals(drivers[i].DriverId, driverId, StringComparison.OrdinalIgnoreCase))
                    {
                        drivers.RemoveAt(i);
                        removed = true;
                    }
                }
                return removed;
            }
        }

        public static List<IHardwareDriver> GetAllDriversOrdered()
        {
            BuiltInDrivers.EnsureRegistered();
            lock (syncRoot)
            {
                if (orderedSnapshot == null) orderedSnapshot = new List<IHardwareDriver>(drivers);
                return new List<IHardwareDriver>(orderedSnapshot);
            }
        }

        public static IHardwareDriver FindDriverForDevice(MouseBatteryInfo dev)
        {
            return ResolveDriver(dev);
        }

        /// <summary>
        /// 仲裁一台设备的归属驱动。
        /// [P4 说明] 这里刻意不缓存解析结果：部分驱动的 CanHandle 依赖自身可变状态
        /// （如 LogitechMR0097 的端点身份要等 AcceptIdentity 后才认）。
        /// </summary>
        public static IHardwareDriver ResolveDriver(MouseBatteryInfo dev)
        {
            if (dev == null) return null;
            List<IHardwareDriver> snapshot = GetAllDriversOrdered();

            int vid, pid;
            bool hasVidPid = HardwareDriverBase.TryExtractDeviceVidPid(dev, out vid, out pid);

            // 1. 物理 VID:PID 精确匹配（共用公版 PID 的驱动必须再过 CanHandle 四元组）
            if (hasVidPid)
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    IHardwareDriver drv = snapshot[i];
                    if (drv != null && drv.MatchesVidPid(vid, pid) &&
                        (!RequiresStrictIdentity(drv) || drv.CanHandle(dev)))
                    {
                        return drv;
                    }
                }
            }

            // 2. 显式绑定的 DriverId
            if (!string.IsNullOrEmpty(dev.DriverId))
            {
                for (int i = 0; i < snapshot.Count; i++)
                {
                    IHardwareDriver drv = snapshot[i];
                    if (drv != null && string.Equals(drv.DriverId, dev.DriverId, StringComparison.OrdinalIgnoreCase) &&
                        (!RequiresStrictIdentity(drv) || drv.CanHandle(dev)))
                    {
                        return drv;
                    }
                }
            }

            // 3. 兜底 CanHandle（品牌 / 特征前缀）
            for (int i = 0; i < snapshot.Count; i++)
            {
                IHardwareDriver drv = snapshot[i];
                if (drv != null && drv.CanHandle(dev))
                {
                    return drv;
                }
            }

            return null;
        }

        public static void EnsureCapabilitiesInitialized(MouseBatteryInfo dev)
        {
            if (dev == null) return;
            IHardwareDriver drv = ResolveDriver(dev);
            if (drv != null) drv.PopulateCapabilities(dev);
        }

        public static bool IsKnownMouseHardwarePath(string devPath)
        {
            if (string.IsNullOrEmpty(devPath)) return false;
            string lower = devPath.ToLowerInvariant();

            int vid, pid;
            if (HardwareDriverBase.TryExtractVidPidFromString(lower, out vid, out pid))
            {
                List<IHardwareDriver> snapshot = GetAllDriversOrdered();
                for (int i = 0; i < snapshot.Count; i++)
                {
                    IHardwareDriver drv = snapshot[i];
                    if (drv != null && drv.MatchesVidPid(vid, pid))
                    {
                        return true;
                    }
                }
            }

            if (lower.Contains("vid_1532") ||
                lower.Contains("vid_046d") ||
                lower.Contains("vid_24ae") ||
                lower.Contains("vid_3554") ||
                lower.Contains("vid_258a") ||
                lower.Contains("vid_3837") ||
                lower.Contains("vid_373b") ||
                lower.Contains("vid_373e") ||
                lower.Contains("vid_37b0") ||
                lower.Contains("vid_3710") ||
                lower.Contains("vid_36a7") ||
                lower.Contains("vid_3367"))
            {
                return true;
            }

            return false;
        }
    }
}
