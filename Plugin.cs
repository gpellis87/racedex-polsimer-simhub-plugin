using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using GameReaderCommon;
using HidLibrary;
using SimHub.Plugins;

namespace Polsimer.SimHub.Plugin
{
    [PluginName("RaceDex.gg Polsimer Plugin")]
    [PluginDescription("Drives Polsimer wheel RPM LEDs over USB HID.")]
    [PluginAuthor("Built by RaceDex.gg")]
    public class PolsimerLedsPlugin : IPlugin, IDataPlugin, IWPFSettings
    {
        private const int VendorId = 0x16C0;
        private const int ProductId = 0x0486;
        private const ushort TargetUsagePage = 0xFF00;
        private const ushort TargetUsage = 0x0100;

        private const int LedCount = 12;
        private const int PayloadLength = LedCount * 3;
        private const int ReportLength = 65;
        private const byte CommandSetLeds = 0xF8;

        private readonly byte[] _lastReport = new byte[ReportLength];
        private HidDevice? _device;
        private DateTime _nextReconnect = DateTime.MinValue;
        private double _lastRawRatio = 0.0;
        private DateTime _lastRawRatioTime = DateTime.MinValue;
        private double _lastDisplayRatio = 0.0;
        private TestModeRequest _activeTestMode = TestModeRequest.None;
        private DateTime _activeTestModeUntil = DateTime.MinValue;
        private DateTime _activeTestModeStarted = DateTime.MinValue;
        private PluginPreset? _activeTestPreset;

        public PluginManager PluginManager { get; set; } = null!;

        public void Init(PluginManager pluginManager)
        {
            PluginManager = pluginManager;
            pluginManager.AddProperty("PolsimerLeds.Connected", GetType(), false);
            pluginManager.AddProperty("PolsimerLeds.RpmRatio", GetType(), 0.0d); // raw ratio
            pluginManager.AddProperty("PolsimerLeds.DisplayRatio", GetType(), 0.0d); // predictive ratio
            pluginManager.AddProperty("PolsimerLeds.LastWriteOk", GetType(), false);
            pluginManager.AddProperty("PolsimerLeds.DevicePath", GetType(), string.Empty);
            pluginManager.AddProperty("PolsimerLeds.Style", GetType(), "LeftToRight");
            pluginManager.AddProperty("PolsimerLeds.ColorScheme", GetType(), "RaceDexClassic");
            pluginManager.AddProperty("PolsimerLeds.BrightnessPercent", GetType(), 100);
            pluginManager.AddProperty("PolsimerLeds.FlashEnabled", GetType(), true);
            pluginManager.AddProperty("PolsimerLeds.ActivePreset", GetType(), "RaceDex Default");
            pluginManager.AddProperty("PolsimerLeds.TelemetrySource", GetType(), "Unknown");
            pluginManager.AddProperty("PolsimerLeds.RawRpm", GetType(), 0.0d);
            pluginManager.AddProperty("PolsimerLeds.MaxRpm", GetType(), 0.0d);
            pluginManager.AddProperty("PolsimerLeds.FlashMode", GetType(), FlashMode.WhiteRedAlternate.ToString());
            pluginManager.AddProperty("PolsimerLeds.CurveMode", GetType(), CurveMode.Linear.ToString());
            pluginManager.AddProperty("PolsimerLeds.TestMode", GetType(), TestModeRequest.None.ToString());

            PluginSettingsStore.Initialize(pluginManager);

            pluginManager.AddAction("PolsimerLeds.Test.Pattern", GetType(), (a, b) => PluginSettingsStore.RequestTestMode(TestModeRequest.PreviewPattern));
            pluginManager.AddAction("PolsimerLeds.Test.Flash", GetType(), (a, b) => PluginSettingsStore.RequestTestMode(TestModeRequest.FlashTest));
            pluginManager.AddAction("PolsimerLeds.Test.AllOff", GetType(), (a, b) => PluginSettingsStore.RequestTestMode(TestModeRequest.AllOff));

            TryConnect(force: true);
        }

