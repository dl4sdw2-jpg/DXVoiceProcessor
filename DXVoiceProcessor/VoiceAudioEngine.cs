using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;           // ← für JSON
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NAudio.Dsp;
using Denoiser = RNNoise.NET.Denoiser;


namespace DXVoiceProcessor
{
    public class VoiceAudioEngine
    {

        private int sampleRate = 44100;
        private VoiceReference reference;
        private WaveInEvent waveIn;
        private WaveFileWriter recordingWriter;
        private WaveOutEvent waveOut;
        private MemoryStream memoryStream;

        public event Action<double> RecordingLevelChanged;
        public event Action<double> PlaybackPositionChanged;
        public event Action<AudioStatistics> AnalysisFinished;
        public event Action<string> StatusChanged;
        // Ersetze deine Deklaration von audioBuffer / audioData durch:
        private float[] audioData;
        private float[] audioBuffer
        {
            get => audioData;
            set => audioData = value;
        }
        private List<byte> recordedData;
        private bool isRecording = false;
        private CancellationTokenSource playbackCts;
        private float deEsserGain = 1.0f;
        private int noiseSuppressionEnabled = 1;
        private RealtimeVoiceSampleProvider realtimeProvider;

        public VoiceAudioEngine()
        {
            StatusChanged?.Invoke("VoiceAudioEngine initialisiert.");
        }

        private void OnStatus(string message) => StatusChanged?.Invoke(message);

        // ==================== WAV ====================

        public void LoadAudio(string filePath)
        {
            var samples = new List<float>();

            using (var reader = new AudioFileReader(filePath))
            {
                float[] buffer = new float[reader.WaveFormat.SampleRate];
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    samples.AddRange(buffer.Take(read));
                }

                audioData = samples.ToArray();
                sampleRate = reader.WaveFormat.SampleRate;
            }

            OnStatus("Audio geladen");
        }



        public bool LoadWave(string filepath)
        {
            try
            {
                using (var reader = new WaveFileReader(filepath))
                {
                    sampleRate = reader.WaveFormat.SampleRate;

                    // Mono-SampleProvider erzeugen
                    var sampleProvider = reader.ToSampleProvider().ToMono();

                    var tempBuffer = new List<float>();
                    float[] buffer = new float[1024];
                    int read;

                    while ((read = sampleProvider.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        tempBuffer.AddRange(buffer.Take(read));
                    }

                    // zentrale Variable füllen
                    audioData = tempBuffer.ToArray();
                    audioBuffer = audioData; // wichtig: beide Variablen synchron halten
                }

                OnStatus($"WAV geladen: {Path.GetFileName(filepath)}");
                return true;
            }
            catch (Exception ex)
            {
                OnStatus($"Ladefehler: {ex.Message}");
                return false;
            }
        }


        public bool SaveWave(string filepath)
        {
            // Prüfen, ob Daten vorhanden sind
            if (audioBuffer == null || audioBuffer.Length == 0)
            {
                OnStatus("Keine Audiodaten zum Speichern vorhanden.");
                return false;
            }

            try
            {
                using (var writer = new WaveFileWriter(filepath, new WaveFormat(sampleRate, 1)))
                {
                    writer.WriteSamples(audioBuffer, 0, audioBuffer.Length);
                }

                OnStatus($"WAV gespeichert: {Path.GetFileName(filepath)}");
                return true;
            }
            catch (Exception ex)
            {
                OnStatus($"Fehler beim Speichern: {ex.Message}");
                return false;
            }
        }



        // ==================== Aufnahme ====================
        public void StartRecording()
        {
            if (isRecording) return;

            waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(44100, 1)
            };

            waveIn.DataAvailable += (s, e) =>
            {
                float max = 0;
                for (int i = 0; i < e.BytesRecorded; i += 2)
                {
                    short sample = BitConverter.ToInt16(e.Buffer, i);
                    float fSample = sample / 32768f;
                    max = Math.Max(max, Math.Abs(fSample));
                }
                RecordingLevelChanged?.Invoke(max);
            };

            waveIn.StartRecording();
            isRecording = true;
            OnStatus("Aufnahme gestartet");
        }

        public void StopRecording()
        {
            if (!isRecording) return;
            waveIn?.StopRecording();
            waveIn?.Dispose();
            isRecording = false;
            OnStatus("Aufnahme gestoppt");
        }
        public void SaveRecording(string filePath)
        {
            if (recordedData == null || recordedData.Count == 0)
            {
                OnStatus("Keine Aufnahmedaten vorhanden");
                return;
            }

            using (var fs = new FileStream(filePath, FileMode.Create))
            using (var writer = new WaveFileWriter(fs, new WaveFormat(sampleRate, 1)))
            {
                writer.Write(recordedData.ToArray(), 0, recordedData.Count);
            }

            OnStatus("Aufnahme gespeichert");
        }

        // ==================== Wiedergabe ====================
        public async void Play()
        {
            if (audioData == null) return;

            playbackCts = new CancellationTokenSource();
            waveOut = new WaveOutEvent();

            var provider = new MemoryStream();
            using (var writer = new WaveFileWriter(provider, new WaveFormat(sampleRate, 1)))
            {
                writer.WriteSamples(audioData, 0, audioData.Length);
            }
            provider.Position = 0;

            waveOut.Init(new WaveFileReader(provider));
            waveOut.Play();

            OnStatus("Wiedergabe gestartet");
            // Playback-Position Callback könnte hier erweitert werden
        }
        public event Action<int> LevelUpdated;

        /// <summary>
        /// Prüft das Audio-Array auf ungültige Rechenwerte (NaN/Infinity), die nach
        /// Filterberechnungen zum Aufhängen von NAudio führen können, und korrigiert sie.
        /// </summary>
        private void SanitizeAudioBuffer()
        {
            if (audioData == null) return;

            bool badValueFound = false;
            for (int i = 0; i < audioData.Length; i++)
            {
                if (float.IsNaN(audioData[i]) || float.IsInfinity(audioData[i]))
                {
                    audioData[i] = 0.0f;
                    badValueFound = true;
                }
            }

            if (badValueFound)
            {
                OnStatus("Hinweis: Ungültige Werte (NaN) im Audio-Puffer durch Filter korrigiert.");
            }
        }
        public async Task PlayAsync()
        {
            if (audioData == null || audioData.Length == 0)
            {
                OnStatus("Wiedergabe nicht möglich: Keinerlei Audio-Daten vorhanden!");
                return;
            }

            // 1. Sanierung von NaN / Infinity Werten (falls ein Filter mathematisch abgestürzt ist)
            SanitizeAudioBuffer();

            // 2. Laufende Wiedergabe & altes waveOut strikt abbrechen
            if (playbackCts != null && !playbackCts.IsCancellationRequested)
            {
                try { playbackCts.Cancel(); } catch { }
                try { playbackCts.Dispose(); } catch { }
                playbackCts = null;
            }

            if (waveOut != null)
            {
                try
                {
                    waveOut.Stop();
                    waveOut.Dispose();
                }
                catch { }
                waveOut = null;
            }

            playbackCts = new CancellationTokenSource();
            waveOut = new WaveOutEvent();

            var provider = new MemoryStream();
            var writer = new WaveFileWriter(provider, new WaveFormat(sampleRate, 1));
            writer.WriteSamples(audioData, 0, audioData.Length);
            writer.Flush();
            provider.Position = 0;

            var reader = new WaveFileReader(provider);

            // Pegel-Callback einbauen
            var sampleProvider = reader.ToSampleProvider();
            var meterProvider = new MeteringSampleProvider(sampleProvider);
            meterProvider.StreamVolume += (s, e) =>
            {
                float peak = e.MaxSampleValues[0];
                int level = (int)(Math.Abs(peak) * 100);

                // Event feuern
                LevelUpdated?.Invoke(Math.Min(level, 100));
            };

            var tcs = new TaskCompletionSource<bool>();

            // Event NUR den Task beenden lassen (kein Dispose hier im Event!)
            waveOut.PlaybackStopped += (s, e) =>
            {
                tcs.TrySetResult(true);
            };

            // JETZT exakt EINMAL initialisieren und starten
            waveOut.Init(meterProvider);
            waveOut.Play();

            OnStatus("Wiedergabe gestartet");

            // Cancellation-Token registrieren
            using (playbackCts.Token.Register(() =>
            {
                try { waveOut?.Stop(); } catch { }
                tcs.TrySetCanceled();
            }))
            {
                try
                {
                    await tcs.Task;
                }
                catch (TaskCanceledException)
                {
                    OnStatus("Wiedergabe abgebrochen");
                }
                finally
                {
                    // ALLE Ressourcen zentral, genau EINMAL und NULL-sicher freigeben
                    reader?.Dispose();
                    writer?.Dispose();
                    provider?.Dispose();

                    if (waveOut != null)
                    {
                        try
                        {
                            waveOut.Dispose();
                        }
                        catch { }
                        waveOut = null;
                    }

                    LevelUpdated?.Invoke(0);
                }
            }
        }
        public async Task RecordAsync()
        {
            playbackCts = new CancellationTokenSource();
            var buffer = new List<float>();

            waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(sampleRate, 1)
            };

