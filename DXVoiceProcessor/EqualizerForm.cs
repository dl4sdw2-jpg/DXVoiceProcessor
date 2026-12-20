// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DXVoiceProcessor
{
    internal sealed class EqualizerForm : Form
    {
        private static readonly float[] Frequencies =
            { 90f, 150f, 220f, 300f, 430f, 600f, 850f, 1200f, 1700f, 2400f, 3300f, 4700f };
        private static readonly string[] PresetNames =
        {
            "Shure SM7B Style", "Electro-Voice RE20", "Heil Sound PR40",
            "Shure 55 Unidyne", "Heil Sound PR781", "Flat (Reset)"
        };

        private readonly ComboBox comboPresets;
        private readonly TrackBar[] gainSliders = new TrackBar[12];
        private readonly TrackBar[] thresholdSliders = new TrackBar[12];
        private readonly NumericUpDown[] ratioInputs = new NumericUpDown[12];
        private readonly NumericUpDown[] attackInputs = new NumericUpDown[12];
        private readonly NumericUpDown[] releaseInputs = new NumericUpDown[12];
        private readonly ProgressBar[] gainReductionMeters = new ProgressBar[12];
        private readonly Label[] gainReductionValues = new Label[12];
        private readonly Label[] gainValues = new Label[12];
        private readonly Label[] thresholdValues = new Label[12];
        private readonly Label lblPresetState;
        private readonly VoiceRoundButton btnCalibrate;
        private readonly VoiceRoundButton btnSaveProfile;
        private readonly VoiceRoundButton btnDeleteProfile;
        private readonly VoiceRoundButton btnPreviewPtt;
        private readonly EqProfileStore profileStore;
        private readonly VoiceAudioEngine engine;
        private readonly PttController pttController;
        private readonly UserPreferences preferences;
        private readonly int inputDevice;
        private readonly int outputDevice;
        private readonly System.Windows.Forms.Timer gainReductionTimer;
        private bool loading;
        private bool closingAfterPreview;
        private CancellationTokenSource previewCts;
        private Task previewTask;
        private VoiceAudioEngine.EqBandSettings[] baseline;
        private VoiceAudioEngine.EqBandSettings[] calibrationBase;

        public EqualizerForm(
            VoiceAudioEngine.EqBandSettings[] settings, string presetName, EqProfileStore profileStore,
            int inputDevice, int outputDevice, VoiceAudioEngine engine,
            PttController pttController, UserPreferences preferences)
        {
            this.profileStore = profileStore;
            this.inputDevice = inputDevice;
            this.outputDevice = outputDevice;
            this.engine = engine;
            this.pttController = pttController;
            this.preferences = preferences;
            gainReductionTimer = new System.Windows.Forms.Timer { Interval = 100 };
            gainReductionTimer.Tick += GainReductionTimer_Tick;
            Text = "12-Band Equalizer";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1000, 740);
            MinimumSize = new Size(920, 700);
            Font = VoiceTheme.Ui;
            BackColor = VoiceTheme.WindowBackground;
            ForeColor = VoiceTheme.TextPrimary;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                BackColor = VoiceTheme.WindowBackground,
                ColumnCount = 1,
                RowCount = 3
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            Controls.Add(layout);

            var presetPanel = new VoiceStripPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                Padding = new Padding(10, 4, 10, 4),
                BottomBorder = true
            };
            var presetLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 6,
                RowCount = 1
            };
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 125));
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 115));
            presetLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            presetLayout.Controls.Add(new Label
            {
                Text = "Preset:",
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleLeft,
                Margin = new Padding(0, 4, 10, 0)
            }, 0, 0);
            comboPresets = new ComboBox
            {
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Ui,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 2, 14, 2)
            };
            comboPresets.Items.AddRange(PresetNames);
            presetLayout.Controls.Add(comboPresets, 1, 0);
            btnCalibrate = new VoiceRoundButton
            {
                Text = "Einmessen",
                Dock = DockStyle.Fill,
                Height = 32,
                Accent = true,
                Font = VoiceTheme.Small,
                Margin = new Padding(0, 2, 8, 2)
            };
            btnCalibrate.Click += BtnCalibrate_Click;
            presetLayout.Controls.Add(btnCalibrate, 2, 0);
            btnSaveProfile = new VoiceRoundButton
            {
                Text = "Profil speichern ...",
                Dock = DockStyle.Fill,
                Height = 32,
                Font = VoiceTheme.Small,
                Margin = new Padding(0, 2, 8, 2)
            };
            btnSaveProfile.Click += BtnSaveProfile_Click;
            presetLayout.Controls.Add(btnSaveProfile, 3, 0);
            btnDeleteProfile = new VoiceRoundButton
            {
                Text = "Profil löschen",
                Dock = DockStyle.Fill,
                Height = 32,
                Font = VoiceTheme.Small,
                Margin = new Padding(0, 2, 10, 2),
                Enabled = false
            };
            btnDeleteProfile.Click += BtnDeleteProfile_Click;
            presetLayout.Controls.Add(btnDeleteProfile, 4, 0);
            lblPresetState = new Label
            {
                AutoSize = true,
                Margin = new Padding(0, 5, 0, 0),
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = Color.Transparent
            };
            presetLayout.Controls.Add(lblPresetState, 5, 0);
            presetPanel.Controls.Add(presetLayout);
            layout.Controls.Add(presetPanel, 0, 0);

            var tableCard = new VoiceCardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 10, 0, 10),
                Padding = new Padding(8)
            };
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 8,
                RowCount = 13,
                CellBorderStyle = TableLayoutPanelCellBorderStyle.Single
            };
            int[] widths = { 65, 60, 170, 170, 65, 65, 65, 150 };
            foreach (int width in widths)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            for (int row = 1; row < 13; row++)
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

            string[] headers = { "Band", "Freq.", "Gain", "Threshold", "Ratio", "Attack ms", "Release ms", "GR (0–60 dB)" };
            for (int column = 0; column < headers.Length; column++)
                table.Controls.Add(new Label
                {
                    Text = headers[column],
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = VoiceTheme.UiBold,
                    ForeColor = VoiceTheme.TextSecondary,
                    BackColor = VoiceTheme.SurfaceAlt,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0)
                }, column, 0);

            for (int band = 0; band < 12; band++)
                AddBandRow(table, band);
            tableCard.Controls.Add(table);
            layout.Controls.Add(tableCard, 0, 1);

            var buttons = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.WindowBackground,
                ColumnCount = 5,
                RowCount = 1,
                Padding = new Padding(0, 6, 0, 0)
            };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            btnPreviewPtt = new VoiceRoundButton
            {
                Text = "PTT einschalten",
                Width = 135,
                Height = 34,
                Accent = true,
                AccentColor = VoiceTheme.Ok
            };
            btnPreviewPtt.MouseDown += BtnPreviewPtt_MouseDown;
            var btnCancel = new VoiceRoundButton
            {
                Text = "Abbruch",
                Width = 110,
                Height = 34,
                DialogResult = DialogResult.Cancel
            };
            var btnDiscard = new VoiceRoundButton
            {
                Text = "Auswahl verwerfen",
                Width = 160,
                Height = 34,
                Margin = new Padding(10, 0, 0, 0)
            };
            var btnApply = new VoiceRoundButton
            {
                Text = "Anwenden",
                Width = 120,
                Height = 34,
                Accent = true,
                Font = VoiceTheme.UiBold,
                Margin = new Padding(10, 0, 0, 0)
            };
            btnCancel.Click += (s, e) => Close();
            btnDiscard.Click += (s, e) =>
            {
                LoadSettings(CreatePreset("Flat (Reset)"));
                comboPresets.SelectedItem = "Flat (Reset)";
                SelectedPreset = "Flat (Reset)";
                DialogResult = DialogResult.OK;
                Close();
            };
            btnApply.Click += (s, e) =>
            {
                SelectedPreset = comboPresets.SelectedItem as string ?? "Flat (Reset)";
                DialogResult = DialogResult.OK;
                Close();
            };
            buttons.Controls.Add(btnPreviewPtt, 1, 0);
            buttons.Controls.Add(btnCancel, 2, 0);
            buttons.Controls.Add(btnDiscard, 3, 0);
            buttons.Controls.Add(btnApply, 4, 0);
            layout.Controls.Add(buttons, 0, 2);
            FormClosing += EqualizerForm_FormClosing;
            FormClosed += (s, e) => gainReductionTimer.Dispose();

            AcceptButton = btnApply;
            CancelButton = btnCancel;
            PopulatePresets();
            SelectedPreset = IsPresetAvailable(presetName) ? presetName : "Flat (Reset)";
            calibrationBase = profileStore.LastCalibrationBase == null
                ? null
                : CloneSettings(profileStore.LastCalibrationBase);
            baseline = CreatePreset(SelectedPreset);
            comboPresets.SelectedIndexChanged += (s, e) =>
            {
                SelectedPreset = comboPresets.SelectedItem as string ?? "Flat (Reset)";
                baseline = CreatePreset(SelectedPreset);
                LoadSettings(baseline);
                UpdateProfileButtons();
            };

            comboPresets.SelectedItem = SelectedPreset;
            LoadSettings(settings);
            VoiceLocalization.Apply(this);
        }

        public string SelectedPreset { get; private set; }
        public event Action<VoiceAudioEngine.EqBandSettings[]> SettingsChanged;

        // Einmess-Basis des Mikrofons (null, solange nicht eingemessen wurde).
        public VoiceAudioEngine.EqBandSettings[] CalibrationBase
        {
            get { return calibrationBase == null ? null : CloneSettings(calibrationBase); }
        }

        public bool HasCalibrationBase
        {
            get { return calibrationBase != null; }
        }

        private async void BtnPreviewPtt_MouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
                return;

            if (previewCts != null)
            {
                btnPreviewPtt.Enabled = false;
                btnPreviewPtt.Text = VoiceLocalization.Translate("PTT wird beendet ...");
                SetPreviewPttState(true);
                previewCts.Cancel();
                return;
            }

            var lifetime = new CancellationTokenSource();
            previewCts = lifetime;
            SetPreviewPttState(true);
            gainReductionTimer.Start();
            previewTask = RunPreviewAsync(lifetime);
            await previewTask;
        }

        private void SetPreviewPttState(bool active)
        {
            btnPreviewPtt.AccentColor = active ? VoiceTheme.Danger : VoiceTheme.Ok;
            if (active)
                btnPreviewPtt.Text = VoiceLocalization.Translate("PTT ausschalten");
        }

        private async Task RunPreviewAsync(CancellationTokenSource lifetime)
        {
            try
            {
                await Task.Run(() => pttController.Activate(preferences));
                lifetime.Token.ThrowIfCancellationRequested();
                await engine.StartRealtimeEq(lifetime.Token, inputDevice, outputDevice);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                    MessageBox.Show(this, VoiceLocalization.Translate("PTT Fehler: ") +
                        VoiceLocalization.Translate(ex.Message), "DXVoiceProcessor",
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
                            VoiceLocalization.Translate(ex.Message), "DXVoiceProcessor",
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                if (ReferenceEquals(previewCts, lifetime))
                {
                    previewCts.Dispose();
                    previewCts = null;
                    previewTask = null;
                }

                gainReductionTimer.Stop();
                ResetGainReductionMeters();
                if (!IsDisposed && !closingAfterPreview)
                {
                    btnPreviewPtt.Enabled = true;
                    SetPreviewPttState(false);
                    btnPreviewPtt.Text = VoiceLocalization.Translate("PTT einschalten");
                }
            }
        }

        private async void EqualizerForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (previewCts == null || closingAfterPreview)
                return;

            e.Cancel = true;
            closingAfterPreview = true;
            Task runningPreview = previewTask;
            previewCts.Cancel();
            if (runningPreview != null)
                await runningPreview;
            if (!IsDisposed)
                BeginInvoke((Action)Close);
        }

        private void PopulatePresets()
        {
            foreach (CustomEqProfile profile in profileStore.Profiles)
                comboPresets.Items.Add(profile.Name);
        }

        private bool IsPresetAvailable(string name)
        {
            return Array.IndexOf(PresetNames, name) >= 0 ||
                profileStore.FindProfile(name) != null;
        }

        private void UpdateProfileButtons()
        {
            if (btnDeleteProfile != null)
                btnDeleteProfile.Enabled = profileStore.FindProfile(SelectedPreset) != null;
        }

        private void BtnSaveProfile_Click(object sender, EventArgs e)
        {
            string defaultName = profileStore.FindProfile(SelectedPreset) == null
                ? string.Empty
                : SelectedPreset;
            string name = PromptForProfileName(this, defaultName);
            if (name == null)
                return;

            name = name.Trim();
            if (name.Length == 0 || name.Length > 40)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Der Profilname muss 1 bis 40 Zeichen lang sein."),
                    VoiceLocalization.Translate("EQ-Profil"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (EqProfileStore.IsBuiltIn(name))
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Dieser Name ist bereits für ein integriertes Preset reserviert."),
                    VoiceLocalization.Translate("EQ-Profil"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            CustomEqProfile existing = profileStore.FindProfile(name);
            if (existing != null && MessageBox.Show(
                this, string.Format(VoiceLocalization.Translate(
                    "Das Profil \"{0}\" existiert bereits. Soll es mit den aktuellen Werten überschrieben werden?"), name),
                VoiceLocalization.Translate("EQ-Profil überschreiben"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            VoiceAudioEngine.EqBandSettings[] settings = Settings;
            try
            {
                profileStore.SaveProfile(name, settings);
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException ||
                ex is System.Text.Json.JsonException || ex is NotSupportedException ||
                ex is ArgumentException || ex is InvalidOperationException)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Das EQ-Profil konnte nicht gespeichert werden.\r\n\r\n") + ex.Message,
                    VoiceLocalization.Translate("EQ-Profil"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!comboPresets.Items.Contains(name))
                comboPresets.Items.Add(name);
            SelectedPreset = name;
            baseline = settings;
            comboPresets.SelectedItem = name;
            UpdatePresetState();
            UpdateProfileButtons();
        }

        private void BtnCalibrate_Click(object sender, EventArgs e)
        {
            int deviceCount;
            try
            {
                deviceCount = NAudio.Wave.WaveIn.DeviceCount;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Mikrofone konnten nicht ermittelt werden.\r\n\r\n") + ex.Message,
                    VoiceLocalization.Translate("Mikrofon einmessen"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (inputDevice < 0 || inputDevice >= deviceCount)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Es ist kein gültiges Mikrofon ausgewählt. Bitte zuerst ein Mikrofon auswählen."),
                    VoiceLocalization.Translate("Mikrofon einmessen"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string inputName;
            try
            {
                inputName = NAudio.Wave.WaveIn.GetCapabilities(inputDevice).ProductName;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Das ausgewählte Mikrofon ist nicht verfügbar.\r\n\r\n") + ex.Message,
                    VoiceLocalization.Translate("Mikrofon einmessen"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            btnCalibrate.Enabled = false;
            try
            {
                VoiceCalibrationResult result;
                // Immer von der neutralen Kurve aus messen, damit die Einmess-Basis nur das
                // Mikrofon beschreibt und nicht zusätzlich das aktuell gewählte Preset enthält.
                VoiceAudioEngine.EqBandSettings[] neutralSettings =
                    CreatePresetSettings("Flat (Reset)");
                using (var capture = new VoiceCalibrationCaptureForm(
                    inputDevice, inputName, neutralSettings))
                {
                    if (capture.ShowDialog(this) != DialogResult.OK)
                        return;
                    result = capture.Calibration;
                }

                using (var preview = new VoiceCalibrationPreviewForm(result, neutralSettings))
                {
                    if (preview.ShowDialog(this) != DialogResult.OK)
                        return;
                    calibrationBase = CloneSettings(preview.SuggestedSettings);
                    baseline = CreatePreset(SelectedPreset);
                    LoadSettings(baseline);
                    UpdatePresetState();
                    UpdateProfileButtons();
                }
            }
            finally
            {
                if (!IsDisposed)
                    btnCalibrate.Enabled = true;
            }
        }

        private void BtnDeleteProfile_Click(object sender, EventArgs e)
        {
            CustomEqProfile profile = profileStore.FindProfile(SelectedPreset);
            if (profile == null)
                return;
            if (MessageBox.Show(this,
                string.Format(VoiceLocalization.Translate(
                    "Das eigene Profil \"{0}\" dauerhaft löschen und auf „Flat (Reset)“ wechseln?"), profile.Name),
                VoiceLocalization.Translate("EQ-Profil löschen"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            try
            {
                profileStore.DeleteProfile(profile.Name);
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException ||
                ex is System.Text.Json.JsonException || ex is NotSupportedException ||
                ex is InvalidOperationException)
            {
                MessageBox.Show(this, VoiceLocalization.Translate("Das EQ-Profil konnte nicht gelöscht werden.\r\n\r\n") + ex.Message,
                    VoiceLocalization.Translate("EQ-Profil"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            comboPresets.Items.Remove(profile.Name);
            SelectedPreset = "Flat (Reset)";
            comboPresets.SelectedItem = SelectedPreset;
            baseline = CreatePreset(SelectedPreset);
            LoadSettings(baseline);
            UpdateProfileButtons();
        }

        private static string PromptForProfileName(IWin32Window owner, string initialName)
        {
            using (var dialog = new Form())
            using (var nameInput = new TextBox())
            using (var saveButton = new VoiceRoundButton())
            using (var cancelButton = new VoiceRoundButton())
            using (var layout = new TableLayoutPanel())
            using (var buttons = new FlowLayoutPanel())
            {
                dialog.Text = "EQ-Profil speichern";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.ClientSize = new Size(420, 150);
                dialog.MinimizeBox = false;
                dialog.MaximizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.Font = VoiceTheme.Ui;
                dialog.BackColor = VoiceTheme.WindowBackground;

                layout.Dock = DockStyle.Fill;
                layout.Padding = new Padding(14);
                layout.BackColor = VoiceTheme.WindowBackground;
                layout.ColumnCount = 1;
                layout.RowCount = 3;
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.Controls.Add(new Label
                {
                    Text = "Name des eigenen EQ-Profils (max. 40 Zeichen):",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft,
                    ForeColor = VoiceTheme.TextPrimary,
                    BackColor = Color.Transparent
                }, 0, 0);
                nameInput.Dock = DockStyle.Fill;
                nameInput.MaxLength = 40;
                nameInput.Text = initialName;
                layout.Controls.Add(nameInput, 0, 1);
                buttons.Dock = DockStyle.Fill;
                buttons.FlowDirection = FlowDirection.RightToLeft;
                buttons.WrapContents = false;
                buttons.Padding = new Padding(0, 8, 0, 0);
                saveButton.Text = "Speichern";
                saveButton.Width = 110;
                saveButton.Accent = true;
                saveButton.DialogResult = DialogResult.OK;
                cancelButton.Text = "Abbrechen";
                cancelButton.Width = 110;
                cancelButton.DialogResult = DialogResult.Cancel;
                buttons.Controls.Add(saveButton);
                buttons.Controls.Add(cancelButton);
                layout.Controls.Add(buttons, 0, 2);
                dialog.Controls.Add(layout);
                dialog.AcceptButton = saveButton;
                dialog.CancelButton = cancelButton;
                VoiceLocalization.Apply(dialog);
                return dialog.ShowDialog(owner) == DialogResult.OK ? nameInput.Text : null;
            }
        }

        public VoiceAudioEngine.EqBandSettings[] Settings
        {
            get
            {
                var result = new VoiceAudioEngine.EqBandSettings[12];
                for (int band = 0; band < 12; band++)
                {
                    result[band] = new VoiceAudioEngine.EqBandSettings
                    {
                        Frequency = Frequencies[band],
                        GainDb = gainSliders[band].Value / 10f,
                        ThresholdDb = thresholdSliders[band].Value / 10f,
                        Ratio = (float)ratioInputs[band].Value,
                        AttackMs = (int)attackInputs[band].Value,
                        ReleaseMs = (int)releaseInputs[band].Value
                    };
                }
                return result;
            }
        }

        public bool IsModified
        {
            get
            {
                var settings = Settings;
                for (int band = 0; band < settings.Length; band++)
                {
                    if (Math.Abs(settings[band].GainDb - baseline[band].GainDb) > 0.05f ||
                        Math.Abs(settings[band].ThresholdDb - baseline[band].ThresholdDb) > 0.05f ||
                        Math.Abs(settings[band].Ratio - baseline[band].Ratio) > 0.05f ||
                        settings[band].AttackMs != baseline[band].AttackMs ||
                        settings[band].ReleaseMs != baseline[band].ReleaseMs)
                        return true;
                }
                return false;
            }
        }

        private void AddBandRow(TableLayoutPanel table, int band)
        {
            table.Controls.Add(new Label
            {
                Text = VoiceLocalization.Translate("Band ") + (band + 1),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = VoiceTheme.Surface
            }, 0, band + 1);
            table.Controls.Add(new Label
            {
                Text = Frequencies[band].ToString("0") + " Hz",
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = VoiceTheme.Surface
            }, 1, band + 1);

            gainSliders[band] = CreateSlider(-240, 120);
            gainValues[band] = new Label
            {
                Width = 45,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = VoiceTheme.Surface
            };
            table.Controls.Add(CreateSliderPanel(gainSliders[band], gainValues[band]), 2, band + 1);

            thresholdSliders[band] = CreateSlider(-600, 0);
            thresholdValues[band] = new Label
            {
                Width = 45,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = VoiceTheme.Surface
            };
            table.Controls.Add(CreateSliderPanel(thresholdSliders[band], thresholdValues[band]), 3, band + 1);

            ratioInputs[band] = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 30,
                Value = 3,
                DecimalPlaces = 1,
                Increment = 0.5m,
                Width = 70,
                Anchor = AnchorStyles.None,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary
            };
            attackInputs[band] = new NumericUpDown
            {
                Minimum = 1,
                Maximum = 300,
                Value = 10,
                Width = 70,
                Anchor = AnchorStyles.None,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary
            };
            releaseInputs[band] = new NumericUpDown
            {
                Minimum = 10,
                Maximum = 2000,
                Value = 100,
                Width = 70,
                Anchor = AnchorStyles.None,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary
            };
            table.Controls.Add(ratioInputs[band], 4, band + 1);
            table.Controls.Add(attackInputs[band], 5, band + 1);
            table.Controls.Add(releaseInputs[band], 6, band + 1);
            gainReductionMeters[band] = new ProgressBar
            {
                Minimum = 0,
                Maximum = 600,
                Style = ProgressBarStyle.Continuous,
                Margin = new Padding(6, 12, 4, 12)
            };
            gainReductionValues[band] = new Label
            {
                Width = 42,
                Text = "–",
                TextAlign = ContentAlignment.MiddleRight,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = VoiceTheme.Surface
            };
            var meterPanel = new Panel { Dock = DockStyle.Fill };
            gainReductionMeters[band].Left = 2;
            gainReductionMeters[band].Top = 13;
            gainReductionMeters[band].Width = 96;
            gainReductionValues[band].Left = 100;
            gainReductionValues[band].Top = 10;
            meterPanel.Controls.Add(gainReductionMeters[band]);
            meterPanel.Controls.Add(gainReductionValues[band]);
            table.Controls.Add(meterPanel, 7, band + 1);

            gainSliders[band].ValueChanged += (s, e) => UpdateLabels(band);
            thresholdSliders[band].ValueChanged += (s, e) => UpdateLabels(band);
            ratioInputs[band].ValueChanged += (s, e) => NotifySettingsChanged();
            attackInputs[band].ValueChanged += (s, e) => NotifySettingsChanged();
            releaseInputs[band].ValueChanged += (s, e) => NotifySettingsChanged();
        }

        private static TrackBar CreateSlider(int minimum, int maximum)
        {
            return new TrackBar
            {
                Minimum = minimum,
                Maximum = maximum,
                TickFrequency = 20,
                Width = 120,
                Height = 42,
                Margin = new Padding(0)
            };
        }

        private static Panel CreateSliderPanel(TrackBar slider, Label value)
        {
            var panel = new Panel { Dock = DockStyle.Fill };
            slider.Left = 0;
            slider.Top = 1;
            value.Left = 120;
            value.Top = 8;
            panel.Controls.Add(slider);
            panel.Controls.Add(value);
            return panel;
        }

        private void GainReductionTimer_Tick(object sender, EventArgs e)
        {
            float[] reductions = engine.GetRealtimeGainReduction();
            for (int band = 0; band < reductions.Length; band++)
            {
                float reduction = Math.Max(0f, Math.Min(60f, reductions[band]));
                gainReductionMeters[band].Value = (int)Math.Round(reduction * 10f);
                gainReductionValues[band].Text = reduction.ToString("0.0") + " dB";
            }
        }

        private void ResetGainReductionMeters()
        {
            foreach (ProgressBar meter in gainReductionMeters)
                meter.Value = 0;
            foreach (Label value in gainReductionValues)
                value.Text = "–";
        }

        private void LoadSettings(VoiceAudioEngine.EqBandSettings[] settings)
        {
            loading = true;
            for (int band = 0; band < 12; band++)
            {
                var setting = settings[band];
                gainSliders[band].Value = Clamp((int)Math.Round(setting.GainDb * 10f), -240, 120);
                thresholdSliders[band].Value = Clamp((int)Math.Round(setting.ThresholdDb * 10f), -600, 0);
                ratioInputs[band].Value = Clamp((decimal)setting.Ratio, 1m, 30m);
                attackInputs[band].Value = Clamp(setting.AttackMs, 1, 300);
                releaseInputs[band].Value = Clamp(setting.ReleaseMs, 10, 2000);
                UpdateLabels(band);
            }
            loading = false;
            UpdatePresetState();
            NotifySettingsChanged();
        }

        private void UpdateLabels(int band)
        {
            gainValues[band].Text = (gainSliders[band].Value / 10f).ToString("+0.0;-0.0;0.0") + " dB";
            thresholdValues[band].Text = (thresholdSliders[band].Value / 10f).ToString("0.0") + " dB";
            UpdatePresetState();
            NotifySettingsChanged();
        }

        private void NotifySettingsChanged()
        {
            if (!loading)
                SettingsChanged?.Invoke(Settings);
        }

        private void UpdatePresetState()
        {
            if (!loading && lblPresetState != null)
                lblPresetState.Text = VoiceLocalization.Translate(
                    IsModified ? "Preset geändert" : "Preset unverändert") +
                    (HasCalibrationBase
                        ? " · " + VoiceLocalization.Translate("Einmessung als Basis")
                        : string.Empty);
        }

        private static int Clamp(int value, int minimum, int maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static decimal Clamp(decimal value, decimal minimum, decimal maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        internal static VoiceAudioEngine.EqBandSettings[] CreatePresetSettings(string name)
        {
            var settings = new VoiceAudioEngine.EqBandSettings[12];
            for (int band = 0; band < settings.Length; band++)
            {
                settings[band] = new VoiceAudioEngine.EqBandSettings
                {
                    Frequency = Frequencies[band],
                    GainDb = 0f,
                    ThresholdDb = -12f,
                    Ratio = 3f,
                    AttackMs = 10,
                    ReleaseMs = 100
                };
            }

            switch (name)
            {
                case "Shure SM7B Style":
                    SetBand(settings, 0, 3f, -12f, 3f, 10, 100);
                    SetBand(settings, 3, -2f, -12f, 3f, 10, 100);
                    SetBand(settings, 9, 3f, -10f, 3f, 15, 120);
                    SetBand(settings, 10, 2f, -10f, 3f, 15, 120);
                    break;
                case "Electro-Voice RE20":
                    SetBand(settings, 0, 0f, -12f, 2f, 15, 120);
                    SetBand(settings, 9, 2f, -12f, 2f, 15, 120);
                    SetBand(settings, 11, -2f, -12f, 2f, 20, 150);
                    break;
                case "Heil Sound PR40":
                    SetBand(settings, 0, 4f, -10f, 4f, 15, 120);
                    SetBand(settings, 9, 2f, -8f, 3f, 10, 100);
                    SetBand(settings, 11, 3f, -8f, 3f, 10, 100);
                    break;
                case "Shure 55 Unidyne":
                    SetBand(settings, 0, -2f, -12f, 3f, 10, 100);
                    SetBand(settings, 5, 2f, -12f, 3f, 15, 120);
                    SetBand(settings, 7, 3f, -12f, 3f, 15, 120);
                    SetBand(settings, 11, -3f, -12f, 2f, 20, 150);
                    break;
                case "Heil Sound PR781":
                    SetBand(settings, 0, -4f, -12f, 3f, 10, 100);
                    SetBand(settings, 2, -2f, -12f, 3f, 10, 100);
                    SetBand(settings, 8, 4f, -10f, 3f, 15, 120);
                    SetBand(settings, 9, 5f, -10f, 3f, 15, 120);
                    SetBand(settings, 10, 3f, -10f, 3f, 15, 120);
                    SetBand(settings, 11, -2f, -12f, 2f, 20, 150);
                    break;
                case "Flat (Reset)":
                    for (int band = 0; band < settings.Length; band++)
                        SetBand(settings, band, 0f, -12f, 3f, 10, 100);
                    break;
            }

            return settings;
        }

        private VoiceAudioEngine.EqBandSettings[] CreatePreset(string name)
        {
            CustomEqProfile profile = profileStore.FindProfile(name);
            if (profile != null)
                return CloneSettings(profile.Settings);
            return CombineWithBase(CreatePresetSettings(name), calibrationBase);
        }

        // Die integrierten Mikrofon-Presets beschreiben die Abweichung eines Zielmikrofons
        // von einer neutralen Kurve ("Flat (Reset)" = Bezug). Auf die Einmess-Basis werden
        // genau diese Abweichungen addiert (bzw. bei negativen Werten subtrahiert).
        // Ohne Einmessung (baseSettings == null) bleibt das Preset unverändert.
        internal static VoiceAudioEngine.EqBandSettings[] CombineWithBase(
            VoiceAudioEngine.EqBandSettings[] presetSettings,
            VoiceAudioEngine.EqBandSettings[] baseSettings)
        {
            VoiceAudioEngine.EqBandSettings[] result = CloneSettings(presetSettings);
            if (baseSettings == null)
                return result;

            VoiceAudioEngine.EqBandSettings[] neutral = CreatePresetSettings("Flat (Reset)");
            for (int band = 0; band < result.Length; band++)
            {
                var measured = baseSettings[band];
                var target = result[band];
                var reference = neutral[band];
                result[band] = new VoiceAudioEngine.EqBandSettings
                {
                    Frequency = Frequencies[band],
                    GainDb = Round1(Clamp(
                        measured.GainDb + (target.GainDb - reference.GainDb), -24f, 12f)),
                    ThresholdDb = Round1(Clamp(
                        measured.ThresholdDb + (target.ThresholdDb - reference.ThresholdDb), -60f, 0f)),
                    Ratio = Round1(Clamp(
                        measured.Ratio + (target.Ratio - reference.Ratio), 1f, 30f)),
                    AttackMs = (int)Clamp(
                        measured.AttackMs + (target.AttackMs - reference.AttackMs), 1, 300),
                    ReleaseMs = (int)Clamp(
                        measured.ReleaseMs + (target.ReleaseMs - reference.ReleaseMs), 10, 2000)
                };
            }
            return result;
        }

        internal static VoiceAudioEngine.EqBandSettings[] CloneSettings(
            VoiceAudioEngine.EqBandSettings[] settings)
        {
            return settings.Select(band => new VoiceAudioEngine.EqBandSettings
            {
                Frequency = band.Frequency,
                GainDb = band.GainDb,
                ThresholdDb = band.ThresholdDb,
                Ratio = band.Ratio,
                AttackMs = band.AttackMs,
                ReleaseMs = band.ReleaseMs
            }).ToArray();
        }

        private static float Clamp(float value, float minimum, float maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }

        private static float Round1(float value)
        {
            return (float)Math.Round(value, 1, MidpointRounding.AwayFromZero);
        }

        private static void SetBand(VoiceAudioEngine.EqBandSettings[] settings, int band, float gain,
            float threshold, float ratio, int attack, int release)
        {
            settings[band].GainDb = gain;
            settings[band].ThresholdDb = threshold;
            settings[band].Ratio = ratio;
            settings[band].AttackMs = attack;
            settings[band].ReleaseMs = release;
        }
    }
}
