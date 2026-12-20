// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using NAudio.Dsp;
using NAudio.Wave;

namespace DXVoiceProcessor
{
    internal sealed class VoiceCalibrationResult
    {
        public VoiceAudioEngine.EqBandSettings[] SuggestedSettings { get; set; }
        public float[] BandLevelsDb { get; set; }
        public double SpeechLevelDb { get; set; }
        public double NoiseFloorDb { get; set; }
        public double ClippingPercent { get; set; }
        public int SpeechSeconds { get; set; }
        public string Warning { get; set; }
    }

    internal static class VoiceCalibration
    {
        private static readonly float[] Frequencies =
            { 90f, 150f, 220f, 300f, 430f, 600f, 850f, 1200f, 1700f, 2400f, 3300f, 4700f };
        private const int SampleRate = 44100;
        private const int FrameSize = SampleRate / 50;
        private const double MinimumSpeechThresholdDb = -60d;
        private const double SpeechThresholdAboveNoiseDb = 6d;
        private const int MinimumSpeechFrames = 30;

        public static async Task<float[]> CaptureAsync(
            int deviceIndex, CancellationToken cancellationToken, IProgress<int> progress)
        {
            if (deviceIndex < 0 || deviceIndex >= WaveIn.DeviceCount)
                throw new InvalidOperationException("Bitte zuerst ein gültiges Mikrofon auswählen.");

            var input = new WaveInEvent
            {
                DeviceNumber = deviceIndex,
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 100
            };
            var samples = new List<float>(SampleRate * 8);
            var stopped = new TaskCompletionSource<bool>();
            Exception recordingError = null;
            bool recordingStarted = false;
            object samplesLock = new object();
            input.DataAvailable += (sender, args) =>
            {
                lock (samplesLock)
                {
                    for (int i = 0; i + 1 < args.BytesRecorded; i += 2)
                        samples.Add(BitConverter.ToInt16(args.Buffer, i) / 32768f);
                }
            };
            input.RecordingStopped += (sender, args) =>
            {
                recordingError = args.Exception;
                stopped.TrySetResult(true);
            };

            try
            {
                input.StartRecording();
                recordingStarted = true;
                for (int elapsed = 0; elapsed < 8000; elapsed += 100)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (progress != null)
                        progress.Report(Math.Min(8, elapsed / 1000));

                    Task delay = Task.Delay(100, cancellationToken);
                    Task completed = await Task.WhenAny(delay, stopped.Task);
                    if (completed == stopped.Task)
                    {
                        if (recordingError != null)
                            throw new InvalidOperationException(
                                "Die Mikrofonaufnahme wurde unterbrochen: " + recordingError.Message,
                                recordingError);
                        throw new InvalidOperationException(
                            "Die Mikrofonaufnahme wurde vorzeitig beendet. Bitte Mikrofonzugriff prüfen.");
                    }
                    await delay;
                }

                if (progress != null)
                    progress.Report(8);
                lock (samplesLock)
                    return samples.ToArray();
            }
            finally
            {
                try
                {
                    if (recordingStarted)
                        input.StopRecording();
                }
                finally
                {
                    input.Dispose();
                }
            }
        }

        public static VoiceCalibrationResult Analyze(
            float[] samples, VoiceAudioEngine.EqBandSettings[] currentSettings)
        {
            if (samples == null || samples.Length < SampleRate * 2)
                throw new InvalidOperationException(
                    "Es wurden zu wenige Audiodaten aufgenommen. Bitte die Einmessung erneut starten.");
            if (currentSettings == null || currentSettings.Length != 12)
                throw new InvalidOperationException("Die aktuellen EQ-Werte sind ungültig.");

            int frameCount = (samples.Length + FrameSize - 1) / FrameSize;
            var frameRms = new double[frameCount];
            long clippedSamples = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float sample = samples[i];
                if (float.IsNaN(sample) || float.IsInfinity(sample))
                    throw new InvalidOperationException("Die Mikrofonaufnahme enthält ungültige Audiodaten.");
                if (Math.Abs(sample) >= 0.985f)
                    clippedSamples++;
            }