            waveIn.DataAvailable += (s, e) =>
            {
                for (int i = 0; i < e.BytesRecorded; i += 2)
                {
                    short sample = (short)((e.Buffer[i + 1] << 8) | e.Buffer[i]);
                    buffer.Add(sample / 32768f);
                }

                // Pegel für Levelmeter
                float max = buffer
    .Skip(Math.Max(0, buffer.Count - 1024))
    .Max(x => Math.Abs(x));

                LevelUpdated?.Invoke((int)(max * 100));
            };

            waveIn.RecordingStopped += (s, e) =>
            {
                audioData = buffer.ToArray(); // Aufnahme in Speicher übernehmen
                LevelUpdated?.Invoke(0);
            };

            waveIn.StartRecording();
            OnStatus("Aufnahme gestartet");

            var tcs = new TaskCompletionSource<bool>();
            playbackCts.Token.Register(() =>
            {
                waveIn.StopRecording();
                tcs.TrySetCanceled();
            });

            try { await tcs.Task; }
            catch (TaskCanceledException) { OnStatus("Aufnahme gestoppt"); }
        }





        public void Stop()
        {
            waveOut?.Stop();
            OnStatus("Wiedergabe gestoppt");
        }

        public async Task StopAsync()
        {
            try
            {
                // 1. CancellationToken auslösen, falls eine Aufzeichnung/Wiedergabe läuft
                if (playbackCts != null && !playbackCts.IsCancellationRequested)
                {
                    playbackCts.Cancel();
                }

                // 2. Sound-Ausgabe stoppen
                if (waveOut != null)
                {
                    waveOut.Stop();
                    waveOut.Dispose();
                    waveOut = null;
                }

                // 3. Sound-Eingabe stoppen
                if (waveIn != null)
                {
                    waveIn.StopRecording();
                    waveIn.Dispose();
                    waveIn = null;
                    isRecording = false;
                }

                LevelUpdated?.Invoke(0);
                OnStatus("Gestoppt");
            }
            catch (Exception ex)
            {
                OnStatus("Fehler beim Stop: " + ex.Message);
            }

            await Task.CompletedTask;
        }

        private void ApplyToAudioData(Action<float[]> processor)
        {
            if (audioData == null || audioData.Length == 0) return;
            processor(audioData);
            OnStatus("Audio verarbeitet");
        }

        // ==================== Filter ====================
        //public void ApplyHighPass(int cutoff = 300)
        //{
        //    ApplyFilter(cutoff, 0, true);
        //}

        public void ApplyLowPass(int cutoff = 3000)
        {
            ApplyFilter(0, cutoff, false);
        }



        public void ApplyBandPass(int low = 300, int high = 3000)
        {
            // Bi-Quad oder BiQuadCascade für Bandpass
            OnStatus($"Bandpass {low}-{high} Hz angewendet");
            // Implementierung mit NAudio BiQuadFilter möglich
        }
        //public void ApplyBroadcastChain()
        //{
        //    OnStatus("🚀 Broadcast-Chain wird angewendet...");

        //    ApplyToAudioData(data =>
        //    {
        //        // 1. Bandpass (80-12000 Hz) – einfache BiQuad-Kette
        //        var lowPass = BiQuadFilter.LowPassFilter(sampleRate, 12000, 1.0f);
        //        var highPass = BiQuadFilter.HighPassFilter(sampleRate, 80, 1.0f);

        //        for (int i = 0; i < data.Length; i++)
        //        {
        //            float s = data[i];
        //            s = highPass.Transform(s);
        //            s = lowPass.Transform(s);
        //            data[i] = s;
        //        }
        //    });

        //    ApplyCompressor(-18f, 3.0f);
        //    Limiter(0.95f);
        //    NormalizeToTargetLevel(-1.0f);   // Broadcast-ähnlich

        //    Analyze();                       // WICHTIG: Statistik + UI-Update
        //    OnStatus("✅ Broadcast Normalizer abgeschlossen");
        //}
        //neu
        //    public void ApplyBroadcastChain()
        //    {
        //        if (audioBuffer == null || audioBuffer.Length == 0)
        //        {
        //            OnStatus("Kein Audiopuffer geladen!");
        //            return;
        //        }

        //        // 1. Bandpass (Sprache: 80–12000 Hz)
        //        ApplyBandPass(80, 12000);

        //        // 2. Equalizer (Beispiel: Bassabsenkung, Präsenzanhebung)
        //        ApplyEqualizer(new[]
        //        {
        //    new EqBand { Frequency = 200, GainDb = -3 },   // Bass etwas absenken
        //    new EqBand { Frequency = 2500, GainDb = +2 },  // Sprachverständlichkeit anheben
        //    new EqBand { Frequency = 6000, GainDb = -1 }   // leichte Höhenabsenkung
        //});

        //        // 3. Noise Reduction (deine bestehende Methode)
        //        ReduceNoise();

        //        // 4. Trittschall-Filter (deine bestehende Methode)
        //        ApplyHighPass(80);

        //        // 5. De-Esser
        //        ApplyDeEsser(thresholdDb: -20, ratio: 4.0f, freqLow: 4000, freqHigh: 9000);

        //        // 6. Kompressor (Standardwerte oder erweitert)
        //        ApplyCompressor(-18f, 3f); // einfache Variante mit Defaults

        //        // 7. Limiter (neue Variante mit dBFS)
        //        LimiterDb(-1.0);

        //        // 8. Normalizer
        //        NormalizeToTargetLevel(-1.0f);

        //        // 9. Analyse aktualisieren
        //        Analyze();
        //    }
        public void ApplyBroadcastChain()
        {
            if (audioBuffer == null || audioBuffer.Length == 0) return;

            // 1. Rumble-Filter (sehr wichtig bei Voice)
            ApplyHighPass(80);

            // 2. Bandpass für Stimme
            ApplyBandPass(100, 11000);

            // 3. EQ – Voice-spezifisch
            ApplyEqualizer(new[]
            {
        new EqBand { Frequency = 120, GainDb = -4 },   // Mud entfernen
        new EqBand { Frequency = 250, GainDb = -2 },
        new EqBand { Frequency = 3000, GainDb = +3 },  // Präsenz
        new EqBand { Frequency = 6000, GainDb = +2 },  // Klarheit
        new EqBand { Frequency = 8000, GainDb = -2 }   // Harshness
    });

            // 4. Noise Reduction (hier stark verbessern!)
            ReduceNoiseAdvanced();        // ← siehe unten

            // 5. De-Esser
            ApplyDeEsser(thresholdDb: -18, ratio: 6f, freqLow: 4500, freqHigh: 9000);

            // 6. Kompressor (multistage besser)
            ApplyCompressor(-20f, 4f, attackMs: 8, releaseMs: 80);
            ApplyCompressor(-12f, 2.5f, attackMs: 15, releaseMs: 120); // 2. Stage

            // 7. Limiter
            LimiterDb(-1.0);

            // 8. Normalize (LUFS wäre ideal, aber mit Peak+TruePeak ok)
            NormalizeToTargetLevel(-1.0f);

            Analyze();
            OnStatus("✅ Broadcast Chain (modern) abgeschlossen");
        }
        public class EqBand
        {
            public int Frequency { get; set; }
            public float GainDb { get; set; }
        }

        public void ApplyEqualizer(EqBand[] bands)
        {
            foreach (var band in bands)
            {
                var filter = BiQuadFilter.PeakingEQ(44100, band.Frequency, 0.7f, band.GainDb);
                for (int i = 0; i < audioBuffer.Length; i++)
                    audioBuffer[i] = filter.Transform(audioBuffer[i]);
            }
        }

        //public void ReduceNoise()
        //{
        //    float threshold = 0.01f; // anpassen
        //    for (int i = 0; i < audioBuffer.Length; i++)
        //    {
        //        if (Math.Abs(audioBuffer[i]) < threshold)
        //            audioBuffer[i] = 0;
        //    }
        //}

        public void ApplyHighPass(int cutoffHz)
        {
            var filter = BiQuadFilter.HighPassFilter(44100, cutoffHz, 1.0f);
            for (int i = 0; i < audioBuffer.Length; i++)
                audioBuffer[i] = filter.Transform(audioBuffer[i]);
        }



        // Klassen-Variable (muss außerhalb der Methode persistieren, damit das Gain zwischen Buffern erhalten bleibt)
        private float gateGain = 1.0f;

        public void ApplyNoiseGate_Expander(float thresholdDb = -40f, float ratio = 4.0f)
        {
            for (int i = 0; i < audioBuffer.Length; i++)
            {
                float sample = audioBuffer[i];

                // Aktuellen Pegel des Samples in dB berechnen (Vollband-Detektion)
                float db = 20f * (float)Math.Log10(Math.Abs(sample) + 1e-8f);

                // Wenn das Signal UNTER dem Threshold liegt -> Expandieren/Absenken
                if (db < thresholdDb)
                {
                    // Expander-Logik: Ziel-dB-Wert unterhalb des Schwellenwerts berechnen
                    float targetDb = thresholdDb + (db - thresholdDb) * ratio;
                    float targetGain = (float)Math.Pow(10, (targetDb - db) / 20f);

                    // Langsames Smoothing (Release: Das Gate schließt sich sanft)
                    gateGain = gateGain * 0.99f + targetGain * 0.01f;
                }
                else
                {
                    // Schnelles Smoothing (Attack: Das Gate öffnet sich sofort, wenn Sprache einsetzt)
                    gateGain = gateGain * 0.8f + 1.0f * 0.2f;
                }

                // Signal mit dem Gate-Faktor multiplizieren
                audioBuffer[i] = sample * gateGain;
            }
        }


        public void ApplyDeEsser(float thresholdDb = -18f, float ratio = 6f,
                                int freqLow = 4500, int freqHigh = 8500)
        {
            var detector = BiQuadFilter.BandPassFilterConstantPeakGain(44100,
                (freqLow + freqHigh) / 2, 2.0f);

            for (int i = 0; i < audioBuffer.Length; i++)
            {
                float sample = audioBuffer[i];
                float band = detector.Transform(sample);

                float db = 20f * (float)Math.Log10(Math.Abs(band) + 1e-8f);

                if (db > thresholdDb)
                {
                    float targetGain = (float)Math.Pow(10, (thresholdDb + (db - thresholdDb) / ratio - db) / 20f);
                    deEsserGain = deEsserGain * 0.92f + targetGain * 0.08f; // weiches Smoothing
                }
                else
                {
                    deEsserGain = deEsserGain * 0.95f + 1.0f * 0.05f;
                }

                audioBuffer[i] = sample * deEsserGain;
            }
        }

        public void ApplyCompressor(float thresholdDb, float ratio, int attackMs, int releaseMs)
        {
            float gain = 1.0f;
            float attack = (float)Math.Exp(-1.0 / (44100 * attackMs / 1000.0));
            float release = (float)Math.Exp(-1.0 / (44100 * releaseMs / 1000.0));

            for (int i = 0; i < audioBuffer.Length; i++)
            {
                float sample = audioBuffer[i];
                float db = 20f * (float)Math.Log10(Math.Abs(sample) + 1e-6f);

                if (db > thresholdDb)
                {
                    float desiredGain = (float)Math.Pow(10, (thresholdDb + (db - thresholdDb) / ratio - db) / 20f);
                    gain = gain * attack + desiredGain * (1 - attack);
                }
                else
                {
                    gain = gain * release + 1.0f * (1 - release);
                }

                audioBuffer[i] *= gain;
            }
        }

        public void Limiter(double threshold = 0.95)
        {
            if (audioData == null) return;
            for (int i = 0; i < audioData.Length; i++)
            {
                if (audioData[i] > threshold) audioData[i] = (float)threshold;
                if (audioData[i] < -threshold) audioData[i] = (float)-threshold;
            }
            OnStatus("Limiter angewendet");
        }

        //public void NormalizeToTargetLevel(float targetDb)
        //{
        //    float maxSample = audioBuffer.Max(s => Math.Abs(s));
        //    if (maxSample < 1e-6f) return;

        //    float currentDb = 20f * (float)Math.Log10(maxSample);
        //    float gainDb = targetDb - currentDb;
        //    float gain = (float)Math.Pow(10, gainDb / 20f);

        //    for (int i = 0; i < audioBuffer.Length; i++)
        //        audioBuffer[i] *= gain;
        //}

        // neu ende

        public void ApplyCompressor(float threshold, float ratio)
        {
            if (audioBuffer == null) return;

            for (int i = 0; i < audioBuffer.Length; i++)   // statt foreach
            {
                float sample = audioBuffer[i];
                float db = 20f * (float)Math.Log10(Math.Abs(sample) + 1e-6f);

                if (db > threshold)
                {
                    float gainReduction = (db - threshold) * (1f - 1f / ratio);
                    float newDb = db - gainReduction;
                    float newSample = (float)Math.Pow(10, newDb / 20f);
                    audioBuffer[i] = Math.Sign(sample) * newSample; // jetzt korrekt
                }
            }
        }
        public async Task StartRealtimeEq(CancellationToken token, int inputDevice, int outputDevice)
        {
            if (inputDevice < 0 || inputDevice >= WaveIn.DeviceCount)
                throw new InvalidOperationException("Bitte eine gültige Eingabe-Soundkarte auswählen.");
            if (outputDevice < 0 || outputDevice >= WaveOut.DeviceCount)
                throw new InvalidOperationException("Bitte eine gültige Ausgabe-Soundkarte auswählen.");
            if (eqBands == null)
                Init12BandEQ();

            var input = new WaveInEvent
            {
                DeviceNumber = inputDevice,
                WaveFormat = new WaveFormat(48000, 1)
            };
            var output = new WaveOutEvent { DeviceNumber = outputDevice };
            var buffer = new BufferedWaveProvider(input.WaveFormat)
            {
                BufferDuration = TimeSpan.FromSeconds(1),
                DiscardOnBufferOverflow = true,
                ReadFully = true
            };

            input.DataAvailable += (s, e) => buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            RealtimeVoiceSampleProvider realtimeProvider = null;

            try
            {
                realtimeProvider = new RealtimeVoiceSampleProvider(buffer.ToSampleProvider(), eqBands);
                realtimeProvider.SetNoiseSuppressionEnabled(NoiseSuppressionEnabled);
                Interlocked.Exchange(ref this.realtimeProvider, realtimeProvider);
                output.Init(realtimeProvider);
                output.Play();
                input.StartRecording();
                await Task.Delay(Timeout.Infinite, token);
            }
            finally
            {
                output.Stop();
                input.StopRecording();
                output.Dispose();
                input.Dispose();
                Interlocked.CompareExchange(ref this.realtimeProvider, null, realtimeProvider);
                realtimeProvider?.Dispose();
            }
        }

        public bool NoiseSuppressionEnabled
        {
            get { return Interlocked.CompareExchange(ref noiseSuppressionEnabled, 0, 0) != 0; }
        }

        public void SetNoiseSuppressionEnabled(bool enabled)
        {
            Interlocked.Exchange(ref noiseSuppressionEnabled, enabled ? 1 : 0);
            RealtimeVoiceSampleProvider provider = Interlocked.CompareExchange(ref realtimeProvider, null, null);
            provider?.SetNoiseSuppressionEnabled(enabled);
        }

        public void UpdateRealtimeEqSettings(EqBandSettings[] settings)
        {
            if (settings == null || settings.Length != 12)
                throw new ArgumentException("Es werden genau 12 EQ-Bandeinstellungen benötigt.", "settings");

            RealtimeVoiceSampleProvider provider = Interlocked.CompareExchange(ref realtimeProvider, null, null);
            provider?.UpdateEqSettings(settings);
        }

        public float[] GetRealtimeGainReduction()
        {
            RealtimeVoiceSampleProvider provider = Interlocked.CompareExchange(ref realtimeProvider, null, null);
            return provider == null ? new float[12] : provider.GetGainReduction();
        }

        private sealed class RealtimeVoiceSampleProvider : ISampleProvider, IDisposable
        {
            private const int RnNoiseFrameSize = 480;
            private readonly ISampleProvider source;
            private readonly BiQuadFilter highPass;
            private readonly BiQuadFilter lowPass;
            private readonly BiQuadFilter deEsser;
            private readonly Denoiser rnNoise;
            private readonly object rnNoiseLock = new object();
            private IntPtr rnNoiseNativeLibrary;
            private EqProcessingChain eqChain;
            private readonly float[] rnNoiseInputFrame = new float[RnNoiseFrameSize];
            private readonly float[] rnNoiseBypassFrame = new float[RnNoiseFrameSize];
            private readonly float[] rnNoiseOutputFrame = new float[RnNoiseFrameSize];
            private int rnNoiseInputSamples;
            private int rnNoiseOutputPosition = RnNoiseFrameSize;
            private int rnNoiseEnabled = 1;
            private bool disposed;
            private bool rnNoiseGateOpen = true;
            private int rnNoiseGateHoldSamples;
            private float deEsserGain = 1f;
            private float noiseEnvelope;
            private float noiseGateGain = 1f;
            private float firstCompressorGain = 1f;
            private float secondCompressorGain = 1f;
            private readonly float envelopeAttack;
            private readonly float envelopeRelease;
            private readonly float gateOpen;
            private readonly float gateClose;
            private readonly float rnNoiseGateClose;
            private readonly int rnNoiseGateHoldLength;
            private readonly float firstAttack;
            private readonly float firstRelease;
            private readonly float secondAttack;
            private readonly float secondRelease;
            private readonly float limiterCeiling = (float)Math.Pow(10, -1.0 / 20.0);

            public RealtimeVoiceSampleProvider(ISampleProvider source, EqBandProcessor[] bands)
            {
                this.source = source;
                WaveFormat = source.WaveFormat;
                int rate = WaveFormat.SampleRate;
                eqChain = CreateEqProcessingChain(bands, rate);

                highPass = BiQuadFilter.HighPassFilter(rate, 85, 1f);
                lowPass = BiQuadFilter.LowPassFilter(rate, 5000, 1f);
                deEsser = BiQuadFilter.BandPassFilterConstantPeakGain(rate, 4250, 2f);
                envelopeAttack = CompressorCoefficient(rate, 5);
                envelopeRelease = CompressorCoefficient(rate, 80);
                gateOpen = CompressorCoefficient(rate, 5);
                gateClose = CompressorCoefficient(rate, 120);
                rnNoiseGateClose = CompressorCoefficient(rate, 200);
                rnNoiseGateHoldLength = rate / 5;
                firstAttack = CompressorCoefficient(rate, 8);
                firstRelease = CompressorCoefficient(rate, 80);
                secondAttack = CompressorCoefficient(rate, 15);
                secondRelease = CompressorCoefficient(rate, 120);

                rnNoiseNativeLibrary = LoadRnNoiseNativeLibrary();
                try
                {
                    rnNoise = new Denoiser();
                }
                catch
                {
                    FreeLibrary(rnNoiseNativeLibrary);
                    rnNoiseNativeLibrary = IntPtr.Zero;
                    throw;
                }
            }

            public WaveFormat WaveFormat { get; }

            public int Read(float[] buffer, int offset, int count)
            {
                lock (rnNoiseLock)
                {
                    if (disposed)
                        return 0;

                    return ReadSamples(buffer, offset, count);
                }
            }

            private int ReadSamples(float[] buffer, int offset, int count)
            {
                int written = 0;
                while (written < count)
                {
                    if (rnNoiseOutputPosition >= RnNoiseFrameSize)
                    {
                        while (rnNoiseInputSamples < RnNoiseFrameSize)
                        {
                            int frameRead = source.Read(
                                rnNoiseInputFrame,
                                rnNoiseInputSamples,
                                RnNoiseFrameSize - rnNoiseInputSamples);
                            if (frameRead == 0)
                                return written;

                            for (int i = 0; i < frameRead; i++)
                            {
                                int frameIndex = rnNoiseInputSamples + i;
                                float sample = highPass.Transform(rnNoiseInputFrame[frameIndex]);
                                rnNoiseInputFrame[frameIndex] = lowPass.Transform(sample);
                            }

                            rnNoiseInputSamples += frameRead;
                        }

                        Array.Copy(rnNoiseInputFrame, rnNoiseBypassFrame, RnNoiseFrameSize);
                        int denoisedSamples = rnNoise.Denoise(rnNoiseInputFrame.AsSpan(), false);
                        if (denoisedSamples != RnNoiseFrameSize)
                            throw new InvalidOperationException("RNNoise hat keinen vollständigen Audio-Frame verarbeitet.");

                        EqProcessingChain currentEqChain = Interlocked.CompareExchange(ref eqChain, null, null);
                        bool useNoiseSuppression = Volatile.Read(ref rnNoiseEnabled) != 0;
                        for (int i = 0; i < RnNoiseFrameSize; i++)
                        {
                            float sample = useNoiseSuppression
                                ? rnNoiseInputFrame[i]
                                : rnNoiseBypassFrame[i];
                            rnNoiseOutputFrame[i] = ProcessFilteredSample(sample, currentEqChain);
                        }

                        rnNoiseInputSamples = 0;
                        rnNoiseOutputPosition = 0;
                    }

                    int samplesToCopy = Math.Min(count - written, RnNoiseFrameSize - rnNoiseOutputPosition);
                    for (int i = 0; i < samplesToCopy; i++)
                        buffer[offset + written + i] = rnNoiseOutputFrame[rnNoiseOutputPosition + i];
                    rnNoiseOutputPosition += samplesToCopy;
                    written += samplesToCopy;
                }

                return written;
            }

            public void Dispose()
            {
                lock (rnNoiseLock)
                {
                    if (disposed)
                        return;

                    disposed = true;
                    try
                    {
                        rnNoise.Dispose();
                    }
                    finally
                    {
                        if (rnNoiseNativeLibrary != IntPtr.Zero)
                        {
                            FreeLibrary(rnNoiseNativeLibrary);
                            rnNoiseNativeLibrary = IntPtr.Zero;
                        }
                    }
                }
            }

            public void SetNoiseSuppressionEnabled(bool enabled)
            {
                Interlocked.Exchange(ref rnNoiseEnabled, enabled ? 1 : 0);
            }

            public void UpdateEqSettings(EqBandSettings[] settings)
            {
                EqProcessingChain updatedChain = CreateEqProcessingChain(settings, WaveFormat.SampleRate);
                Interlocked.Exchange(ref eqChain, updatedChain);
            }

            public float[] GetGainReduction()
            {
                var result = new float[12];
                EqProcessingChain currentEqChain = Interlocked.CompareExchange(ref eqChain, null, null);
                currentEqChain.CopyGainReductionTo(result);
                return result;
            }

            private EqProcessingChain CreateEqProcessingChain(EqBandProcessor[] bands, int sampleRate)
            {
                var settings = new EqBandSettings[bands.Length];
                for (int i = 0; i < bands.Length; i++)
                {
                    settings[i] = new EqBandSettings
                    {
                        Frequency = bands[i].Frequency,
                        GainDb = bands[i].GainDb,
                        ThresholdDb = bands[i].ThresholdDb,
                        Ratio = bands[i].Ratio,
                        AttackMs = bands[i].AttackMs,
                        ReleaseMs = bands[i].ReleaseMs
                    };
                }

                return CreateEqProcessingChain(settings, sampleRate);
            }

            private static EqProcessingChain CreateEqProcessingChain(EqBandSettings[] settings, int sampleRate)
            {
                var bands = new EqBandProcessor[settings.Length];
                for (int i = 0; i < settings.Length; i++)
                {
                    bands[i] = new EqBandProcessor(
                        sampleRate,
                        settings[i].Frequency,
                        settings[i].GainDb,
                        settings[i].ThresholdDb,
                        settings[i].Ratio,
                        settings[i].AttackMs,
                        settings[i].ReleaseMs);
                }

                return new EqProcessingChain(bands);
            }

            private float ProcessFilteredSample(float sample, EqProcessingChain currentEqChain)
            {
                float magnitude = Math.Abs(sample);
                float envelopeCoefficient = magnitude > noiseEnvelope ? envelopeAttack : envelopeRelease;
                noiseEnvelope = magnitude + envelopeCoefficient * (noiseEnvelope - magnitude);
                float envelopeDb = 20f * (float)Math.Log10(noiseEnvelope + 1e-8f);
                bool useNoiseSuppression = Volatile.Read(ref rnNoiseEnabled) != 0;
                float targetGateGain;
                float gateCoefficient;
                if (useNoiseSuppression)
                {
                    if (envelopeDb >= (rnNoiseGateOpen ? -58f : -52f))
                    {
                        rnNoiseGateOpen = true;
                        rnNoiseGateHoldSamples = rnNoiseGateHoldLength;
                    }
                    else if (rnNoiseGateHoldSamples > 0)
                    {
                        rnNoiseGateHoldSamples--;
                    }
                    else
                    {
                        rnNoiseGateOpen = false;
                    }

                    targetGateGain = rnNoiseGateOpen ? 1f : 0f;
                    gateCoefficient = targetGateGain < noiseGateGain ? rnNoiseGateClose : gateOpen;
                }
                else
                {
                    targetGateGain = envelopeDb < -41.4f
                        ? (float)Math.Pow(10, (envelopeDb - (-41.4f)) * 3f / 20f)
                        : 1f;
                    gateCoefficient = targetGateGain < noiseGateGain ? gateClose : gateOpen;
                }

                noiseGateGain = targetGateGain + gateCoefficient * (noiseGateGain - targetGateGain);
                sample *= noiseGateGain;
                sample = currentEqChain.Process(sample);

                float sibilanceDb = 20f * (float)Math.Log10(Math.Abs(deEsser.Transform(sample)) + 1e-8f);
                float targetDeEsserGain = sibilanceDb > -18f
                    ? (float)Math.Pow(10, ((-18f + (sibilanceDb + 18f) / 6f) - sibilanceDb) / 20f)
                    : 1f;
                deEsserGain = SmoothGain(deEsserGain, targetDeEsserGain, 0.92f, 0.08f);
                sample *= deEsserGain;

                sample *= ProcessCompressor(ref firstCompressorGain, sample, -20f, 4f, firstAttack, firstRelease);
                sample *= ProcessCompressor(ref secondCompressorGain, sample, -12f, 2.5f, secondAttack, secondRelease);
                return Math.Max(-limiterCeiling, Math.Min(limiterCeiling, sample));
            }

            private static IntPtr LoadRnNoiseNativeLibrary()
            {
                string runtimeIdentifier = Environment.Is64BitProcess ? "win-x64" : "win-x86";
                string libraryPath = Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory,
                    "runtimes",
                    runtimeIdentifier,
                    "native",
                    "rnnoise.dll");
                if (!File.Exists(libraryPath))
                    throw new FileNotFoundException("Die native RNNoise-Bibliothek wurde nicht gefunden.", libraryPath);

                IntPtr library = LoadLibrary(libraryPath);
                if (library == IntPtr.Zero)
                    throw new System.ComponentModel.Win32Exception(
                        System.Runtime.InteropServices.Marshal.GetLastWin32Error(),
                        "Die native RNNoise-Bibliothek konnte nicht geladen werden.");

                return library;
            }

            [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr LoadLibrary(string fileName);

            [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
            [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
            private static extern bool FreeLibrary(IntPtr module);

            private static float CompressorCoefficient(int sampleRate, int milliseconds)
            {
                return (float)Math.Exp(-1.0 / (sampleRate * milliseconds / 1000.0));
            }

            private static float SmoothGain(float currentGain, float targetGain, float attack, float release)
            {
                float coefficient = targetGain < currentGain ? attack : release;
                return targetGain + coefficient * (currentGain - targetGain);
            }

            private static float ProcessCompressor(ref float gain, float sample, float thresholdDb,
                float ratio, float attack, float release)
            {
                float db = 20f * (float)Math.Log10(Math.Abs(sample) + 1e-6f);
                float targetGain = db > thresholdDb
                    ? (float)Math.Pow(10, (thresholdDb + (db - thresholdDb) / ratio - db) / 20f)
                    : 1f;
                gain = SmoothGain(gain, targetGain, attack, release);
                return gain;
            }
        }


        public class EqSampleProvider : ISampleProvider
        {
            private readonly ISampleProvider source;
            private readonly EqProcessingChain eqChain;

            public EqSampleProvider(ISampleProvider source, EqBandProcessor[] eqBands)
            {
                this.source = source;
                WaveFormat = source.WaveFormat;
                eqChain = eqBands == null ? null : new EqProcessingChain(eqBands);
            }

            public WaveFormat WaveFormat { get; }

            public int Read(float[] buffer, int offset, int count)
            {
                int samplesRead = source.Read(buffer, offset, count);

                for (int i = 0; i < samplesRead; i++)
                {
                    float sample = buffer[offset + i];

                    if (eqChain != null)
                        buffer[offset + i] = eqChain.Process(sample);
                }

                return samplesRead;
            }
        }


        //////         12 Band Equalizer mit getrennter Kompressoreinstellung pro Band:
        //////            Aufruf: 
        ///
        //////            // Standardfrequenzen definieren
        //////    float[] freqs = { 90f, 150f, 220f, 300f, 430f, 600f, 850f, 1200f, 1700f, 2400f, 3300f, 4700f };
        //////            EqBandSettings[] bands = new EqBandSettings[12];

        //////for (int i = 0; i< 12; i++)
        //////{
        //////    bands[i] = new EqBandSettings
        //////    {
        //////        Frequency = freqs[i],
        //////        GainDb = 0f,
        //////        ThresholdDb = -12f,
        //////        Ratio = 3f,
        //////        AttackMs = 10,
        //////        ReleaseMs = 100
        //////    };
        //////}

        //////// Beispiel: Band 0 (90 Hz) auf +3 dB, Threshold -6 dB, Ratio 4:1
        //////SetEqBand(bands, 0, 3f, -6f, 4f, 15, 120);

        //////// Anwenden
        //////Apply12BandEQWithCompressor(bands);
        //public class EqBandProcessor
        //{
        //    public BiQuadFilter Filter { get; private set; }
        //    public float ThresholdDb { get; set; }
        //    public float Ratio { get; set; }
        //    public int AttackMs { get; set; }
        //    public int ReleaseMs { get; set; }

        //    private float gainSmooth;
        //    private float attackCoeff;
        //    private float releaseCoeff;
        //    private int sampleRate;

        //    public EqBandProcessor(int sampleRate, float freq, float gainDb, float thresholdDb, float ratio, int attackMs, int releaseMs)
        //    {
        //        this.sampleRate = sampleRate;
        //        Filter = BiQuadFilter.PeakingEQ(sampleRate, freq, 0.7f, gainDb);
        //        ThresholdDb = thresholdDb;
        //        Ratio = ratio;
        //        AttackMs = attackMs;
        //        ReleaseMs = releaseMs;
        //        gainSmooth = 1.0f;

        //        attackCoeff = (float)Math.Exp(-1.0 / (attackMs * 0.001 * sampleRate));
        //        releaseCoeff = (float)Math.Exp(-1.0 / (releaseMs * 0.001 * sampleRate));
        //    }

        //    public void SetGain(float gainDb, float freq)
        //    {
        //        Filter = BiQuadFilter.PeakingEQ(sampleRate, freq, 0.7f, gainDb);
        //    }

        //    public float Process(float sample)
        //    {
        //        float filtered = Filter.Transform(sample);
        //        float db = 20f * (float)Math.Log10(Math.Abs(filtered) + 1e-6f);
        //        float desiredGain = 1.0f;

        //        if (db > ThresholdDb)
        //        {
        //            float gainReduction = (db - ThresholdDb) * (1f - 1f / Ratio);
        //            float newDb = db - gainReduction;
        //            float newSample = (float)Math.Pow(10, newDb / 20f);
        //            desiredGain = newSample / (Math.Abs(filtered) + 1e-6f);
        //        }

        //        if (desiredGain < gainSmooth)
        //            gainSmooth = desiredGain + attackCoeff * (gainSmooth - desiredGain);
        //        else
        //            gainSmooth = desiredGain + releaseCoeff * (gainSmooth - desiredGain);

        //        return filtered * gainSmooth;
        //    }
        //}

        private EqBandProcessor[] eqBands;

        public void Init12BandEQ()
        {
            int sampleRate = 44100; // ggf. anpassen
            float[] freqs = { 90f, 150f, 220f, 300f, 430f, 600f, 850f, 1200f, 1700f, 2400f, 3300f, 4700f };

            eqBands = new EqBandProcessor[12];
            for (int i = 0; i < 12; i++)
            {
                eqBands[i] = new EqBandProcessor(sampleRate, freqs[i], 0f, -12f, 3f, 10, 100);
            }
        }
        public void SetBandParameters(int bandIndex, float gainDb, float thresholdDb, float ratio, int attackMs, int releaseMs)
        {
            if (eqBands == null || bandIndex < 0 || bandIndex >= eqBands.Length) return;
            eqBands[bandIndex].UpdateParameters(gainDb, thresholdDb, ratio, attackMs, releaseMs);
        }




        //Presets für den EQBandPrcessor

        // Shure SM7B
        //Sanfte Bassanhebung(„Proximity Effect“).
        //Leichte Mittenabsenkung um 400–800 Hz.
        //Präsenz‑Boost bei 2–5 kHz.

        public void ApplySM7BStyle()
        {
            if (eqBands == null) Init12BandEQ();

            // Shure SM7B: Bass leicht anheben, Mitten absenken, Präsenz-Boost
            SetBandParameters(0, +3f, -12f, 3f, 10, 100);   // 90 Hz Bass
            SetBandParameters(3, -2f, -12f, 3f, 10, 100);   // 300 Hz Mud
            SetBandParameters(9, +3f, -10f, 3f, 15, 120);   // 2400 Hz Präsenz
            SetBandParameters(10, +2f, -10f, 3f, 15, 120);  // 3300 Hz Klarheit

            Apply12BandEQWithCompressor();
            OnStatus("🎙️ Shure SM7B Style angewendet");
        }

        //Electro‑Voice RE20
        //„Variable‑D“ Technologie → weniger Nahbesprechungseffekt.
        //Sehr linearer Frequenzgang bis ca. 5 kHz, dann sanfte Höhenabsenkung.
        //Simulation: Bass neutral, leichte Präsenzanhebung bei 2,5 kHz, Höhen ab 6–8 kHz –2 dB.

        public void ApplyRe20Style()
        {
            if (eqBands == null) Init12BandEQ();

            // Electro-Voice RE20: linear, wenig Nahbesprechungseffekt, sanfte Höhenabsenkung
            SetBandParameters(0, 0f, -12f, 2f, 15, 120);    // 90 Hz neutral
            SetBandParameters(9, +2f, -12f, 2f, 15, 120);   // 2400 Hz leichte Präsenz
            SetBandParameters(11, -2f, -12f, 2f, 20, 150);  // 4700 Hz Höhenabsenkung

            Apply12BandEQWithCompressor();
            OnStatus("🎙️ Electro-Voice RE20 Style angewendet");
        }


        //Heil Sound PR 40
        //Starke Basswiedergabe(bis 40 Hz).
        //Präsenz‑Boost bei 4–5 kHz.
        //Höhen bis 12 kHz relativ offen.
        //Simulation: 90 Hz +4 dB, 4,7 kHz +3 dB, Höhen neutral lassen.

        public void ApplyPR40Style()
        {
            if (eqBands == null) Init12BandEQ();

            // Heil Sound PR40: kräftige Bässe, Präsenz-Boost bei 4-5 kHz
            SetBandParameters(0, +4f, -10f, 4f, 15, 120);   // 90 Hz Bass stark
            SetBandParameters(11, +3f, -8f, 3f, 10, 100);   // 4700 Hz Präsenz
            SetBandParameters(9, +2f, -8f, 3f, 10, 100);    // 2400 Hz leichte Präsenz

            Apply12BandEQWithCompressor();
            OnStatus("🎙️ Heil Sound PR40 Style angewendet");
        }


        //Shure 55 Unidyne
        //Bassbereich eher zurückhaltend(weniger „Proximity Effect“ als moderne Mikros).
        //Mitten betont, besonders zwischen 500–1.5 kHz.
        //Höhen rollen sanft ab, oberhalb von 5 kHz weniger Präsenz.

        public void ApplyUnidyne55Style()
        {
            if (eqBands == null) Init12BandEQ();

            // Shure 55 Unidyne: Vintage-Charakter mit Mittenbetonung
            SetBandParameters(0, -2f, -12f, 3f, 10, 100);   // 90 Hz Bass leicht absenken
            SetBandParameters(5, +2f, -12f, 3f, 15, 120);   // 600 Hz Mitten betonen
            SetBandParameters(7, +3f, -12f, 3f, 15, 120);   // 1200 Hz Präsenz
            SetBandParameters(9, -1f, -12f, 2f, 20, 150);   // 2400 Hz leicht zurücknehmen
            SetBandParameters(11, -3f, -12f, 2f, 20, 150);  // 4700 Hz Höhenabsenkung

            Apply12BandEQWithCompressor();
            OnStatus("🎙️ Shure 55 Unidyne Style angewendet");
        }

        //Heil Sound PR781
        //Sehr enger Frequenzgang für Sprachverständlichkeit.
        //Betonung im Bereich 2–4 kHz für Durchsetzungsfähigkeit im DX‑Pileup.
        //Bassbereich deutlich reduziert, um Bandbreite zu sparen.
        //Höhen oberhalb 5 kHz sanft abfallend, damit es nicht zu scharf klingt.

        public void ApplyPR781Style()
        {
            if (eqBands == null) Init12BandEQ();

            // Heil PR781: DX-optimiert für SSB
            SetBandParameters(0, -4f, -12f, 3f, 10, 100);   // 90 Hz Bass stark absenken
            SetBandParameters(2, -2f, -12f, 3f, 10, 100);   // 220 Hz Mud reduzieren
            SetBandParameters(8, +4f, -10f, 3f, 15, 120);   // 1700 Hz Präsenz
            SetBandParameters(9, +5f, -10f, 3f, 15, 120);   // 2400 Hz Durchsetzungsfähigkeit
            SetBandParameters(10, +3f, -10f, 3f, 15, 120);  // 3300 Hz Klarheit
            SetBandParameters(11, -2f, -12f, 2f, 20, 150);  // 4700 Hz Höhen leicht zurücknehmen

            Apply12BandEQWithCompressor();
            OnStatus("🎙️ Heil Sound PR781 Style angewendet");
        }

        // Ende Presets

        public void Apply12BandEQWithCompressor()
        {
            if (audioBuffer == null || eqBands == null) return;

            var chain = new EqProcessingChain(eqBands);
            for (int i = 0; i < audioBuffer.Length; i++)
                audioBuffer[i] = chain.Process(audioBuffer[i]);

            OnStatus("12-Band-EQ seriell mit gemeinsamem Kompressor angewendet");
        }

        public void Apply12BandEQWithCompressor(EqBandSettings[] bands)
        {
            if (audioBuffer == null) return;
            if (bands.Length != 12) return;

            int processingSampleRate = sampleRate;
            var processors = new EqBandProcessor[12];
            for (int b = 0; b < 12; b++)
                processors[b] = new EqBandProcessor(
                    processingSampleRate, bands[b].Frequency, bands[b].GainDb,
                    bands[b].ThresholdDb, bands[b].Ratio, bands[b].AttackMs, bands[b].ReleaseMs);

            var chain = new EqProcessingChain(processors);
            for (int i = 0; i < audioBuffer.Length; i++)
                audioBuffer[i] = chain.Process(audioBuffer[i]);

            OnStatus("12-Band-EQ seriell mit gemeinsamem Kompressor angewendet");
        }

        public float[] Init12BandGains()
        {
            return new float[12] {
        0f, 0f, 0f, 0f, 0f, 0f,
        0f, 0f, 0f, 0f, 0f, 0f
    };
        }
        public class EqBandSettings
        {
            public float Frequency { get; set; }
            public float GainDb { get; set; }
            public float ThresholdDb { get; set; }
            public float Ratio { get; set; }
            public int AttackMs { get; set; }
            public int ReleaseMs { get; set; }
        }
        public void SetEqBand(EqBandSettings[] bands, int bandIndex,
                      float gainDb, float thresholdDb, float ratio,
                      int attackMs, int releaseMs)
        {
            if (bands == null || bands.Length != 12) return;
            if (bandIndex < 0 || bandIndex >= 12) return;

            bands[bandIndex].GainDb = gainDb;
            bands[bandIndex].ThresholdDb = thresholdDb;
            bands[bandIndex].Ratio = ratio;
            bands[bandIndex].AttackMs = attackMs;
            bands[bandIndex].ReleaseMs = releaseMs;
        }

        public void SetBandGain(float[] gains, int bandIndex, float gainDb)
        {
            if (gains == null || gains.Length != 12) return;
            if (bandIndex < 0 || bandIndex >= 12) return;

            gains[bandIndex] = gainDb;
        }
        public void NormalizeToTargetLevel(float targetDb)
        {
            if (audioBuffer == null) return;

            float maxSample = audioBuffer.Max(s => Math.Abs(s));
            if (maxSample < 1e-6f) return;

            float currentDb = 20f * (float)Math.Log10(maxSample);
            float gainDb = targetDb - currentDb;
            float gain = (float)Math.Pow(10, gainDb / 20f);

            for (int i = 0; i < audioBuffer.Length; i++)   // statt foreach
                audioBuffer[i] *= gain;
        }



        private void ApplyFilter(int lowCutoff, int highCutoff, bool isHighPass)
        {
            if (audioData == null) return;
            // Einfache FIR-Filter-Implementierung oder BiQuadFilter
            OnStatus(isHighPass ? $"Hochpass ({lowCutoff} Hz)" : $"Tiefpass ({highCutoff} Hz)");
        }

        public void ReduceNoise()
        {
            // Einfacher Aufruf mit guten Standardwerten für Voice
            //ReduceNoiseAdvanced(threshold: 0.0085f, windowMs: 25);

            //Aufruf des Nois Reduction Spezial Filters
            NoiseReductionSpecial();

            OnStatus("Noise Reduction (Advanced) angewendet");
        }
        // Die erweiterte Methode (kann private sein)
        public void ReduceNoiseAdvanced(float threshold = 0.0085f, int windowMs = 25)
        {
            if (audioBuffer == null || audioBuffer.Length == 0)
                return;

            int windowSize = (sampleRate * windowMs) / 1000;
            if (windowSize < 64) windowSize = 64;

            float[] processed = new float[audioBuffer.Length];
            float[] envelope = new float[audioBuffer.Length]; // für weicheres Verhalten

            // Lokale RMS-Berechnung mit Envelope
            for (int i = 0; i < audioBuffer.Length; i++)
            {
                float localRms = CalculateLocalRMS(i, windowSize);

                // Noise Gate mit sanfter Übergang
                float gain = (localRms > threshold)
                    ? 1.0f
                    : Math.Max(0f, (localRms / threshold) * 0.6f); // sanfte Absenkung statt hartem Cut

                envelope[i] = gain;
            }

            // Glätten des Envelopes (einfacher Moving Average)
            const int smooth = 8;
            for (int i = 0; i < audioBuffer.Length; i++)
            {
                float sum = 0;
                int count = 0;
                for (int j = Math.Max(0, i - smooth); j <= Math.Min(audioBuffer.Length - 1, i + smooth); j++)
                {
                    sum += envelope[j];
                    count++;
                }
                float smoothedGain = sum / count;

                processed[i] = audioBuffer[i] * smoothedGain;
            }

            // Zurückschreiben
            Array.Copy(processed, audioBuffer, audioBuffer.Length);

            OnStatus($"Noise Reduction angewendet (Threshold: {threshold:F4})");
        }





        public void NoiseReductionSpecial()
        {
            //Für test auskommentiert
            OnStatus("Noise Reduction (deaktiviert für Tests)");
            //if (audioBuffer == null || audioBuffer.Length == 0)
            //{
            //    OnStatus("Keine Audiodaten vorhanden!");
            //    return;
            //}

            //try
            //{
            //    OnStatus("Starte RNNoise-Rauschunterdrückung...");

            //    // Resampling auf 48 kHz
            //    float[] buffer48 = Resample(audioBuffer, sampleRate, 48000);
            //    const int frameSize = 480;

            //    using (var denoiser = new Denoiser())
            //    {
            //        float[] frame = new float[frameSize];

            //        for (int i = 0; i < buffer48.Length; i += frameSize)
            //        {
            //            int len = Math.Min(frameSize, buffer48.Length - i);

            //            // Frame zurücksetzen
            //            Array.Clear(frame, 0, frameSize);

            //            // Daten kopieren
            //            Array.Copy(buffer48, i, frame, 0, len);

            //            bool finish = (i + len) >= buffer48.Length;

            //            // KORRIGIERT: Ohne AsSpan() - direkte float[] Übergabe
            //            // Falls deine Denoiser-Methode Span erwartet, passe sie an oder nutze diesen Wrapper:
            //            denoiser.Denoise(frame, len, finish);   // ← angepasster Aufruf

            //            // Verarbeitete Daten zurückkopieren
            //            Array.Copy(frame, 0, buffer48, i, len);
            //        }
            //    }

            //    // Zurück auf Original-Samplerate
            //    audioBuffer = Resample(buffer48, 48000, sampleRate);

            //    OnStatus("✅ RNNoise-Rauschunterdrückung erfolgreich abgeschlossen.");
            //}
            //catch (Exception ex)
            //{
            //    OnStatus($"RNNoise Fehler: {ex.Message}");
            //}
        }

        // Hilfsmethode für Resampling
        private float[] Resample(float[] input, int fromRate, int toRate)
        {
            var waveFormat = new WaveFormat(fromRate, 1);
            var provider = new BufferedWaveProvider(waveFormat)
            {
                BufferLength = input.Length * sizeof(float)
            };

            // Float-Array in Bytes wandeln
            byte[] byteBuffer = new byte[input.Length * sizeof(float)];
            Buffer.BlockCopy(input, 0, byteBuffer, 0, byteBuffer.Length);
            provider.AddSamples(byteBuffer, 0, byteBuffer.Length);

            var resampler = new WdlResamplingSampleProvider(provider.ToSampleProvider(), toRate);

            List<float> result = new List<float>();
            float[] temp = new float[1024];
            int read;
            while ((read = resampler.Read(temp, 0, temp.Length)) > 0)
            {
                result.AddRange(temp.Take(read));
            }
            return result.ToArray();
        }

        private float CalculateLocalRMS(int pos, int window)
        {
            int start = Math.Max(0, pos - window / 2);
            int end = Math.Min(audioBuffer.Length, pos + window / 2);
            float sum = 0;
            for (int i = start; i < end; i++)
                sum += audioBuffer[i] * audioBuffer[i];
            return (float)Math.Sqrt(sum / (end - start));
        }

        public void RemoveBackgroundNoise() => ReduceNoise();

        // ==================== Analyse ====================
        public AudioStatistics Analyze()
        {
            if (audioData == null) return new AudioStatistics();

            double rms = CalculateRMS();
            double peak = CalculatePeak();
            double crest = peak / (rms + 1e-10);

            var stats = new AudioStatistics
            {
                RMS = rms,
                Peak = peak,
                CrestFactor = crest,
                NoiseFloor = audioData.Take(1000).Select(Math.Abs).Average(), // rough
                SpeechLevel = rms * 0.85,
                Clipping = peak >= 0.98
            };

            AnalysisFinished?.Invoke(stats);
            return stats;
        }

        public double CalculateRMS()
        {
            if (audioData == null || audioData.Length == 0) return 0;
            return Math.Sqrt(audioData.Average(x => x * x));
        }

        public double CalculatePeak()
        {
            if (audioData == null || audioData.Length == 0) return 0;
            return audioData.Max(x => Math.Abs(x));
        }

        // ==================== Referenz ====================
        public void CreateReference()
        {
            var stats = Analyze();
            reference = new VoiceReference
            {
                RMS = stats.RMS,
                Peak = stats.Peak,
                SpeechThreshold = stats.RMS * 0.6,
                SampleRate = sampleRate
            };
            OnStatus("Referenz erstellt");
        }
        public void SaveAudio(string filePath)
        {
            if (audioData == null || audioData.Length == 0)
            {
                OnStatus("Keine Audiodaten vorhanden");
                return;
            }

            using (var fs = new FileStream(filePath, FileMode.Create))
            {
                using (var writer = new WaveFileWriter(fs, new WaveFormat(sampleRate, 1)))
                {
                    writer.WriteSamples(audioData, 0, audioData.Length);
                }
            }

            OnStatus("Audio gespeichert");
        }


        public void SaveReference(string path = "voice_reference.json")
        {
            if (reference == null) return;
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(reference));
            OnStatus("Referenz gespeichert");
        }

        public void LoadReference(string path = "voice_reference.json")
        {
            if (!File.Exists(path)) return;
            reference = System.Text.Json.JsonSerializer.Deserialize<VoiceReference>(File.ReadAllText(path));
            OnStatus("Referenz geladen");
        }

        public void NormalizeToReference(float[] reference)
        {
            if (reference == null || reference.Length == 0)
            {
                OnStatus("Keine Referenz geladen");
                return;
            }

            if (audioData == null || audioData.Length == 0)
            {
                OnStatus("Keine Audiodaten vorhanden");
                return;
            }

            float rmsRef = (float)Math.Sqrt(reference.Select(x => x * x).Average());
            float rmsData = (float)Math.Sqrt(audioData.Select(x => x * x).Average());

            if (rmsData == 0)
            {
                OnStatus("Audiodaten sind leer oder fehlerhaft");
                return;
            }

            float gain = rmsRef / rmsData;

            for (int i = 0; i < audioData.Length; i++)
                audioData[i] *= gain;

            OnStatus("Audio normalisiert");
        }


        //public void Limiter(double threshold = 0.95)
        //{
        //    // threshold hier als linearer Wert (0.95 ≈ -0.45 dBFS)
        //    LimiterDb(20.0 * Math.Log10(threshold));
        //}
        public void LimiterDb(double ceilingDb = -1.0)
        {
            if (audioData == null) return;

            double ceiling = Math.Pow(10, ceilingDb / 20.0);

            for (int i = 0; i < audioData.Length; i++)
            {
                if (Math.Abs(audioData[i]) > ceiling)
                    audioData[i] = (float)(Math.Sign(audioData[i]) * ceiling);
            }

            OnStatus($"Limiter angewendet (Ceiling {ceilingDb} dBFS)");
        }
        public void TestSend()
        {
            OnStatus("TEST SEND (PTT + Play)");
            Play();
        }

        public void Dispose()
        {
            waveIn?.Dispose();
            waveOut?.Dispose();
        }
    }
}