        public void End(PluginManager pluginManager)
        {
            try
            {
                SendAllOff();
            }
            catch
            {
                // Ignore shutdown errors.
            }

            try
            {
                _device?.CloseDevice();
            }
            catch
            {
                // Ignore shutdown errors.
            }
            finally
            {
                _device = null;
            }
        }

        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            TryConnect(force: false);
            HandlePendingTestMode();

            if (_device == null || !_device.IsConnected)
            {
                pluginManager.SetPropertyValue("PolsimerLeds.Connected", GetType(), false);
                return;
            }

            var preset = PluginSettingsStore.GetActivePreset();
            pluginManager.SetPropertyValue("PolsimerLeds.ActivePreset", GetType(), preset.Name);
            pluginManager.SetPropertyValue("PolsimerLeds.Style", GetType(), preset.Style.ToString());
            pluginManager.SetPropertyValue("PolsimerLeds.ColorScheme", GetType(), preset.Scheme.ToString());
            pluginManager.SetPropertyValue("PolsimerLeds.BrightnessPercent", GetType(), preset.BrightnessPercent);
            pluginManager.SetPropertyValue("PolsimerLeds.FlashEnabled", GetType(), preset.EnableShiftFlash);
            pluginManager.SetPropertyValue("PolsimerLeds.FlashMode", GetType(), preset.FlashMode.ToString());
            pluginManager.SetPropertyValue("PolsimerLeds.CurveMode", GetType(), preset.Curve.ToString());
            pluginManager.SetPropertyValue("PolsimerLeds.TestMode", GetType(), _activeTestMode.ToString());

            if (_activeTestMode != TestModeRequest.None && DateTime.UtcNow < _activeTestModeUntil)
            {
                var testPreset = _activeTestPreset ?? preset;
                var testElapsed = DateTime.UtcNow - _activeTestModeStarted;
                var testLeds = BuildTestLeds(_activeTestMode, testPreset, testElapsed);
                var testOk = SendLeds(testLeds);
                pluginManager.SetPropertyValue("PolsimerLeds.LastWriteOk", GetType(), testOk);
                pluginManager.SetPropertyValue("PolsimerLeds.Connected", GetType(), _device.IsConnected);
                return;
            }

            if (!data.GameRunning)
            {
                pluginManager.SetPropertyValue("PolsimerLeds.RpmRatio", GetType(), 0.0d);
                pluginManager.SetPropertyValue("PolsimerLeds.DisplayRatio", GetType(), 0.0d);
                pluginManager.SetPropertyValue("PolsimerLeds.LastWriteOk", GetType(), SendAllOff());
                pluginManager.SetPropertyValue("PolsimerLeds.TelemetrySource", GetType(), "GameNotRunning");
                return;
            }

            var telemetry = ReadRpmTelemetry(pluginManager);
            var rawRpmRatio = telemetry.ratio;
            var displayRatio = ComputeResponsiveRatio(rawRpmRatio, preset);
            pluginManager.SetPropertyValue("PolsimerLeds.RpmRatio", GetType(), rawRpmRatio);
            pluginManager.SetPropertyValue("PolsimerLeds.DisplayRatio", GetType(), displayRatio);
            pluginManager.SetPropertyValue("PolsimerLeds.TelemetrySource", GetType(), telemetry.source);
            pluginManager.SetPropertyValue("PolsimerLeds.RawRpm", GetType(), telemetry.rpm);
            pluginManager.SetPropertyValue("PolsimerLeds.MaxRpm", GetType(), telemetry.maxRpm);

            var leds = BuildLeds(displayRatio, preset);
            var writeOk = SendLeds(leds);
            pluginManager.SetPropertyValue("PolsimerLeds.LastWriteOk", GetType(), writeOk);
            pluginManager.SetPropertyValue("PolsimerLeds.Connected", GetType(), _device.IsConnected);
        }