            for (int frame = 0; frame < frameCount; frame++)
                frameRms[frame] = CalculateRms(samples, frame * FrameSize,
                    Math.Min(FrameSize, samples.Length - frame * FrameSize));

            double[] sortedLevels = frameRms
                .Select(level => 20d * Math.Log10(level + 1e-9))
                .OrderBy(level => level)
                .ToArray();
            double noiseFloorDb = sortedLevels[(int)Math.Floor((sortedLevels.Length - 1) * 0.2)];
            double speechThresholdDb = Math.Max(
                MinimumSpeechThresholdDb, noiseFloorDb + SpeechThresholdAboveNoiseDb);
            var speechFrames = new bool[frameCount];
            int speechFrameCount = 0;
            double speechPower = 0;
            for (int frame = 0; frame < frameCount; frame++)
            {
                double levelDb = 20d * Math.Log10(frameRms[frame] + 1e-9);
                if (levelDb >= speechThresholdDb)
                {
                    speechFrames[frame] = true;
                    speechFrameCount++;
                    speechPower += frameRms[frame] * frameRms[frame];
                }
            }
            if (speechFrameCount < MinimumSpeechFrames)
                return null;

            double speechLevelDb = 10d * Math.Log10(speechPower / speechFrameCount + 1e-12);
            double clippingPercent = clippedSamples * 100d / samples.Length;
            if (clippingPercent > 1d)
                throw new InvalidOperationException(string.Format(
                    VoiceLocalization.Translate("Die Aufnahme ist stark übersteuert ({0:0.0}% der Samples clippen). Mikrofonpegel senken und erneut einmessen."),
                    clippingPercent));

            var bandRms = new double[12];
            var bandPeak = new double[12];
            var filters = Frequencies.Select(frequency =>
                BiQuadFilter.BandPassFilterConstantPeakGain(SampleRate, frequency, 1.4f)).ToArray();
            var bandPower = new double[12];
            long speechSampleCount = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                int frame = i / FrameSize;
                if (!speechFrames[frame])
                {
                    for (int band = 0; band < filters.Length; band++)
                        filters[band].Transform(samples[i]);
                    continue;
                }

