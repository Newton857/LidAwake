using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LidAwake
{
    public sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly PowerManager _power;
        private readonly NotifyIcon _trayIcon;
        private IStatusPopup _popup;
        private readonly int _activateMsg;

        private readonly ToolStripMenuItem _toggleMenuItem;
        private readonly ToolStripMenuItem _owlMenuItem;
        private readonly ToolStripMenuItem _coffeeMenuItem;
        private readonly ToolStripMenuItem _boltMenuItem;
        private readonly ToolStripMenuItem _lowBatteryMenuItem;
        private readonly ToolStripMenuItem _autoStartMenuItem;

        private readonly Timer _batteryTimer;
        private readonly bool _isTestBranch;
        private BlackoutForm _blackoutForm;
        private Icon _currentTrayIcon;
        private bool _exiting;

        public TrayAppContext(bool startMinimized, int activateMsg, bool isTestBranch, bool forceClassicUi)
        {
            _activateMsg = activateMsg;
            _isTestBranch = isTestBranch;
            _config = ConfigStore.Load();
            _power = new PowerManager();

            // If a previous session crashed while guard was active, restore original lid policy first.
            if (_config.GuardActiveLastSession)
            {
                string err;
                _power.DisableGuard(_config, out err);
            }

            _toggleMenuItem = new ToolStripMenuItem();
            _toggleMenuItem.Font = new Font(_toggleMenuItem.Font, FontStyle.Bold);
            _toggleMenuItem.Click += (s, e) => ToggleGuard();

            var screenOffItem = new ToolStripMenuItem("暗屏挂机（0% 亮度黑屏，后台与 Agent 不断）");
            screenOffItem.Click += (s, e) => EnterBlackoutMode();

            var openPanelItem = new ToolStripMenuItem("打开状态面板");
            openPanelItem.Click += (s, e) => _popup.ShowNearTray();

            _owlMenuItem = new ToolStripMenuItem("猫头鹰（默认）");
            _owlMenuItem.Click += (s, e) => SetTheme(IconTheme.Owl);

            _coffeeMenuItem = new ToolStripMenuItem("咖啡杯");
            _coffeeMenuItem.Click += (s, e) => SetTheme(IconTheme.Coffee);

            _boltMenuItem = new ToolStripMenuItem("闪电月亮");
            _boltMenuItem.Click += (s, e) => SetTheme(IconTheme.BoltMoon);

            var themeRoot = new ToolStripMenuItem("切换图标风格");
            themeRoot.DropDownItems.AddRange(new ToolStripItem[] { _owlMenuItem, _coffeeMenuItem, _boltMenuItem });

            _lowBatteryMenuItem = new ToolStripMenuItem("电池低于 10% 自动关闭")
            {
                CheckOnClick = false
            };
            _lowBatteryMenuItem.Click += (s, e) => SetLowBatteryGuard(!_config.LowBatteryGuardEnabled);

            _autoStartMenuItem = new ToolStripMenuItem("开机自动启动")
            {
                CheckOnClick = false
            };
            _autoStartMenuItem.Click += (s, e) => SetAutoStart(!ConfigStore.IsAutoStartEnabled());

            var exitItem = new ToolStripMenuItem("彻底退出（还原合盖设置）");
            exitItem.Click += (s, e) => ExitGracefully();

            var menu = new ContextMenuStrip();
            menu.Items.AddRange(new ToolStripItem[]
            {
                _toggleMenuItem,
                screenOffItem,
                openPanelItem,
                new ToolStripSeparator(),
                themeRoot,
                _lowBatteryMenuItem,
                _autoStartMenuItem,
                new ToolStripSeparator(),
                exitItem
            });

            _trayIcon = new NotifyIcon
            {
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (_popup.Visible)
                    {
                        _popup.Hide();
                    }
                    else
                    {
                        _popup.ShowNearTray();
                    }
                }
            };

            _popup = CreatePopup(forceClassicUi);
            WirePopup(_popup);

            // Force handle creation so single-instance WndProc receives activation messages even when hidden.
            IntPtr unusedHandle = _popup.Handle;

            _batteryTimer = new Timer { Interval = 30000 };
            _batteryTimer.Tick += (s, e) => CheckLowBatteryGuard();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.SessionEnding += OnSessionEnding;
            Application.ApplicationExit += OnApplicationExit;

            RefreshAllUi();

            if (!startMinimized)
            {
                _popup.ShowNearTray();
            }
        }

        private void ToggleGuard()
        {
            string err;
            if (_power.IsGuardEnabled)
            {
                if (!_power.DisableGuard(_config, out err) && !string.IsNullOrEmpty(err))
                {
                    ShowNotice("还原合盖设置失败", err, ToolTipIcon.Warning);
                }
            }
            else
            {
                if (_config.LowBatteryGuardEnabled && IsBatteryCritical())
                {
                    ShowNotice("电量过低", "当前电池电量已低于 10%，请插电或关闭低电量保护后再开启。", ToolTipIcon.Warning);
                    RefreshAllUi();
                    return;
                }

                if (!_power.EnableGuard(_config, out err))
                {
                    ShowNotice("开启失败", err ?? "无法启用合盖不睡眠。", ToolTipIcon.Error);
                }
            }

            RefreshAllUi();
        }

        private void EnterBlackoutMode()
        {
            if (_blackoutForm != null && !_blackoutForm.IsDisposed)
            {
                _blackoutForm.Activate();
                return;
            }

            if (_config.LowBatteryGuardEnabled && IsBatteryCritical())
            {
                ShowNotice("电量过低", "当前电池电量已低于 10%，请插电或关闭低电量保护后再开启暗屏挂机。", ToolTipIcon.Warning);
                RefreshAllUi();
                return;
            }

            string lockErr;
            if (!_power.EnterBlackoutLock(out lockErr))
            {
                ShowNotice("暗屏锁定失败", lockErr ?? "无法锁定显示唤醒锁。", ToolTipIcon.Error);
                RefreshAllUi();
                return;
            }

            RefreshAllUi();
            _popup.Hide();

            _blackoutForm = new BlackoutForm();
            _blackoutForm.FormClosed += (s, e) =>
            {
                _power.ExitBlackoutLock();
                _blackoutForm = null;
                RefreshAllUi();
            };
            _blackoutForm.Show();
        }

        private IStatusPopup CreatePopup(bool forceClassicUi)
        {
            if (!forceClassicUi && !string.IsNullOrEmpty(LiquidGlassPopupForm.ResolveUiDirectory()))
            {
                try
                {
                    var glass = new LiquidGlassPopupForm(
                        _power,
                        _config,
                        _activateMsg,
                        _isTestBranch,
                        ToggleGuard,
                        EnterBlackoutMode,
                        SetTheme,
                        SetLowBatteryGuard,
                        SetAutoStart,
                        SetGlassBackdropMode,
                        SetGlassTheme,
                        ExitGracefully);
                    glass.FallbackRequested += OnGlassFallbackRequested;
                    return glass;
                }
                catch
                {
                    // Fall back to classic WinForms popup safely.
                }
            }

            return CreateClassicPopup();
        }

        private StatusPopupForm CreateClassicPopup()
        {
            return new StatusPopupForm(
                _power,
                _config,
                _activateMsg,
                ToggleGuard,
                EnterBlackoutMode,
                SetTheme,
                SetLowBatteryGuard,
                SetAutoStart,
                ExitGracefully);
        }

        private void WirePopup(IStatusPopup popup)
        {
            popup.ActivateRequested += () => _popup.ShowNearTray();
        }

        private void OnGlassFallbackRequested(string reason)
        {
            bool wasVisible = _popup != null && _popup.Visible;
            var old = _popup;
            _popup = CreateClassicPopup();
            WirePopup(_popup);
            IntPtr unusedHandle = _popup.Handle;
            if (wasVisible)
            {
                _popup.ShowNearTray();
            }

            if (old != null)
            {
                try
                {
                    old.Hide();
                    old.Dispose();
                }
                catch
                {
                    // Ignore cleanup error on failed WebView2 popup.
                }
            }
        }

        private void SetGlassBackdropMode(string mode)
        {
            _config.GlassBackdropMode = string.Equals(mode, "wallpaper", StringComparison.OrdinalIgnoreCase)
                ? "wallpaper"
                : "live";
            ConfigStore.Save(_config);
            RefreshAllUi();
        }

        private void SetGlassTheme(string theme)
        {
            _config.GlassTheme = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase)
                ? "light"
                : "dark";
            ConfigStore.Save(_config);
            RefreshAllUi();
        }

        private void SetTheme(IconTheme theme)
        {
            _config.IconTheme = theme.ToString();
            ConfigStore.Save(_config);
            RefreshAllUi();
        }

        private void SetLowBatteryGuard(bool enabled)
        {
            _config.LowBatteryGuardEnabled = enabled;
            ConfigStore.Save(_config);
            RefreshAllUi();
        }

        private void SetAutoStart(bool enabled)
        {
            if (_isTestBranch)
            {
                ShowNotice("测试分支提示", "测试分支不会修改正式版的开机自启配置。", ToolTipIcon.Info);
                RefreshAllUi();
                return;
            }

            ConfigStore.SetAutoStart(enabled, Application.ExecutablePath);
            RefreshAllUi();
        }

        private bool IsBatteryCritical()
        {
            PowerStatus ps = SystemInformation.PowerStatus;
            if (ps.PowerLineStatus != PowerLineStatus.Offline)
            {
                return false;
            }

            int pct = (int)Math.Round(ps.BatteryLifePercent * 100f);
            return pct <= _config.LowBatteryThreshold;
        }

        private void CheckLowBatteryGuard()
        {
            if ((!_power.IsGuardEnabled && !_power.IsBlackoutActive) || !_config.LowBatteryGuardEnabled)
            {
                return;
            }

            if (IsBatteryCritical())
            {
                if (_blackoutForm != null && !_blackoutForm.IsDisposed)
                {
                    _blackoutForm.Close();
                }

                if (_power.IsGuardEnabled)
                {
                    string err;
                    _power.DisableGuard(_config, out err);
                }

                RefreshAllUi();
                ShowNotice("低电量自动保护已触发", "电池电量已低于 10%，已自动退出守护并恢复正常睡眠。", ToolTipIcon.Warning);
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.StatusChange)
            {
                CheckLowBatteryGuard();
                if (_popup.Visible)
                {
                    _popup.RefreshView();
                }
            }
        }

        private void RefreshAllUi()
        {
            bool active = _power.IsGuardEnabled;
            IconTheme theme = IconFactory.ParseTheme(_config.IconTheme);

            Icon nextIcon = IconFactory.CreateTrayIcon(theme, active);
            Icon prevIcon = _currentTrayIcon;
            _currentTrayIcon = nextIcon;
            _trayIcon.Icon = _currentTrayIcon;
            if (prevIcon != null)
            {
                prevIcon.Dispose();
            }

            string prefix = _isTestBranch ? "[测试分支] " : "";
            _trayIcon.Text = active
                ? prefix + "LidAwake - 守护中（合盖/暗屏不睡眠）"
                : prefix + "LidAwake - 已关闭（正常睡眠）";

            _toggleMenuItem.Text = active ? "关闭合盖不睡眠" : "开启合盖不睡眠";
            _owlMenuItem.Checked = theme == IconTheme.Owl;
            _coffeeMenuItem.Checked = theme == IconTheme.Coffee;
            _boltMenuItem.Checked = theme == IconTheme.BoltMoon;
            _lowBatteryMenuItem.Checked = _config.LowBatteryGuardEnabled;
            _autoStartMenuItem.Checked = ConfigStore.IsAutoStartEnabled();

            _batteryTimer.Enabled = (active || _power.IsBlackoutActive) && _config.LowBatteryGuardEnabled;

            if (_popup.Visible)
            {
                _popup.RefreshView();
            }
        }

        private void ShowNotice(string title, string text, ToolTipIcon icon)
        {
            _trayIcon.BalloonTipTitle = title;
            _trayIcon.BalloonTipText = text;
            _trayIcon.BalloonTipIcon = icon;
            _trayIcon.ShowBalloonTip(4000);
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            CleanupBeforeExit();
        }

        private void OnApplicationExit(object sender, EventArgs e)
        {
            CleanupBeforeExit();
        }

        private void ExitGracefully()
        {
            CleanupBeforeExit();
            ExitThread();
        }

        private void CleanupBeforeExit()
        {
            if (_exiting)
            {
                return;
            }

            _exiting = true;
            _batteryTimer.Stop();
            _batteryTimer.Dispose();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            Application.ApplicationExit -= OnApplicationExit;

            if (_popup != null)
            {
                try
                {
                    _popup.Hide();
                    _popup.Dispose();
                }
                catch
                {
                    // Ignore teardown errors on WebView2 host during shutdown.
                }

                _popup = null;
            }

            if (_blackoutForm != null && !_blackoutForm.IsDisposed)
            {
                _blackoutForm.Close();
                _blackoutForm.Dispose();
                _blackoutForm = null;
            }

            if (_power.IsBlackoutActive)
            {
                _power.ExitBlackoutLock();
            }

            if (_power.IsGuardEnabled || _config.GuardActiveLastSession)
            {
                string err;
                _power.DisableGuard(_config, out err);
            }

            _power.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            if (_currentTrayIcon != null)
            {
                _currentTrayIcon.Dispose();
                _currentTrayIcon = null;
            }
        }
    }
}