        private void HandlePendingTestMode()
        {
            var request = PluginSettingsStore.ConsumeTestMode();
            if (!request.hasRequest)
            {
                return;
            }

            if (request.mode == TestModeRequest.Stop)
            {
                _activeTestMode = TestModeRequest.None;
                _activeTestPreset = null;
                _activeTestModeUntil = DateTime.MinValue;
                _activeTestModeStarted = DateTime.MinValue;
                SendAllOff();
                return;
            }

            _activeTestMode = request.mode;
            _activeTestPreset = request.preset;
            _activeTestModeStarted = DateTime.UtcNow;
            if (request.runUntilStopped)
            {
                _activeTestModeUntil = DateTime.MaxValue;
            }
            else
            {
                var durationMs = request.mode == TestModeRequest.AllOff ? 600 : 3000;
                _activeTestModeUntil = DateTime.UtcNow.AddMilliseconds(durationMs);
            }
        }

        private void TryConnect(bool force)
        {
            if (!force && DateTime.UtcNow < _nextReconnect)
            {
                return;
            }

            if (_device != null && _device.IsConnected)
            {
                return;
            }

            _nextReconnect = DateTime.UtcNow.AddSeconds(2);

            var candidates = HidDevices.Enumerate(VendorId, ProductId).ToList();
            var target = candidates.FirstOrDefault(IsTargetInterface);
            if (target == null)
            {
                _device = null;
                PluginManager.SetPropertyValue("PolsimerLeds.Connected", GetType(), false);
                PluginManager.SetPropertyValue("PolsimerLeds.DevicePath", GetType(), string.Empty);
                return;
            }

            target.OpenDevice();
            target.MonitorDeviceEvents = false;
            _device = target;
            PluginManager.SetPropertyValue("PolsimerLeds.Connected", GetType(), _device.IsConnected);
            PluginManager.SetPropertyValue("PolsimerLeds.DevicePath", GetType(), target.DevicePath ?? string.Empty);
        }

        private static bool IsTargetInterface(HidDevice device)
        {
            try
            {
                var usagePage = unchecked((ushort)device.Capabilities.UsagePage);
                var usage = unchecked((ushort)device.Capabilities.Usage);
                return usagePage == TargetUsagePage && usage == TargetUsage;
            }
            catch
            {
                return false;
            }
        }

        private (double ratio, string source, double rpm, double maxRpm) ReadRpmTelemetry(PluginManager pluginManager)
        {
            var rpm = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.Rpms");
            if (rpm.HasValue)
            {
                var maxRpm = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.MaxRpm")
                             ?? GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.MaxRPM")
                             ?? 0.0;
                if (maxRpm > 1.0)
                {
                    return (Clamp01(rpm.Value / maxRpm), "NewData.Rpms/MaxRpm", rpm.Value, maxRpm);
                }
            }

            var rpmLegacy = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.RPM");
            var maxRpmLegacy = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.MaxRPM")
                               ?? GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.MaxRpm");
            if (rpmLegacy.HasValue && maxRpmLegacy.GetValueOrDefault() > 1.0)
            {
                var maxLegacyValue = maxRpmLegacy.GetValueOrDefault();
                return (Clamp01(rpmLegacy.Value / maxLegacyValue), "NewData.RPM/MaxRPM", rpmLegacy.Value, maxLegacyValue);
            }

            var percent = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.RpmsPercent");
            if (percent.HasValue)
            {
                var normalized = percent.Value > 1.5 ? percent.Value / 100.0 : percent.Value;
                return (Clamp01(normalized), "NewData.RpmsPercent", 0.0, 0.0);
            }

            var percentLegacy = GetDouble(pluginManager, "DataCorePlugin.GameData.NewData.RPMPercent");
            if (percentLegacy.HasValue)
            {
                var normalized = percentLegacy.Value > 1.5 ? percentLegacy.Value / 100.0 : percentLegacy.Value;
                return (Clamp01(normalized), "NewData.RPMPercent", 0.0, 0.0);
            }

            return (0.0, "Unavailable", 0.0, 0.0);
        }

