// DX Voice Processor
// Copyright (c) 2026 Jürgen Häfele
// Licensed under the GPL-3.0 license
// See LICENSE file in the project root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace DXVoiceProcessor
{
    internal sealed class UserPreferences
    {
        public int Version { get; set; } = 1;
        public string Language { get; set; } = "de";
        public int InputDevice { get; set; }
        public int OutputDevice { get; set; }
        public bool NoiseSuppressionEnabled { get; set; } = true;
        public bool MiniMode { get; set; }
        public string PttMode { get; set; } = "vox";
        public string RigctlHost { get; set; } = "127.0.0.1";
        public int RigctlPort { get; set; } = 4532;
        public string SerialPortName { get; set; } = "";
        public string SerialLine { get; set; } = "RTS";
        public int WindowX { get; set; } = int.MinValue;
        public int WindowY { get; set; } = int.MinValue;
    }

    internal sealed class UserPreferencesStore
    {
        private readonly string filePath;

        public UserPreferencesStore()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DXVoiceProcessor", "user-settings.json"))
        {
        }

        internal UserPreferencesStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("A settings file path is required.", "filePath");
            this.filePath = Path.GetFullPath(filePath);
        }

        public string LoadWarning { get; private set; }

        public UserPreferences Load()
        {
            if (!File.Exists(filePath))
                return new UserPreferences();

            try
            {
                if (new FileInfo(filePath).Length > 64 * 1024)
                    throw new InvalidDataException("The settings file exceeds the 64 KB limit.");

                UserPreferences preferences = JsonSerializer.Deserialize<UserPreferences>(
                    File.ReadAllText(filePath));
                if (preferences == null || preferences.Version != 1)
                    throw new InvalidDataException("The settings file has an unsupported format.");

                if (preferences.Language != "de" &&
                    preferences.Language != "en" &&
                    preferences.Language != "es")
                    preferences.Language = "de";

                if (preferences.InputDevice < 0)
                    preferences.InputDevice = 0;
                if (preferences.OutputDevice < 0)
                    preferences.OutputDevice = 0;
                if (preferences.PttMode != "rigctl" && preferences.PttMode != "serial")
                    preferences.PttMode = "vox";
                if (string.IsNullOrWhiteSpace(preferences.RigctlHost))
                    preferences.RigctlHost = "127.0.0.1";
                if (preferences.RigctlPort < 1 || preferences.RigctlPort > 65535)
                    preferences.RigctlPort = 4532;
                if (preferences.SerialLine != "DTR")
                    preferences.SerialLine = "RTS";
                return preferences;
            }
            catch (Exception ex) when (
                ex is IOException || ex is UnauthorizedAccessException ||
                ex is System.Security.SecurityException ||
                ex is JsonException || ex is NotSupportedException)
            {
                LoadWarning = VoiceLocalization.Translate(
                    "Saved preferences could not be read. Default settings will be used.\r\n\r\n") +
                    ex.Message;
                return new UserPreferences();
            }
        }

        public void Save(UserPreferences preferences)
        {
            if (preferences == null)
                throw new ArgumentNullException("preferences");

            string directory = Path.GetDirectoryName(filePath);
            Directory.CreateDirectory(directory);
            string temporaryPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string json = JsonSerializer.Serialize(preferences,
                new JsonSerializerOptions { WriteIndented = true });
            try
            {
                File.WriteAllText(temporaryPath, json);
                if (File.Exists(filePath))
                {
                    try
                    {
                        File.Replace(temporaryPath, filePath, null);
                    }
                    catch (Exception replaceError) when (
                        replaceError is IOException || replaceError is UnauthorizedAccessException)
                    {
                        try
                        {
                            using (var stream = new FileStream(
                                filePath, FileMode.Create, FileAccess.Write, FileShare.None))
                            using (var writer = new StreamWriter(stream))
                                writer.Write(json);
                        }
                        catch (Exception writeError) when (
                            writeError is IOException || writeError is UnauthorizedAccessException ||
                            writeError is System.Security.SecurityException ||
                            writeError is ArgumentException || writeError is NotSupportedException)
                        {
                            throw new IOException(
                                "The settings file could not be atomically replaced or written directly. " +
                                "Replace error: " + replaceError.Message +
                                " Direct-write error: " + writeError.Message,
                                new AggregateException(replaceError, writeError));
                        }
                    }
                }
                else
                    File.Move(temporaryPath, filePath);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }
    }

    internal static class VoiceLocalization
    {
        private static readonly Dictionary<string, string[]> Translations =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                { "DX Voice Processor", new[] { "DX Voice Processor", "DX Voice Processor", "DX Voice Processor" } },
                { "Echtzeit-Sprachverarbeitung für Funk und Kommunikation", new[] { "Echtzeit-Sprachverarbeitung für Funk und Kommunikation", "Real-time voice processing for radio and communications", "Procesamiento de voz en tiempo real para radio y comunicaciones" } },
                { "Sprache:", new[] { "Sprache:", "Language:", "Idioma:" } },
                { "Saved preferences could not be read. Default settings will be used.\r\n\r\n", new[] { "Gespeicherte Einstellungen konnten nicht gelesen werden. Standardwerte werden verwendet.\r\n\r\n", "Saved preferences could not be read. Default settings will be used.\r\n\r\n", "No se pudo leer la configuración guardada. Se usarán los valores predeterminados.\r\n\r\n" } },
                { "Die gespeicherten EQ-Einstellungen konnten nicht gelesen werden. Es werden die Standardwerte verwendet.\r\n\r\n", new[] { "Die gespeicherten EQ-Einstellungen konnten nicht gelesen werden. Es werden die Standardwerte verwendet.\r\n\r\n", "Saved EQ settings could not be read. Default settings will be used.\r\n\r\n", "No se pudo leer la configuración guardada del EQ. Se usarán los valores predeterminados.\r\n\r\n" } },
                { "Die gespeicherten EQ-Einstellungen haben ein ungültiges oder nicht unterstütztes Format. Es werden die Standardwerte verwendet.", new[] { "Die gespeicherten EQ-Einstellungen haben ein ungültiges oder nicht unterstütztes Format. Es werden die Standardwerte verwendet.", "The saved EQ settings have an invalid or unsupported format. Default settings will be used.", "La configuración guardada del EQ tiene un formato no válido o no compatible. Se usarán los valores predeterminados." } },
                { "Zusätzliche Profile über dem Limit von 10 wurden ignoriert.", new[] { "Zusätzliche Profile über dem Limit von 10 wurden ignoriert.", "Additional profiles exceeding the limit of 10 were ignored.", "Se ignoraron los perfiles adicionales que superan el límite de 10." } },
                { "Ein ungültiges oder doppeltes eigenes EQ-Profil wurde ignoriert.", new[] { "Ein ungültiges oder doppeltes eigenes EQ-Profil wurde ignoriert.", "An invalid or duplicate custom EQ profile was ignored.", "Se ignoró un perfil de EQ personalizado no válido o duplicado." } },
                { "Das zuletzt verwendete Preset war ungültig; Standardwerte werden verwendet.", new[] { "Das zuletzt verwendete Preset war ungültig; Standardwerte werden verwendet.", "The last-used preset was invalid; default settings will be used.", "El último preajuste usado no era válido; se usarán los valores predeterminados." } },
                { "nicht verfügbar", new[] { "nicht verfügbar", "unavailable", "no disponible" } },
                { "Vollansicht öffnen", new[] { "Vollansicht öffnen", "Open full view", "Abrir vista completa" } },
                { "Mini-Modus öffnen", new[] { "Mini-Modus öffnen", "Open mini mode", "Abrir modo mini" } },
                { "Eingang:", new[] { "Eingang:", "Input:", "Entrada:" } },
                { "Ausgang:", new[] { "Ausgang:", "Output:", "Salida:" } },
                { "Signalverarbeitung", new[] { "Signalverarbeitung", "Signal processing", "Procesamiento de señal" } },
                { "RNNoise-Unterdrückung", new[] { "RNNoise-Unterdrückung", "RNNoise suppression", "Reducción de ruido RNNoise" } },
                { "12-Band-EQ einstellen ...", new[] { "12-Band-EQ einstellen ...", "Configure 12-band EQ...", "Config. EQ 12 Bandas" } },
                { "PTT halten", new[] { "PTT halten", "Hold PTT", "Mantener PTT" } },
                { "PTT 1 Min", new[] { "PTT 1 Min", "PTT 1 min", "PTT 1 min" } },
                { "PTT-Steuerung:", new[] { "PTT-Steuerung:", "PTT control:", "Control de PTT:" } },
                { "VOX (Funkgerät)", new[] { "VOX (Funkgerät)", "Radio VOX", "VOX de la radio" } },
                { "rigctl-Server", new[] { "rigctl-Server", "rigctl server", "Servidor rigctl" } },
                { "COM-Schnittstelle", new[] { "COM-Schnittstelle", "Serial port", "Puerto COM" } },
                { "Server:", new[] { "Server:", "Server:", "Servidor:" } },
                { "Port:", new[] { "Port:", "Port:", "Puerto:" } },
                { "Leitung:", new[] { "Leitung:", "Line:", "Línea:" } },
                { "COM:", new[] { "COM:", "COM:", "COM:" } },
                { "Keine COM-Ports gefunden", new[] { "Keine COM-Ports gefunden", "No COM ports found", "No se encontraron puertos COM" } },
                { "PTT is already active.", new[] { "PTT ist bereits aktiv.", "PTT is already active.", "El PTT ya está activo." } },
                { "Select a serial COM port for PTT control.", new[] { "Wählen Sie für die PTT-Steuerung einen seriellen COM-Port aus.", "Select a serial COM port for PTT control.", "Seleccione un puerto COM serie para controlar el PTT." } },
                { "Enter a rigctl server address.", new[] { "Geben Sie die Adresse des rigctl-Servers ein.", "Enter a rigctl server address.", "Introduzca la dirección del servidor rigctl." } },
                { "The rigctl server port must be between 1 and 65535.", new[] { "Der rigctl-Server-Port muss zwischen 1 und 65535 liegen.", "The rigctl server port must be between 1 and 65535.", "El puerto del servidor rigctl debe estar entre 1 y 65535." } },
                { "The selected PTT control mode is not supported.", new[] { "Der ausgewählte PTT-Steuerungsmodus wird nicht unterstützt.", "The selected PTT control mode is not supported.", "El modo de control PTT seleccionado no es compatible." } },
                { "Timed out connecting to the rigctl server.", new[] { "Zeitüberschreitung beim Verbinden mit dem rigctl-Server.", "Timed out connecting to the rigctl server.", "Se agotó el tiempo de conexión con el servidor rigctl." } },
                { "The rigctl server rejected the PTT command: ", new[] { "Der rigctl-Server hat den PTT-Befehl abgelehnt: ", "The rigctl server rejected the PTT command: ", "El servidor rigctl rechazó el comando PTT: " } },
                { "no response", new[] { "keine Antwort", "no response", "sin respuesta" } },
                { "12-Band Equalizer", new[] { "12-Band Equalizer", "12-band equalizer", "Ecualizador de 12 bandas" } },
                { "Preset:", new[] { "Preset:", "Preset:", "Preajuste:" } },
                { "Einmessen", new[] { "Einmessen", "Calibrate", "Calibrar" } },
                { "Profil speichern ...", new[] { "Profil speichern ...", "Save profile...", "Guardar perfil..." } },
                { "Profil löschen", new[] { "Profil löschen", "Delete profile", "Eliminar perfil" } },
                { "Band", new[] { "Band", "Band", "Banda" } },
                { "Freq.", new[] { "Freq.", "Freq.", "Frec." } },
                { "Gain", new[] { "Gain", "Gain", "Ganancia" } },
                { "Threshold", new[] { "Threshold", "Threshold", "Umbral" } },
                { "Ratio", new[] { "Ratio", "Ratio", "Relación" } },
                { "Attack ms", new[] { "Attack ms", "Attack ms", "Ataque ms" } },
                { "Release ms", new[] { "Release ms", "Release ms", "Liberación ms" } },
                { "GR (0–60 dB)", new[] { "GR (0–60 dB)", "GR (0–60 dB)", "Red. ganancia (0–60 dB)" } },
                { "PTT einschalten", new[] { "PTT einschalten", "Enable PTT", "Activar PTT" } },
                { "Abbruch", new[] { "Abbruch", "Cancel", "Cancelar" } },
                { "Auswahl verwerfen", new[] { "Auswahl verwerfen", "Discard changes", "Descartar cambios" } },
                { "Anwenden", new[] { "Anwenden", "Apply", "Aplicar" } },
                { "PTT wird beendet ...", new[] { "PTT wird beendet ...", "Stopping PTT...", "Deteniendo PTT..." } },
                { "PTT ausschalten", new[] { "PTT ausschalten", "Disable PTT", "Desactivar PTT" } },
                { "Dieser Name ist bereits für ein integriertes Preset reserviert.", new[] { "Dieser Name ist bereits für ein integriertes Preset reserviert.", "This name is reserved for a built-in preset.", "Este nombre está reservado para un preajuste integrado." } },
                { "EQ-Profil", new[] { "EQ-Profil", "EQ profile", "Perfil de EQ" } },
                { "Das Profil \"{0}\" existiert bereits. Soll es mit den aktuellen Werten überschrieben werden?", new[] { "Das Profil \"{0}\" existiert bereits. Soll es mit den aktuellen Werten überschrieben werden?", "The profile \"{0}\" already exists. Overwrite it with the current values?", "El perfil \"{0}\" ya existe. ¿Sobrescribirlo con los valores actuales?" } },
                { "EQ-Profil überschreiben", new[] { "EQ-Profil überschreiben", "Overwrite EQ profile", "Sobrescribir perfil de EQ" } },
                { "Das EQ-Profil konnte nicht gespeichert werden.\r\n\r\n", new[] { "Das EQ-Profil konnte nicht gespeichert werden.\r\n\r\n", "The EQ profile could not be saved.\r\n\r\n", "No se pudo guardar el perfil de EQ.\r\n\r\n" } },
                { "Mikrofone konnten nicht ermittelt werden.\r\n\r\n", new[] { "Mikrofone konnten nicht ermittelt werden.\r\n\r\n", "Microphones could not be detected.\r\n\r\n", "No se pudieron detectar los micrófonos.\r\n\r\n" } },
                { "Es ist kein gültiges Mikrofon ausgewählt. Bitte zuerst ein Mikrofon auswählen.", new[] { "Es ist kein gültiges Mikrofon ausgewählt. Bitte zuerst ein Mikrofon auswählen.", "No valid microphone is selected. Select a microphone first.", "No hay un micrófono válido seleccionado. Seleccione uno primero." } },
                { "Das ausgewählte Mikrofon ist nicht verfügbar.\r\n\r\n", new[] { "Das ausgewählte Mikrofon ist nicht verfügbar.\r\n\r\n", "The selected microphone is unavailable.\r\n\r\n", "El micrófono seleccionado no está disponible.\r\n\r\n" } },
                { "Das eigene Profil \"{0}\" dauerhaft löschen und auf „Flat (Reset)“ wechseln?", new[] { "Das eigene Profil \"{0}\" dauerhaft löschen und auf „Flat (Reset)“ wechseln?", "Permanently delete the custom profile \"{0}\" and switch to “Flat (Reset)”?",
                    "¿Eliminar permanentemente el perfil personalizado \"{0}\" y cambiar a «Flat (Reset)»?" } },
                { "EQ-Profil löschen", new[] { "EQ-Profil löschen", "Delete EQ profile", "Eliminar perfil de EQ" } },
                { "Das EQ-Profil konnte nicht gelöscht werden.\r\n\r\n", new[] { "Das EQ-Profil konnte nicht gelöscht werden.\r\n\r\n", "The EQ profile could not be deleted.\r\n\r\n", "No se pudo eliminar el perfil de EQ.\r\n\r\n" } },
                { "EQ-Profil speichern", new[] { "EQ-Profil speichern", "Save EQ profile", "Guardar perfil de EQ" } },
                { "Name des eigenen EQ-Profils (max. 40 Zeichen):", new[] { "Name des eigenen EQ-Profils (max. 40 Zeichen):", "Custom EQ profile name (max. 40 characters):", "Nombre del perfil de EQ personalizado (máx. 40 caracteres):" } },
                { "Speichern", new[] { "Speichern", "Save", "Guardar" } },
                { "Abbrechen", new[] { "Abbrechen", "Cancel", "Cancelar" } },
                { "Preset geändert", new[] { "Preset geändert", "Preset modified", "Preajuste modificado" } },
                { "Preset unverändert", new[] { "Preset unverändert", "Preset unchanged", "Preajuste sin cambios" } },
                { "Mikrofon einmessen", new[] { "Mikrofon einmessen", "Microphone calibration", "Calibración del micrófono" } },
                { "Guten Abend, hier ist meine Stimme. Ich spreche ruhig und deutlich. In diesem kurzen Test lese ich einen Satz und zähle von eins bis fünf.", new[] { "Guten Abend, hier ist meine Stimme. Ich spreche ruhig und deutlich. In diesem kurzen Test lese ich einen Satz und zähle von eins bis fünf. 1, 2, 3, 4, 5.", "Good evening, this is my voice. I am speaking calmly and clearly. In this short test, I will read a sentence and count from one to five. 1, 2, 3, 4, 5.", "Buenas tardes, esta es mi voz. Hablo con calma y claridad. En esta breve prueba leeré una frase y contaré del uno al cinco. 1, 2, 3, 4, 5." } },
                { "Aufnahme starten", new[] { "Aufnahme starten", "Start recording", "Iniciar grabación" } },
                { "Einmessung – EQ-Vorschlag", new[] { "Einmessung – EQ-Vorschlag", "Calibration – EQ suggestion", "Calibración – sugerencia de EQ" } },
                { "Mikrofon: {0}. Aufnahme dauert etwa 8 Sekunden.", new[] { "Mikrofon: {0}. Aufnahme dauert etwa 8 Sekunden.", "Microphone: {0}. Recording takes about 8 seconds.", "Micrófono: {0}. La grabación dura unos 8 segundos." } },
                { "Aufnahme läuft – noch etwa {0} Sekunden. Bitte weiter vorlesen.", new[] { "Aufnahme läuft – noch etwa {0} Sekunden. Bitte weiter vorlesen.", "Recording in progress – about {0} seconds left. Please keep reading.", "Grabando – quedan unos {0} segundos. Siga leyendo, por favor." } },
                { "Sprachpegel {0:0} dBFS  ·  Rauschen {1:0} dBFS  ·  Sprache {2} s  ·  Clipping {3:0.00}%", new[] { "Sprachpegel {0:0} dBFS  ·  Rauschen {1:0} dBFS  ·  Sprache {2} s  ·  Clipping {3:0.00}%", "Speech level {0:0} dBFS  ·  Noise {1:0} dBFS  ·  Speech {2} s  ·  Clipping {3:0.00}%", "Nivel de voz {0:0} dBFS  ·  Ruido {1:0} dBFS  ·  Voz {2} s  ·  Recorte {3:0.00}%" } },
                { "Pegel zu hoch", new[] { "Pegel zu hoch", "Level too high", "Nivel demasiado alto" } },
                { "Erhöhtes Hintergrundrauschen erkannt (Rauschboden {0:0} dBFS, Sprachabstand {1:0} dB). Ruhigere Umgebung oder höheren Mikrofonabstand prüfen.", new[] { "Erhöhtes Hintergrundrauschen erkannt (Rauschboden {0:0} dBFS, Sprachabstand {1:0} dB). Ruhigere Umgebung oder höheren Mikrofonabstand prüfen.", "Elevated background noise detected (noise floor {0:0} dBFS, speech-to-noise ratio {1:0} dB). Try a quieter environment or move closer to the microphone.", "Se detectó ruido de fondo elevado (ruido {0:0} dBFS, relación voz/ruido {1:0} dB). Pruebe un entorno más silencioso o acérquese al micrófono." } },
                { "Leichte Übersteuerung erkannt ({0:0.00}%); der EQ-Vorschlag wurde begrenzt.", new[] { "Leichte Übersteuerung erkannt ({0:0.00}%); der EQ-Vorschlag wurde begrenzt.", "Slight clipping detected ({0:0.00}%); the EQ suggestion was limited.", "Se detectó una ligera saturación ({0:0.00}%); se limitó la sugerencia de EQ." } },
                { "Die Aufnahme ist stark übersteuert ({0:0.0}% der Samples clippen). Mikrofonpegel senken und erneut einmessen.", new[] { "Die Aufnahme ist stark übersteuert ({0:0.0}% der Samples clippen). Mikrofonpegel senken und erneut einmessen.", "The recording is heavily clipped ({0:0.0}% of samples). Lower the microphone level and calibrate again.", "La grabación está muy saturada ({0:0.0}% de las muestras). Baje el nivel del micrófono y vuelva a calibrar." } },
                { "Die Mikrofonaufnahme wurde vorzeitig beendet. Bitte Mikrofonzugriff prüfen.", new[] { "Die Mikrofonaufnahme wurde vorzeitig beendet. Bitte Mikrofonzugriff prüfen.", "The microphone recording ended early. Check microphone access.", "La grabación del micrófono terminó antes de tiempo. Compruebe el acceso al micrófono." } },
                { "Die aktuellen EQ-Werte sind ungültig.", new[] { "Die aktuellen EQ-Werte sind ungültig.", "The current EQ values are invalid.", "Los valores actuales del EQ no son válidos." } },
                { "Die Mikrofonaufnahme enthält ungültige Audiodaten.", new[] { "Die Mikrofonaufnahme enthält ungültige Audiodaten.", "The microphone recording contains invalid audio data.", "La grabación del micrófono contiene datos de audio no válidos." } },
                { "Der Profilname muss 1 bis 40 Zeichen lang sein.", new[] { "Der Profilname muss 1 bis 40 Zeichen lang sein.", "The profile name must be between 1 and 40 characters.", "El nombre del perfil debe tener entre 1 y 40 caracteres." } },
                { "Band ", new[] { "Band ", "Band ", "Banda " } },
                { "Pegel", new[] { "Pegel", "Level", "Nivel" } },
                { "Gain neutral", new[] { "Gain neutral", "Neutral gain", "Ganancia neutra" } },
                { "Gain Basis", new[] { "Gain Basis", "Base gain", "Ganancia base" } },
                { "Kompressor", new[] { "Kompressor", "Compressor", "Compresor" } },
                { "Vorschlag übernehmen", new[] { "Vorschlag übernehmen", "Apply suggestion", "Aplicar sugerencia" } },
                { "Verwerfen", new[] { "Verwerfen", "Discard", "Descartar" } },
                { "PTT Fehler: ", new[] { "PTT Fehler: ", "PTT error: ", "Error de PTT: " } },
                { "Die aktuelle EQ-Auswahl konnte nicht dauerhaft gespeichert werden.\r\n\r\n", new[] { "Die aktuelle EQ-Auswahl konnte nicht dauerhaft gespeichert werden.\r\n\r\n", "The current EQ selection could not be saved.\r\n\r\n", "No se pudo guardar la selección actual de EQ.\r\n\r\n" } },
                { "EQ übernommen.", new[] { "EQ übernommen.", "EQ applied.", "EQ aplicado." } },
                { "Geändert: Preset ", new[] { "Geändert: Preset ", "Modified: preset ", "Modificado: preajuste " } },
                { "Preset: ", new[] { "Preset: ", "Preset: ", "Preajuste: " } },
                { "Signalweg: Hochpass → Tiefpass → RNNoise ", new[] { "Signalweg: Hochpass → Tiefpass → RNNoise ", "Signal chain: high-pass → low-pass → RNNoise ", "Cadena de señal: paso alto → paso bajo → RNNoise " } },
                { "ein", new[] { "ein", "on", "activado" } },
                { "aus", new[] { "aus", "off", "desactivado" } },
                { " → Noise-Gate → EQ → Broadcast-Chain.", new[] { " → Noise-Gate → EQ → Broadcast-Chain.", " → noise gate → EQ → broadcast chain.", " → puerta de ruido → EQ → cadena de emisión." } },
                { "PTT-Zeit auf 60 Sekunden zurückgesetzt.", new[] { "PTT-Zeit auf 60 Sekunden zurückgesetzt.", "PTT timer reset to 60 seconds.", "Temporizador de PTT restablecido a 60 segundos." } },
                { "Noch {0:00} s – Klick: +60 s", new[] { "Noch {0:00} s – Klick: +60 s", "{0:00} s left – click: +60 s", "Quedan {0:00} s – clic: +60 s" } },
                { "PTT aktiv {0:00} s", new[] { "PTT aktiv {0:00} s", "PTT active {0:00} s", "PTT activo {0:00} s" } },
                { "PTT aktiv 60 s", new[] { "PTT aktiv 60 s", "PTT active 60 s", "PTT activo 60 s" } },
                { "PTT beenden", new[] { "PTT beenden", "Stop PTT", "Detener PTT" } },
                { "Senden ... (loslassen)", new[] { "Senden ... (loslassen)", "Transmitting... (release)", "Transmitiendo... (suelte)" } },
                { "Live-Signal aktiv.", new[] { "Live-Signal aktiv.", "Live signal active.", "Señal en directo activa." } },
                { "Bereit.", new[] { "Bereit.", "Ready.", "Listo." } },
                { "Hochpass", new[] { "Hochpass", "High-pass", "Paso alto" } },
                { "Tiefpass", new[] { "Tiefpass", "Low-pass", "Paso bajo" } },
                { "Bitte diesen Text in normaler Sprechlautstärke vorlesen:", new[] { "Bitte diesen Text in normaler Sprechlautstärke vorlesen.", "Please read this text aloud at a normal speaking volume.", "Por favor, lee este texto en voz alta a un volumen normal." } },
                { "Bitte eine gültige Eingabe-Soundkarte auswählen.", new[] { "Bitte eine gültige Eingabe-Soundkarte auswählen.", "Select a valid input sound device.", "Seleccione un dispositivo de entrada válido." } },
                { "Bitte eine gültige Ausgabe-Soundkarte auswählen.", new[] { "Bitte eine gültige Ausgabe-Soundkarte auswählen.", "Select a valid output sound device.", "Seleccione un dispositivo de salida válido." } },
                { "Es wurde keine ausreichende Sprache erkannt. Bitte den Satz vollständig und in normaler Lautstärke vorlesen und den Mikrofonpegel prüfen.", new[] { "Es wurde keine ausreichende Sprache erkannt. Bitte den Satz vollständig und in normaler Lautstärke vorlesen und den Mikrofonpegel prüfen.", "Not enough speech was detected. Read the full sentence at a normal volume and check the microphone level.", "No se detectó suficiente voz. Lea la frase completa a volumen normal y compruebe el nivel del micrófono." } },
                { "Keine Sprache erkannt. Sie können die Einmessung erneut starten.", new[] { "Keine Sprache erkannt. Sie können die Einmessung erneut starten.", "No speech detected. You can start calibration again.", "No se detectó voz. Puede iniciar la calibración de nuevo." } },
                { "Einmessung abgebrochen.", new[] { "Einmessung abgebrochen.", "Calibration cancelled.", "Calibración cancelada." } },
                { "Einmessung fehlgeschlagen. Sie können es erneut versuchen.", new[] { "Einmessung fehlgeschlagen. Sie können es erneut versuchen.", "Calibration failed. You can try again.", "La calibración falló. Puede intentarlo de nuevo." } },
                { "Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons. Mikrofon-Presets werden auf diese Basis addiert; erst „Anwenden“ ändert den aktiven EQ.", new[] { "Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons. Mikrofon-Presets werden auf diese Basis addiert; erst „Anwenden“ ändert den aktiven EQ.", "The suggestion (max. ±3 dB EQ) becomes the microphone's calibration base. Microphone presets are added on top of this base; only Apply changes the active EQ.", "La sugerencia (máx. ±3 dB EQ) se convierte en la base de calibración del micrófono. Los preajustes de micrófono se suman a esta base; solo Aplicar cambia el EQ activo." } },
                { "Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons; Presets werden darauf addiert. Erst „Anwenden“ ändert den aktiven EQ.", new[] { "Der Vorschlag (max. ±3 dB EQ) wird zur Einmess-Basis des Mikrofons; Presets werden darauf addiert. Erst „Anwenden“ ändert den aktiven EQ.", "The suggestion (max. ±3 dB EQ) becomes the microphone's calibration base; presets are added on top of it. Only Apply changes the active EQ.", "La sugerencia (máx. ±3 dB EQ) se convierte en la base de calibración del micrófono; los preajustes se suman a ella. Solo Aplicar cambia el EQ activo." } },
                { "Einmessung als Basis", new[] { "Einmessung als Basis", "calibration as base", "calibración como base" } },
                { "Die gespeicherte Einmess-Basis war ungültig und wurde ignoriert.", new[] { "Die gespeicherte Einmess-Basis war ungültig und wurde ignoriert.", "The saved calibration base was invalid and has been ignored.", "La base de calibración guardada no era válida y se ignoró." } }
            };

        private static readonly string[] LanguageNames = { "Deutsch", "English", "Español" };

        public static string Language { get; private set; } = "de";

        public static void SetLanguage(string language)
        {
            Language = language == "en" || language == "es" ? language : "de";
        }

        public static string CodeForIndex(int index)
        {
            return index == 1 ? "en" : index == 2 ? "es" : "de";
        }

        public static int IndexForCode(string language)
        {
            return language == "en" ? 1 : language == "es" ? 2 : 0;
        }

        public static string LanguageName(int index)
        {
            return LanguageNames[index >= 0 && index < LanguageNames.Length ? index : 0];
        }

        public static string Translate(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text;

            int languageIndex = IndexForCode(Language);
            foreach (KeyValuePair<string, string[]> entry in Translations)
            {
                if (string.Equals(text, entry.Key, StringComparison.Ordinal))
                    return entry.Value[languageIndex];
                for (int i = 1; i < entry.Value.Length; i++)
                {
                    if (string.Equals(text, entry.Value[i], StringComparison.Ordinal))
                        return entry.Value[languageIndex];
                }
            }
            return text;
        }

        public static void Apply(Control control)
        {
            if (control == null)
                return;
            control.Text = Translate(control.Text);
            foreach (Control child in control.Controls)
                Apply(child);
        }
    }
}
