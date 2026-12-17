using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace GifCapture.Services
{
    /// <summary>
    /// User settings persisted as JSON under %AppData%\GifCapture\settings.json.
    /// </summary>
    public sealed class AppSettings
    {
        public const string CaptureWindow = "CaptureWindow";
        public const string CaptureRegion = "CaptureRegion";
        public const string CaptureScreen = "CaptureScreen";
        public const string RecordWindow = "RecordWindow";
        public const string RecordRegion = "RecordRegion";
        public const string RecordScreen = "RecordScreen";
        public const string StopRecording = "StopRecording";

        public static readonly string[] HotkeyActions =
        {
            CaptureWindow, CaptureRegion, CaptureScreen,
            RecordWindow, RecordRegion, RecordScreen,
            StopRecording
        };

        public Dictionary<string, string> Hotkeys { get; set; } = new Dictionary<string, string>();
        public bool AutoStart { get; set; }
        public bool EnableEditor { get; set; }
        public string SaveDirectory { get; set; } = string.Empty;
        public int DelayIndex { get; set; }
        public bool IncludeCursor { get; set; }
        public int Quality { get; set; }
        public int Fps { get; set; } = 10;

        private static string SettingsPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GifCapture", "settings.json");

        public static AppSettings CreateDefault()
        {
            var settings = new AppSettings
            {
                Hotkeys = new Dictionary<string, string>
                {
                    { CaptureWindow, "Ctrl+Alt+Shift+W" },
                    { CaptureRegion, "Ctrl+Alt+Shift+R" },
                    { CaptureScreen, "Ctrl+Alt+Shift+S" },
                    { RecordWindow, "Ctrl+Alt+Shift+A" },
                    { RecordRegion, "Ctrl+Alt+Shift+D" },
                    { RecordScreen, "Ctrl+Alt+Shift+F" },
                    { StopRecording, "Ctrl+Alt+Shift+Q" }
                },
                EnableEditor = true
            };
            Normalize(settings);
            return settings;
        }

        public static AppSettings Load()
        {
            var settings = CreateDefault();
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var json = File.ReadAllText(SettingsPath);
                    var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                    if (loaded != null)
                    {
                        settings.AutoStart = loaded.AutoStart;
                        // Missing key in older settings files means "not opted out" -> keep default true.
                        if (json.IndexOf("EnableEditor", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            settings.EnableEditor = loaded.EnableEditor;
                        }
                        settings.SaveDirectory = loaded.SaveDirectory ?? string.Empty;
                        settings.DelayIndex = loaded.DelayIndex;
                        settings.IncludeCursor = loaded.IncludeCursor;
                        settings.Quality = loaded.Quality;
                        settings.Fps = loaded.Fps;
                        if (loaded.Hotkeys != null)
                        {
                            foreach (var pair in loaded.Hotkeys)
                            {
                                if (HotkeyActions.Contains(pair.Key))
                                {
                                    settings.Hotkeys[pair.Key] = pair.Value ?? string.Empty;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // A broken settings file must never prevent the app from starting.
            }

            Normalize(settings);
            return settings;
        }

        public void Save()
        {
            try
            {
                Normalize(this);
                var directory = Path.GetDirectoryName(SettingsPath);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions
                {
                    WriteIndented = true
                }));
            }
            catch
            {
                // Settings are best-effort; ignore write failures.
            }
        }

        public AppSettings Clone()
        {
            var json = JsonSerializer.Serialize(this);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? CreateDefault();
        }

        private static void Normalize(AppSettings settings)
        {
            foreach (var action in HotkeyActions)
            {
                if (!settings.Hotkeys.ContainsKey(action))
                {
                    settings.Hotkeys[action] = string.Empty;
                }
            }
            settings.DelayIndex = Math.Max(0, Math.Min(4, settings.DelayIndex));
            settings.Quality = Math.Max(0, Math.Min(1, settings.Quality));
            settings.Fps = Math.Max(1, Math.Min(60, settings.Fps));
        }
    }
}
