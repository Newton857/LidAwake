using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace LidAwake
{
    public sealed class BackdropInfo
    {
        public string DataUrl { get; set; }
        public double ScreenW { get; set; }
        public double ScreenH { get; set; }
        public double WinX { get; set; }
        public double WinY { get; set; }
        public bool Transparent { get; set; }
        public bool IsLive { get; set; }
    }

    public static class BackdropCapture
    {
        private const uint SPI_GETDESKWALLPAPER = 0x0073;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, StringBuilder pvParam, uint fWinIni);

        public static BackdropInfo CaptureBehindRect(Rectangle windowBoundsPx, float dpiScale)
        {
            return CaptureBehindRectInternal(windowBoundsPx, dpiScale, true);
        }

        private static BackdropInfo CaptureBehindRectInternal(Rectangle windowBoundsPx, float dpiScale, bool allowWallpaperFallback)
        {
            float scale = Math.Max(1.0f, dpiScale);
            Rectangle monitor = Screen.FromRectangle(windowBoundsPx).Bounds;
            int margin = (int)Math.Round(64 * scale);

            int x0 = Math.Max(monitor.Left, windowBoundsPx.Left - margin);
            int y0 = Math.Max(monitor.Top, windowBoundsPx.Top - margin);
            int x1 = Math.Min(monitor.Right, windowBoundsPx.Right + margin);
            int y1 = Math.Min(monitor.Bottom, windowBoundsPx.Bottom + margin);

            int capW = Math.Max(2, x1 - x0);
            int capH = Math.Max(2, y1 - y0);

            try
            {
                using (var raw = new Bitmap(capW, capH, PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(raw))
                    {
                        g.CopyFromScreen(x0, y0, 0, 0, new Size(capW, capH), CopyPixelOperation.SourceCopy);
                    }

                    string dataUrl = EncodeBlurredJpeg(raw, 640, 2, 88L);
                    return new BackdropInfo
                    {
                        DataUrl = dataUrl,
                        ScreenW = capW / (double)scale,
                        ScreenH = capH / (double)scale,
                        WinX = (windowBoundsPx.Left - x0) / (double)scale,
                        WinY = (windowBoundsPx.Top - y0) / (double)scale,
                        Transparent = false,
                        IsLive = true
                    };
                }
            }
            catch
            {
                if (allowWallpaperFallback)
                {
                    return CaptureWallpaperInternal(windowBoundsPx, scale, false);
                }

                return null;
            }
        }

        public static BackdropInfo CaptureWallpaper(Rectangle windowBoundsPx, float dpiScale)
        {
            return CaptureWallpaperInternal(windowBoundsPx, dpiScale, true);
        }

        private static BackdropInfo CaptureWallpaperInternal(Rectangle windowBoundsPx, float dpiScale, bool allowLiveFallback)
        {
            float scale = Math.Max(1.0f, dpiScale);
            Rectangle monitor = Screen.FromRectangle(windowBoundsPx).Bounds;

            string wpPath = GetWallpaperPath();
            if (!string.IsNullOrEmpty(wpPath) && File.Exists(wpPath))
            {
                try
                {
                    string dataUrl = GetCachedBlurredWallpaperDataUrl(wpPath);
                    if (!string.IsNullOrEmpty(dataUrl))
                    {
                        return new BackdropInfo
                        {
                            DataUrl = dataUrl,
                            ScreenW = monitor.Width / (double)scale,
                            ScreenH = monitor.Height / (double)scale,
                            WinX = (windowBoundsPx.Left - monitor.Left) / (double)scale,
                            WinY = (windowBoundsPx.Top - monitor.Top) / (double)scale,
                            Transparent = false,
                            IsLive = false
                        };
                    }
                }
                catch
                {
                    // Fall back to live screen capture if wallpaper cannot be decoded.
                }
            }

            return allowLiveFallback ? CaptureBehindRectInternal(windowBoundsPx, scale, false) : null;
        }

        private static string GetWallpaperPath()
        {
            try
            {
                var sb = new StringBuilder(512);
                if (SystemParametersInfoW(SPI_GETDESKWALLPAPER, (uint)sb.Capacity, sb, 0))
                {
                    return sb.ToString().Trim();
                }
            }
            catch
            {
                // Ignore SPI errors.
            }

            return null;
        }

        private static string GetCachedBlurredWallpaperDataUrl(string path)
        {
            var fi = new FileInfo(path);
            string keySource = string.Format("{0}|{1}|{2}", path, fi.LastWriteTimeUtc.Ticks, fi.Length);
            string hash;
            using (var md5 = MD5.Create())
            {
                byte[] bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(keySource));
                var sb = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++)
                {
                    sb.Append(bytes[i].ToString("x2"));
                }

                hash = sb.ToString();
            }

            string cachedPath = Path.Combine(Path.GetTempPath(), "lidawake-glass-wp-" + hash + ".jpg");
            if (!File.Exists(cachedPath))
            {
                using (var src = Image.FromFile(path))
                {
                    byte[] jpgBytes = RenderBlurredJpegBytes(src, 720, 3, 88L);
                    string tmp = cachedPath + ".tmp";
                    File.WriteAllBytes(tmp, jpgBytes);
                    if (File.Exists(cachedPath))
                    {
                        File.Delete(cachedPath);
                    }

                    File.Move(tmp, cachedPath);
                }
            }

            byte[] cached = File.ReadAllBytes(cachedPath);
            return "data:image/jpeg;base64," + Convert.ToBase64String(cached);
        }

        private static string EncodeBlurredJpeg(Image src, int maxEdge, int blurRadius, long quality)
        {
            byte[] bytes = RenderBlurredJpegBytes(src, maxEdge, blurRadius, quality);
            return "data:image/jpeg;base64," + Convert.ToBase64String(bytes);
        }

        private static byte[] RenderBlurredJpegBytes(Image src, int maxEdge, int blurRadius, long quality)
        {
            int w = src.Width;
            int h = src.Height;
            if (w > maxEdge || h > maxEdge)
            {
                double ratio = Math.Min(maxEdge / (double)w, maxEdge / (double)h);
                w = Math.Max(2, (int)Math.Round(w * ratio));
                h = Math.Max(2, (int)Math.Round(h * ratio));
            }

            using (var resized = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            {
                using (var g = Graphics.FromImage(resized))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.SmoothingMode = SmoothingMode.HighSpeed;
                    g.DrawImage(src, 0, 0, w, h);
                }

                // Pre-blur CPU-side (equivalent to PIL GaussianBlur(2.5)) so the WebGL
                // shader's 3x3 taps produce creamy frost instead of multi-exposure ghosting.
                ApplyFastGaussianBlur(resized, blurRadius);

                using (var ms = new MemoryStream())
                {
                    ImageCodecInfo jpegCodec = GetJpegCodec();
                    if (jpegCodec != null)
                    {
                        using (var ep = new EncoderParameters(1))
                        {
                            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                            resized.Save(ms, jpegCodec, ep);
                        }
                    }
                    else
                    {
                        resized.Save(ms, ImageFormat.Jpeg);
                    }

                    return ms.ToArray();
                }
            }
        }

        private static void ApplyFastGaussianBlur(Bitmap bmp, int radius)
        {
            if (radius <= 0 || bmp.Width < 3 || bmp.Height < 3)
            {
                return;
            }

            int w = bmp.Width;
            int h = bmp.Height;
            var rect = new Rectangle(0, 0, w, h);
            BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride;
                int totalBytes = stride * h;
                byte[] bufA = new byte[totalBytes];
                byte[] bufB = new byte[totalBytes];
                Marshal.Copy(data.Scan0, bufA, 0, totalBytes);

                // 3 passes of separable box blur closely approximate a true Gaussian kernel.
                for (int pass = 0; pass < 3; pass++)
                {
                    BoxBlurH(bufA, bufB, w, h, stride, radius);
                    BoxBlurV(bufB, bufA, w, h, stride, radius);
                }

                Marshal.Copy(bufA, 0, data.Scan0, totalBytes);
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private static void BoxBlurH(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int div = r * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int sumB = 0, sumG = 0, sumR = 0;
                for (int i = -r; i <= r; i++)
                {
                    int x = i < 0 ? 0 : (i >= w ? w - 1 : i);
                    int idx = row + x * 3;
                    sumB += src[idx];
                    sumG += src[idx + 1];
                    sumR += src[idx + 2];
                }

                for (int x = 0; x < w; x++)
                {
                    int outIdx = row + x * 3;
                    dst[outIdx] = (byte)(sumB / div);
                    dst[outIdx + 1] = (byte)(sumG / div);
                    dst[outIdx + 2] = (byte)(sumR / div);

                    int addX = x + r + 1;
                    if (addX >= w) addX = w - 1;
                    int subX = x - r;
                    if (subX < 0) subX = 0;

                    int addIdx = row + addX * 3;
                    int subIdx = row + subX * 3;
                    sumB += src[addIdx] - src[subIdx];
                    sumG += src[addIdx + 1] - src[subIdx + 1];
                    sumR += src[addIdx + 2] - src[subIdx + 2];
                }
            }
        }

        private static void BoxBlurV(byte[] src, byte[] dst, int w, int h, int stride, int r)
        {
            int div = r * 2 + 1;
            for (int x = 0; x < w; x++)
            {
                int col = x * 3;
                int sumB = 0, sumG = 0, sumR = 0;
                for (int i = -r; i <= r; i++)
                {
                    int y = i < 0 ? 0 : (i >= h ? h - 1 : i);
                    int idx = y * stride + col;
                    sumB += src[idx];
                    sumG += src[idx + 1];
                    sumR += src[idx + 2];
                }

                for (int y = 0; y < h; y++)
                {
                    int outIdx = y * stride + col;
                    dst[outIdx] = (byte)(sumB / div);
                    dst[outIdx + 1] = (byte)(sumG / div);
                    dst[outIdx + 2] = (byte)(sumR / div);

                    int addY = y + r + 1;
                    if (addY >= h) addY = h - 1;
                    int subY = y - r;
                    if (subY < 0) subY = 0;

                    int addIdx = addY * stride + col;
                    int subIdx = subY * stride + col;
                    sumB += src[addIdx] - src[subIdx];
                    sumG += src[addIdx + 1] - src[subIdx + 1];
                    sumR += src[addIdx + 2] - src[subIdx + 2];
                }
            }
        }

        private static ImageCodecInfo GetJpegCodec()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageDecoders();
            for (int i = 0; i < codecs.Length; i++)
            {
                if (codecs[i].FormatID == ImageFormat.Jpeg.Guid)
                {
                    return codecs[i];
                }
            }

            return null;
        }
    }
}
