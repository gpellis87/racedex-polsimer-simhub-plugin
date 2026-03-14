using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Win32;
using SimHub.Plugins;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace Polsimer.SimHub.Plugin
{
    public partial class SettingsControl : UserControl
    {
        private readonly PluginManager _pluginManager;
        private readonly DispatcherTimer _diagTimer;
        private readonly (int r, int g, int b)[] _customColors = new (int r, int g, int b)[6];
        private (int r, int g, int b) _flashColorA = (255, 0, 0);
        private (int r, int g, int b) _flashColorB = (255, 255, 255);
        private (int r, int g, int b) _flash2ColorA = (255, 220, 0);
        private (int r, int g, int b) _flash2ColorB = (255, 0, 0);
        private bool _updatingHexFields;
        private bool _updatingCustomToggle;
        private int _lastNonCustomSchemeIndex = (int)ColorScheme.RaceDexClassic;

        public SettingsControl(PluginManager pluginManager)
        {
            _pluginManager = pluginManager;
            InitializeComponent();
            Loaded += SettingsControl_Loaded;
            Unloaded += SettingsControl_Unloaded;
            _diagTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _diagTimer.Tick += DiagTimer_Tick;
        }

        private void SettingsControl_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshPresetList();
            LoadActivePresetIntoUi();
            _diagTimer.Start();
        }

        private void SettingsControl_Unloaded(object sender, RoutedEventArgs e)
        {
            _diagTimer.Stop();
        }

        private void RefreshPresetList()
        {
            var selected = PresetCombo.SelectedItem as string;
            PresetCombo.ItemsSource = PluginSettingsStore.GetPresetNames();
            var active = PluginSettingsStore.GetActivePresetName();
            PresetCombo.SelectedItem = selected ?? active;
            if (PresetCombo.SelectedItem == null)
            {
                PresetCombo.SelectedItem = active;
            }
        }

        private void LoadActivePresetIntoUi()
        {
            var s = PluginSettingsStore.GetActivePreset();
            PresetNameText.Text = s.Name;

            StyleCombo.SelectedIndex = ClampIndex(StyleCombo.Items.Count, (int)s.Style);
            SchemeCombo.SelectedIndex = ClampIndex(SchemeCombo.Items.Count, (int)s.Scheme);
            if (s.Scheme != ColorScheme.Custom)
            {
                _lastNonCustomSchemeIndex = (int)s.Scheme;
            }
            CurveCombo.SelectedIndex = ClampIndex(CurveCombo.Items.Count, (int)s.Curve);
            FlashModeCombo.SelectedIndex = ClampIndex(FlashModeCombo.Items.Count, (int)s.FlashMode);

            BrightnessSlider.Value = s.BrightnessPercent;
            StartThresholdSlider.Value = s.StartThreshold * 100.0;
            EndThresholdSlider.Value = s.EndThreshold * 100.0;
            LookAheadSlider.Value = s.LookAheadMs;
            SmoothingSlider.Value = s.SmoothingMs;
            HysteresisSlider.Value = s.HysteresisPercent;
            EnableShiftFlashCheck.IsChecked = s.EnableShiftFlash;
            FlashThresholdSlider.Value = s.FlashThreshold * 100.0;
            FlashPeriodSlider.Value = s.FlashPeriodMs;
            EnableShiftFlash2Check.IsChecked = s.EnableShiftFlashStage2;
            Flash2ThresholdSlider.Value = s.Flash2Threshold * 100.0;
            Flash2PeriodSlider.Value = s.Flash2PeriodMs;

            _customColors[0] = (s.CustomP1R, s.CustomP1G, s.CustomP1B);
            _customColors[1] = (s.CustomP2R, s.CustomP2G, s.CustomP2B);
            _customColors[2] = (s.CustomP3R, s.CustomP3G, s.CustomP3B);
            _customColors[3] = (s.CustomP4R, s.CustomP4G, s.CustomP4B);
            _customColors[4] = (s.CustomP5R, s.CustomP5G, s.CustomP5B);
            _customColors[5] = (s.CustomP6R, s.CustomP6G, s.CustomP6B);
            _flashColorA = (s.FlashColor1R, s.FlashColor1G, s.FlashColor1B);
            _flashColorB = (s.FlashColor2R, s.FlashColor2G, s.FlashColor2B);
            _flash2ColorA = (s.Flash2Color1R, s.Flash2Color1G, s.Flash2Color1B);
            _flash2ColorB = (s.Flash2Color2R, s.Flash2Color2G, s.Flash2Color2B);
            FlashMode2Combo.SelectedIndex = ClampIndex(FlashMode2Combo.Items.Count, (int)s.FlashMode2);
            UpdateColorSwatches();
            UpdateFlashColorSwatches();
            SyncCustomToggleFromScheme();
            UpdateCustomColorInputsEnabled();
            UpdateFlashColorInputsEnabled();
            StatusText.Text = $"Loaded preset: {s.Name}";
        }

        private PluginPreset ReadPresetFromUi(string name)
        {
            return new PluginPreset
            {
                Name = name,
                Style = (LedStyle)Math.Max(0, StyleCombo.SelectedIndex),
                Scheme = (ColorScheme)Math.Max(0, SchemeCombo.SelectedIndex),
                Curve = (CurveMode)Math.Max(0, CurveCombo.SelectedIndex),
                FlashMode = (FlashMode)Math.Max(0, FlashModeCombo.SelectedIndex),
                BrightnessPercent = (int)Math.Round(BrightnessSlider.Value),
                StartThreshold = StartThresholdSlider.Value / 100.0,
                EndThreshold = EndThresholdSlider.Value / 100.0,
                LookAheadMs = (int)Math.Round(LookAheadSlider.Value),
                SmoothingMs = (int)Math.Round(SmoothingSlider.Value),
                HysteresisPercent = HysteresisSlider.Value,
                EnableShiftFlash = EnableShiftFlashCheck.IsChecked == true,
                FlashThreshold = FlashThresholdSlider.Value / 100.0,
                FlashPeriodMs = (int)Math.Round(FlashPeriodSlider.Value),
                FlashColor1R = _flashColorA.r, FlashColor1G = _flashColorA.g, FlashColor1B = _flashColorA.b,
                FlashColor2R = _flashColorB.r, FlashColor2G = _flashColorB.g, FlashColor2B = _flashColorB.b,
                EnableShiftFlashStage2 = EnableShiftFlash2Check.IsChecked == true,
                Flash2Threshold = Flash2ThresholdSlider.Value / 100.0,
                Flash2PeriodMs = (int)Math.Round(Flash2PeriodSlider.Value),
                FlashMode2 = (FlashMode)Math.Max(0, FlashMode2Combo.SelectedIndex),
                Flash2Color1R = _flash2ColorA.r, Flash2Color1G = _flash2ColorA.g, Flash2Color1B = _flash2ColorA.b,
                Flash2Color2R = _flash2ColorB.r, Flash2Color2G = _flash2ColorB.g, Flash2Color2B = _flash2ColorB.b,
                CustomP1R = _customColors[0].r, CustomP1G = _customColors[0].g, CustomP1B = _customColors[0].b,
                CustomP2R = _customColors[1].r, CustomP2G = _customColors[1].g, CustomP2B = _customColors[1].b,
                CustomP3R = _customColors[2].r, CustomP3G = _customColors[2].g, CustomP3B = _customColors[2].b,
                CustomP4R = _customColors[3].r, CustomP4G = _customColors[3].g, CustomP4B = _customColors[3].b,
                CustomP5R = _customColors[4].r, CustomP5G = _customColors[4].g, CustomP5B = _customColors[4].b,
                CustomP6R = _customColors[5].r, CustomP6G = _customColors[5].g, CustomP6B = _customColors[5].b
            };
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            var active = PluginSettingsStore.GetActivePresetName();
            var ok = PluginSettingsStore.SaveCurrentAsPreset(active, ReadPresetFromUi(active), overwrite: true);
            RefreshPresetList();
            if (ok)
            {
                StatusText.Text = $"Saved preset: {active}";
                PluginSettingsStore.SetActivePreset(active);
            }
            else
            {
                StatusText.Text = "Save failed.";
            }
        }

        private void ReloadButton_Click(object sender, RoutedEventArgs e)
        {
            PluginSettingsStore.Load();
            RefreshPresetList();
            LoadActivePresetIntoUi();
            StatusText.Text = "Reloaded";
        }

        private void SchemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SchemeCombo.SelectedIndex >= 0 && SchemeCombo.SelectedIndex != (int)ColorScheme.Custom)
            {
                _lastNonCustomSchemeIndex = SchemeCombo.SelectedIndex;
            }
            SyncCustomToggleFromScheme();
            UpdateCustomColorInputsEnabled();
        }

        private void FlashModeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateFlashColorInputsEnabled();
        }

        private void FlashMode2Combo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateFlashColorInputsEnabled();
        }

        private void EnableShiftFlash2Check_Changed(object sender, RoutedEventArgs e)
        {
            UpdateFlashColorInputsEnabled();
        }

        private void EnableCustomColorsCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingCustomToggle || SchemeCombo == null || EnableCustomColorsCheck == null)
            {
                return;
            }

            var enabled = EnableCustomColorsCheck.IsChecked == true;
            if (enabled)
            {
                SchemeCombo.SelectedIndex = (int)ColorScheme.Custom;
                StatusText.Text = "Custom colors enabled.";
            }
            else
            {
                var fallback = ClampIndex(SchemeCombo.Items.Count, _lastNonCustomSchemeIndex);
                if (fallback == (int)ColorScheme.Custom)
                {
                    fallback = (int)ColorScheme.RaceDexClassic;
                }
                SchemeCombo.SelectedIndex = fallback;
                StatusText.Text = "Custom colors disabled. Using selected built-in scheme.";
            }
        }

        private void PresetCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PresetCombo.SelectedItem is string name)
            {
                PresetNameText.Text = name;
            }
        }

        private void LoadPresetButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(PresetCombo.SelectedItem is string name)) return;
            if (!PluginSettingsStore.SetActivePreset(name))
            {
                StatusText.Text = "Unable to load preset.";
                return;
            }
            LoadActivePresetIntoUi();
            StatusText.Text = $"Loaded preset: {name}";
        }

        private void SaveAsPresetButton_Click(object sender, RoutedEventArgs e)
        {
            var name = (PresetNameText.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                StatusText.Text = "Enter a preset name.";
                return;
            }
            var ok = PluginSettingsStore.SaveCurrentAsPreset(name, ReadPresetFromUi(name), overwrite: false);
            if (!ok)
            {
                StatusText.Text = "Preset name exists. Use Overwrite Active or rename.";
                return;
            }
            RefreshPresetList();
            PresetCombo.SelectedItem = name;
            StatusText.Text = $"Saved new preset: {name}";
        }

        private void OverwritePresetButton_Click(object sender, RoutedEventArgs e)
        {
            var target = PluginSettingsStore.GetActivePresetName();
            var ok = PluginSettingsStore.SaveCurrentAsPreset(target, ReadPresetFromUi(target), overwrite: true);
            StatusText.Text = ok ? $"Overwrote preset: {target}" : "Overwrite failed.";
            RefreshPresetList();
        }

        private void RenamePresetButton_Click(object sender, RoutedEventArgs e)
        {
            var oldName = PluginSettingsStore.GetActivePresetName();
            var newName = (PresetNameText.Text ?? string.Empty).Trim();
            if (!PluginSettingsStore.RenamePreset(oldName, newName))
            {
                StatusText.Text = "Rename failed (duplicate/empty name).";
                return;
            }
            RefreshPresetList();
            PresetCombo.SelectedItem = newName;
            LoadActivePresetIntoUi();
            StatusText.Text = $"Renamed to: {newName}";
        }

        private void DeletePresetButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = PresetCombo.SelectedItem as string ?? PluginSettingsStore.GetActivePresetName();
            if (!PluginSettingsStore.DeletePreset(selected))
            {
                StatusText.Text = "Delete failed (cannot delete last preset).";
                return;
            }
            RefreshPresetList();
            LoadActivePresetIntoUi();
            StatusText.Text = $"Deleted preset: {selected}";
        }

        private void ExportPresetButton_Click(object sender, RoutedEventArgs e)
        {
            var selected = PresetCombo.SelectedItem as string ?? PluginSettingsStore.GetActivePresetName();
            var dialog = new SaveFileDialog
            {
                Filter = "Polsimer preset (*.json)|*.json",
                FileName = $"{selected}.json",
                Title = "Export preset"
            };
            if (dialog.ShowDialog() != true) return;
            var ok = PluginSettingsStore.ExportPresetToFile(selected, dialog.FileName);
            StatusText.Text = ok ? $"Exported: {dialog.FileName}" : "Export failed.";
        }

        private void ImportPresetButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Polsimer preset (*.json)|*.json|All files (*.*)|*.*",
                Title = "Import preset"
            };
            if (dialog.ShowDialog() != true) return;
            var ok = PluginSettingsStore.ImportPresetFromFile(dialog.FileName, ImportOverwriteCheck.IsChecked == true, out var importedName);
            if (!ok)
            {
                StatusText.Text = "Import failed (invalid file or name conflict).";
                return;
            }
            RefreshPresetList();
            PresetCombo.SelectedItem = importedName;
            LoadActivePresetIntoUi();
            StatusText.Text = $"Imported preset: {importedName}";
        }

        private void TestPreviewButton_Click(object sender, RoutedEventArgs e)
        {
            var hold = HoldTestModeCheck?.IsChecked == true;
            PluginSettingsStore.RequestTestMode(TestModeRequest.PreviewPattern, ReadPresetFromUi((PresetNameText.Text ?? "Preview").Trim()), hold);
            StatusText.Text = hold
                ? "Preview running until stopped (current unsaved settings)."
                : "Preview running with current (unsaved) settings.";
        }

        private void TestFlashButton_Click(object sender, RoutedEventArgs e)
        {
            var hold = HoldTestModeCheck?.IsChecked == true;
            PluginSettingsStore.RequestTestMode(TestModeRequest.FlashTest, ReadPresetFromUi((PresetNameText.Text ?? "Preview").Trim()), hold);
            StatusText.Text = hold
                ? "Shift flash test running until stopped (current unsaved settings)."
                : "Shift flash test running with current mode/settings.";
        }

        private void TestOffButton_Click(object sender, RoutedEventArgs e)
        {
            PluginSettingsStore.RequestTestMode(TestModeRequest.AllOff);
            StatusText.Text = "All-off requested.";
        }

        private void StopTestButton_Click(object sender, RoutedEventArgs e)
        {
            PluginSettingsStore.RequestTestMode(TestModeRequest.Stop);
            StatusText.Text = "Test mode stopped.";
        }

        private void DiagTimer_Tick(object sender, EventArgs e)
        {
            DiagConnectedText.Text = ReadProperty("PolsimerLeds.Connected");
            DiagPathText.Text = ReadProperty("PolsimerLeds.DevicePath");
            DiagTelemetryText.Text = ReadProperty("PolsimerLeds.TelemetrySource");
            DiagRatioText.Text = $"{ReadProperty("PolsimerLeds.RpmRatio")} / {ReadProperty("PolsimerLeds.DisplayRatio")}";
            DiagRpmText.Text = $"{ReadProperty("PolsimerLeds.RawRpm")} / {ReadProperty("PolsimerLeds.MaxRpm")}";
            DiagWriteText.Text = ReadProperty("PolsimerLeds.LastWriteOk");
        }

        private string ReadProperty(string path)
        {
            try
            {
                var v = _pluginManager.GetPropertyValue(path);
                return v?.ToString() ?? "-";
            }
            catch
            {
                return "-";
            }
        }

        private static int ClampIndex(int itemCount, int desired)
        {
            if (itemCount <= 0) return 0;
            return Math.Max(0, Math.Min(itemCount - 1, desired));
        }

        private void UpdateColorSwatches()
        {
            _updatingHexFields = true;
            SetSwatch(P1Swatch, P1HexText, _customColors[0]);
            SetSwatch(P2Swatch, P2HexText, _customColors[1]);
            SetSwatch(P3Swatch, P3HexText, _customColors[2]);
            SetSwatch(P4Swatch, P4HexText, _customColors[3]);
            SetSwatch(P5Swatch, P5HexText, _customColors[4]);
            SetSwatch(P6Swatch, P6HexText, _customColors[5]);
            _updatingHexFields = false;
        }

        private static void SetSwatch(Border swatch, TextBox valueText, (int r, int g, int b) color)
        {
            if (swatch == null || valueText == null) return;
            var c = MediaColor.FromRgb((byte)color.r, (byte)color.g, (byte)color.b);
            swatch.Background = new SolidColorBrush(c);
            valueText.Text = ToHex(color);
        }

        private bool PickColorForPoint(int pointIndex)
        {
            if (pointIndex < 0 || pointIndex >= _customColors.Length) return false;
            var current = _customColors[pointIndex];
            var dialog = new Forms.ColorDialog
            {
                FullOpen = true,
                AnyColor = true,
                Color = Color.FromArgb(current.r, current.g, current.b)
            };

            if (dialog.ShowDialog() != Forms.DialogResult.OK)
            {
                return false;
            }

            _customColors[pointIndex] = (dialog.Color.R, dialog.Color.G, dialog.Color.B);
            if (SchemeCombo != null)
            {
                SchemeCombo.SelectedIndex = (int)ColorScheme.Custom;
            }
            UpdateColorSwatches();
            return true;
        }

        private bool PickColorForFlash(string slot)
        {
            var key = (slot ?? string.Empty).Trim().ToUpperInvariant();
            var current = key switch
            {
                "A" => _flashColorA,
                "B" => _flashColorB,
                "2A" => _flash2ColorA,
                "2B" => _flash2ColorB,
                _ => _flashColorA
            };
            var dialog = new Forms.ColorDialog
            {
                FullOpen = true,
                AnyColor = true,
                Color = Color.FromArgb(current.r, current.g, current.b)
            };

            if (dialog.ShowDialog() != Forms.DialogResult.OK)
            {
                return false;
            }

            var picked = (dialog.Color.R, dialog.Color.G, dialog.Color.B);
            switch (key)
            {
                case "A":
                    _flashColorA = picked;
                    break;
                case "B":
                    _flashColorB = picked;
                    break;
                case "2A":
                    _flash2ColorA = picked;
                    break;
                case "2B":
                    _flash2ColorB = picked;
                    break;
            }

            UpdateFlashColorSwatches();
            return true;
        }

        private void SyncCustomToggleFromScheme()
        {
            if (EnableCustomColorsCheck == null || SchemeCombo == null)
            {
                return;
            }

            _updatingCustomToggle = true;
            EnableCustomColorsCheck.IsChecked = SchemeCombo.SelectedIndex == (int)ColorScheme.Custom;
            _updatingCustomToggle = false;
        }

        private void UpdateFlashColorSwatches()
        {
            _updatingHexFields = true;
            SetSwatch(FlashColorASwatch, FlashColorAHexText, _flashColorA);
            SetSwatch(FlashColorBSwatch, FlashColorBHexText, _flashColorB);
            SetSwatch(Flash2ColorASwatch, Flash2ColorAHexText, _flash2ColorA);
            SetSwatch(Flash2ColorBSwatch, Flash2ColorBHexText, _flash2ColorB);
            _updatingHexFields = false;
        }

        private void UpdateFlashColorInputsEnabled()
        {
            if (FlashModeCombo == null || FlashMode2Combo == null)
            {
                return;
            }

            var mode1 = (FlashMode)Math.Max(0, FlashModeCombo.SelectedIndex);
            var mode1NeedsA = mode1 == FlashMode.CustomSingle || mode1 == FlashMode.CustomSingleSolid || mode1 == FlashMode.CustomDual;
            var mode1NeedsB = mode1 == FlashMode.CustomDual;

            if (PickFlashAButton != null) PickFlashAButton.IsEnabled = mode1NeedsA;
            if (PickFlashBButton != null) PickFlashBButton.IsEnabled = mode1NeedsB;
            if (FlashColorASwatch != null) FlashColorASwatch.Opacity = mode1NeedsA ? 1.0 : 0.45;
            if (FlashColorBSwatch != null) FlashColorBSwatch.Opacity = mode1NeedsB ? 1.0 : 0.45;
            if (FlashColorAHexText != null) FlashColorAHexText.IsEnabled = mode1NeedsA;
            if (FlashColorBHexText != null) FlashColorBHexText.IsEnabled = mode1NeedsB;

            var stage2Enabled = EnableShiftFlash2Check?.IsChecked == true;
            if (Stage2ConfigPanel != null)
            {
                Stage2ConfigPanel.IsEnabled = stage2Enabled;
                Stage2ConfigPanel.Opacity = stage2Enabled ? 1.0 : 0.65;
            }
            var mode2 = (FlashMode)Math.Max(0, FlashMode2Combo.SelectedIndex);
            var mode2NeedsA = stage2Enabled && (mode2 == FlashMode.CustomSingle || mode2 == FlashMode.CustomSingleSolid || mode2 == FlashMode.CustomDual);
            var mode2NeedsB = stage2Enabled && mode2 == FlashMode.CustomDual;

            if (PickFlash2AButton != null) PickFlash2AButton.IsEnabled = mode2NeedsA;
            if (PickFlash2BButton != null) PickFlash2BButton.IsEnabled = mode2NeedsB;
            if (Flash2ColorASwatch != null) Flash2ColorASwatch.Opacity = mode2NeedsA ? 1.0 : 0.45;
            if (Flash2ColorBSwatch != null) Flash2ColorBSwatch.Opacity = mode2NeedsB ? 1.0 : 0.45;
            if (Flash2ColorAHexText != null) Flash2ColorAHexText.IsEnabled = mode2NeedsA;
            if (Flash2ColorBHexText != null) Flash2ColorBHexText.IsEnabled = mode2NeedsB;
        }

        private void PickP1Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(0); }
        private void PickP2Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(1); }
        private void PickP3Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(2); }
        private void PickP4Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(3); }
        private void PickP5Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(4); }
        private void PickP6Button_Click(object sender, RoutedEventArgs e) { PickColorForPoint(5); }
        private void PickFlashAButton_Click(object sender, RoutedEventArgs e) { PickColorForFlash("A"); }
        private void PickFlashBButton_Click(object sender, RoutedEventArgs e) { PickColorForFlash("B"); }
        private void PickFlash2AButton_Click(object sender, RoutedEventArgs e) { PickColorForFlash("2A"); }
        private void PickFlash2BButton_Click(object sender, RoutedEventArgs e) { PickColorForFlash("2B"); }

        private void CustomHexText_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_updatingHexFields || !(sender is TextBox tb)) return;
            var idx = ParseTagInt(tb.Tag);
            if (idx < 0 || idx >= _customColors.Length) return;
            if (TryParseHex(tb.Text, out var c))
            {
                _customColors[idx] = c;
                UpdateColorSwatches();
            }
            else
            {
                tb.Text = ToHex(_customColors[idx]);
            }
        }

        private void FlashHexText_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_updatingHexFields || !(sender is TextBox tb)) return;
            var tag = (tb.Tag?.ToString() ?? string.Empty).Trim().ToUpperInvariant();
            if (TryParseHex(tb.Text, out var c))
            {
                if (tag == "A")
                {
                    _flashColorA = c;
                }
                else if (tag == "2A")
                {
                    _flash2ColorA = c;
                }
                else if (tag == "2B")
                {
                    _flash2ColorB = c;
                }
                else
                {
                    _flashColorB = c;
                }
                UpdateFlashColorSwatches();
            }
            else
            {
                tb.Text = tag switch
                {
                    "A" => ToHex(_flashColorA),
                    "2A" => ToHex(_flash2ColorA),
                    "2B" => ToHex(_flash2ColorB),
                    _ => ToHex(_flashColorB)
                };
            }
        }

        private void CopyCustomColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe)) return;
            var idx = ParseTagInt(fe.Tag);
            if (idx < 0 || idx >= _customColors.Length) return;
            Clipboard.SetText(ToHex(_customColors[idx]));
            StatusText.Text = $"Copied Point {idx + 1} color.";
        }

        private void PasteCustomColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe)) return;
            var idx = ParseTagInt(fe.Tag);
            if (idx < 0 || idx >= _customColors.Length) return;
            if (TryParseHex(Clipboard.GetText(), out var c))
            {
                _customColors[idx] = c;
                UpdateColorSwatches();
                StatusText.Text = $"Pasted color into Point {idx + 1}.";
            }
        }

        private void CopyFlashColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe)) return;
            var tag = (fe.Tag?.ToString() ?? string.Empty).Trim().ToUpperInvariant();
            var color = tag switch
            {
                "A" => _flashColorA,
                "B" => _flashColorB,
                "2A" => _flash2ColorA,
                "2B" => _flash2ColorB,
                _ => _flashColorA
            };
            Clipboard.SetText(ToHex(color));
            StatusText.Text = tag switch
            {
                "2A" => "Copied Secondary flash color A.",
                "2B" => "Copied Secondary flash color B.",
                "B" => "Copied Primary flash color B.",
                _ => "Copied Primary flash color A."
            };
        }

        private void PasteFlashColorButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement fe)) return;
            if (!TryParseHex(Clipboard.GetText(), out var c)) return;
            var tag = (fe.Tag?.ToString() ?? string.Empty).Trim().ToUpperInvariant();
            switch (tag)
            {
                case "A":
                    _flashColorA = c;
                    break;
                case "B":
                    _flashColorB = c;
                    break;
                case "2A":
                    _flash2ColorA = c;
                    break;
                case "2B":
                    _flash2ColorB = c;
                    break;
                default:
                    _flashColorA = c;
                    break;
            }
            UpdateFlashColorSwatches();
            StatusText.Text = tag switch
            {
                "2A" => "Pasted Secondary flash color A.",
                "2B" => "Pasted Secondary flash color B.",
                "B" => "Pasted Primary flash color B.",
                _ => "Pasted Primary flash color A."
            };
        }

        private static int ParseTagInt(object tag)
        {
            if (tag == null) return -1;
            var s = tag.ToString() ?? string.Empty;
            return int.TryParse(s, out var v) ? v : -1;
        }

        private static string ToHex((int r, int g, int b) color)
        {
            return $"#{color.r:X2}{color.g:X2}{color.b:X2}";
        }

        private static bool TryParseHex(string text, out (int r, int g, int b) color)
        {
            color = (0, 0, 0);
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length != 6) return false;
            if (!int.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r)) return false;
            if (!int.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g)) return false;
            if (!int.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b)) return false;
            color = (r, g, b);
            return true;
        }

        private void UpdateCustomColorInputsEnabled()
        {
            if (SchemeCombo == null)
            {
                return;
            }

            var isCustom = SchemeCombo.SelectedIndex == (int)ColorScheme.Custom;
            if (PickP1Button != null) PickP1Button.IsEnabled = isCustom;
            if (PickP2Button != null) PickP2Button.IsEnabled = isCustom;
            if (PickP3Button != null) PickP3Button.IsEnabled = isCustom;
            if (PickP4Button != null) PickP4Button.IsEnabled = isCustom;
            if (PickP5Button != null) PickP5Button.IsEnabled = isCustom;
            if (PickP6Button != null) PickP6Button.IsEnabled = isCustom;
            if (P1Swatch != null) P1Swatch.Opacity = isCustom ? 1.0 : 0.45;
            if (P2Swatch != null) P2Swatch.Opacity = isCustom ? 1.0 : 0.45;
            if (P3Swatch != null) P3Swatch.Opacity = isCustom ? 1.0 : 0.45;
            if (P4Swatch != null) P4Swatch.Opacity = isCustom ? 1.0 : 0.45;
            if (P5Swatch != null) P5Swatch.Opacity = isCustom ? 1.0 : 0.45;
            if (P6Swatch != null) P6Swatch.Opacity = isCustom ? 1.0 : 0.45;
        }

        private void RaceDexLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = e.Uri.AbsoluteUri,
                    UseShellExecute = true
                });
            }
            catch
            {
                StatusText.Text = "Unable to open link from SimHub host.";
            }
            e.Handled = true;
        }
    }
}
