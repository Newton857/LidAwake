using System;
using System.Drawing;
using System.Management;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LidAwake
{
    public sealed class BlackoutForm : Form
    {
        private readonly Label _hintLabel;
        private readonly Timer _hintTimer;
        private byte _originalBrightness;
        private bool _hasOriginalBrightness;
        private bool _cursorHidden;
        private bool _restored;

        public BlackoutForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            TopMost = true;
            ShowInTaskbar = false;
            KeyPreview = true;

            _hintLabel = new Label
            {
                Text = "暗屏挂机中（后台与 Agent 持续运行）· 按 Esc / 空格 / 双击屏幕退出",
                AutoSize = false,
                Width = 760,
                Height = 36,
                ForeColor = Color.FromArgb(130, 140, 155),
                BackColor = Color.Black,
                Font = new Font("Microsoft YaHei UI", 10f),
                TextAlign = ContentAlignment.MiddleCenter
            };
            Controls.Add(_hintLabel);

            _hintTimer = new Timer { Interval = 2500 };
            _hintTimer.Tick += (s, e) =>
            {
                _hintTimer.Stop();
                _hintLabel.Visible = false;
            };

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.Space)
                {
                    Close();
                }
            };

            MouseDoubleClick += (s, e) => Close();
            _hintLabel.MouseDoubleClick += (s, e) => Close();

            SystemEvents.SessionEnding += OnSessionEnding;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            Rectangle primary = Screen.PrimaryScreen.Bounds;
            _hintLabel.Location = new Point(
                primary.Left - Left + (primary.Width - _hintLabel.Width) / 2,
                primary.Bottom - Top - 72);

            _hasOriginalBrightness = TryGetBrightness(out _originalBrightness);
            if (_hasOriginalBrightness && _originalBrightness > 0)
            {
                TrySetBrightness(0);
            }

            if (!_cursorHidden)
            {
                Cursor.Hide();
                _cursorHidden = true;
            }

            _hintTimer.Start();
            Activate();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            RestoreEnvironment();
            base.OnFormClosed(e);
        }

        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            RestoreEnvironment();
        }

        private void RestoreEnvironment()
        {
            if (_restored)
            {
                return;
            }

            _restored = true;
            SystemEvents.SessionEnding -= OnSessionEnding;
            _hintTimer.Stop();
            _hintTimer.Dispose();

            if (_cursorHidden)
            {
                Cursor.Show();
                _cursorHidden = false;
            }

            if (_hasOriginalBrightness)
            {
                TrySetBrightness(_originalBrightness);
            }
        }

        public static bool TryGetBrightness(out byte level)
        {
            level = 0;
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            level = Convert.ToByte(obj["CurrentBrightness"]);
                            return true;
                        }
                    }
                }
            }
            catch
            {
                // Ignore on external monitors without WMI brightness support.
            }

            return false;
        }

        public static bool TrySetBrightness(byte level)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (var results = searcher.Get())
                {
                    bool any = false;
                    foreach (ManagementObject obj in results)
                    {
                        using (obj)
                        {
                            obj.InvokeMethod("WmiSetBrightness", new object[] { 0u, level });
                            any = true;
                        }
                    }

                    return any;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
