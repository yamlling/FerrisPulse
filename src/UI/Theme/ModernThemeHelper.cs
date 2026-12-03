// ============================================================================
// 模块名称: ModernThemeHelper.cs
// 所属区域: UI/Theme (现代设计系统与主题渲染层)
// 核心职责:
//   提供 Windows 11 云母/沉浸式暗黑样式 DWM 设置、Win10 无边框原生 DWM 阴影/动画兼容、
//   设备类型专属现代矢量图形绘制、抗锯齿圆角几何生成以及矢量充电闪电图标渲染。
// 依赖关系: Models.DeviceCategory, NativeMethods
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [契约同步更新]: 任何 AI Agent 在修改本文件逻辑、颜色值或矢量坐标时，【必须】同步更新上方说明。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法（❌ 严禁 $"..." 插值，必须使用 string.Format 或 + 拼接）。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace RazerBatteryTray
{
    public static class ModernThemeHelper
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int LeftWidth;
            public int RightWidth;
            public int TopHeight;
            public int BottomHeight;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS pMarInset);

        private const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        [DllImport("uxtheme.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        public static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        public static void ApplyModernWin11Theme(IntPtr hWnd)
        {
            try
            {
                int enableTransitions = 0; // 0 = 允许 Windows 原生 DWM 窗口动画 (不禁用)
                DwmSetWindowAttribute(hWnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref enableTransitions, sizeof(int));

                int trueVal = 1;
                DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref trueVal, sizeof(int));
                DwmSetWindowAttribute(hWnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref trueVal, sizeof(int));

                int roundVal = 2;
                DwmSetWindowAttribute(hWnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref roundVal, sizeof(int));

                int captionBg = 0x00171312;
                DwmSetWindowAttribute(hWnd, DWMWA_CAPTION_COLOR, ref captionBg, sizeof(int));

                int captionText = 0x00FFFFFF;
                DwmSetWindowAttribute(hWnd, DWMWA_TEXT_COLOR, ref captionText, sizeof(int));

                int borderCol = 0x003A2E2A;
                DwmSetWindowAttribute(hWnd, DWMWA_BORDER_COLOR, ref borderCol, sizeof(int));
            }
            catch { }
        }

        /// <summary>
        /// Windows 10 (Build &lt; 22000) 无边框窗口在使用 WS_CAPTION + WM_NCCALCSIZE 时需向底部扩展 1px DWM 阴影以保持原生开关动画与阴影；
        /// Windows 11 (Build &gt;= 22000) 已由 DWMWA_WINDOW_CORNER_PREFERENCE 原生提供圆角、阴影与动画，无需额外扩展避免底部 1px 玻璃溢光。
        /// </summary>
        public static void ApplyFramelessLegacyShadowIfNeeded(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            try
            {
                if (Environment.OSVersion.Version.Build < 22000)
                {
                    MARGINS margins = new MARGINS { LeftWidth = 0, RightWidth = 0, TopHeight = 0, BottomHeight = 1 };
                    DwmExtendFrameIntoClientArea(hWnd, ref margins);
                }
            }
            catch { }
        }

        public static GraphicsPath GetRoundedRectangle(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            if (d > bounds.Width) d = bounds.Width;
            if (d > bounds.Height) d = bounds.Height;
            if (d <= 0) d = 1;

            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static GraphicsPath GetRoundRectF(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2;
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawVectorLightning(Graphics g, float cx, float cy, float height, Color color)
        {
            float hh = height / 2f;
            float hw = (height * 0.55f) / 2f;
            PointF[] pts = new PointF[]
            {
                new PointF(cx + 0.15f * hw, cy - hh),
                new PointF(cx - hw, cy + 0.05f * hh),
                new PointF(cx - 0.05f * hw, cy + 0.05f * hh),
                new PointF(cx - 0.4f * hw, cy + hh),
                new PointF(cx + hw, cy - 0.05f * hh),
                new PointF(cx + 0.05f * hw, cy - 0.05f * hh)
            };
            var prevSm = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPolygon(b, pts);
            }
            g.SmoothingMode = prevSm;
        }

        public static void DrawVectorLightning(Graphics g, RectangleF bounds, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float w = bounds.Width;
            float h = bounds.Height;
            float x = bounds.X;
            float y = bounds.Y;

            PointF[] pts = new PointF[]
            {
                new PointF(x + w * 0.58f, y),
                new PointF(x + w * 0.18f, y + h * 0.52f),
                new PointF(x + w * 0.48f, y + h * 0.52f),
                new PointF(x + w * 0.38f, y + h),
                new PointF(x + w * 0.82f, y + h * 0.44f),
                new PointF(x + w * 0.52f, y + h * 0.44f),
                new PointF(x + w * 0.62f, y)
            };

            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(pts);
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.FillPath(brush, path);
                }
            }
        }

        public static Color GetBatteryLevelColor(int percent, bool isCharging)
        {
            if (isCharging) return Color.FromArgb(0, 230, 118);
            if (percent > 50) return Color.FromArgb(0, 230, 118);
            if (percent > 20) return Color.FromArgb(255, 214, 0);
            return Color.FromArgb(255, 61, 0);
        }

        public static void DrawModernDeviceIcon(Graphics g, Rectangle bounds, DeviceCategory category, Color accent)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;
            float dim = Math.Min(bounds.Width, bounds.Height);
            float s = dim / 24.0f;

            if (category == DeviceCategory.Keyboard)
            {
                Rectangle kbRect = new Rectangle((int)(cx - 9.5f * s), (int)(cy - 6.5f * s), (int)(19 * s), (int)(13 * s));
                int kbR = Math.Max(1, (int)(3 * s));
                using (GraphicsPath kbPath = GetRoundedRectangle(kbRect, kbR))
                {
                    using (SolidBrush kbBg = new SolidBrush(Color.FromArgb(32, 38, 52)))
                    {
                        g.FillPath(kbBg, kbPath);
                    }
                    using (Pen kbBorder = new Pen(Color.FromArgb(170, 185, 210), 1.2f * s))
                    {
                        g.DrawPath(kbBorder, kbPath);
                    }
                }
                using (SolidBrush keyBrush = new SolidBrush(Color.FromArgb(220, 230, 245)))
                {
                    g.FillRectangle(keyBrush, cx - 7f * s, cy - 4f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush, cx - 3f * s, cy - 4f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush, cx + 1f * s, cy - 4f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush, cx + 4.5f * s, cy - 4f * s, 2.5f * s, 2f * s);
                }
                using (SolidBrush keyBrush2 = new SolidBrush(Color.FromArgb(180, 195, 215)))
                {
                    g.FillRectangle(keyBrush2, cx - 7f * s, cy - 0.5f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush2, cx - 3f * s, cy - 0.5f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush2, cx + 1f * s, cy - 0.5f * s, 2.5f * s, 2f * s);
                    g.FillRectangle(keyBrush2, cx + 4.5f * s, cy - 0.5f * s, 2.5f * s, 2f * s);
                }
                using (SolidBrush spaceBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(spaceBrush, cx - 5f * s, cy + 2.5f * s, 10f * s, 1.8f * s);
                }
            }
            else if (category == DeviceCategory.Generic)
            {
                Rectangle genRect = new Rectangle((int)(cx - 7f * s), (int)(cy - 7f * s), (int)(14 * s), (int)(14 * s));
                int genR = Math.Max(1, (int)(3 * s));
                using (GraphicsPath genPath = GetRoundedRectangle(genRect, genR))
                {
                    using (SolidBrush genBg = new SolidBrush(Color.FromArgb(32, 38, 52)))
                    {
                        g.FillPath(genBg, genPath);
                    }
                    using (Pen genBorder = new Pen(Color.FromArgb(170, 185, 210), 1.2f * s))
                    {
                        g.DrawPath(genBorder, genPath);
                    }
                }
                using (SolidBrush coreBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(coreBrush, cx - 2.5f * s, cy - 2.5f * s, 5f * s, 5f * s);
                }
                using (Pen pinPen = new Pen(Color.FromArgb(200, 220, 245), 1.1f * s))
                {
                    g.DrawLine(pinPen, cx - 4.5f * s, cy - 9f * s, cx - 4.5f * s, cy - 7f * s);
                    g.DrawLine(pinPen, cx + 4.5f * s, cy - 9f * s, cx + 4.5f * s, cy - 7f * s);
                    g.DrawLine(pinPen, cx - 4.5f * s, cy + 7f * s, cx - 4.5f * s, cy + 9f * s);
                    g.DrawLine(pinPen, cx + 4.5f * s, cy + 7f * s, cx + 4.5f * s, cy + 9f * s);
                }
            }
            else // Mouse or default
            {
                Rectangle mRect = new Rectangle((int)(cx - 5.5f * s), (int)(cy - 8.5f * s), (int)(11 * s), (int)(17 * s));
                int mR = Math.Max(2, (int)(5 * s));
                using (GraphicsPath mPath = GetRoundedRectangle(mRect, mR))
                {
                    using (SolidBrush mBg = new SolidBrush(Color.FromArgb(32, 38, 52)))
                    {
                        g.FillPath(mBg, mPath);
                    }
                    using (Pen mBorder = new Pen(Color.FromArgb(170, 185, 210), 1.2f * s))
                    {
                        g.DrawPath(mBorder, mPath);
                    }
                }
                using (Pen slitPen = new Pen(Color.FromArgb(110, 125, 150), 1f * s))
                {
                    g.DrawLine(slitPen, cx, cy - 8f * s, cx, cy - 3f * s);
                }
                RectangleF wheelRect = new RectangleF(cx - 1f * s, cy - 6.5f * s, 2f * s, 4.5f * s);
                using (SolidBrush wheelBrush = new SolidBrush(accent))
                {
                    g.FillRectangle(wheelBrush, wheelRect);
                }
            }
        }
    }
}
