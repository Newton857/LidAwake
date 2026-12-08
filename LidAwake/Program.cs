using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LidAwake
{
    internal static class Program
    {
        private const string ProdMutexName = @"Local\LidAwake_SingleInstance_v1";
        private const string TestMutexName = @"Local\LidAwake_TestInstance_v1";
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xffff);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string lpString);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            EnableDpiAwareness();

            bool isTestBranch = Path.GetFileNameWithoutExtension(Application.ExecutablePath)
                .EndsWith("-Test", StringComparison.OrdinalIgnoreCase);
            if (isTestBranch)
            {
                ConfigStore.UseTestProfile();
            }

            bool startMinimized = false;
            bool forceClassicUi = false;
            bool verifyPower = false;
            bool verifyBlackout = false;
            string snapshotDir = null;
            string glassVerifyDir = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string arg = args[i];
                    if (string.Equals(arg, "--startup", StringComparison.OrdinalIgnoreCase))
                    {
                        startMinimized = true;
                    }
                    else if (string.Equals(arg, "--classic-ui", StringComparison.OrdinalIgnoreCase))
                    {
                        forceClassicUi = true;
                    }
                    else if (string.Equals(arg, "--verify-power", StringComparison.OrdinalIgnoreCase))
                    {
                        verifyPower = true;
                    }
                    else if (string.Equals(arg, "--verify-blackout", StringComparison.OrdinalIgnoreCase))
                    {
                        verifyBlackout = true;
                    }
                    else if (string.Equals(arg, "--snapshot", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        snapshotDir = args[++i];
                    }
                    else if (string.Equals(arg, "--glass-verify", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        glassVerifyDir = args[++i];
                    }
                }
            }

            if (verifyPower)
            {
                return RunPowerSelfVerify();
            }

            if (verifyBlackout)
            {
                return RunBlackoutSelfVerify();
            }

            if (!string.IsNullOrEmpty(snapshotDir))
            {
                return RunSnapshot(snapshotDir);
            }

            if (!string.IsNullOrEmpty(glassVerifyDir))
            {
                return RunGlassVerify(glassVerifyDir, isTestBranch);
            }

            string msgName = isTestBranch ? "LidAwake_TestActivate_Msg_v1" : "LidAwake_Activate_Msg_v1";
            string mutexName = isTestBranch ? TestMutexName : ProdMutexName;
            int activateMsg = RegisterWindowMessage(msgName);
            bool createdNew;
            using (var mutex = new Mutex(true, mutexName, out createdNew))
            {
                if (!createdNew)
                {
                    if (activateMsg != 0)
                    {
                        PostMessage(HWND_BROADCAST, activateMsg, IntPtr.Zero, IntPtr.Zero);
                    }

                    return 0;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayAppContext(startMinimized, activateMsg, isTestBranch, forceClassicUi));
            }

            return 0;
        }

        private static void EnableDpiAwareness()
        {
            try
            {
                // PER_MONITOR_AWARE_V2 = -4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    return;
                }
            }
            catch
            {
                // Ignore on older Windows versions.
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
                // Ignore.
            }
        }

        private static int RunPowerSelfVerify()
        {
            var sb = new StringBuilder();
            string reportPath = Path.Combine(Path.GetTempPath(), "lidawake-verify.txt");
            var config = ConfigStore.Load();
            using (var power = new PowerManager())
            {
                uint initAc, initDc;
                if (!power.GetLidAction(out initAc, out initDc))
                {
                    File.WriteAllText(reportPath, "FAIL: Cannot read initial LIDACTION.");
                    return 1;
                }

                sb.AppendLine(string.Format("Initial LIDACTION: AC={0} ({1}), DC={2} ({3})",
                    initAc, PowerManager.FormatLidAction(initAc),
                    initDc, PowerManager.FormatLidAction(initDc)));

                string err;
                if (!power.EnableGuard(config, out err))
                {
                    sb.AppendLine("FAIL: EnableGuard failed: " + err);
                    File.WriteAllText(reportPath, sb.ToString());
                    return 2;
                }

                uint onAc, onDc;
                power.GetLidAction(out onAc, out onDc);
                sb.AppendLine(string.Format("Enabled LIDACTION: AC={0}, DC={1}, SystemReq={2}, ExecReq={3}, ThreadExec={4}",
                    onAc, onDc, power.HasSystemRequest, power.HasExecutionRequest, power.HasThreadExecutionState));

                bool enabledOk = (onAc == 0 && onDc == 0 && (power.HasSystemRequest || power.HasExecutionRequest));

                string disableErr;
                bool disableCallOk = power.DisableGuard(config, out disableErr);

                uint offAc, offDc;
                power.GetLidAction(out offAc, out offDc);
                sb.AppendLine(string.Format("Restored LIDACTION: AC={0} ({1}), DC={2} ({3}), DisableOk={4}, Err={5}",
                    offAc, PowerManager.FormatLidAction(offAc),
                    offDc, PowerManager.FormatLidAction(offDc),
                    disableCallOk, disableErr ?? "none"));

                bool restoredOk = (offAc == initAc && offDc == initDc && !power.IsGuardEnabled);
                sb.AppendLine("Result: " + (enabledOk && restoredOk ? "PASS" : "FAIL"));
                File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);

                return (enabledOk && restoredOk) ? 0 : 3;
            }
        }

        private static int RunBlackoutSelfVerify()
        {
            var sb = new StringBuilder();
            string reportPath = Path.Combine(Path.GetTempPath(), "lidawake-blackout-verify.txt");

            byte origBrightness;
            bool hasBrightness = BlackoutForm.TryGetBrightness(out origBrightness);
            sb.AppendLine("Original Brightness: " + (hasBrightness ? origBrightness.ToString() : "N/A"));

            using (var power = new PowerManager())
            {
                uint initAc, initDc;
                if (!power.GetLidAction(out initAc, out initDc))
                {
                    File.WriteAllText(reportPath, "FAIL: Cannot read initial LIDACTION.", Encoding.UTF8);
                    return 1;
                }

                string err;
                if (!power.EnterBlackoutLock(out err))
                {
                    sb.AppendLine("FAIL: EnterBlackoutLock failed: " + err);
                    File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
                    return 3;
                }

                bool guardStayedOffDuring = !power.IsGuardEnabled;
                uint duringAc, duringDc;
                power.GetLidAction(out duringAc, out duringDc);
                bool lidUntouchedDuring = (duringAc == initAc && duringDc == initDc);
                bool locksActiveDuring = power.HasSystemRequest && power.HasExecutionRequest && power.HasDisplayRequest;

                bool dimOk = !hasBrightness || BlackoutForm.TrySetBrightness(0);
                byte dimmedLevel = 255;
                if (hasBrightness)
                {
                    BlackoutForm.TryGetBrightness(out dimmedLevel);
                }

                double maxGapMs = 0;
                DateTime prev = DateTime.UtcNow;
                for (int i = 0; i < 5; i++)
                {
                    Thread.Sleep(1000);
                    DateTime now = DateTime.UtcNow;
                    double gap = (now - prev).TotalMilliseconds;
                    if (gap > maxGapMs)
                    {
                        maxGapMs = gap;
                    }

                    prev = now;
                }

                bool restoreBrightOk = !hasBrightness || BlackoutForm.TrySetBrightness(origBrightness);
                byte restoredLevel = 255;
                if (hasBrightness)
                {
                    BlackoutForm.TryGetBrightness(out restoredLevel);
                }

                power.ExitBlackoutLock();

                uint afterAc, afterDc;
                power.GetLidAction(out afterAc, out afterDc);
                bool guardStayedOffAfter = !power.IsGuardEnabled;
                bool lidUntouchedAfter = (afterAc == initAc && afterDc == initDc);
                bool locksClearedAfter = !power.HasSystemRequest && !power.HasExecutionRequest && !power.HasDisplayRequest;

                bool pass = dimOk
                    && restoreBrightOk
                    && (!hasBrightness || (dimmedLevel == 0 && restoredLevel == origBrightness))
                    && maxGapMs < 2000
                    && guardStayedOffDuring && guardStayedOffAfter
                    && lidUntouchedDuring && lidUntouchedAfter
                    && locksActiveDuring && locksClearedAfter;

                sb.AppendLine(string.Format("During: IsGuardEnabled={0}, LID={1}/{2}, Locks={3}/{4}/{5}, Dimmed={6}",
                    power.IsGuardEnabled, duringAc, duringDc, locksActiveDuring, power.HasExecutionRequest, power.HasDisplayRequest, dimmedLevel));
                sb.AppendLine(string.Format("After: IsGuardEnabled={0}, LID={1}/{2}, LocksCleared={3}, Restored={4}, MaxGapMs={5:F0}",
                    power.IsGuardEnabled, afterAc, afterDc, locksClearedAfter, restoredLevel, maxGapMs));
                sb.AppendLine("Result: " + (pass ? "PASS" : "FAIL"));
                File.WriteAllText(reportPath, sb.ToString(), Encoding.UTF8);
                return pass ? 0 : 4;
            }
        }

        private static int RunSnapshot(string outputDir)
        {
            Directory.CreateDirectory(outputDir);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var config = ConfigStore.Load();
            using (var power = new PowerManager())
            using (var form = new StatusPopupForm(power, config, 0, null, null, null, null, null, null))
            {
                form.TopMost = false;
                form.Location = new System.Drawing.Point(-32000, -32000);
                form.Show();
                form.RefreshView();
                Application.DoEvents();
                using (var bmp = new System.Drawing.Bitmap(form.Width, form.Height))
                {
                    form.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, form.Width, form.Height));
                    bmp.Save(Path.Combine(outputDir, "popup-snapshot.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                form.Close();
            }

            using (var iconBmp = IconFactory.RenderAppIconBitmap(256))
            {
                iconBmp.Save(Path.Combine(outputDir, "coffee-icon-256.png"), System.Drawing.Imaging.ImageFormat.Png);
            }

            return 0;
        }

        private static int RunGlassVerify(string outputDir, bool isTestBranch)
        {
            Directory.CreateDirectory(outputDir);
            string tracePath = Path.Combine(outputDir, "glass-trace.log");
            Action<string> log = msg => File.AppendAllText(tracePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + Environment.NewLine, Encoding.UTF8);
            File.WriteAllText(tracePath, "", Encoding.UTF8);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
            {
                log("ThreadException: " + e.Exception);
                Application.ExitThread();
            };

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var config = ConfigStore.Load();
            config.GlassTheme = "dark";
            config.GlassBackdropMode = "live";

            bool webglOk = false;
            int panelCount = 0;
            bool backdropOk = false;
            string fallbackErr = null;
            int stage = 0;

            try
            {
                log("Creating PowerManager & LiquidGlassPopupForm...");
                using (var power = new PowerManager())
                using (var form = new LiquidGlassPopupForm(
                    power,
                    config,
                    0,
                    isTestBranch,
                    null,
                    null,
                    null,
                    null,
                    null,
                    m => config.GlassBackdropMode = m,
                    t => config.GlassTheme = t,
                    null))
                {
                    form.SuppressDeactivateHide = true;
                    form.FallbackRequested += err =>
                    {
                        log("FallbackRequested: " + err);
                        fallbackErr = err;
                        Application.ExitThread();
                    };
                    form.TelemetryReceived += (wg, pc, bd) =>
                    {
                        log(string.Format("Telemetry: webgl={0}, panels={1}, backdrop={2}", wg, pc, bd));
                        webglOk = wg;
                        panelCount = pc;
                        backdropOk = bd;
                    };

                    bool webReady = false;
                    form.WebReady += () =>
                    {
                        log("WebReady received!");
                        webReady = true;
                    };

                    using (var watchdog = new System.Windows.Forms.Timer { Interval = 18000 })
                    using (var timer = new System.Windows.Forms.Timer { Interval = 700 })
                    {
                        watchdog.Tick += (s, e) =>
                        {
                            log("Watchdog timeout!");
                            fallbackErr = "timeout waiting for WebView2";
                            watchdog.Stop();
                            Application.ExitThread();
                        };

                        bool busy = false;
                        timer.Tick += async (s, e) =>
                        {
                            if (busy || !webReady)
                            {
                                return;
                            }

                            busy = true;
                            try
                            {
                                log("Timer tick stage=" + stage);
                                if (stage == 0)
                                {
                                    form.RequestTelemetry();
                                    stage = 1;
                                }
                                else if (stage == 1)
                                {
                                    await form.CaptureWebViewPngAsync(Path.Combine(outputDir, "glass-dark.png"));
                                    log("Captured glass-dark.png, switching to light theme...");
                                    form.SetGlassThemeProgrammatic("light");
                                    await System.Threading.Tasks.Task.Delay(900);
                                    stage = 2;
                                }
                                else if (stage == 2)
                                {
                                    form.RequestTelemetry();
                                    await form.CaptureWebViewPngAsync(Path.Combine(outputDir, "glass-light.png"));
                                    log("Captured glass-light.png, finishing...");
                                    timer.Stop();
                                    watchdog.Stop();
                                    form.Close();
                                    Application.ExitThread();
                                }
                            }
                            catch (Exception ex)
                            {
                                log("Tick exception: " + ex);
                                fallbackErr = ex.Message;
                                timer.Stop();
                                watchdog.Stop();
                                Application.ExitThread();
                            }
                            finally
                            {
                                busy = false;
                            }
                        };

                        log("Calling ShowNearTray...");
                        form.ShowNearTray();
                        log("ShowNearTray returned, starting timer & Application.Run...");
                        watchdog.Start();
                        timer.Start();
                        Application.Run();
                        log("Application.Run returned.");
                    }
                }
            }
            catch (Exception ex)
            {
                log("Exception: " + ex);
                fallbackErr = ex.Message;
            }

            bool pass = string.IsNullOrEmpty(fallbackErr) && webglOk && panelCount > 0 && backdropOk;
            var sb = new StringBuilder();
            sb.AppendLine("FallbackError: " + (fallbackErr ?? "none"));
            sb.AppendLine("WebGL: " + webglOk);
            sb.AppendLine("PanelCount: " + panelCount);
            sb.AppendLine("BackdropLoaded: " + backdropOk);
            sb.AppendLine("Result: " + (pass ? "PASS" : "FAIL"));
            File.WriteAllText(Path.Combine(outputDir, "glass-verify.txt"), sb.ToString(), Encoding.UTF8);
            return pass ? 0 : 5;
        }
    }
}
