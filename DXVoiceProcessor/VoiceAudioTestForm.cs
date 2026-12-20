// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NAudio.Wave;

namespace DXVoiceProcessor
{
    public class VoiceAudioTestForm : Form
    {
        private readonly VoiceAudioEngine engine;
        private readonly ComboBox comboInput;
        private readonly ComboBox comboOutput;
        private readonly VoiceRoundButton btnEqualizer;
        private readonly VoiceRoundButton btnPTT;
        private readonly VoiceRoundButton btnPTT1Min;
        private readonly CheckBox chkNoiseSuppression;
        private readonly ComboBox comboLanguage;
        private readonly ComboBox comboPttMode;
        private readonly ComboBox comboSerialPort;
        private readonly ComboBox comboSerialLine;
        private readonly TextBox txtRigctlHost;
        private readonly NumericUpDown numRigctlPort;
        private readonly Label lblPttControl;
        private readonly Label lblRigctlHost;
        private readonly Label lblRigctlPort;
        private readonly Label lblSerialPort;
        private readonly Label lblSerialLine;
        private readonly FlowLayoutPanel rigctlSettingsPanel;
        private readonly FlowLayoutPanel serialSettingsPanel;
        private readonly Label lblLanguage;
        private readonly Label title;
        private readonly Label subtitle;
        private readonly TableLayoutPanel mainLayout;
        private readonly VoiceTriangleButton btnWindowMode;
        private readonly Label lblPreset;
        private readonly Label lblStatus;
        private readonly EqProfileStore profileStore;
        private readonly UserPreferencesStore preferencesStore;
        private readonly UserPreferences preferences;
        private readonly PttController pttController = new PttController();
        private VoiceAudioEngine.EqBandSettings[] activeSettings;
        private string activePreset;
        private bool presetModified;
        private CancellationTokenSource realtimeCts;
        private readonly System.Windows.Forms.Timer pttCountdownTimer;
        private DateTime oneMinuteDeadline;
        private bool oneMinuteActive;
        private bool oneMinuteWarning;
        private string statusMessage = "Bereit.";
        private bool updatingLanguage;
        private bool miniMode;

        public VoiceAudioTestForm()
        {
            preferencesStore = new UserPreferencesStore();
            preferences = preferencesStore.Load();
            VoiceLocalization.SetLanguage(preferences.Language);
            engine = new VoiceAudioEngine();
            engine.Init12BandEQ();

            profileStore = new EqProfileStore();
            profileStore.Load();
            activePreset = profileStore.LastPreset;
            activeSettings = profileStore.LastSettings;
            presetModified = profileStore.LastSettingsModified;
            ApplySettingsToEngine(activeSettings);

            Text = "DXVoiceProcessor";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(760, 522);
            MinimumSize = new Size(660, 482);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            Font = VoiceTheme.Ui;
            BackColor = VoiceTheme.WindowBackground;
            ForeColor = VoiceTheme.TextPrimary;
            DoubleBuffered = true;

            mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.WindowBackground,
                ColumnCount = 1,
                RowCount = 4
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
            Controls.Add(mainLayout);

            var header = new VoiceStripPanel
            {
                Dock = DockStyle.Fill,
                BottomBorder = true,
                Padding = new Padding(16, 8, 16, 8)
            };
            var headerContent = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent
            };
            title = new Label
            {
                Text = "DX Voice Processor",
                Font = VoiceTheme.Title,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = Point.Empty,
                Size = new Size(420, 26),
                AutoEllipsis = true
            };
            subtitle = new Label
            {
                Text = "Echtzeit-Sprachverarbeitung für Funk und Kommunikation",
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = Color.Transparent,
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Location = new Point(0, 26),
                Size = new Size(420, 18),
                AutoEllipsis = true
            };
            headerContent.Controls.Add(subtitle);
            headerContent.Controls.Add(title);
            var languagePicker = new FlowLayoutPanel
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.Transparent,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Location = new Point(0, 12),
                Size = new Size(175, 30)
            };
            lblLanguage = new Label
            {
                Text = "Sprache:",
                AutoSize = true,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(0, 7, 6, 0)
            };
            comboLanguage = new ComboBox
            {
                Width = 100,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = VoiceTheme.Small,
                Margin = new Padding(0, 2, 0, 0)
            };
            comboLanguage.Items.AddRange(new object[]
            {
                VoiceLocalization.LanguageName(0),
                VoiceLocalization.LanguageName(1),
                VoiceLocalization.LanguageName(2)
            });
            comboLanguage.SelectedIndex = VoiceLocalization.IndexForCode(preferences.Language);
            languagePicker.Controls.Add(lblLanguage);
            languagePicker.Controls.Add(comboLanguage);
            headerContent.Controls.Add(languagePicker);
            header.Controls.Add(headerContent);
            mainLayout.Controls.Add(header, 0, 0);

