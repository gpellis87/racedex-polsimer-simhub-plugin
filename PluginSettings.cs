using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using SimHub.Plugins;

namespace Polsimer.SimHub.Plugin
{
    public enum LedStyle
    {
        LeftToRight = 0,
        RightToLeft = 1,
        CenterOut = 2,
        EdgesIn = 3
    }

    public enum ColorScheme
    {
        RaceDexClassic = 0,
        GT3 = 1,
        F1Modern = 2,
        WhiteHot = 3,
        Custom = 4
    }

    public enum FlashMode
    {
        WhiteRedAlternate = 0,
        RedPulse = 1,
        PulseWhite = 2,
        // 3 was legacy RedOffStrobe (removed)
        YellowRedAlternate = 4,
        YellowPulse = 5,
        CustomSingle = 6, // pulse behavior
        CustomDual = 7,
        CustomSingleSolid = 8
    }

    public enum CurveMode
    {
        Linear = 0,
        Progressive = 1,
        Aggressive = 2
    }

    public enum TestModeRequest
    {
        None = 0,
        PreviewPattern = 1,
        FlashTest = 2,
        AllOff = 3,
        Stop = 4
    }

    [DataContract]
    public sealed class PluginPreset
    {
        [DataMember] public string Name { get; set; } = "RaceDex Default";
        [DataMember] public LedStyle Style { get; set; } = LedStyle.LeftToRight;
        [DataMember] public ColorScheme Scheme { get; set; } = ColorScheme.RaceDexClassic;
        [DataMember] public int BrightnessPercent { get; set; } = 100;
        [DataMember] public double StartThreshold { get; set; } = 0.78;
        [DataMember] public double EndThreshold { get; set; } = 0.985;
        [DataMember] public bool EnableShiftFlash { get; set; } = true;
        [DataMember] public double FlashThreshold { get; set; } = 0.97;
        [DataMember] public int FlashPeriodMs { get; set; } = 84;
        [DataMember] public FlashMode FlashMode { get; set; } = FlashMode.WhiteRedAlternate;
        [DataMember] public int FlashColor1R { get; set; } = 255;
        [DataMember] public int FlashColor1G { get; set; } = 0;
        [DataMember] public int FlashColor1B { get; set; } = 0;
        [DataMember] public int FlashColor2R { get; set; } = 255;
        [DataMember] public int FlashColor2G { get; set; } = 255;
        [DataMember] public int FlashColor2B { get; set; } = 255;
        [DataMember] public bool EnableShiftFlashStage2 { get; set; } = false;
        [DataMember] public double Flash2Threshold { get; set; } = 0.99;
        [DataMember] public int Flash2PeriodMs { get; set; } = 70;
        [DataMember] public FlashMode FlashMode2 { get; set; } = FlashMode.YellowPulse;
        [DataMember] public int Flash2Color1R { get; set; } = 255;
        [DataMember] public int Flash2Color1G { get; set; } = 220;
        [DataMember] public int Flash2Color1B { get; set; } = 0;
        [DataMember] public int Flash2Color2R { get; set; } = 255;
        [DataMember] public int Flash2Color2G { get; set; } = 0;
        [DataMember] public int Flash2Color2B { get; set; } = 0;
        [DataMember] public int LookAheadMs { get; set; } = 70;
        [DataMember] public int SmoothingMs { get; set; } = 40;
        [DataMember] public double HysteresisPercent { get; set; } = 0.3;
        [DataMember] public CurveMode Curve { get; set; } = CurveMode.Linear;

        // Six custom points spread across RPM ramp (2 LEDs per point).
        [DataMember] public int CustomP1R { get; set; } = 80;
        [DataMember] public int CustomP1G { get; set; } = 255;
        [DataMember] public int CustomP1B { get; set; } = 0;
        [DataMember] public int CustomP2R { get; set; } = 140;
        [DataMember] public int CustomP2G { get; set; } = 255;
        [DataMember] public int CustomP2B { get; set; } = 0;
        [DataMember] public int CustomP3R { get; set; } = 255;
        [DataMember] public int CustomP3G { get; set; } = 220;
        [DataMember] public int CustomP3B { get; set; } = 0;
        [DataMember] public int CustomP4R { get; set; } = 255;
        [DataMember] public int CustomP4G { get; set; } = 140;
        [DataMember] public int CustomP4B { get; set; } = 0;
        [DataMember] public int CustomP5R { get; set; } = 255;
        [DataMember] public int CustomP5G { get; set; } = 40;
        [DataMember] public int CustomP5B { get; set; } = 0;
        [DataMember] public int CustomP6R { get; set; } = 255;
        [DataMember] public int CustomP6G { get; set; } = 0;
        [DataMember] public int CustomP6B { get; set; } = 0;
    }

