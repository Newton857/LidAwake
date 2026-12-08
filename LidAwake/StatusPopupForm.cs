using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LidAwake
{
    public interface IStatusPopup : IDisposable
    {
        bool Visible { get; }
        IntPtr Handle { get; }
        event Action ActivateRequested;
        void RefreshView();
        void ShowNearTray();
        void Hide();
    }

    public sealed class StatusPopupForm : Form, IStatusPopup
    {
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private readonly PowerManager _power;
        private readonly AppConfig _config;
        private readonly Action _onToggleGuard;
        private readonly Action _onTurnOffScreen;
        private readonly Action<IconTheme> _onSelectTheme;
        private readonly Action<bool> _onToggleLowBattery;
        private readonly Action<bool> _onToggleAutoStart;
        private readonly Action _onExitApp;
        private readonly int _activateMsg;
        private readonly float _scale;

        private PictureBox _iconBox;
        private Label _statusBadge;
        private Label _subTitleLabel;
        private Button _toggleButton;
        private Button _screenOffButton;

        private Label _lidValueLabel;
        private Label _lockValueLabel;
        private Label _powerValueLabel;

        private CheckBox _lowBatteryCheck;
        private CheckBox _autoStartCheck;
        private Button _owlBtn;
        private Button _coffeeBtn;
        private Button _boltBtn;
        private bool _suppressCheckEvents;

        public event Action ActivateRequested;

        public StatusPopupForm(
            PowerManager power,
            AppConfig config,
            int activateMsg,
            Action onToggleGuard,
            Action onTurnOffScreen,
            Action<IconTheme> onSelectTheme,
            Action<bool> onToggleLowBattery,
            Action<bool> onToggleAutoStart,
            Action onExitApp)
        {
            _power = power;
            _config = config;
            _activateMsg = activateMsg;
            _onToggleGuard = onToggleGuard;
            _onTurnOffScreen = onTurnOffScreen;
            _onSelectTheme = onSelectTheme;
            _onToggleLowBattery = onToggleLowBattery;
            _onToggleAutoStart = onToggleAutoStart;
            _onExitApp = onExitApp;

            using (var g = CreateGraphics())
            {
                _scale = Math.Max(1.0f, g.DpiX / 96f);
            }

            InitializeForm();
            BuildLayout();
            RefreshView();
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
            BackColor = Color.FromArgb(26, 29, 36);
            ForeColor = Color.FromArgb(241, 245, 249);
            Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular);
            ClientSize = new Size(S(430), S(548));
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
                if (Visible)
                {
                    Hide();
                }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int preference = DWMWCP_ROUND;
                DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
            }
            catch
            {
                // Older builds ignore DWM corner preference safely.
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Color.FromArgb(55, 62, 76), 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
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

        private void BuildLayout()
        {
            // Header
            _iconBox = new PictureBox
            {
                Location = new Point(S(20), S(18)),
                Size = new Size(S(52), S(52)),
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent
            };
            Controls.Add(_iconBox);

            var titleLabel = new Label
            {
                Text = "LidAwake",
                Location = new Point(S(84), S(16)),
                Size = new Size(S(240), S(28)),
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.White,
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(titleLabel);

            _statusBadge = new Label
            {
                Location = new Point(S(84), S(46)),
                Size = new Size(S(280), S(24)),
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(_statusBadge);

            var closeBtn = new Button
            {
                Text = "×",
                Location = new Point(S(382), S(16)),
                Size = new Size(S(32), S(32)),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 12f, FontStyle.Regular),
                ForeColor = Color.FromArgb(156, 163, 175),
                BackColor = Color.Transparent,
                Cursor = Cursors.Hand,
                TabStop = false
            };
            closeBtn.FlatAppearance.BorderSize = 0;
            closeBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(45, 50, 62);
            closeBtn.Click += (s, e) => Hide();
            Controls.Add(closeBtn);

            _subTitleLabel = new Label
            {
                Location = new Point(S(20), S(80)),
                Size = new Size(S(390), S(24)),
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(_subTitleLabel);

            // Primary action button
            _toggleButton = new Button
            {
                Location = new Point(S(20), S(112)),
                Size = new Size(S(390), S(44)),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _toggleButton.FlatAppearance.BorderSize = 0;
            _toggleButton.Click += (s, e) =>
            {
                if (_onToggleGuard != null)
                {
                    _onToggleGuard();
                }
            };
            Controls.Add(_toggleButton);

            // Secondary blackout button
            _screenOffButton = new Button
            {
                Text = "暗屏挂机（0% 亮度黑屏，后台与 Agent 不断）",
                Location = new Point(S(20), S(166)),
                Size = new Size(S(390), S(36)),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 9.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 41, 59),
                BackColor = Color.FromArgb(253, 230, 138),
                Cursor = Cursors.Hand
            };
            _screenOffButton.FlatAppearance.BorderColor = Color.FromArgb(252, 211, 77);
            _screenOffButton.FlatAppearance.BorderSize = 1;
            _screenOffButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(252, 211, 77);
            _screenOffButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(245, 158, 11);
            _screenOffButton.Click += (s, e) =>
            {
                if (_onTurnOffScreen != null)
                {
                    _onTurnOffScreen();
                }
            };
            Controls.Add(_screenOffButton);

            // Live system verification card
            var verifyCard = new Panel
            {
                Location = new Point(S(20), S(214)),
                Size = new Size(S(390), S(118)),
                BackColor = Color.FromArgb(33, 37, 46)
            };
            verifyCard.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(50, 56, 70), 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, verifyCard.Width - 1, verifyCard.Height - 1);
                }
            };
            Controls.Add(verifyCard);

            var verifyHeader = new Label
            {
                Text = "系统实时核验（直接读取 Windows 内核状态）",
                Location = new Point(S(14), S(10)),
                Size = new Size(S(362), S(22)),
                Font = new Font("Microsoft YaHei UI", 8.2f, FontStyle.Bold),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleLeft
            };
            verifyCard.Controls.Add(verifyHeader);

            _lidValueLabel = AddStatusRow(verifyCard, "合盖策略", 38);
            _lockValueLabel = AddStatusRow(verifyCard, "防冻结锁", 64);
            _powerValueLabel = AddStatusRow(verifyCard, "当前供电", 90);

            // Prominent quick settings card
            var settingsCard = new Panel
            {
                Location = new Point(S(20), S(344)),
                Size = new Size(S(390), S(148)),
                BackColor = Color.FromArgb(33, 37, 46)
            };
            settingsCard.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(50, 56, 70), 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, settingsCard.Width - 1, settingsCard.Height - 1);
                }
            };
            Controls.Add(settingsCard);

            _lowBatteryCheck = new CheckBox
            {
                Text = "电池低于 10% 自动关闭不睡眠（可随时关）",
                Location = new Point(S(14), S(12)),
                Size = new Size(S(362), S(26)),
                Font = new Font("Microsoft YaHei UI", 9f),
                ForeColor = Color.FromArgb(226, 232, 240),
                Cursor = Cursors.Hand
            };
            _lowBatteryCheck.CheckedChanged += (s, e) =>
            {
                if (_suppressCheckEvents || _onToggleLowBattery == null)
                {
                    return;
                }

                _onToggleLowBattery(_lowBatteryCheck.Checked);
            };
            settingsCard.Controls.Add(_lowBatteryCheck);

            var batTip = new Label
            {
                Text = "保护电池不过放；Windows 底线 2% 关键电量休眠仍保留",
                Location = new Point(S(36), S(39)),
                Size = new Size(S(340), S(20)),
                Font = new Font("Microsoft YaHei UI", 7.8f),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleLeft
            };
            settingsCard.Controls.Add(batTip);

            _autoStartCheck = new CheckBox
            {
                Text = "开机自动启动（默认关闭态静默缩入托盘）",
                Location = new Point(S(14), S(66)),
                Size = new Size(S(362), S(26)),
                Font = new Font("Microsoft YaHei UI", 9f),
                ForeColor = Color.FromArgb(226, 232, 240),
                Cursor = Cursors.Hand
            };
            _autoStartCheck.CheckedChanged += (s, e) =>
            {
                if (_suppressCheckEvents || _onToggleAutoStart == null)
                {
                    return;
                }

                _onToggleAutoStart(_autoStartCheck.Checked);
            };
            settingsCard.Controls.Add(_autoStartCheck);

            var themeLabel = new Label
            {
                Text = "托盘图标：",
                Location = new Point(S(14), S(106)),
                Size = new Size(S(82), S(26)),
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = Color.FromArgb(180, 190, 204),
                TextAlign = ContentAlignment.MiddleLeft
            };
            settingsCard.Controls.Add(themeLabel);

            _owlBtn = CreateThemeButton("猫头鹰", 98, IconTheme.Owl);
            _coffeeBtn = CreateThemeButton("咖啡杯", 194, IconTheme.Coffee);
            _boltBtn = CreateThemeButton("闪电月亮", 290, IconTheme.BoltMoon);
            settingsCard.Controls.Add(_owlBtn);
            settingsCard.Controls.Add(_coffeeBtn);
            settingsCard.Controls.Add(_boltBtn);

            // Footer
            var hintLabel = new Label
            {
                Text = "点右上角 × 或空白处将缩入右下角托盘",
                Location = new Point(S(20), S(506)),
                Size = new Size(S(268), S(26)),
                Font = new Font("Microsoft YaHei UI", 8.2f),
                ForeColor = Color.FromArgb(120, 130, 145),
                TextAlign = ContentAlignment.MiddleLeft
            };
            Controls.Add(hintLabel);

            var exitBtn = new Button
            {
                Text = "彻底退出",
                Location = new Point(S(304), S(504)),
                Size = new Size(S(106), S(30)),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.5f),
                ForeColor = Color.FromArgb(248, 113, 113),
                BackColor = Color.FromArgb(42, 34, 38),
                Cursor = Cursors.Hand
            };
            exitBtn.FlatAppearance.BorderColor = Color.FromArgb(100, 52, 56);
            exitBtn.FlatAppearance.BorderSize = 1;
            exitBtn.FlatAppearance.MouseOverBackColor = Color.FromArgb(62, 38, 44);
            exitBtn.FlatAppearance.MouseDownBackColor = Color.FromArgb(78, 42, 48);
            exitBtn.Click += (s, e) =>
            {
                if (_onExitApp != null)
                {
                    _onExitApp();
                }
            };
            Controls.Add(exitBtn);
        }

        private Label AddStatusRow(Panel parent, string title, int y)
        {
            var nameLbl = new Label
            {
                Text = title,
                Location = new Point(S(14), S(y)),
                Size = new Size(S(84), S(22)),
                Font = new Font("Microsoft YaHei UI", 8.8f),
                ForeColor = Color.FromArgb(148, 163, 184),
                TextAlign = ContentAlignment.MiddleLeft
            };
            parent.Controls.Add(nameLbl);

            var valLbl = new Label
            {
                Location = new Point(S(102), S(y)),
                Size = new Size(S(274), S(22)),
                Font = new Font("Microsoft YaHei UI", 8.8f, FontStyle.Bold),
                ForeColor = Color.FromArgb(226, 232, 240),
                TextAlign = ContentAlignment.MiddleRight
            };
            parent.Controls.Add(valLbl);
            return valLbl;
        }

        private Button CreateThemeButton(string text, int x, IconTheme theme)
        {
            var btn = new Button
            {
                Text = text,
                Location = new Point(S(x), S(104)),
                Size = new Size(S(88), S(30)),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Microsoft YaHei UI", 8.5f),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.Click += (s, e) =>
            {
                if (_onSelectTheme != null)
                {
                    _onSelectTheme(theme);
                }
            };
            return btn;
        }

        public void RefreshView()
        {
            bool active = _power.IsGuardEnabled;
            IconTheme theme = IconFactory.ParseTheme(_config.IconTheme);

            var oldImage = _iconBox.Image;
            _iconBox.Image = IconFactory.RenderBitmap(theme, active, S(64));
            if (oldImage != null)
            {
                oldImage.Dispose();
            }

            if (active)
            {
                _statusBadge.Text = "● 合盖不睡眠 · 守护中";
                _statusBadge.ForeColor = Color.FromArgb(74, 222, 128);
                _subTitleLabel.Text = "合盖或锁屏熄屏时，系统不进 S0 待机，Agent 持续运行";
                _toggleButton.Text = "关闭合盖不睡眠（恢复正常睡眠）";
                _toggleButton.BackColor = Color.FromArgb(22, 163, 74);
                _toggleButton.ForeColor = Color.White;
                _toggleButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
            }
            else
            {
                _statusBadge.Text = "○ 正常睡眠 · 已关闭";
                _statusBadge.ForeColor = Color.FromArgb(148, 163, 184);
                _subTitleLabel.Text = "当前遵循系统默认合盖睡眠策略，点击下方按钮一键开启";
                _toggleButton.Text = "开启合盖不睡眠（插电 / 电池通用）";
                _toggleButton.BackColor = Color.FromArgb(37, 99, 235);
                _toggleButton.ForeColor = Color.White;
                _toggleButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
            }

            // Live read from Windows APIs
            uint ac, dc;
            if (_power.GetLidAction(out ac, out dc))
            {
                _lidValueLabel.Text = string.Format("插电:{0}  ·  电池:{1}",
                    PowerManager.FormatLidAction(ac),
                    PowerManager.FormatLidAction(dc));
                _lidValueLabel.ForeColor = (ac == 0 && dc == 0)
                    ? Color.FromArgb(74, 222, 128)
                    : Color.FromArgb(226, 232, 240);
            }
            else
            {
                _lidValueLabel.Text = "读取失败";
                _lidValueLabel.ForeColor = Color.FromArgb(248, 113, 113);
            }

            if (_power.IsGuardEnabled && (_power.HasSystemRequest || _power.HasExecutionRequest))
            {
                _lockValueLabel.Text = "已锁定 (S0 Execution + System)";
                _lockValueLabel.ForeColor = Color.FromArgb(74, 222, 128);
            }
            else
            {
                _lockValueLabel.Text = "未锁定";
                _lockValueLabel.ForeColor = Color.FromArgb(148, 163, 184);
            }

            PowerStatus ps = SystemInformation.PowerStatus;
            int pct = (int)Math.Round(ps.BatteryLifePercent * 100f);
            bool plugged = ps.PowerLineStatus == PowerLineStatus.Online;
            _powerValueLabel.Text = plugged
                ? string.Format("插电中 ({0}%)", pct)
                : string.Format("电池供电 ({0}%)", pct);
            _powerValueLabel.ForeColor = (!plugged && pct <= _config.LowBatteryThreshold)
                ? Color.FromArgb(251, 191, 36)
                : Color.FromArgb(226, 232, 240);

            _suppressCheckEvents = true;
            _lowBatteryCheck.Checked = _config.LowBatteryGuardEnabled;
            _autoStartCheck.Checked = ConfigStore.IsAutoStartEnabled();
            _suppressCheckEvents = false;

            StyleThemeButton(_owlBtn, theme == IconTheme.Owl);
            StyleThemeButton(_coffeeBtn, theme == IconTheme.Coffee);
            StyleThemeButton(_boltBtn, theme == IconTheme.BoltMoon);
        }

        private static void StyleThemeButton(Button btn, bool selected)
        {
            if (selected)
            {
                btn.BackColor = Color.FromArgb(37, 99, 235);
                btn.ForeColor = Color.White;
                btn.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(29, 78, 216);
                btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(30, 64, 175);
            }
            else
            {
                btn.BackColor = Color.FromArgb(42, 48, 60);
                btn.ForeColor = Color.FromArgb(203, 213, 225);
                btn.FlatAppearance.BorderColor = Color.FromArgb(78, 88, 108);
                btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(56, 65, 82);
                btn.FlatAppearance.MouseDownBackColor = Color.FromArgb(71, 85, 105);
            }
        }

        public void ShowNearTray()
        {
            RefreshView();
            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int x = workArea.Right - Width - S(12);
            int y = workArea.Bottom - Height - S(12);
            Location = new Point(x, y);

            if (!Visible)
            {
                Show();
            }

            Activate();
        }
    }
}
