using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace LidAwake
{
    public enum IconTheme
    {
        Owl,
        Coffee,
        BoltMoon
    }

    public static class IconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static IconTheme ParseTheme(string value)
        {
            if (string.Equals(value, "Coffee", StringComparison.OrdinalIgnoreCase))
            {
                return IconTheme.Coffee;
            }

            if (string.Equals(value, "BoltMoon", StringComparison.OrdinalIgnoreCase))
            {
                return IconTheme.BoltMoon;
            }

            return IconTheme.Owl;
        }

        public static string ThemeToDisplayName(IconTheme theme)
        {
            switch (theme)
            {
                case IconTheme.Coffee: return "咖啡杯";
                case IconTheme.BoltMoon: return "闪电月亮";
                default: return "猫头鹰";
            }
        }

        public static Icon CreateTrayIcon(IconTheme theme, bool active)
        {
            using (var bmp = RenderBitmap(theme, active, 32))
            {
                return BitmapToIcon(bmp);
            }
        }

        public static Bitmap RenderAppIconBitmap(int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                float s = size;
                float pad = s * 0.05f;
                float rectSize = s - pad * 2f;
                float radius = s * 0.22f;

                using (var sqPath = CreateRoundedRect(pad, pad, rectSize, rectSize, radius))
                {
                    using (var bgBrush = new LinearGradientBrush(
                        new PointF(0, 0),
                        new PointF(s, s),
                        Color.FromArgb(40, 44, 58),
                        Color.FromArgb(20, 23, 32)))
                    {
                        g.FillPath(bgBrush, sqPath);
                    }

                    // Subtle warm glow behind the coffee mug
                    using (var glowPath = new GraphicsPath())
                    {
                        glowPath.AddEllipse(s * 0.16f, s * 0.22f, s * 0.68f, s * 0.64f);
                        using (var pgb = new PathGradientBrush(glowPath))
                        {
                            pgb.CenterColor = Color.FromArgb(72, 245, 158, 11);
                            pgb.SurroundColors = new[] { Color.FromArgb(0, 245, 158, 11) };
                            g.FillPath(pgb, glowPath);
                        }
                    }

                    using (var borderPen = new Pen(Color.FromArgb(78, 86, 108), Math.Max(1.2f, s * 0.025f)))
                    {
                        g.DrawPath(borderPen, sqPath);
                    }
                }

                // Minimalist programmer coffee mug (cream cup + rounded handle)
                using (var handlePen = new Pen(Color.FromArgb(245, 224, 195), Math.Max(1.8f, s * 0.068f)))
                {
                    handlePen.StartCap = LineCap.Round;
                    handlePen.EndCap = LineCap.Round;
                    g.DrawArc(handlePen, s * 0.56f, s * 0.46f, s * 0.19f, s * 0.21f, -90, 180);
                }

                using (var cupPath = CreateRoundedRect(s * 0.24f, s * 0.41f, s * 0.40f, s * 0.36f, s * 0.09f))
                {
                    using (var cupBrush = new LinearGradientBrush(
                        new PointF(s * 0.24f, s * 0.41f),
                        new PointF(s * 0.64f, s * 0.77f),
                        Color.FromArgb(255, 250, 242),
                        Color.FromArgb(228, 214, 196)))
                    {
                        g.FillPath(cupBrush, cupPath);
                    }

                    // Warm espresso band on top rim
                    using (var rimBrush = new SolidBrush(Color.FromArgb(146, 64, 14)))
                    {
                        g.FillEllipse(rimBrush, s * 0.265f, s * 0.42f, s * 0.35f, s * 0.075f);
                    }
                }

                // Smooth rising steam waves
                using (var steamPen = new Pen(Color.FromArgb(251, 191, 36), Math.Max(1.5f, s * 0.048f)))
                {
                    steamPen.StartCap = LineCap.Round;
                    steamPen.EndCap = LineCap.Round;
                    g.DrawBezier(steamPen,
                        new PointF(s * 0.36f, s * 0.35f),
                        new PointF(s * 0.30f, s * 0.27f),
                        new PointF(s * 0.42f, s * 0.23f),
                        new PointF(s * 0.36f, s * 0.16f));
                    g.DrawBezier(steamPen,
                        new PointF(s * 0.51f, s * 0.35f),
                        new PointF(s * 0.45f, s * 0.27f),
                        new PointF(s * 0.57f, s * 0.23f),
                        new PointF(s * 0.51f, s * 0.16f));
                }

                // Subtle emerald "awake" indicator dot in top-right of squircle
                float dotR = s * 0.07f;
                float dotCx = s * 0.78f;
                float dotCy = s * 0.22f;
                using (var dotBrush = new SolidBrush(Color.FromArgb(74, 222, 128)))
                {
                    g.FillEllipse(dotBrush, dotCx - dotR, dotCy - dotR, dotR * 2f, dotR * 2f);
                }
            }

            return bmp;
        }

        private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
        {
            var path = new GraphicsPath();
            float d = r * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static Bitmap RenderBitmap(IconTheme theme, bool active, int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                switch (theme)
                {
                    case IconTheme.Coffee:
                        DrawCoffee(g, size, active);
                        break;
                    case IconTheme.BoltMoon:
                        DrawBoltMoon(g, size, active);
                        break;
                    default:
                        DrawOwl(g, size, active);
                        break;
                }
            }

            return bmp;
        }

        private static Icon BitmapToIcon(Bitmap bmp)
        {
            IntPtr hIcon = bmp.GetHicon();
            try
            {
                using (var temp = Icon.FromHandle(hIcon))
                {
                    return (Icon)temp.Clone();
                }
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        private static void DrawBadgeBackground(Graphics g, int size, Color fill, Color border)
        {
            float pad = size * 0.04f;
            float d = size - pad * 2f;
            using (var brush = new SolidBrush(fill))
            {
                g.FillEllipse(brush, pad, pad, d, d);
            }

            using (var pen = new Pen(border, Math.Max(1.2f, size * 0.045f)))
            {
                g.DrawEllipse(pen, pad, pad, d, d);
            }
        }

        private static void DrawStatusDot(Graphics g, int size, Color dotColor)
        {
            float r = size * 0.14f;
            float cx = size * 0.80f;
            float cy = size * 0.20f;
            using (var ring = new SolidBrush(Color.FromArgb(24, 24, 30)))
            {
                g.FillEllipse(ring, cx - r - 1.2f, cy - r - 1.2f, (r + 1.2f) * 2f, (r + 1.2f) * 2f);
            }

            using (var brush = new SolidBrush(dotColor))
            {
                g.FillEllipse(brush, cx - r, cy - r, r * 2f, r * 2f);
            }
        }

        private static void DrawOwl(Graphics g, int size, bool active)
        {
            Color bg = active ? Color.FromArgb(16, 118, 92) : Color.FromArgb(58, 63, 75);
            Color border = active ? Color.FromArgb(52, 211, 153) : Color.FromArgb(100, 110, 128);
            DrawBadgeBackground(g, size, bg, border);

            float s = size;
            Color bodyColor = active ? Color.FromArgb(245, 224, 185) : Color.FromArgb(148, 156, 170);
            Color earColor = active ? Color.FromArgb(217, 176, 115) : Color.FromArgb(118, 125, 138);

            // Ear tufts
            using (var earBrush = new SolidBrush(earColor))
            {
                g.FillPolygon(earBrush, new[]
                {
                    new PointF(s * 0.24f, s * 0.34f),
                    new PointF(s * 0.20f, s * 0.17f),
                    new PointF(s * 0.38f, s * 0.27f)
                });
                g.FillPolygon(earBrush, new[]
                {
                    new PointF(s * 0.76f, s * 0.34f),
                    new PointF(s * 0.80f, s * 0.17f),
                    new PointF(s * 0.62f, s * 0.27f)
                });
            }

            // Head / body
            using (var bodyBrush = new SolidBrush(bodyColor))
            {
                g.FillEllipse(bodyBrush, s * 0.20f, s * 0.24f, s * 0.60f, s * 0.58f);
            }

            if (active)
            {
                // Wide awake bright eyes
                using (var white = new SolidBrush(Color.White))
                using (var amber = new SolidBrush(Color.FromArgb(251, 191, 36)))
                using (var pupil = new SolidBrush(Color.FromArgb(18, 22, 28)))
                using (var glint = new SolidBrush(Color.White))
                {
                    g.FillEllipse(white, s * 0.25f, s * 0.35f, s * 0.23f, s * 0.23f);
                    g.FillEllipse(white, s * 0.52f, s * 0.35f, s * 0.23f, s * 0.23f);

                    g.FillEllipse(amber, s * 0.28f, s * 0.38f, s * 0.17f, s * 0.17f);
                    g.FillEllipse(amber, s * 0.55f, s * 0.38f, s * 0.17f, s * 0.17f);

                    g.FillEllipse(pupil, s * 0.325f, s * 0.425f, s * 0.08f, s * 0.08f);
                    g.FillEllipse(pupil, s * 0.595f, s * 0.425f, s * 0.08f, s * 0.08f);

                    g.FillEllipse(glint, s * 0.34f, s * 0.435f, s * 0.03f, s * 0.03f);
                    g.FillEllipse(glint, s * 0.61f, s * 0.435f, s * 0.03f, s * 0.03f);
                }

                // Orange beak
                using (var beak = new SolidBrush(Color.FromArgb(249, 115, 22)))
                {
                    g.FillPolygon(beak, new[]
                    {
                        new PointF(s * 0.45f, s * 0.56f),
                        new PointF(s * 0.55f, s * 0.56f),
                        new PointF(s * 0.50f, s * 0.67f)
                    });
                }

                DrawStatusDot(g, size, Color.FromArgb(74, 222, 128));
            }
            else
            {
                // Closed sleeping eyes
                using (var eyePen = new Pen(Color.FromArgb(55, 62, 74), Math.Max(1.6f, s * 0.06f)))
                {
                    eyePen.StartCap = LineCap.Round;
                    eyePen.EndCap = LineCap.Round;
                    g.DrawArc(eyePen, s * 0.27f, s * 0.41f, s * 0.19f, s * 0.12f, 15, 150);
                    g.DrawArc(eyePen, s * 0.54f, s * 0.41f, s * 0.19f, s * 0.12f, 15, 150);
                }

                // Muted beak
                using (var beak = new SolidBrush(Color.FromArgb(100, 108, 120)))
                {
                    g.FillPolygon(beak, new[]
                    {
                        new PointF(s * 0.46f, s * 0.57f),
                        new PointF(s * 0.54f, s * 0.57f),
                        new PointF(s * 0.50f, s * 0.65f)
                    });
                }

                // Subtle "Z" sleep mark at top-right
                using (var zPen = new Pen(Color.FromArgb(203, 213, 225), Math.Max(1.4f, s * 0.055f)))
                {
                    zPen.StartCap = LineCap.Round;
                    zPen.EndCap = LineCap.Round;
                    zPen.LineJoin = LineJoin.Round;
                    g.DrawLines(zPen, new[]
                    {
                        new PointF(s * 0.69f, s * 0.17f),
                        new PointF(s * 0.83f, s * 0.17f),
                        new PointF(s * 0.69f, s * 0.30f),
                        new PointF(s * 0.83f, s * 0.30f)
                    });
                }
            }
        }

        private static void DrawCoffee(Graphics g, int size, bool active)
        {
            Color bg = active ? Color.FromArgb(154, 72, 22) : Color.FromArgb(58, 63, 75);
            Color border = active ? Color.FromArgb(251, 146, 60) : Color.FromArgb(100, 110, 128);
            DrawBadgeBackground(g, size, bg, border);

            float s = size;
            Color cupColor = active ? Color.FromArgb(255, 247, 237) : Color.FromArgb(156, 163, 175);
            Color handleColor = active ? Color.FromArgb(254, 215, 170) : Color.FromArgb(130, 138, 150);

            // Cup handle
            using (var handlePen = new Pen(handleColor, Math.Max(1.8f, s * 0.075f)))
            {
                g.DrawArc(handlePen, s * 0.60f, s * 0.43f, s * 0.18f, s * 0.22f, -90, 180);
            }

            // Cup body
            using (var cupBrush = new SolidBrush(cupColor))
            using (var path = new GraphicsPath())
            {
                float x = s * 0.24f;
                float y = s * 0.39f;
                float w = s * 0.42f;
                float h = s * 0.36f;
                path.AddLine(x, y, x + w, y);
                path.AddLine(x + w, y, x + w * 0.90f, y + h);
                path.AddArc(x + w * 0.10f, y + h - s * 0.08f, w * 0.80f, s * 0.08f, 0, 180);
                path.CloseFigure();
                g.FillPath(cupBrush, path);
            }

            if (active)
            {
                // Rising steam lines
                using (var steamPen = new Pen(Color.FromArgb(253, 224, 71), Math.Max(1.5f, s * 0.055f)))
                {
                    steamPen.StartCap = LineCap.Round;
                    steamPen.EndCap = LineCap.Round;
                    g.DrawBezier(steamPen,
                        new PointF(s * 0.36f, s * 0.33f),
                        new PointF(s * 0.31f, s * 0.25f),
                        new PointF(s * 0.41f, s * 0.21f),
                        new PointF(s * 0.36f, s * 0.14f));
                    g.DrawBezier(steamPen,
                        new PointF(s * 0.52f, s * 0.33f),
                        new PointF(s * 0.47f, s * 0.25f),
                        new PointF(s * 0.57f, s * 0.21f),
                        new PointF(s * 0.52f, s * 0.14f));
                }

                DrawStatusDot(g, size, Color.FromArgb(74, 222, 128));
            }
            else
            {
                // Flat lid / rim shadow for cold cup
                using (var lidPen = new Pen(Color.FromArgb(95, 102, 114), Math.Max(1.4f, s * 0.05f)))
                {
                    g.DrawLine(lidPen, s * 0.26f, s * 0.42f, s * 0.64f, s * 0.42f);
                }
            }
        }

        private static void DrawBoltMoon(Graphics g, int size, bool active)
        {
            Color bg = active ? Color.FromArgb(16, 112, 82) : Color.FromArgb(52, 58, 76);
            Color border = active ? Color.FromArgb(52, 211, 153) : Color.FromArgb(100, 112, 138);
            DrawBadgeBackground(g, size, bg, border);

            float s = size;
            if (active)
            {
                // Bright lightning bolt
                using (var boltBrush = new SolidBrush(Color.FromArgb(250, 204, 21)))
                using (var boltBorder = new Pen(Color.FromArgb(254, 249, 195), Math.Max(1f, s * 0.025f)))
                {
                    var pts = new[]
                    {
                        new PointF(s * 0.56f, s * 0.15f),
                        new PointF(s * 0.30f, s * 0.53f),
                        new PointF(s * 0.48f, s * 0.53f),
                        new PointF(s * 0.42f, s * 0.85f),
                        new PointF(s * 0.70f, s * 0.45f),
                        new PointF(s * 0.52f, s * 0.45f)
                    };
                    g.FillPolygon(boltBrush, pts);
                    g.DrawPolygon(boltBorder, pts);
                }

                DrawStatusDot(g, size, Color.FromArgb(74, 222, 128));
            }
            else
            {
                // Crescent moon (drawn via path/exclude)
                using (var moonPath = new GraphicsPath())
                using (var cutPath = new GraphicsPath())
                {
                    moonPath.AddEllipse(s * 0.24f, s * 0.22f, s * 0.52f, s * 0.52f);
                    cutPath.AddEllipse(s * 0.40f, s * 0.18f, s * 0.46f, s * 0.46f);
                    using (var region = new Region(moonPath))
                    {
                        region.Exclude(cutPath);
                        using (var moonBrush = new SolidBrush(Color.FromArgb(186, 198, 218)))
                        {
                            g.FillRegion(moonBrush, region);
                        }
                    }
                }

                using (var starBrush = new SolidBrush(Color.FromArgb(203, 213, 225)))
                {
                    g.FillEllipse(starBrush, s * 0.64f, s * 0.28f, s * 0.09f, s * 0.09f);
                }
            }
        }
    }
}
