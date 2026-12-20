// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace DXVoiceProcessor
{
    internal sealed class EqProfileStore
    {
        private const int CurrentVersion = 1;
        internal const int MaximumCustomProfiles = 10;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private static readonly string[] BuiltInNames =
        {
            "Shure SM7B Style", "Electro-Voice RE20", "Heil Sound PR40",
            "Shure 55 Unidyne", "Heil Sound PR781", "Flat (Reset)"
        };

        private static readonly string[] Frequencies =
        {
            "90", "150", "220", "300", "430", "600",
            "850", "1200", "1700", "2400", "3300", "4700"
        };

        private readonly string filePath;
        private readonly List<CustomEqProfile> profiles = new List<CustomEqProfile>();

        public EqProfileStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DXVoiceProcessor", "equalizer-settings.json"))
        {
        }

        internal EqProfileStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A settings file path is required.", "filePath");
            this.filePath = Path.GetFullPath(filePath);
            LastPreset = "Shure SM7B Style";
            LastSettings = EqualizerForm.CreatePresetSettings(LastPreset);
        }

        public string LastPreset { get; private set; }
        public VoiceAudioEngine.EqBandSettings[] LastSettings { get; private set; }
        public bool LastSettingsModified { get; private set; }
        // Einmess-Basis des Mikrofons; null, solange keine Einmessung übernommen wurde.
        public VoiceAudioEngine.EqBandSettings[] LastCalibrationBase { get; private set; }
        public string LoadWarning { get; private set; }
        public IReadOnlyList<CustomEqProfile> Profiles { get { return profiles.AsReadOnly(); } }

        public void Load()
        {
            if (!File.Exists(filePath))
                return;

            StoreDocument document;
            try
            {
                if (new FileInfo(filePath).Length > 1024 * 1024)
                    throw new InvalidDataException("Die Einstellungsdatei überschreitet die zulässige Größe von 1 MB.");
                string json = File.ReadAllText(filePath);
                document = JsonSerializer.Deserialize<StoreDocument>(json, JsonOptions);
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException ||
                ex is JsonException || ex is NotSupportedException)
            {
                LoadWarning = VoiceLocalization.Translate(
                    "Die gespeicherten EQ-Einstellungen konnten nicht gelesen werden. Es werden die Standardwerte verwendet.\r\n\r\n") +
                    VoiceLocalization.Translate(ex.Message);
                return;
            }

            if (document == null || document.Version != CurrentVersion)
            {
                LoadWarning = VoiceLocalization.Translate(
                    "Die gespeicherten EQ-Einstellungen haben ein ungültiges oder nicht unterstütztes Format. Es werden die Standardwerte verwendet.");
                return;
            }

            var warnings = new List<string>();
            if (document.Profiles != null)
            {
                foreach (CustomEqProfile profile in document.Profiles)
                {
                    if (profiles.Count >= MaximumCustomProfiles)
                    {
                        warnings.Add(VoiceLocalization.Translate("Zusätzliche Profile über dem Limit von 10 wurden ignoriert."));
                        break;
                    }

                    string error;
                    if (!IsValidProfile(profile, out error) ||
                        profiles.Any(existing => string.Equals(
                            existing.Name, profile.Name, StringComparison.OrdinalIgnoreCase)))
                    {
                        warnings.Add(VoiceLocalization.Translate("Ein ungültiges oder doppeltes eigenes EQ-Profil wurde ignoriert."));
                        continue;
                    }

                    profiles.Add(Clone(profile));
                }
            }

            if (!IsValidName(document.LastPreset) ||
                !IsBuiltIn(document.LastPreset) && FindProfile(document.LastPreset) == null ||
                !IsValidSettings(document.LastSettings))
            {
                warnings.Add(VoiceLocalization.Translate("Das zuletzt verwendete Preset war ungültig; Standardwerte werden verwendet."));
            }
            else
            {
                LastPreset = document.LastPreset;
                LastSettings = CloneSettings(document.LastSettings);
                LastSettingsModified = document.LastSettingsModified;
            }

            if (document.CalibrationBase != null)
            {
                if (IsValidSettings(document.CalibrationBase))
                    LastCalibrationBase = CloneSettings(document.CalibrationBase);
                else
                    warnings.Add(VoiceLocalization.Translate(
                        "Die gespeicherte Einmess-Basis war ungültig und wurde ignoriert."));
            }

            if (warnings.Count > 0)
                LoadWarning = string.Join("\r\n", warnings.Distinct().ToArray());
        }

        public void SaveProfile(string name, VoiceAudioEngine.EqBandSettings[] settings)
        {
            name = (name ?? string.Empty).Trim();
            if (!IsValidName(name))
                throw new ArgumentException("Der Profilname muss 1 bis 40 Zeichen lang sein.", "name");
            if (IsBuiltIn(name))
                throw new ArgumentException("Der Name ist bereits für ein integriertes Preset reserviert.", "name");
            if (!IsValidSettings(settings))
                throw new ArgumentException("Die EQ-Werte sind ungültig.", "settings");

            CustomEqProfile existing = FindProfile(name);
            if (existing == null && profiles.Count >= MaximumCustomProfiles)
                throw new InvalidOperationException("Es können höchstens 10 eigene Profile gespeichert werden.");

            var replacement = new CustomEqProfile
            {
                Name = name,
                Settings = CloneSettings(settings)
            };
            int index = existing == null ? -1 : profiles.IndexOf(existing);
            VoiceAudioEngine.EqBandSettings[] previousSettings = LastSettings;
            bool previousModified = LastSettingsModified;
            if (index >= 0)
                profiles[index] = replacement;
            else
                profiles.Add(replacement);
            if (string.Equals(LastPreset, name, StringComparison.OrdinalIgnoreCase))
            {
                LastSettings = CloneSettings(settings);
                LastSettingsModified = false;
            }

            try
            {
                SaveDocument();
            }
            catch
            {
                if (index >= 0)
                    profiles[index] = existing;
                else
                    profiles.Remove(replacement);
                LastSettings = previousSettings;
                LastSettingsModified = previousModified;
                throw;
            }
        }

        public void DeleteProfile(string name)
        {
            CustomEqProfile profile = FindProfile(name);
            if (profile == null)
                throw new InvalidOperationException("Das eigene EQ-Profil wurde nicht gefunden.");

            int index = profiles.IndexOf(profile);
            string previousPreset = LastPreset;
            VoiceAudioEngine.EqBandSettings[] previousSettings = LastSettings;
            bool previousModified = LastSettingsModified;
            profiles.RemoveAt(index);
            if (string.Equals(LastPreset, profile.Name, StringComparison.OrdinalIgnoreCase))
            {
                LastPreset = "Flat (Reset)";
                LastSettings = EqualizerForm.CombineWithBase(
                    EqualizerForm.CreatePresetSettings(LastPreset), LastCalibrationBase);
                LastSettingsModified = false;
            }
            try
            {
                SaveDocument();
            }
            catch
            {
                profiles.Insert(index, profile);
                LastPreset = previousPreset;
                LastSettings = previousSettings;
                LastSettingsModified = previousModified;
                throw;
            }
        }

        public void SaveLastSelection(
            string presetName, VoiceAudioEngine.EqBandSettings[] settings, bool modified,
            VoiceAudioEngine.EqBandSettings[] calibrationBase = null)
        {
            if (!IsValidName(presetName) ||
                !IsBuiltIn(presetName) && FindProfile(presetName) == null ||
                !IsValidSettings(settings) ||
                calibrationBase != null && !IsValidSettings(calibrationBase))
                throw new ArgumentException("Das ausgewählte EQ-Preset oder seine Werte sind ungültig.");

            string previousPreset = LastPreset;
            VoiceAudioEngine.EqBandSettings[] previousSettings = LastSettings;
            bool previousModified = LastSettingsModified;
            VoiceAudioEngine.EqBandSettings[] previousBase = LastCalibrationBase;
            LastPreset = presetName;
            LastSettings = CloneSettings(settings);
            LastSettingsModified = modified;
            LastCalibrationBase = calibrationBase == null ? null : CloneSettings(calibrationBase);
            try
            {
                SaveDocument();
            }
            catch
            {
                LastPreset = previousPreset;
                LastSettings = previousSettings;
                LastSettingsModified = previousModified;
                LastCalibrationBase = previousBase;
                throw;
            }
        }

        public CustomEqProfile FindProfile(string name)
        {
            return profiles.FirstOrDefault(profile =>
                string.Equals(profile.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        internal static bool IsBuiltIn(string name)
        {
            return BuiltInNames.Any(builtIn =>
                string.Equals(builtIn, name, StringComparison.OrdinalIgnoreCase));
        }

        private void SaveDocument()
        {
            var document = new StoreDocument
            {
                Version = CurrentVersion,
                LastPreset = LastPreset,
                LastSettings = CloneSettings(LastSettings),
                LastSettingsModified = LastSettingsModified,
                CalibrationBase = LastCalibrationBase == null ? null : CloneSettings(LastCalibrationBase),
                Profiles = profiles.Select(Clone).ToList()
            };

            Directory.CreateDirectory(Path.GetDirectoryName(filePath));
            string temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(document, JsonOptions));
                if (File.Exists(filePath))
                    File.Replace(temporaryPath, filePath, null);
                else
                    File.Move(temporaryPath, filePath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private static bool IsValidProfile(CustomEqProfile profile, out string error)
        {
            error = null;
            if (profile == null || !IsValidName(profile.Name) || IsBuiltIn(profile.Name) ||
                !IsValidSettings(profile.Settings))
            {
                error = "Invalid profile";
                return false;
            }
            return true;
        }

        private static bool IsValidName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) &&
                name.Trim().Length <= 40 &&
                string.Equals(name, name.Trim(), StringComparison.Ordinal) &&
                !name.Any(char.IsControl);
        }

        private static bool IsValidSettings(VoiceAudioEngine.EqBandSettings[] settings)
        {
            if (settings == null || settings.Length != 12)
                return false;

            for (int i = 0; i < settings.Length; i++)
            {
                VoiceAudioEngine.EqBandSettings band = settings[i];
                if (band == null ||
                    !IsFinite(band.Frequency) ||
                    Math.Abs(band.Frequency - float.Parse(Frequencies[i],
                        System.Globalization.CultureInfo.InvariantCulture)) > 0.1f ||
                    !IsFinite(band.GainDb) || band.GainDb < -24f || band.GainDb > 12f ||
                    !IsFinite(band.ThresholdDb) || band.ThresholdDb < -60f || band.ThresholdDb > 0f ||
                    !IsFinite(band.Ratio) || band.Ratio < 1f || band.Ratio > 30f ||
                    band.AttackMs < 1 || band.AttackMs > 300 ||
                    band.ReleaseMs < 10 || band.ReleaseMs > 2000)
                    return false;
            }

            return true;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static VoiceAudioEngine.EqBandSettings[] CloneSettings(
            VoiceAudioEngine.EqBandSettings[] settings)
        {
            if (settings == null)
                return null;

            return settings.Select(band => band == null ? null : new VoiceAudioEngine.EqBandSettings
            {
                Frequency = band.Frequency,
                GainDb = band.GainDb,
                ThresholdDb = band.ThresholdDb,
                Ratio = band.Ratio,
                AttackMs = band.AttackMs,
                ReleaseMs = band.ReleaseMs
            }).ToArray();
        }

        private static CustomEqProfile Clone(CustomEqProfile profile)
        {
            return new CustomEqProfile
            {
                Name = profile.Name,
                Settings = CloneSettings(profile.Settings)
            };
        }

        private sealed class StoreDocument
        {
            public StoreDocument() { }
            public int Version { get; set; }
            public string LastPreset { get; set; }
            public VoiceAudioEngine.EqBandSettings[] LastSettings { get; set; }
            public bool LastSettingsModified { get; set; }
            public VoiceAudioEngine.EqBandSettings[] CalibrationBase { get; set; }
            public List<CustomEqProfile> Profiles { get; set; }
        }
    }

    internal sealed class CustomEqProfile
    {
        public CustomEqProfile() { }
        public string Name { get; set; }
        public VoiceAudioEngine.EqBandSettings[] Settings { get; set; }
    }
}