            var deviceStrip = new VoiceStripPanel
            {
                Dock = DockStyle.Fill,
                BottomBorder = true,
                Padding = new Padding(16, 8, 16, 6)
            };
            var deviceLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 4,
                RowCount = 2
            };
            deviceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            deviceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            deviceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
            deviceLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            deviceLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            deviceLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            comboInput = CreateDeviceCombo();
            comboOutput = CreateDeviceCombo();
            deviceLayout.Controls.Add(CreateOptionLabel("Eingang:"), 0, 0);
            comboInput.Dock = DockStyle.Fill;
            deviceLayout.Controls.Add(comboInput, 1, 0);
            deviceLayout.Controls.Add(CreateOptionLabel("Ausgang:"), 2, 0);
            comboOutput.Dock = DockStyle.Fill;
            deviceLayout.Controls.Add(comboOutput, 3, 0);

            lblPttControl = CreateOptionLabel("PTT-Steuerung:");
            comboPttMode = new ComboBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Height = 26,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = VoiceTheme.Ui,
                Margin = new Padding(0, 6, 18, 6)
            };
            comboPttMode.Items.AddRange(new object[]
            {
                VoiceLocalization.Translate("VOX (Funkgerät)"),
                VoiceLocalization.Translate("rigctl-Server"),
                VoiceLocalization.Translate("COM-Schnittstelle")
            });
            comboPttMode.SelectedIndex = preferences.PttMode == "rigctl" ? 1 :
                preferences.PttMode == "serial" ? 2 : 0;

            rigctlSettingsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Visible = false
            };
            lblRigctlHost = CreateInlineOptionLabel("Server:", 48);
            txtRigctlHost = new TextBox
            {
                Width = 132,
                Height = 26,
                Font = VoiceTheme.Ui,
                Text = preferences.RigctlHost,
                Margin = new Padding(0, 3, 8, 3)
            };
            lblRigctlPort = CreateInlineOptionLabel("Port:", 35);
            numRigctlPort = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 65535,
                Value = preferences.RigctlPort >= 1 && preferences.RigctlPort <= 65535
                    ? preferences.RigctlPort : 4532,
                Width = 72,
                Height = 26,
                Font = VoiceTheme.Ui,
                Margin = new Padding(0, 3, 0, 3)
            };
            rigctlSettingsPanel.Controls.Add(lblRigctlHost);
            rigctlSettingsPanel.Controls.Add(txtRigctlHost);
            rigctlSettingsPanel.Controls.Add(lblRigctlPort);
            rigctlSettingsPanel.Controls.Add(numRigctlPort);

            serialSettingsPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = Padding.Empty,
                Visible = false
            };
            lblSerialPort = CreateInlineOptionLabel("COM:", 42);
            comboSerialPort = new ComboBox
            {
                Width = 95,
                Height = 26,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = VoiceTheme.Ui,
                Margin = new Padding(0, 3, 6, 3)
            };
            lblSerialLine = CreateInlineOptionLabel("Leitung:", 60);
            comboSerialLine = new ComboBox
            {
                Width = 68,
                Height = 26,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = VoiceTheme.Ui,
                Margin = new Padding(0, 3, 0, 3)
            };
            comboSerialLine.Items.AddRange(new object[] { "RTS", "DTR" });
            comboSerialLine.SelectedIndex = preferences.SerialLine == "DTR" ? 1 : 0;
            serialSettingsPanel.Controls.Add(lblSerialPort);
            serialSettingsPanel.Controls.Add(comboSerialPort);
            serialSettingsPanel.Controls.Add(lblSerialLine);
            serialSettingsPanel.Controls.Add(comboSerialLine);

            var pttSettingsPanel = new Panel { Dock = DockStyle.Fill };
            pttSettingsPanel.Controls.Add(rigctlSettingsPanel);
            pttSettingsPanel.Controls.Add(serialSettingsPanel);
            deviceLayout.Controls.Add(lblPttControl, 0, 1);
            deviceLayout.Controls.Add(comboPttMode, 1, 1);
            deviceLayout.Controls.Add(pttSettingsPanel, 2, 1);
            deviceLayout.SetColumnSpan(pttSettingsPanel, 2);
            deviceStrip.Controls.Add(deviceLayout);
            mainLayout.Controls.Add(deviceStrip, 0, 1);

            var info = new VoiceCardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(14, 12, 14, 10),
                Padding = new Padding(14)
            };
            var infoLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 3,
                RowCount = 2
            };
            infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            infoLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 205));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            infoLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var infoHeading = new Label
            {
                Text = "Signalverarbeitung",
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            chkNoiseSuppression = new CheckBox
            {
                Text = "RNNoise-Unterdrückung",
                Checked = preferences.NoiseSuppressionEnabled,
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(4, 0, 4, 0)
            };
            chkNoiseSuppression.CheckedChanged += ChkNoiseSuppression_CheckedChanged;
            btnEqualizer = new VoiceRoundButton
            {
                Text = "12-Band-EQ einstellen ...",
                Width = 205,
                Dock = DockStyle.Fill,
                Accent = true,
                Font = VoiceTheme.UiBold,
                Margin = new Padding(10, 4, 0, 4)
            };
            btnEqualizer.Click += BtnEqualizer_Click;
            var infoDetails = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 1,
                RowCount = 2
            };
            infoDetails.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            infoDetails.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            lblPreset = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent
            };
            lblStatus = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.TopLeft,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = Color.Transparent,
                Text = BuildStatusText()
            };
            infoDetails.Controls.Add(lblPreset, 0, 0);
            infoDetails.Controls.Add(lblStatus, 0, 1);
            infoLayout.Controls.Add(infoHeading, 0, 0);
            infoLayout.Controls.Add(chkNoiseSuppression, 1, 0);
            infoLayout.Controls.Add(btnEqualizer, 2, 0);
            infoLayout.Controls.Add(infoDetails, 0, 1);
            infoLayout.SetColumnSpan(infoDetails, 3);
            info.Controls.Add(infoLayout);
            mainLayout.Controls.Add(info, 0, 2);

            var pttPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = VoiceTheme.WindowBackground,
                Padding = new Padding(14, 6, 14, 12)
            };
            pttPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            pttPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            btnPTT = new VoiceRoundButton
            {
                Text = "PTT halten",
                Dock = DockStyle.Fill,
                Height = 54,
                Accent = true,
                AccentColor = VoiceTheme.Ok,
                Font = new Font(VoiceTheme.UiBold.FontFamily, 11f, FontStyle.Bold),
                Margin = new Padding(0, 0, 10, 0)
            };
            btnPTT.MouseDown += BtnPTT_MouseDown;
            btnPTT.MouseUp += BtnPTT_MouseUp;
            btnPTT.Click += BtnPTT_Click;

            btnPTT1Min = new VoiceRoundButton
            {
                Text = "PTT 1 Min",
                Dock = DockStyle.Fill,
                Height = 54,
                Accent = true,
                AccentColor = VoiceTheme.Ok,
                Font = VoiceTheme.UiBold
            };
            btnPTT1Min.Click += BtnPTT1Min_Click;
            pttPanel.Controls.Add(btnPTT, 0, 0);
            pttPanel.Controls.Add(btnPTT1Min, 1, 0);
            mainLayout.Controls.Add(pttPanel, 0, 3);

            btnWindowMode = new VoiceTriangleButton
            {
                Size = new Size(28, 38),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                PointsRight = false
            };
            btnWindowMode.Click += (sender, args) =>
            {
                bool requestedMode = !miniMode;
                BeginInvoke(new Action(() => SetMiniMode(requestedMode, true)));
            };
            Controls.Add(btnWindowMode);
            btnWindowMode.BringToFront();

            pttCountdownTimer = new System.Windows.Forms.Timer { Interval = 250 };
            pttCountdownTimer.Tick += PttCountdownTimer_Tick;

            PopulateDeviceCombos();
            PopulateSerialPorts();
            if (preferences.InputDevice < comboInput.Items.Count)
                comboInput.SelectedIndex = preferences.InputDevice;
            if (preferences.OutputDevice < comboOutput.Items.Count)
                comboOutput.SelectedIndex = preferences.OutputDevice;
            comboInput.SelectedIndexChanged += (sender, args) => SavePreferences();
            comboOutput.SelectedIndexChanged += (sender, args) => SavePreferences();
            comboPttMode.SelectedIndexChanged += (sender, args) =>
            {
                UpdatePttSettingsPanel();
                SavePreferences();
            };
            comboSerialPort.SelectedIndexChanged += (sender, args) => SavePreferences();
            comboSerialLine.SelectedIndexChanged += (sender, args) => SavePreferences();
            txtRigctlHost.TextChanged += (sender, args) => SavePreferences();
            numRigctlPort.ValueChanged += (sender, args) => SavePreferences();
            comboLanguage.SelectedIndexChanged += ComboLanguage_SelectedIndexChanged;
            UpdatePttSettingsPanel();
            UpdatePresetInformation();
            engine.SetNoiseSuppressionEnabled(preferences.NoiseSuppressionEnabled);
            engine.StatusChanged += UpdateStatus;
            VoiceLocalization.Apply(this);
            SetMiniMode(preferences.MiniMode, false);
            RefreshLocalizedText();
            RestoreWindowLocation();
            if (!string.IsNullOrEmpty(profileStore.LoadWarning))
                MessageBox.Show(this, VoiceLocalization.Translate(profileStore.LoadWarning), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (!string.IsNullOrEmpty(preferencesStore.LoadWarning))
                MessageBox.Show(this, preferencesStore.LoadWarning, Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void ComboLanguage_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (updatingLanguage || comboLanguage.SelectedIndex < 0)
                return;

            VoiceLocalization.SetLanguage(VoiceLocalization.CodeForIndex(comboLanguage.SelectedIndex));
            preferences.Language = VoiceLocalization.Language;
            updatingLanguage = true;
            try
            {
                VoiceLocalization.Apply(this);
                comboLanguage.SelectedIndex = VoiceLocalization.IndexForCode(preferences.Language);
                RefreshLocalizedText();
            }
            finally
            {
                updatingLanguage = false;
            }
            SavePreferences();
        }

        private void RefreshLocalizedText()
        {
            Text = "DXVoiceProcessor";
            RefreshPttControlText();
            UpdatePresetInformation();
            UpdateInfoStatus(statusMessage);
            UpdateWindowModeButton();
            if (realtimeCts != null)
                SetPttState(true, oneMinuteActive);
            else
            {
                btnPTT.Text = VoiceLocalization.Translate("PTT halten");
                btnPTT1Min.Text = VoiceLocalization.Translate("PTT 1 Min");
            }
            if (oneMinuteActive)
                UpdateOneMinuteButton();
        }

        private void RefreshPttControlText()
        {
            int selectedMode = comboPttMode.SelectedIndex;
            comboPttMode.Items[0] = VoiceLocalization.Translate("VOX (Funkgerät)");
            comboPttMode.Items[1] = VoiceLocalization.Translate("rigctl-Server");
            comboPttMode.Items[2] = VoiceLocalization.Translate("COM-Schnittstelle");
            comboPttMode.SelectedIndex = selectedMode < 0 ? 0 : selectedMode;
            UpdatePttSettingsPanel();
        }

        private void UpdatePttSettingsPanel()
        {
            if (comboPttMode == null)
                return;

            rigctlSettingsPanel.Visible = comboPttMode.SelectedIndex == 1;
            serialSettingsPanel.Visible = comboPttMode.SelectedIndex == 2;
        }

        private void PopulateSerialPorts()
        {
            string[] ports = SerialPort.GetPortNames();
            Array.Sort(ports, StringComparer.OrdinalIgnoreCase);
            foreach (string port in ports)
                comboSerialPort.Items.Add(port);

            if (!string.IsNullOrWhiteSpace(preferences.SerialPortName) &&
                !comboSerialPort.Items.Contains(preferences.SerialPortName))
                comboSerialPort.Items.Add(preferences.SerialPortName);

            if (!string.IsNullOrWhiteSpace(preferences.SerialPortName))
                comboSerialPort.SelectedItem = preferences.SerialPortName;
            else if (comboSerialPort.Items.Count > 0)
                comboSerialPort.SelectedIndex = 0;
        }

        private void SetMiniMode(bool enabled, bool save)
        {
            miniMode = enabled;
            mainLayout.GetControlFromPosition(0, 1).Visible = !enabled;
            mainLayout.GetControlFromPosition(0, 2).Visible = !enabled;
            subtitle.Visible = !enabled;
            foreach (Control control in title.Parent.Controls)
            {
                if (control is FlowLayoutPanel)
                    control.Visible = !enabled;
            }

            mainLayout.RowStyles[0].Height = enabled ? 48 : 68;
            mainLayout.RowStyles[1].Height = enabled ? 0 : 92;
            mainLayout.RowStyles[1].SizeType = SizeType.Absolute;
            mainLayout.RowStyles[2].Height = enabled ? 0 : 100;
            mainLayout.RowStyles[2].SizeType = enabled ? SizeType.Absolute : SizeType.Percent;
            mainLayout.RowStyles[3].Height = enabled ? 82 : 88;
            mainLayout.GetControlFromPosition(0, 3).Padding = enabled
                ? new Padding(12, 6, 12, 12)
                : new Padding(14, 6, 14, 12);
            MinimumSize = enabled ? Size.Empty : new Size(660, 460);
            var pttPanel = mainLayout.GetControlFromPosition(0, 3) as TableLayoutPanel;
            if (pttPanel != null)
            {
                pttPanel.ColumnStyles[0].Width = enabled ? 55 : 65;
                pttPanel.ColumnStyles[1].Width = enabled ? 45 : 35;
            }
            ClientSize = enabled ? new Size(440, 130) : new Size(760, 522);
            UpdateHeaderPadding();
            btnWindowMode.PointsRight = enabled;
            UpdateWindowModeButton();
            PositionWindowModeButton();
            btnWindowMode.BringToFront();
            preferences.MiniMode = enabled;
            if (save)
                SavePreferences();
        }

        private void UpdateHeaderPadding()
        {
            Control header = mainLayout.GetControlFromPosition(0, 0);
            if (header != null)
                header.Padding = miniMode ? new Padding(12, 6, 22, 4) : new Padding(16, 8, 16, 8);
        }

        private void UpdateWindowModeButton()
        {
            btnWindowMode.AccessibleName = VoiceLocalization.Translate(
                miniMode ? "Vollansicht öffnen" : "Mini-Modus öffnen");
            btnWindowMode.AccessibleDescription = btnWindowMode.AccessibleName;
        }

        private void PositionWindowModeButton()
        {
            if (btnWindowMode != null)
                btnWindowMode.Location = new Point(ClientSize.Width - btnWindowMode.Width, 5);
        }

        private void RestoreWindowLocation()
        {
            if (preferences.WindowX == int.MinValue || preferences.WindowY == int.MinValue)
                return;

            var location = new Point(preferences.WindowX, preferences.WindowY);
            Rectangle bounds = new Rectangle(location, Size);
            Screen screen = Screen.FromRectangle(bounds);
            Rectangle working = screen.WorkingArea;
            if (!working.IntersectsWith(bounds))
                location = new Point(working.Left + 20, working.Top + 20);
            StartPosition = FormStartPosition.Manual;
            Location = location;
        }

        private void SavePreferences()
        {
            if (comboInput == null || comboOutput == null || chkNoiseSuppression == null)
                return;

            preferences.InputDevice = Math.Max(0, comboInput.SelectedIndex);
            preferences.OutputDevice = Math.Max(0, comboOutput.SelectedIndex);
            preferences.NoiseSuppressionEnabled = chkNoiseSuppression.Checked;
            preferences.MiniMode = miniMode;
            preferences.PttMode = comboPttMode.SelectedIndex == 1 ? "rigctl" :
                comboPttMode.SelectedIndex == 2 ? "serial" : "vox";
            preferences.RigctlHost = txtRigctlHost.Text.Trim();
            preferences.RigctlPort = (int)numRigctlPort.Value;
            preferences.SerialPortName = comboSerialPort.SelectedItem as string ?? "";
            preferences.SerialLine = comboSerialLine.SelectedIndex == 1 ? "DTR" : "RTS";
            if (WindowState == FormWindowState.Normal)
            {
                preferences.WindowX = Left;
                preferences.WindowY = Top;
            }

            try
            {
                preferencesStore.Save(preferences);
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException ||
                ex is System.Text.Json.JsonException || ex is NotSupportedException ||
                ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this,
                    VoiceLocalization.Translate("Einstellungen konnten nicht gespeichert werden.\r\n\r\n") + ex.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static Label CreateOptionLabel(string text)
        {
            return new Label
            {
                Text = text,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 0, 8, 0)
            };
        }

        private static Label CreateInlineOptionLabel(string text, int width)
        {
            return new Label
            {
                Text = text,
                Width = width,
                Height = 26,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 3, 4, 3)
            };
        }

        private static ComboBox CreateDeviceCombo()
        {
            return new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = VoiceTheme.Ui,
                Margin = new Padding(0, 3, 18, 3)
            };
        }

        private void PopulateDeviceCombos()
        {
            for (int device = 0; device < WaveIn.DeviceCount; device++)
                comboInput.Items.Add(device + ": " + WaveIn.GetCapabilities(device).ProductName);
            for (int device = 0; device < WaveOut.DeviceCount; device++)
                comboOutput.Items.Add(device + ": " + WaveOut.GetCapabilities(device).ProductName);

            if (comboInput.Items.Count > 0) comboInput.SelectedIndex = 0;
            if (comboOutput.Items.Count > 0) comboOutput.SelectedIndex = 0;
        }

        private void BtnEqualizer_Click(object sender, EventArgs e)
        {
            using (var dialog = new EqualizerForm(
                activeSettings, activePreset, profileStore, comboInput.SelectedIndex,
                comboOutput.SelectedIndex, engine, pttController, preferences))
            {
                dialog.SettingsChanged += ApplySettingsToEngine;
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    ApplySettingsToEngine(activeSettings);
                    return;
                }

                activeSettings = dialog.Settings;
                activePreset = dialog.SelectedPreset;
                presetModified = dialog.IsModified;
                ApplySettingsToEngine(activeSettings);
                try
                {
                    profileStore.SaveLastSelection(
                        activePreset, activeSettings, presetModified, dialog.CalibrationBase);
                }
                catch (Exception ex) when (
                    ex is IOException || ex is UnauthorizedAccessException ||
                    ex is System.Security.SecurityException ||
                    ex is System.Text.Json.JsonException || ex is NotSupportedException ||
                    ex is ArgumentException || ex is InvalidOperationException)
                {
                    MessageBox.Show(this,
                        VoiceLocalization.Translate("Die aktuelle EQ-Auswahl konnte nicht dauerhaft gespeichert werden.\r\n\r\n") +
                            VoiceLocalization.Translate(ex.Message),
                        "DXVoiceProcessor", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                UpdatePresetInformation();
                UpdateInfoStatus("EQ übernommen.");
            }
        }

        private void ApplySettingsToEngine(VoiceAudioEngine.EqBandSettings[] settings)
        {
            for (int band = 0; band < settings.Length; band++)
            {
                var setting = settings[band];
                engine.SetBandParameters(
                    band,
                    setting.GainDb,
                    setting.ThresholdDb,
                    setting.Ratio,
                    setting.AttackMs,
                    setting.ReleaseMs);
            }
            engine.UpdateRealtimeEqSettings(settings);
        }

        private void UpdatePresetInformation()
        {
            lblPreset.Text = VoiceLocalization.Translate(presetModified
                ? "Geändert: Preset "
                : "Preset: ") + activePreset;
        }

        private void UpdateStatus(string message)
        {
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
                BeginInvoke((Action)(() => UpdateStatus(message)));
            else
                UpdateInfoStatus(VoiceLocalization.Translate(message));
        }

        private void ChkNoiseSuppression_CheckedChanged(object sender, EventArgs e)
        {
            engine.SetNoiseSuppressionEnabled(chkNoiseSuppression.Checked);
            SavePreferences();
            UpdateInfoStatus(statusMessage);
        }

        private string BuildStatusText()
        {
            return statusMessage + Environment.NewLine +
                VoiceLocalization.Translate("Signalweg: Hochpass → Tiefpass → RNNoise ") +
                VoiceLocalization.Translate(engine.NoiseSuppressionEnabled ? "ein" : "aus") +
                VoiceLocalization.Translate(" → Noise-Gate → EQ → Broadcast-Chain.");
        }

        private void UpdateInfoStatus(string message)
        {
            statusMessage = VoiceLocalization.Translate(message);
            lblStatus.Text = BuildStatusText();
        }

        private async void BtnPTT_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            if (oneMinuteActive)
            {
                realtimeCts?.Cancel();
                return;
            }
            if (realtimeCts != null) return;
            realtimeCts = new CancellationTokenSource();
            await RunPttAsync(realtimeCts, false);
        }

        private void BtnPTT_Click(object sender, EventArgs e)
        {
            if (oneMinuteActive)
                realtimeCts?.Cancel();
        }

        private void BtnPTT_MouseUp(object sender, MouseEventArgs e)
        {
            if (!oneMinuteActive && realtimeCts != null)
                realtimeCts.Cancel();
        }

        private async void BtnPTT1Min_Click(object sender, EventArgs e)
        {
            if (realtimeCts != null)
            {
                if (oneMinuteActive && oneMinuteWarning)
                {
                    oneMinuteDeadline = DateTime.UtcNow.AddMinutes(1);
                    oneMinuteWarning = false;
                    UpdateOneMinuteButton();
                    UpdateInfoStatus(VoiceLocalization.Translate("PTT-Zeit auf 60 Sekunden zurückgesetzt."));
                }
                return;
            }

            realtimeCts = new CancellationTokenSource();
            oneMinuteActive = true;
            oneMinuteWarning = false;
            oneMinuteDeadline = DateTime.UtcNow.AddMinutes(1);
            await RunPttAsync(realtimeCts, true);
        }

        private void PttCountdownTimer_Tick(object sender, EventArgs e)
        {
            if (!oneMinuteActive || realtimeCts == null)
            {
                pttCountdownTimer.Stop();
                return;
            }

            if (DateTime.UtcNow >= oneMinuteDeadline)
            {
                realtimeCts.Cancel();
                return;
            }

            oneMinuteWarning = oneMinuteDeadline - DateTime.UtcNow <= TimeSpan.FromSeconds(15);
            UpdateOneMinuteButton();
        }

        private void UpdateOneMinuteButton()
        {
            double remainingSeconds = Math.Max(0, (oneMinuteDeadline - DateTime.UtcNow).TotalSeconds);
            btnPTT1Min.AccentColor = oneMinuteWarning ? VoiceTheme.Warning : VoiceTheme.Danger;
            btnPTT1Min.Text = oneMinuteWarning
                ? string.Format(VoiceLocalization.Translate("Noch {0:00} s – Klick: +60 s"), remainingSeconds)
                : string.Format(VoiceLocalization.Translate("PTT aktiv {0:00} s"), remainingSeconds);
        }

        private async Task RunPttAsync(CancellationTokenSource lifetime, bool oneMinute)
        {
            SetPttState(true, oneMinute);
            try
            {
                if (oneMinute)
                    pttCountdownTimer.Start();

                await Task.Run(() => pttController.Activate(preferences));
                lifetime.Token.ThrowIfCancellationRequested();
                await engine.StartRealtimeEq(lifetime.Token, comboInput.SelectedIndex, comboOutput.SelectedIndex);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                    MessageBox.Show(this, VoiceLocalization.Translate("PTT Fehler: ") +
                        VoiceLocalization.Translate(ex.Message), Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                try
                {
                    await Task.Run(() => pttController.Deactivate());
                }
                catch (Exception ex)
                {
                    if (!IsDisposed && !Disposing)
                        MessageBox.Show(this, VoiceLocalization.Translate("PTT Fehler: ") +
                            VoiceLocalization.Translate(ex.Message), Text,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                pttCountdownTimer.Stop();
                oneMinuteActive = false;
                oneMinuteWarning = false;
                if (ReferenceEquals(realtimeCts, lifetime))
                {
                    realtimeCts.Dispose();
                    realtimeCts = null;
                }
                if (!IsDisposed && !Disposing)
                    SetPttState(false, oneMinute);
            }
        }

        private void SetPttState(bool active, bool oneMinute)
        {
            btnPTT.AccentColor = active && !oneMinute ? VoiceTheme.Danger : VoiceTheme.Ok;
            btnPTT.Text = active && oneMinute
                ? VoiceLocalization.Translate("PTT beenden")
                : VoiceLocalization.Translate(active ? "Senden ... (loslassen)" : "PTT halten");
            btnPTT1Min.AccentColor = active && oneMinute ? VoiceTheme.Danger : VoiceTheme.Ok;
            btnPTT1Min.Text = VoiceLocalization.Translate(active && oneMinute ? "PTT aktiv 60 s" : "PTT 1 Min");
            btnPTT.Enabled = true;
            btnPTT1Min.Enabled = !active || oneMinute;
            btnEqualizer.Enabled = !active;
            comboInput.Enabled = !active;
            comboOutput.Enabled = !active;
            comboPttMode.Enabled = !active;
            txtRigctlHost.Enabled = !active;
            numRigctlPort.Enabled = !active;
            comboSerialPort.Enabled = !active;
            comboSerialLine.Enabled = !active;
            UpdateInfoStatus(active ? "Live-Signal aktiv." : "Bereit.");
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            realtimeCts?.Cancel();
            pttCountdownTimer.Stop();
            SavePreferences();
            try
            {
                pttController.Deactivate();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("PTT Fehler: ") +
                    VoiceLocalization.Translate(ex.Message), Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            engine.Dispose();
            base.OnFormClosing(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionWindowModeButton();
        }
    }
}