    [DataContract]
    public sealed class PluginPresetCollection
    {
        [DataMember] public string ActivePresetName { get; set; } = "RaceDex Default";
        [DataMember] public List<PluginPreset> Presets { get; set; } = new List<PluginPreset>();
    }

    public static class PluginSettingsStore
    {
        private static readonly object Sync = new object();
        private static readonly DataContractJsonSerializer CollectionSerializer =
            new DataContractJsonSerializer(typeof(PluginPresetCollection));
        private static readonly DataContractJsonSerializer PresetSerializer =
            new DataContractJsonSerializer(typeof(PluginPreset));

        private static string _settingsPath = string.Empty;
        public static PluginPresetCollection Data { get; private set; } = new PluginPresetCollection();
        public static TestModeRequest PendingTestMode { get; private set; } = TestModeRequest.None;
        private static PluginPreset? PendingTestPreset { get; set; }
        private static bool PendingTestRunUntilStopped { get; set; }
        private static bool HasPendingTestRequest { get; set; }

        public static void Initialize(PluginManager pluginManager)
        {
            _settingsPath = pluginManager.GetCommonStoragePath("RaceDex.Polsimer.Plugin.settings.txt");
            Load();
        }

        public static void Load()
        {
            lock (Sync)
            {
                if (!File.Exists(_settingsPath))
                {
                    Data = CreateDefaultCollection();
                    Save();
                    return;
                }
                try
                {
                    using (var fs = File.OpenRead(_settingsPath))
                    {
                        var loaded = CollectionSerializer.ReadObject(fs) as PluginPresetCollection;
                        Data = loaded ?? CreateDefaultCollection();
                    }
                }
                catch
                {
                    Data = CreateDefaultCollection();
                }
                Normalize(Data);
            }
        }