                speechSampleCount++;
                for (int band = 0; band < filters.Length; band++)
                {
                    float filtered = filters[band].Transform(samples[i]);
                    bandPower[band] += filtered * filtered;
                    bandPeak[band] = Math.Max(bandPeak[band], Math.Abs(filtered));
                }
            }

            var bandLevelsDb = new float[12];
            var bandCrestsDb = new double[12];
            for (int band = 0; band < bandLevelsDb.Length; band++)
            {
                bandRms[band] = Math.Sqrt(bandPower[band] / Math.Max(1, speechSampleCount));
                bandLevelsDb[band] = (float)(20d * Math.Log10(bandRms[band] + 1e-9));
                bandCrestsDb[band] = 20d * Math.Log10(bandPeak[band] + 1e-9) - bandLevelsDb[band];
            }

            double sortedSpeechLevel = bandLevelsDb.OrderBy(value => value).ElementAt(6);
            double[] rawCorrection = bandLevelsDb
                .Select(level => Clamp((sortedSpeechLevel - level) * 0.35d, -3d, 3d))
                .ToArray();
            var smoothedCorrection = new double[12];
            for (int band = 0; band < smoothedCorrection.Length; band++)
            {
                double previous = rawCorrection[Math.Max(0, band - 1)];
                double next = rawCorrection[Math.Min(11, band + 1)];
                smoothedCorrection[band] = Clamp(
                    previous * 0.25d + rawCorrection[band] * 0.5d + next * 0.25d, -3d, 3d);
            }

            var suggested = new VoiceAudioEngine.EqBandSettings[12];
            for (int band = 0; band < suggested.Length; band++)
            {
                VoiceAudioEngine.EqBandSettings current = currentSettings[band];
                double correction = smoothedCorrection[band];
                double thresholdTarget = bandLevelsDb[band] + 12d;
                double thresholdDelta = Clamp(thresholdTarget - current.ThresholdDb, -2d, 2d);
                float ratioTarget = bandCrestsDb[band] > 14d
                    ? Math.Min(4f, current.Ratio + 0.5f)
                    : bandCrestsDb[band] < 8d
                        ? Math.Max(2f, current.Ratio - 0.5f)
                        : current.Ratio;

                suggested[band] = new VoiceAudioEngine.EqBandSettings
                {
                    Frequency = current.Frequency,
                    GainDb = (float)Clamp(current.GainDb + correction, -24d, 12d),
                    ThresholdDb = (float)Clamp(current.ThresholdDb + thresholdDelta, -60d, 0d),
                    Ratio = (float)Clamp(current.Ratio + (ratioTarget - current.Ratio) * 0.35d, 1d, 30d),
                    AttackMs = current.AttackMs,
                    ReleaseMs = current.ReleaseMs
                };
            }

            var warnings = new List<string>();
            double signalToNoiseDb = speechLevelDb - noiseFloorDb;
            if (noiseFloorDb > -38d || signalToNoiseDb < 18d)
                warnings.Add(string.Format(
                    VoiceLocalization.Translate("Erhöhtes Hintergrundrauschen erkannt (Rauschboden {0:0} dBFS, Sprachabstand {1:0} dB). Ruhigere Umgebung oder höheren Mikrofonabstand prüfen."),
                    noiseFloorDb, signalToNoiseDb));
            if (clippingPercent > 0.1d)
                warnings.Add(string.Format(
                    VoiceLocalization.Translate("Leichte Übersteuerung erkannt ({0:0.00}%); der EQ-Vorschlag wurde begrenzt."),
                    clippingPercent));

            return new VoiceCalibrationResult
            {
                SuggestedSettings = suggested,
                BandLevelsDb = bandLevelsDb,
                SpeechLevelDb = speechLevelDb,
                NoiseFloorDb = noiseFloorDb,
                ClippingPercent = clippingPercent,
                SpeechSeconds = (int)Math.Round(speechFrameCount / 50d),
                Warning = string.Join(Environment.NewLine, warnings.ToArray())
            };
        }

        private static double CalculateRms(float[] samples, int offset, int count)
        {
            if (count <= 0)
                return 0;
            double power = 0;
            for (int i = 0; i < count; i++)
                power += samples[offset + i] * samples[offset + i];
            return Math.Sqrt(power / count);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            return Math.Max(minimum, Math.Min(maximum, value));
        }
    }

    internal sealed class VoiceCalibrationCaptureForm : Form
    {
        private readonly int inputDevice;
        private readonly VoiceAudioEngine.EqBandSettings[] currentSettings;
        private readonly Label status;
        private readonly VoiceRoundButton startButton;
        private readonly VoiceRoundButton cancelButton;
        private CancellationTokenSource cancellation;

        public VoiceCalibrationCaptureForm(
            int inputDevice, string inputName, VoiceAudioEngine.EqBandSettings[] currentSettings)
        {
            this.inputDevice = inputDevice;
            this.currentSettings = CloneSettings(currentSettings);
            Text = "Mikrofon einmessen";
            ClientSize = new Size(560, 330);
            MinimumSize = new Size(560, 330);
            MaximumSize = new Size(560, 330);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = VoiceTheme.Ui;
            BackColor = VoiceTheme.WindowBackground;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18),
                BackColor = VoiceTheme.WindowBackground,
                ColumnCount = 1,
                RowCount = 4
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(new Label
            {
                Text = VoiceLocalization.Translate("Bitte diesen Text in normaler Sprechlautstärke vorlesen:"),
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            var promptCard = new VoiceCardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 0, 8),
                Padding = new Padding(14)
            };
            promptCard.Controls.Add(new Label
            {
                Text = "Guten Abend, hier ist meine Stimme. Ich spreche ruhig und deutlich. In diesem kurzen Test lese ich einen Satz und zähle von eins bis fünf.",
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Ui,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            });
            layout.Controls.Add(promptCard, 0, 1);
            status = new Label
            {
                Text = string.Format(VoiceLocalization.Translate("Mikrofon: {0}. Aufnahme dauert etwa 8 Sekunden."),
                    inputName ?? VoiceLocalization.Translate("nicht verfügbar")),
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Small,
                ForeColor = VoiceTheme.TextSecondary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            };
            layout.Controls.Add(status, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0)
            };
            startButton = new VoiceRoundButton
            {
                Text = "Aufnahme starten",
                Width = 145,
                Accent = true,
                Font = VoiceTheme.UiBold
            };
            startButton.Click += StartButton_Click;
            cancelButton = new VoiceRoundButton
            {
                Text = "Abbrechen",
                Width = 110,
                Margin = new Padding(0, 0, 8, 0)
            };
            cancelButton.Click += (sender, args) =>
            {
                cancellation?.Cancel();
                DialogResult = DialogResult.Cancel;
                Close();
            };
            buttons.Controls.Add(startButton);
            buttons.Controls.Add(cancelButton);
            layout.Controls.Add(buttons, 0, 3);
            Controls.Add(layout);
            VoiceLocalization.Apply(this);
        }

        public VoiceCalibrationResult Calibration { get; private set; }

        private async void StartButton_Click(object sender, EventArgs e)
        {
            startButton.Enabled = false;
            cancellation = new CancellationTokenSource();
            try
            {
                var progress = new Progress<int>(seconds =>
                {
                    if (!IsDisposed)
                        status.Text = string.Format(VoiceLocalization.Translate(
                            "Aufnahme läuft – noch etwa {0} Sekunden. Bitte weiter vorlesen."), 8 - seconds);
                });
                float[] samples = await VoiceCalibration.CaptureAsync(
                    inputDevice, cancellation.Token, progress);
                Calibration = await Task.Run(() => VoiceCalibration.Analyze(samples, currentSettings));
                if (Calibration == null)
                {
                    string message = VoiceLocalization.Translate(
                        "Es wurde keine ausreichende Sprache erkannt. Bitte den Satz vollständig und in normaler Lautstärke vorlesen und den Mikrofonpegel prüfen.");
                    MessageBox.Show(this, message, VoiceLocalization.Translate("Mikrofon einmessen"),
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    status.Text = VoiceLocalization.Translate("Keine Sprache erkannt. Sie können die Einmessung erneut starten.");
                    startButton.Enabled = true;
                    return;
                }

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed)
                {
                    status.Text = VoiceLocalization.Translate("Einmessung abgebrochen.");
                    startButton.Enabled = true;
                }
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    MessageBox.Show(this, VoiceLocalization.Translate(ex.Message),
                        VoiceLocalization.Translate("Mikrofon einmessen"),
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    status.Text = VoiceLocalization.Translate("Einmessung fehlgeschlagen. Sie können es erneut versuchen.");
                    startButton.Enabled = true;
                }
            }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
            }
        }

        private static VoiceAudioEngine.EqBandSettings[] CloneSettings(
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

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            cancellation?.Cancel();
            base.OnFormClosing(e);
        }
    }

    internal sealed class VoiceCalibrationPreviewForm : Form
    {
        public VoiceCalibrationPreviewForm(
            VoiceCalibrationResult result, VoiceAudioEngine.EqBandSettings[] currentSettings)
        {
            Text = "Einmessung – EQ-Vorschlag";
            ClientSize = new Size(620, 670);
            MinimumSize = new Size(620, 670);
            MaximumSize = new Size(620, 670);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = VoiceTheme.Ui;
            BackColor = VoiceTheme.WindowBackground;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14),
                BackColor = VoiceTheme.WindowBackground,
                ColumnCount = 1,
                RowCount = 4
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.Controls.Add(new Label
            {
                Text = string.Format(
                    VoiceLocalization.Translate("Sprachpegel {0:0} dBFS  ·  Rauschen {1:0} dBFS  ·  Sprache {2} s  ·  Clipping {3:0.00}%"),
                    result.SpeechLevelDb, result.NoiseFloorDb, result.SpeechSeconds, result.ClippingPercent),
                Dock = DockStyle.Fill,
                Font = VoiceTheme.UiBold,
                ForeColor = VoiceTheme.TextPrimary,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 0);

            var card = new VoiceCardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 0, 8),
                Padding = new Padding(8)
            };
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                BackColor = VoiceTheme.Surface,
                ColumnCount = 5,
                RowCount = 13,
                CellBorderStyle = TableLayoutPanelCellBorderStyle.Single
            };
            int[] widths = { 95, 105, 95, 95, 165 };
            foreach (int width in widths)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            for (int i = 0; i < 13; i++)
                table.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            string[] headings = { "Band", "Pegel", "Gain neutral", "Gain Basis", "Kompressor" };
            for (int column = 0; column < headings.Length; column++)
                table.Controls.Add(MakeCell(headings[column], true), column, 0);

            for (int band = 0; band < 12; band++)
            {
                table.Controls.Add(MakeCell(VoiceLocalization.Translate("Band ") + (band + 1), false), 0, band + 1);
                table.Controls.Add(MakeCell(result.BandLevelsDb[band].ToString("0.0") + " dB", false), 1, band + 1);
                table.Controls.Add(MakeCell(currentSettings[band].GainDb.ToString("+0.0;-0.0;0.0"), false), 2, band + 1);
                table.Controls.Add(MakeCell(result.SuggestedSettings[band].GainDb.ToString("+0.0;-0.0;0.0"), false), 3, band + 1);
                table.Controls.Add(MakeCell(
                    result.SuggestedSettings[band].ThresholdDb.ToString("0") + " dB / " +
                    result.SuggestedSettings[band].Ratio.ToString("0.0") + ":1", false), 4, band + 1);
            }
            card.Controls.Add(table);
            layout.Controls.Add(card, 0, 1);

            layout.Controls.Add(new Label
            {
                Text = string.IsNullOrEmpty(result.Warning)
                    ? VoiceLocalization.Translate("Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons. Mikrofon-Presets werden auf diese Basis addiert; erst „Anwenden“ ändert den aktiven EQ.")
                    : result.Warning + Environment.NewLine +
                        VoiceLocalization.Translate("Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons; Presets werden darauf addiert. Erst „Anwenden“ ändert den aktiven EQ."),
                Dock = DockStyle.Fill,
                Font = VoiceTheme.Small,
                ForeColor = string.IsNullOrEmpty(result.Warning) ? VoiceTheme.TextSecondary : VoiceTheme.Warning,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 2);

            var buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 6, 0, 0)
            };
            var accept = new VoiceRoundButton
            {
                Text = "Vorschlag übernehmen",
                Width = 170,
                Accent = true,
                Font = VoiceTheme.UiBold
            };
            accept.DialogResult = DialogResult.OK;
            var discard = new VoiceRoundButton
            {
                Text = "Verwerfen",
                Width = 110,
                Margin = new Padding(0, 0, 8, 0),
                DialogResult = DialogResult.Cancel
            };
            buttons.Controls.Add(accept);
            buttons.Controls.Add(discard);
            layout.Controls.Add(buttons, 0, 3);
            Controls.Add(layout);
            VoiceLocalization.Apply(this);
            AcceptButton = accept;
            CancelButton = discard;
            SuggestedSettings = CloneSettings(result.SuggestedSettings);
        }

        public VoiceAudioEngine.EqBandSettings[] SuggestedSettings { get; private set; }

        private static Label MakeCell(string text, bool heading)
        {
            return new Label
            {
                Text = text,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = heading ? VoiceTheme.UiBold : VoiceTheme.Small,
                ForeColor = heading ? VoiceTheme.TextSecondary : VoiceTheme.TextPrimary,
                BackColor = heading ? VoiceTheme.SurfaceAlt : VoiceTheme.Surface,
                Margin = new Padding(0)
            };
        }

        private static VoiceAudioEngine.EqBandSettings[] CloneSettings(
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
    }
}
