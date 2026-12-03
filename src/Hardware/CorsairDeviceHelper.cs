// ============================================================================
// 模块名称: CorsairDeviceHelper.cs
// 所属区域: Hardware (协议驱动层)
// 核心职责:
//   3.0 耳机剔除后，本文件只保留海盗船 M75 AIR 鼠标（CorsairDeviceHelper.Mouse.cs）
//   共用的一组 Win32 重叠 I/O 底座：HID_OVERLAPPED 结构、CreateEvent/ReadFile/WriteFile、
//   ReadReport/WriteReport 与充电态语义判定。HS80 MAX 耳机的 Bragi 协议已物理删除。
// 依赖关系: CorsairDeviceHelper.Mouse.cs（同名分部类）
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [报文冻结]: 本文件不含任何设备报文编解码；鼠标报文在 .Mouse.cs，禁止在此新增耳机分支。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Runtime.InteropServices;

namespace RazerBatteryTray
{
    public static partial class CorsairDeviceHelper
    {
        public const int VendorIdCorsair = 0x1B1C;

        // ---- Win32 重叠 I/O 常量 ----
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint FileFlagOverlapped = 0x40000000;
        private const int ErrorIoPending = 997;
        private const uint WaitObject0 = 0;

        [StructLayout(LayoutKind.Sequential)]
        private struct HID_OVERLAPPED
        {
            public IntPtr Internal;
            public IntPtr InternalHigh;
            public uint Offset;
            public uint OffsetHigh;
            public IntPtr hEvent;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateEvent(IntPtr lpEventAttributes, bool bManualReset, bool bInitialState, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ResetEvent(IntPtr hEvent);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, ref HID_OVERLAPPED lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteFile(IntPtr hFile, byte[] lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, ref HID_OVERLAPPED lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResult(IntPtr hFile, ref HID_OVERLAPPED lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelIo(IntPtr hFile);

        /// <summary>[实机语义] 1 = 充电中；0/2/3 均不得报充电。</summary>
        public static bool IsChargingState(int state)
        {
            return state == 1;
        }

        private static bool WriteReport(IntPtr handle, IntPtr evt, byte[] tx)
        {
            HID_OVERLAPPED ov = new HID_OVERLAPPED();
            ov.hEvent = evt;
            ResetEvent(evt);

            uint written = 0;
            bool pending = false;
            GCHandle pinned = default(GCHandle);
            try
            {
                pinned = GCHandle.Alloc(tx, GCHandleType.Pinned);
                if (WriteFile(handle, tx, (uint)tx.Length, out written, ref ov))
                {
                    return true;
                }

                int err = Marshal.GetLastWin32Error();
                if (err != ErrorIoPending)
                {
                    return false;
                }

                pending = true;
                uint wait = WaitForSingleObject(evt, 220);
                if (wait != WaitObject0)
                {
                    return false;
                }
                bool res = GetOverlappedResult(handle, ref ov, out written, false);
                pending = false;
                return res;
            }
            finally
            {
                if (pending)
                {
                    CancelIo(handle);
                    GetOverlappedResult(handle, ref ov, out written, true);
                }
                if (pinned.IsAllocated) pinned.Free();
            }
        }

        private static int ReadReport(IntPtr handle, IntPtr evt, byte[] buffer, int timeoutMs)
        {
            HID_OVERLAPPED ov = new HID_OVERLAPPED();
            ov.hEvent = evt;
            ResetEvent(evt);

            uint read = 0;
            bool pending = false;
            GCHandle pinned = default(GCHandle);
            try
            {
                pinned = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                if (ReadFile(handle, buffer, (uint)buffer.Length, out read, ref ov))
                {
                    return (int)read;
                }

                int err = Marshal.GetLastWin32Error();
                if (err != ErrorIoPending)
                {
                    return -1;
                }

                pending = true;
                uint wait = WaitForSingleObject(evt, (uint)timeoutMs);
                if (wait != WaitObject0)
                {
                    return 0;
                }

                bool res = GetOverlappedResult(handle, ref ov, out read, false);
                pending = false;
                if (res)
                {
                    return (int)read;
                }
                return -1;
            }
            finally
            {
                if (pending)
                {
                    CancelIo(handle);
                    GetOverlappedResult(handle, ref ov, out read, true);
                }
                if (pinned.IsAllocated) pinned.Free();
            }
        }
    }
}