        public static void Save()
        {
            lock (Sync)
            {
                Normalize(Data);
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath) ?? ".");
                using (var fs = File.Create(_settingsPath))
                {
                    CollectionSerializer.WriteObject(fs, Data);
                }
            }
        }

        public static PluginPreset GetActivePreset()
        {
            lock (Sync)
            {
                Normalize(Data);
                return Clone(Data.Presets.First(p => string.Equals(p.Name, Data.ActivePresetName, StringComparison.Ordinal)));
            }
        }

        public static List<string> GetPresetNames()
        {
            lock (Sync)
            {
                Normalize(Data);
                return Data.Presets.Select(p => p.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        public static string GetActivePresetName()
        {
            lock (Sync)
            {
                Normalize(Data);
                return Data.ActivePresetName;
            }
        }

        public static bool SetActivePreset(string name)
        {
            lock (Sync)
            {
                var hit = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (hit == null) return false;
                Data.ActivePresetName = hit.Name;
                Save();
                return true;
            }
        }

        public static bool SaveCurrentAsPreset(string name, PluginPreset preset, bool overwrite)
        {
            lock (Sync)
            {
                var normalizedName = (name ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(normalizedName)) return false;
                NormalizePreset(preset);
                preset.Name = normalizedName;

                var existing = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, normalizedName, StringComparison.OrdinalIgnoreCase));
                if (existing != null && !overwrite) return false;

                if (existing != null)
                {
                    Data.Presets.Remove(existing);
                }
                Data.Presets.Add(Clone(preset));
                Data.ActivePresetName = normalizedName;
                Save();
                return true;
            }
        }

        public static bool RenamePreset(string oldName, string newName)
        {
            lock (Sync)
            {
                var src = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, oldName, StringComparison.OrdinalIgnoreCase));
                if (src == null) return false;
                var target = (newName ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(target)) return false;
                if (Data.Presets.Any(p => string.Equals(p.Name, target, StringComparison.OrdinalIgnoreCase))) return false;
                src.Name = target;
                if (string.Equals(Data.ActivePresetName, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    Data.ActivePresetName = target;
                }
                Save();
                return true;
            }
        }

        public static bool DeletePreset(string name)
        {
            lock (Sync)
            {
                if (Data.Presets.Count <= 1) return false;
                var src = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
                if (src == null) return false;
                Data.Presets.Remove(src);
                if (string.Equals(Data.ActivePresetName, name, StringComparison.OrdinalIgnoreCase))
                {
                    Data.ActivePresetName = Data.Presets[0].Name;
                }
                Save();
                return true;
            }
        }

        public static bool ExportPresetToFile(string presetName, string filePath)
        {
            lock (Sync)
            {
                var src = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, presetName, StringComparison.OrdinalIgnoreCase));
                if (src == null) return false;
                Directory.CreateDirectory(Path.GetDirectoryName(filePath) ?? ".");
                using (var fs = File.Create(filePath))
                {
                    PresetSerializer.WriteObject(fs, src);
                }
                return true;
            }
        }

        public static bool ImportPresetFromFile(string filePath, bool overwrite, out string importedName)
        {
            importedName = string.Empty;
            lock (Sync)
            {
                if (!File.Exists(filePath)) return false;
                PluginPreset? imported;
                using (var fs = File.OpenRead(filePath))
                {
                    imported = PresetSerializer.ReadObject(fs) as PluginPreset;
                }
                if (imported == null) return false;
                NormalizePreset(imported);
                importedName = imported.Name;

                var existing = Data.Presets.FirstOrDefault(p => string.Equals(p.Name, imported.Name, StringComparison.OrdinalIgnoreCase));
                if (existing != null && !overwrite) return false;
                if (existing != null) Data.Presets.Remove(existing);
                Data.Presets.Add(imported);
                Data.ActivePresetName = imported.Name;
                Save();
                return true;
            }
        }

        public static void RequestTestMode(TestModeRequest mode)
        {
            lock (Sync)
            {
                PendingTestMode = mode;
                PendingTestPreset = null;
                PendingTestRunUntilStopped = false;
                HasPendingTestRequest = true;
            }
        }

        public static void RequestTestMode(TestModeRequest mode, PluginPreset preset, bool runUntilStopped = false)
        {
            lock (Sync)
            {
                NormalizePreset(preset);
                PendingTestMode = mode;
                PendingTestPreset = Clone(preset);
                PendingTestRunUntilStopped = runUntilStopped;
                HasPendingTestRequest = true;
            }
        }

        public static (bool hasRequest, TestModeRequest mode, PluginPreset? preset, bool runUntilStopped) ConsumeTestMode()
        {
            lock (Sync)
            {
                var hasRequest = HasPendingTestRequest;
                var r = PendingTestMode;
                var p = PendingTestPreset;
                var runUntilStopped = PendingTestRunUntilStopped;
                HasPendingTestRequest = false;
                PendingTestMode = TestModeRequest.None;
                PendingTestPreset = null;
                PendingTestRunUntilStopped = false;
                return (hasRequest, r, p, runUntilStopped);
            }
        }

        private static PluginPresetCollection CreateDefaultCollection()
        {
            return new PluginPresetCollection
            {
                ActivePresetName = "RaceDex Default",
                Presets = new List<PluginPreset> { new PluginPreset { Name = "RaceDex Default" } }
            };
        }

        private static void Normalize(PluginPresetCollection collection)
        {
            if (collection.Presets == null) collection.Presets = new List<PluginPreset>();
            if (collection.Presets.Count == 0)
            {
                collection.Presets.Add(new PluginPreset { Name = "RaceDex Default" });
            }
            foreach (var preset in collection.Presets)
            {
                NormalizePreset(preset);
            }
            if (!collection.Presets.Any(p => string.Equals(p.Name, collection.ActivePresetName, StringComparison.OrdinalIgnoreCase)))
            {
                collection.ActivePresetName = collection.Presets[0].Name;
            }
        }

        private static void NormalizePreset(PluginPreset preset)
        {
            preset.Name = string.IsNullOrWhiteSpace(preset.Name) ? "Preset" : preset.Name.Trim();
            if (!Enum.IsDefined(typeof(LedStyle), preset.Style)) preset.Style = LedStyle.LeftToRight;
            if (!Enum.IsDefined(typeof(ColorScheme), preset.Scheme)) preset.Scheme = ColorScheme.RaceDexClassic;
            // Migrate removed legacy mode id=3 (RedOffStrobe) to RedPulse.
            if ((int)preset.FlashMode == 3) preset.FlashMode = FlashMode.RedPulse;
            if ((int)preset.FlashMode2 == 3) preset.FlashMode2 = FlashMode.RedPulse;
            if (!Enum.IsDefined(typeof(FlashMode), preset.FlashMode)) preset.FlashMode = FlashMode.WhiteRedAlternate;
            if (!Enum.IsDefined(typeof(FlashMode), preset.FlashMode2)) preset.FlashMode2 = FlashMode.YellowPulse;
            if (!Enum.IsDefined(typeof(CurveMode), preset.Curve)) preset.Curve = CurveMode.Linear;
            preset.BrightnessPercent = ClampInt(preset.BrightnessPercent, 1, 100);
            preset.StartThreshold = Clamp01(preset.StartThreshold);
            preset.EndThreshold = Clamp01(preset.EndThreshold);
            if (preset.EndThreshold < preset.StartThreshold + 0.01)
            {
                preset.EndThreshold = Math.Min(1.0, preset.StartThreshold + 0.01);
            }
            preset.FlashThreshold = Clamp01(preset.FlashThreshold);
            preset.FlashPeriodMs = ClampInt(preset.FlashPeriodMs, 30, 500);
            preset.FlashColor1R = ClampInt(preset.FlashColor1R, 0, 255);
            preset.FlashColor1G = ClampInt(preset.FlashColor1G, 0, 255);
            preset.FlashColor1B = ClampInt(preset.FlashColor1B, 0, 255);
            preset.FlashColor2R = ClampInt(preset.FlashColor2R, 0, 255);
            preset.FlashColor2G = ClampInt(preset.FlashColor2G, 0, 255);
            preset.FlashColor2B = ClampInt(preset.FlashColor2B, 0, 255);
            preset.Flash2Threshold = Clamp01(preset.Flash2Threshold);
            preset.Flash2PeriodMs = ClampInt(preset.Flash2PeriodMs, 30, 500);
            preset.Flash2Color1R = ClampInt(preset.Flash2Color1R, 0, 255);
            preset.Flash2Color1G = ClampInt(preset.Flash2Color1G, 0, 255);
            preset.Flash2Color1B = ClampInt(preset.Flash2Color1B, 0, 255);
            preset.Flash2Color2R = ClampInt(preset.Flash2Color2R, 0, 255);
            preset.Flash2Color2G = ClampInt(preset.Flash2Color2G, 0, 255);
            preset.Flash2Color2B = ClampInt(preset.Flash2Color2B, 0, 255);
            if (preset.Flash2Threshold < preset.FlashThreshold + 0.005)
            {
                preset.Flash2Threshold = Math.Min(1.0, preset.FlashThreshold + 0.005);
            }
            preset.LookAheadMs = ClampInt(preset.LookAheadMs, 0, 200);
            preset.SmoothingMs = ClampInt(preset.SmoothingMs, 0, 300);
            preset.HysteresisPercent = ClampDouble(preset.HysteresisPercent, 0.0, 5.0);

            preset.CustomP1R = ClampInt(preset.CustomP1R, 0, 255); preset.CustomP1G = ClampInt(preset.CustomP1G, 0, 255); preset.CustomP1B = ClampInt(preset.CustomP1B, 0, 255);
            preset.CustomP2R = ClampInt(preset.CustomP2R, 0, 255); preset.CustomP2G = ClampInt(preset.CustomP2G, 0, 255); preset.CustomP2B = ClampInt(preset.CustomP2B, 0, 255);
            preset.CustomP3R = ClampInt(preset.CustomP3R, 0, 255); preset.CustomP3G = ClampInt(preset.CustomP3G, 0, 255); preset.CustomP3B = ClampInt(preset.CustomP3B, 0, 255);
            preset.CustomP4R = ClampInt(preset.CustomP4R, 0, 255); preset.CustomP4G = ClampInt(preset.CustomP4G, 0, 255); preset.CustomP4B = ClampInt(preset.CustomP4B, 0, 255);
            preset.CustomP5R = ClampInt(preset.CustomP5R, 0, 255); preset.CustomP5G = ClampInt(preset.CustomP5G, 0, 255); preset.CustomP5B = ClampInt(preset.CustomP5B, 0, 255);
            preset.CustomP6R = ClampInt(preset.CustomP6R, 0, 255); preset.CustomP6G = ClampInt(preset.CustomP6G, 0, 255); preset.CustomP6B = ClampInt(preset.CustomP6B, 0, 255);
        }

        private static PluginPreset Clone(PluginPreset source)
        {
            var json = SerializeToString(source, PresetSerializer);
            return DeserializeFromString<PluginPreset>(json, PresetSerializer) ?? new PluginPreset { Name = source.Name };
        }

        private static string SerializeToString(object obj, DataContractJsonSerializer serializer)
        {
            using (var ms = new MemoryStream())
            {
                serializer.WriteObject(ms, obj);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        private static T? DeserializeFromString<T>(string json, DataContractJsonSerializer serializer) where T : class
        {
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                return serializer.ReadObject(ms) as T;
            }
        }

        private static int ClampInt(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
        private static double Clamp01(double value) => ClampDouble(value, 0.0, 1.0);
        private static double ClampDouble(double value, double min, double max) => Math.Max(min, Math.Min(max, value));
    }
}