        private static double Clamp01(double value)
        {
            if (value < 0.0) return 0.0;
            if (value > 1.0) return 1.0;
            return value;
        }

        private double ComputeResponsiveRatio(double rawRatio, PluginPreset preset)
        {
            var now = DateTime.UtcNow;
            if (_lastRawRatioTime == DateTime.MinValue)
            {
                _lastRawRatioTime = now;
                _lastRawRatio = rawRatio;
                _lastDisplayRatio = ApplyCurve(rawRatio, preset.Curve);
                return _lastDisplayRatio;
            }

            var dt = (now - _lastRawRatioTime).TotalSeconds;
            if (dt <= 0.0005)
            {
                return _lastDisplayRatio;
            }

            var slope = (rawRatio - _lastRawRatio) / dt;
            _lastRawRatio = rawRatio;
            _lastRawRatioTime = now;

            // Predict slightly ahead only while accelerating.
            var lookAheadSeconds = preset.LookAheadMs / 1000.0;
            var predicted = rawRatio + Math.Max(0.0, slope) * lookAheadSeconds;
            var curvedTarget = ApplyCurve(Clamp01(predicted), preset.Curve);

            var smoothingSeconds = preset.SmoothingMs / 1000.0;
            var smoothed = curvedTarget;
            if (smoothingSeconds > 0.0001)
            {
                var alpha = dt / (smoothingSeconds + dt);
                smoothed = _lastDisplayRatio + alpha * (curvedTarget - _lastDisplayRatio);
            }

            var hysteresis = preset.HysteresisPercent / 100.0;
            if (Math.Abs(smoothed - _lastDisplayRatio) < hysteresis)
            {
                return _lastDisplayRatio;
            }

            _lastDisplayRatio = Clamp01(smoothed);
            return _lastDisplayRatio;
        }

