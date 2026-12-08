using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace LidAwake
{
    public sealed class LiquidGlassPopupForm : Form, IStatusPopup
    {
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int HTCAPTION = 0x0002;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private readonly PowerManager _power;
        private readonly AppConfig _config;
        private readonly int _activateMsg;
        private readonly bool _isTestBranch;
        private readonly Action _onToggleGuard;
        private readonly Action _onTurnOffScreen;
        private readonly Action<IconTheme> _onSelectTheme;
        private readonly Action<bool> _onToggleLowBattery;
        private readonly Action<bool> _onToggleAutoStart;
        private readonly Action<string> _onSetGlassBackdropMode;
        private readonly Action<string> _onSetGlassTheme;
        private readonly Action _onExitApp;
        private readonly float _scale;
        private readonly string _uiDir;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };

        private WebView2 _webView;
        private bool _initStarted;
        private bool _webReady;
        private bool _isDragging;
        private bool _suppressDeactivateHide;
        private BackdropInfo _pendingBackdrop;

        public event Action ActivateRequested;
        public event Action<string> FallbackRequested;
        public event Action WebReady;
        public event Action<bool, int, bool> TelemetryReceived;

        public bool SuppressDeactivateHide
        {
            get { return _suppressDeactivateHide; }
            set { _suppressDeactivateHide = value; }
        }

        public LiquidGlassPopupForm(
            PowerManager power,
            AppConfig config,
            int activateMsg,
            bool isTestBranch,
            Action onToggleGuard,
            Action onTurnOffScreen,
            Action<IconTheme> onSelectTheme,
            Action<bool> onToggleLowBattery,
            Action<bool> onToggleAutoStart,
            Action<string> onSetGlassBackdropMode,
            Action<string> onSetGlassTheme,
            Action onExitApp)
        {
            _power = power;
            _config = config;
            _activateMsg = activateMsg;
            _isTestBranch = isTestBranch;
            _onToggleGuard = onToggleGuard;
            _onTurnOffScreen = onTurnOffScreen;
            _onSelectTheme = onSelectTheme;
            _onToggleLowBattery = onToggleLowBattery;
            _onToggleAutoStart = onToggleAutoStart;
            _onSetGlassBackdropMode = onSetGlassBackdropMode;
            _onSetGlassTheme = onSetGlassTheme;
            _onExitApp = onExitApp;

            _uiDir = ResolveUiDirectory();

            // Query DPI via desktop DC so we do not trigger OnHandleCreated before controls exist.
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                _scale = Math.Max(1.0f, g.DpiX / 96f);
            }

            InitializeForm();
            InitializeWebViewControl();
        }

        public static string ResolveUiDirectory()
        {
            string exeDir = Path.GetDirectoryName(Application.ExecutablePath) ?? AppDomain.CurrentDomain.BaseDirectory;
            string direct = Path.Combine(exeDir, "ui");
            if (File.Exists(Path.Combine(direct, "index.html")))
            {
                return direct;
            }

            return null;
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _scale);
        }

        private void InitializeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(20, 22, 28);
            ClientSize = new Size(S(424), S(576));
            KeyPreview = true;

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Hide();
                }
            };

            Deactivate += (s, e) =>
            {
                if (Visible && !_suppressDeactivateHide && !_isDragging)
                {
                    Hide();
                }
            };

            LocationChanged += (s, e) =>
            {
                if (_webReady && Visible && string.Equals(_config.GlassBackdropMode, "wallpaper", StringComparison.OrdinalIgnoreCase))
                {
                    Rectangle monitor = Screen.FromRectangle(Bounds).Bounds;
                    PostJson(new Dictionary<string, object>
                    {
                        { "type", "winPos" },
                        { "x", (Left - monitor.Left) / (double)_scale },
                        { "y", (Top - monitor.Top) / (double)_scale }
                    });
                }
            };
        }

        private void InitializeWebViewControl()
        {
            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(255, 20, 22, 28)
            };
            Controls.Add(_webView);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDwmAttributes();

            if (_webView != null && !_initStarted)
            {
                _initStarted = true;
                _webView.CreateControl();
                BeginInvoke(new Action(StartWebViewInit));
            }
        }

        private void ApplyDwmAttributes()
        {
            try
            {
                int pref = DWMWCP_ROUND;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));

                int dark = string.Equals(_config.GlassTheme, "light", StringComparison.OrdinalIgnoreCase) ? 0 : 1;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            }
            catch
            {
                // Older Windows builds ignore DWM attributes safely.
            }
        }

        private async void StartWebViewInit()
        {
            try
            {
                if (string.IsNullOrEmpty(_uiDir) || !Directory.Exists(_uiDir))
                {
                    TriggerFallback("ui directory not found");
                    return;
                }

                string userDataFolder = Path.Combine(
                    ConfigStore.ConfigDirectory,
                    _isTestBranch ? "WebView2Data-Test" : "WebView2Data");
                Directory.CreateDirectory(userDataFolder);

                var envOptions = new CoreWebView2EnvironmentOptions("--disable-features=msWebOOUI");
                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataFolder, envOptions);
                await _webView.EnsureCoreWebView2Async(env);

                CoreWebView2 core = _webView.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = _isTestBranch;
                core.Settings.AreDevToolsEnabled = _isTestBranch;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.Settings.AreBrowserAcceleratorKeysEnabled = _isTestBranch;

                core.SetVirtualHostNameToFolderMapping(
                    "lidawake.local",
                    _uiDir,
                    CoreWebView2HostResourceAccessKind.Allow);

                core.WebMessageReceived += OnWebMessageReceived;
                core.Navigate("https://lidawake.local/index.html");
            }
            catch (Exception ex)
            {
                TriggerFallback("WebView2 init failed: " + ex.Message);
            }
        }

        private void TriggerFallback(string reason)
        {
            if (FallbackRequested != null)
            {
                FallbackRequested(reason);
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (_activateMsg != 0 && m.Msg == _activateMsg)
            {
                if (ActivateRequested != null)
                {
                    ActivateRequested();
                }

                return;
            }

            base.WndProc(ref m);
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string raw = e.TryGetWebMessageAsString();
                if (string.IsNullOrEmpty(raw))
                {
                    return;
                }

                var msg = _json.Deserialize<Dictionary<string, object>>(raw);
                if (msg == null || !msg.ContainsKey("type"))
                {
                    return;
                }

                string type = Convert.ToString(msg["type"]);
                switch (type)
                {
                    case "ready":
                        _webReady = true;
                        PushState();
                        if (_pendingBackdrop != null)
                        {
                            PushBackdrop(_pendingBackdrop);
                            _pendingBackdrop = null;
                        }
                        else
                        {
                            CaptureAndPushBackdrop(false);
                        }

                        if (WebReady != null)
                        {
                            WebReady();
                        }
                        break;

                    case "telemetry":
                        if (TelemetryReceived != null)
                        {
                            bool webgl = msg.ContainsKey("webgl") && Convert.ToBoolean(msg["webgl"]);
                            int panels = msg.ContainsKey("panelCount") ? Convert.ToInt32(msg["panelCount"]) : 0;
                            bool hasBackdrop = msg.ContainsKey("hasBackdrop") && Convert.ToBoolean(msg["hasBackdrop"]);
                            TelemetryReceived(webgl, panels, hasBackdrop);
                        }
                        break;

                    case "toggleGuard":
                        if (_onToggleGuard != null) _onToggleGuard();
                        break;

                    case "enterBlackout":
                        if (_onTurnOffScreen != null) RunDeferred(_onTurnOffScreen);
                        break;

                    case "setIconTheme":
                        if (_onSelectTheme != null && msg.ContainsKey("theme"))
                        {
                            _onSelectTheme(IconFactory.ParseTheme(Convert.ToString(msg["theme"])));
                        }
                        break;

                    case "setLowBattery":
                        if (_onToggleLowBattery != null && msg.ContainsKey("enabled"))
                        {
                            _onToggleLowBattery(Convert.ToBoolean(msg["enabled"]));
                        }
                        break;

                    case "setAutoStart":
                        if (_onToggleAutoStart != null && msg.ContainsKey("enabled"))
                        {
                            _onToggleAutoStart(Convert.ToBoolean(msg["enabled"]));
                        }
                        break;

                    case "setGlassMode":
                        if (msg.ContainsKey("mode"))
                        {
                            string mode = Convert.ToString(msg["mode"]);
                            if (_onSetGlassBackdropMode != null) _onSetGlassBackdropMode(mode);
                            RunDeferred(() => CaptureAndPushBackdrop(Visible));
                        }
                        break;

                    case "setGlassTheme":
                        if (msg.ContainsKey("theme"))
                        {
                            string theme = Convert.ToString(msg["theme"]);
                            if (_onSetGlassTheme != null) _onSetGlassTheme(theme);
                            ApplyDwmAttributes();
                        }
                        break;

                    case "startDrag":
                        RunDeferred(PerformWindowDrag);
                        break;

                    case "hide":
                        RunDeferred(Hide);
                        break;

                    case "exitApp":
                        if (_onExitApp != null) RunDeferred(_onExitApp);
                        break;
                }
            }
            catch
            {
                // Ignore malformed messages to keep popup stable.
            }
        }

        private void RunDeferred(Action action)
        {
            if (action == null || IsDisposed || !IsHandleCreated)
            {
                return;
            }

            BeginInvoke(new Action(() =>
            {
                if (!IsDisposed)
                {
                    action();
                }
            }));
        }

        private void PerformWindowDrag()
        {
            if (!Visible)
            {
                return;
            }

            _isDragging = true;
            try
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
            }
            finally
            {
                _isDragging = false;
            }

            // In live-capture mode, refresh backdrop at the newly dropped position.
            if (Visible && !string.Equals(_config.GlassBackdropMode, "wallpaper", StringComparison.OrdinalIgnoreCase))
            {
                CaptureAndPushBackdrop(true);
            }
        }

        public void SetGlassThemeProgrammatic(string theme)
        {
            if (_onSetGlassTheme != null)
            {
                _onSetGlassTheme(theme);
            }

            ApplyDwmAttributes();
            PushState();
        }

        public void RequestTelemetry()
        {
            if (_webReady)
            {
                PostJson(new Dictionary<string, object> { { "type", "requestTelemetry" } });
            }
        }

        public async Task CaptureWebViewPngAsync(string outPath)
        {
            if (_webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }

            using (var fs = File.Create(outPath))
            {
                await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, fs);
            }
        }

        public void RefreshView()
        {
            if (_webReady)
            {
                PushState();
            }
        }

        public void ShowNearTray()
        {
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int x = workArea.Right - Width - S(12);
            int y = workArea.Bottom - Height - S(12);
            var targetBounds = new Rectangle(x, y, Width, Height);

            // Capture real pixels behind the popup while it is still hidden.
            BackdropInfo info = CaptureForBounds(targetBounds, Visible);

            Location = new Point(x, y);

            if (_webReady)
            {
                PushState();
                if (info != null)
                {
                    PushBackdrop(info);
                }
            }
            else
            {
                _pendingBackdrop = info;
            }

            if (!Visible)
            {
                Show();
            }

            Activate();
        }

        private BackdropInfo CaptureForBounds(Rectangle boundsPx, bool hideTemporarily)
        {
            bool useWallpaper = string.Equals(_config.GlassBackdropMode, "wallpaper", StringComparison.OrdinalIgnoreCase);
            if (useWallpaper)
            {
                return BackdropCapture.CaptureWallpaper(boundsPx, _scale);
            }

            if (!hideTemporarily)
            {
                return BackdropCapture.CaptureBehindRect(boundsPx, _scale);
            }

            // Briefly make invisible so GDI CopyFromScreen sees what is truly behind us.
            double prevOpacity = Opacity;
            bool prevSuppress = _suppressDeactivateHide;
            _suppressDeactivateHide = true;
            try
            {
                Opacity = 0;
                Application.DoEvents();
                System.Threading.Thread.Sleep(25);
                return BackdropCapture.CaptureBehindRect(boundsPx, _scale);
            }
            finally
            {
                Opacity = prevOpacity;
                _suppressDeactivateHide = prevSuppress;
            }
        }

        private void CaptureAndPushBackdrop(bool hideTemporarily)
        {
            BackdropInfo info = CaptureForBounds(Bounds, hideTemporarily);
            if (info != null)
            {
                PushBackdrop(info);
            }
        }

        private void PushBackdrop(BackdropInfo info)
        {
            if (!_webReady || info == null || string.IsNullOrEmpty(info.DataUrl))
            {
                return;
            }

            PostJson(new Dictionary<string, object>
            {
                { "type", "backdrop" },
                { "dataUrl", info.DataUrl },
                { "screenW", info.ScreenW },
                { "screenH", info.ScreenH },
                { "winX", info.WinX },
                { "winY", info.WinY },
                { "transparent", info.Transparent },
                { "isLive", info.IsLive }
            });
        }

        private void PushState()
        {
            if (!_webReady)
            {
                return;
            }

            bool active = _power.IsGuardEnabled;
            IconTheme theme = IconFactory.ParseTheme(_config.IconTheme);

            uint ac, dc;
            bool lidOk = _power.GetLidAction(out ac, out dc);
            string lidText = lidOk
                ? string.Format("插电:{0} · 电池:{1}", PowerManager.FormatLidAction(ac), PowerManager.FormatLidAction(dc))
                : "读取失败";
            bool lidGuardActive = lidOk && ac == 0 && dc == 0;

            bool lockActive = _power.IsGuardEnabled && (_power.HasSystemRequest || _power.HasExecutionRequest);
            string lockText = lockActive ? "已锁定 (S0 Execution + System)" : "未锁定";

            PowerStatus ps = SystemInformation.PowerStatus;
            int pct = (int)Math.Round(ps.BatteryLifePercent * 100f);
            bool plugged = ps.PowerLineStatus == PowerLineStatus.Online;
            string powerText = plugged
                ? string.Format("插电中 ({0}%)", pct)
                : string.Format("电池供电 ({0}%)", pct);
            bool lowBatWarn = !plugged && pct <= _config.LowBatteryThreshold;

            string iconDataUrl = RenderIconDataUrl(theme, active);

            PostJson(new Dictionary<string, object>
            {
                { "type", "state" },
                { "isGuardEnabled", active },
                { "isTestBranch", _isTestBranch },
                { "iconTheme", theme.ToString() },
                { "iconDataUrl", iconDataUrl },
                { "lidText", lidText },
                { "lidOk", lidOk },
                { "lidGuardActive", lidGuardActive },
                { "lockText", lockText },
                { "lockActive", lockActive },
                { "powerText", powerText },
                { "lowBatWarn", lowBatWarn },
                { "lowBatteryGuard", _config.LowBatteryGuardEnabled },
                { "lowBatteryThreshold", _config.LowBatteryThreshold },
                { "autoStart", ConfigStore.IsAutoStartEnabled() },
                { "glassMode", _config.GlassBackdropMode ?? "live" },
                { "glassTheme", _config.GlassTheme ?? "dark" }
            });
        }

        private static string RenderIconDataUrl(IconTheme theme, bool active)
        {
            try
            {
                using (var bmp = IconFactory.RenderBitmap(theme, active, 96))
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
            }
            catch
            {
                return "";
            }
        }

        private void PostJson(Dictionary<string, object> payload)
        {
            try
            {
                if (_webView != null && _webView.CoreWebView2 != null)
                {
                    string json = _json.Serialize(payload);
                    _webView.CoreWebView2.PostWebMessageAsJson(json);
                }
            }
            catch
            {
                // Ignore transient IPC errors during disposal.
            }
        }
    }
}