        private static double? GetDouble(PluginManager pluginManager, string propertyPath)
        {
            try
            {
                var value = pluginManager.GetPropertyValue(propertyPath);
                if (value == null) return null;

                if (value is float f) return f;
                if (value is double d) return d;
                if (value is int i) return i;
                if (value is long l) return l;
                if (value is decimal m) return (double)m;
                if (value is string s && double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed))
                {
                    return parsed;
                }

                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        private static IReadOnlyList<(byte r, byte g, byte b)> BuildLeds(double rpmRatio, PluginPreset settings)
        {
            return BuildLeds(rpmRatio, settings, allowFlash: true);
        }

        private static IReadOnlyList<(byte r, byte g, byte b)> BuildLeds(double rpmRatio, PluginPreset settings, bool allowFlash)
        {
            var zonePalette = BuildPalette(settings);

            var thresholds = BuildThresholds(settings.StartThreshold, settings.EndThreshold);
            var ledsOn = 0;
            for (var i = 0; i < thresholds.Length; i++)
            {
                if (rpmRatio >= thresholds[i]) ledsOn++;
            }

            var shouldFlash = allowFlash && settings.EnableShiftFlash && rpmRatio >= settings.FlashThreshold;
            var shouldFlashStage2 = allowFlash && settings.EnableShiftFlashStage2 && rpmRatio >= settings.Flash2Threshold;
            var outLeds = Enumerable.Repeat((r: (byte)0, g: (byte)0, b: (byte)0), LedCount).ToList();

            if (shouldFlash || shouldFlashStage2)
            {
                var mode = shouldFlashStage2 ? settings.FlashMode2 : settings.FlashMode;
                var period = shouldFlashStage2 ? Math.Max(30, settings.Flash2PeriodMs) : Math.Max(30, settings.FlashPeriodMs);
                var isOn = ((DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond) / period) % 2 == 0;
                var colorA = shouldFlashStage2
                    ? ((byte)settings.Flash2Color1R, (byte)settings.Flash2Color1G, (byte)settings.Flash2Color1B)
                    : ((byte)settings.FlashColor1R, (byte)settings.FlashColor1G, (byte)settings.FlashColor1B);
                var colorB = shouldFlashStage2
                    ? ((byte)settings.Flash2Color2R, (byte)settings.Flash2Color2G, (byte)settings.Flash2Color2B)
                    : ((byte)settings.FlashColor2R, (byte)settings.FlashColor2G, (byte)settings.FlashColor2B);

                if (mode == FlashMode.RedPulse)
                {
                    var c = isOn ? ((byte)255, (byte)0, (byte)0) : ((byte)40, (byte)0, (byte)0);
                    for (var i = 0; i < LedCount; i++) outLeds[i] = c;
                }
                else if (mode == FlashMode.YellowPulse)
                {
                    var c = isOn ? ((byte)255, (byte)220, (byte)0) : ((byte)50, (byte)44, (byte)0);
                    for (var i = 0; i < LedCount; i++) outLeds[i] = c;
                }
                else if (mode == FlashMode.YellowRedAlternate)
                {
                    var flashColor = isOn ? (r: (byte)255, g: (byte)220, b: (byte)0) : (r: (byte)255, g: (byte)0, b: (byte)0);
                    for (var i = 0; i < LedCount; i++) outLeds[i] = flashColor;
                }
                else if (mode == FlashMode.CustomSingleSolid)
                {
                    var flashColor = colorA;
                    for (var i = 0; i < LedCount; i++) outLeds[i] = flashColor;
                }
                else if (mode == FlashMode.CustomSingle)
                {
                    var onColor = colorA;
                    var offColor = (
                        (byte)Math.Max(0, Math.Min(255, onColor.Item1 / 5)),
                        (byte)Math.Max(0, Math.Min(255, onColor.Item2 / 5)),
                        (byte)Math.Max(0, Math.Min(255, onColor.Item3 / 5))
                    );
                    var flashColor = isOn ? onColor : offColor;
                    for (var i = 0; i < LedCount; i++) outLeds[i] = flashColor;
                }
                else if (mode == FlashMode.CustomDual)
                {
                    var flashColor = isOn ? colorA : colorB;
                    for (var i = 0; i < LedCount; i++) outLeds[i] = flashColor;
                }
                else if (mode == FlashMode.PulseWhite)
                {
                    var level = isOn ? (byte)255 : (byte)40;
                    for (var i = 0; i < LedCount; i++) outLeds[i] = (level, level, level);
                }
                else
                {
                    var flashColor = isOn ? (r: (byte)255, g: (byte)255, b: (byte)255) : (r: (byte)255, g: (byte)0, b: (byte)0);
                    for (var i = 0; i < LedCount; i++) outLeds[i] = flashColor;
                }
                ApplyBrightness(outLeds, settings.BrightnessPercent);
                return outLeds;
            }

            for (var i = 0; i < LedCount; i++)
            {
                if (i < ledsOn)
                {
                    var targetIndex = GetLedIndexForStep(i, settings.Style);
                    // Color follows activation step order so low RPM starts green and high RPM ends red,
                    // regardless of physical fill direction/style.
                    outLeds[targetIndex] = zonePalette[i];
                }
            }

            ApplyBrightness(outLeds, settings.BrightnessPercent);
            return outLeds;
        }

        private static double[] BuildThresholds(double start, double end)
        {
            var outThresholds = new double[LedCount];
            var span = Math.Max(0.01, end - start);
            for (var i = 0; i < LedCount; i++)
            {
                var t = i / (double)(LedCount - 1);
                outThresholds[i] = start + t * span;
            }
            return outThresholds;
        }

        private static void ApplyBrightness(IList<(byte r, byte g, byte b)> leds, int brightnessPercent)
        {
            var factor = Math.Max(0.01, Math.Min(1.0, brightnessPercent / 100.0));
            for (var i = 0; i < leds.Count; i++)
            {
                var (r, g, b) = leds[i];
                leds[i] = (
                    (byte)Math.Min(255, Math.Round(r * factor)),
                    (byte)Math.Min(255, Math.Round(g * factor)),
                    (byte)Math.Min(255, Math.Round(b * factor))
                );
            }
        }

        private static int GetLedIndexForStep(int step, LedStyle style)
        {
            switch (style)
            {
                case LedStyle.RightToLeft:
                    return (LedCount - 1) - step;
                case LedStyle.CenterOut:
                    return new[] { 5, 6, 4, 7, 3, 8, 2, 9, 1, 10, 0, 11 }[step];
                case LedStyle.EdgesIn:
                    return new[] { 0, 11, 1, 10, 2, 9, 3, 8, 4, 7, 5, 6 }[step];
                case LedStyle.LeftToRight:
                default:
                    return step;
            }
        }

        private static (byte r, byte g, byte b)[] BuildPalette(PluginPreset settings)
        {
            switch (settings.Scheme)
            {
                case ColorScheme.GT3:
                    return BuildSixPointPalette(new[]
                    {
                        ((byte)0, (byte)160, (byte)255),   // blue
                        ((byte)0, (byte)220, (byte)255),   // cyan
                        ((byte)0, (byte)255, (byte)120),   // green
                        ((byte)255, (byte)196, (byte)0),   // amber
                        ((byte)255, (byte)96, (byte)0),    // orange-red
                        ((byte)255, (byte)0, (byte)0)      // red
                    });
                case ColorScheme.F1Modern:
                    return BuildSixPointPalette(new[]
                    {
                        ((byte)80, (byte)255, (byte)0),    // green
                        ((byte)140, (byte)255, (byte)0),   // yellow-green
                        ((byte)255, (byte)220, (byte)0),   // yellow
                        ((byte)255, (byte)150, (byte)0),   // orange
                        ((byte)255, (byte)64, (byte)0),    // orange-red
                        ((byte)255, (byte)0, (byte)0)      // red
                    });
                case ColorScheme.WhiteHot:
                    return BuildSixPointPalette(new[]
                    {
                        ((byte)0, (byte)128, (byte)255),   // blue
                        ((byte)64, (byte)180, (byte)255),  // cyan-blue
                        ((byte)180, (byte)220, (byte)255), // pale blue
                        ((byte)255, (byte)255, (byte)255), // white
                        ((byte)255, (byte)140, (byte)80),  // hot orange
                        ((byte)255, (byte)32, (byte)32)    // red
                    });
                case ColorScheme.Custom:
                    return BuildSixPointPalette(new[]
                    {
                        ((byte)settings.CustomP1R, (byte)settings.CustomP1G, (byte)settings.CustomP1B),
                        ((byte)settings.CustomP2R, (byte)settings.CustomP2G, (byte)settings.CustomP2B),
                        ((byte)settings.CustomP3R, (byte)settings.CustomP3G, (byte)settings.CustomP3B),
                        ((byte)settings.CustomP4R, (byte)settings.CustomP4G, (byte)settings.CustomP4B),
                        ((byte)settings.CustomP5R, (byte)settings.CustomP5G, (byte)settings.CustomP5B),
                        ((byte)settings.CustomP6R, (byte)settings.CustomP6G, (byte)settings.CustomP6B)
                    });
                case ColorScheme.RaceDexClassic:
                default:
                    return BuildSixPointPalette(new[]
                    {
                        ((byte)80, (byte)255, (byte)0),    // green
                        ((byte)140, (byte)255, (byte)0),   // lime-green
                        ((byte)255, (byte)220, (byte)0),   // yellow
                        ((byte)255, (byte)140, (byte)0),   // orange
                        ((byte)255, (byte)64, (byte)0),    // orange-red
                        ((byte)255, (byte)0, (byte)0)      // red
                    });
            }
        }

        private static double ApplyCurve(double value, CurveMode mode)
        {
            value = Clamp01(value);
            switch (mode)
            {
                case CurveMode.Progressive:
                    return Clamp01(Math.Pow(value, 1.25));
                case CurveMode.Aggressive:
                    return Clamp01(Math.Sqrt(value));
                case CurveMode.Linear:
                default:
                    return value;
            }
        }

        private static (byte r, byte g, byte b)[] BuildSixPointPalette((byte r, byte g, byte b)[] points)
        {
            if (points == null || points.Length < 6)
            {
                points = new[]
                {
                    ((byte)80, (byte)255, (byte)0),
                    ((byte)140, (byte)255, (byte)0),
                    ((byte)255, (byte)220, (byte)0),
                    ((byte)255, (byte)140, (byte)0),
                    ((byte)255, (byte)64, (byte)0),
                    ((byte)255, (byte)0, (byte)0)
                };
            }
            var p = new (byte r, byte g, byte b)[LedCount];
            for (var i = 0; i < LedCount; i++)
            {
                p[i] = points[Math.Min(5, i / 2)];
            }
            return p;
        }

        private bool SendLeds(IReadOnlyList<(byte r, byte g, byte b)> leds)
        {
            if (_device == null || !_device.IsConnected || leds.Count != LedCount)
            {
                return false;
            }

            var report = new byte[ReportLength];
            report[0] = 0x00;
            report[1] = CommandSetLeds;

            var idx = 2;
            for (var i = 0; i < LedCount; i++)
            {
                report[idx++] = leds[i].r;
                report[idx++] = leds[i].g;
                report[idx++] = leds[i].b;
            }

            // Avoid flooding identical reports.
            if (_lastReport.SequenceEqual(report))
            {
                return true;
            }

            var ok = _device.Write(report);
            if (ok)
            {
                Buffer.BlockCopy(report, 0, _lastReport, 0, ReportLength);
                return true;
            }

            // Trigger reconnect path on next update.
            try
            {
                _device.CloseDevice();
            }
            catch
            {
                // Ignore close errors.
            }
            _device = null;
            return false;
        }

        private bool SendAllOff()
        {
            var leds = Enumerable.Repeat((r: (byte)0, g: (byte)0, b: (byte)0), LedCount).ToList();
            return SendLeds(leds);
        }

        private static IReadOnlyList<(byte r, byte g, byte b)> BuildTestLeds(TestModeRequest mode, PluginPreset preset, TimeSpan elapsed)
        {
            if (mode == TestModeRequest.AllOff)
            {
                return Enumerable.Repeat((r: (byte)0, g: (byte)0, b: (byte)0), LedCount).ToList();
            }

            if (mode == TestModeRequest.FlashTest)
            {
                // Force above shift threshold so selected shift flash mode is previewed.
                return BuildLeds(1.0, preset, allowFlash: true);
            }

            // Animated fill preview so LED style and color scheme can be tested live.
            var cycleMs = 2200.0;
            var t = (elapsed.TotalMilliseconds % cycleMs) / cycleMs; // 0..1
            var triangle = t < 0.5 ? t * 2.0 : (1.0 - ((t - 0.5) * 2.0)); // up/down
            var from = Math.Max(0.0, preset.StartThreshold - 0.08);
            var to = Math.Min(1.0, preset.EndThreshold + 0.04);
            var ratio = from + ((to - from) * triangle);
            return BuildLeds(ratio, preset, allowFlash: false);
        }

        public Control GetWPFSettingsControl(PluginManager pluginManager)
        {
            return new SettingsControl(pluginManager);
        }
    }
}
