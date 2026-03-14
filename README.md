# RaceDex.gg Polsimer Plugin

Native SimHub plugin for Polsimer wheel RPM LEDs over USB HID.

Built by [RaceDex.gg](https://racedex.gg).

## What this plugin does

- Auto-detects compatible wheel HID interface:
  - `VID:PID` = `16C0:0486`
  - `usage_page` = `0xFF00`
  - `usage` = `0x0100`
- Drives a 12-LED RPM/shift-light bar with:
  - LED styles (`Left to right`, `Right to left`, `Center out`, `Edges in`)
  - Color schemes (4 built-in + fully custom)
  - Presets (create, load, rename, delete, import/export JSON)
  - Shift warning flash modes near redline
  - Response tuning (curve, prediction, filtering)
- Adds built-in test actions to validate behavior instantly.
- Adds a diagnostics panel for connection and telemetry status.

## Install options

## 1) End users (recommended, no build tools needed)

Download a prebuilt release zip from GitHub Releases, extract it, then:

1. Close SimHub.
2. Run:
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```
3. Re-open SimHub and enable `RaceDex.gg Polsimer Plugin`.

If SimHub is installed in a custom path:
```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -SimHubPath "D:\Apps\SimHub"
```

## 2) Developer/local install (build from source)

From this folder:

```powershell
powershell -ExecutionPolicy Bypass -File .\build-and-install.ps1 -Configuration Release
```

Or build manually:

```powershell
dotnet build ".\Polsimer.SimHub.Plugin.sln" -c Release
powershell -ExecutionPolicy Bypass -File .\install-to-simhub.ps1 -Configuration Release
```

## 3) Publish your own GitHub-ready release package

```powershell
powershell -ExecutionPolicy Bypass -File .\package-release.ps1 -Version "v1.0.0"
```

Output zip:
- `dist\RaceDex.Polsimer.Plugin-v1.0.0.zip`

Zip contents:
- `Polsimer.SimHub.Plugin.dll`
- `install.ps1`
- `INSTALL.txt`
- `README.md`

## Where to access the plugin in SimHub

1. Open SimHub.
2. Go to Plugins.
3. Find `RaceDex.gg Polsimer Plugin`.
4. Open settings.
5. Use the numbered sections in order:
   - `1) Presets`
   - `2) LED Layout & Color Scheme`
   - `3) Custom Colors`
   - `4) Response, Thresholds & Shift Light`
   - `5) Live Test Controls`
   - `6) Live Diagnostics`

## UI settings reference

## Presets

- `Load Now`: Applies selected preset immediately.
- `Create Preset`: Saves current settings as a new preset name.
- `Save to Active`: Overwrites current active preset.
- `Rename`: Renames active preset.
- `Delete`: Deletes selected preset (last preset protected).
- `Export JSON`: Exports one preset file.
- `Import JSON`: Imports one preset file.
- `Overwrite on name conflict`: Allows import to replace same-name preset.

Important: preset switching is **manual-only** (no auto-switch by car/series).

## LED style options

- `Left to right (classic)`: Fills from LED 1 -> LED 12.
- `Right to left`: Fills from LED 12 -> LED 1.
- `Center out`: Starts in center and expands outward.
- `Edges in`: Starts on both edges and fills inward.

## Built-in color schemes

- `RaceDex Classic`: green -> yellow -> orange -> red
- `GT3`: blue/cyan -> green -> amber -> red
- `F1 Modern`: green/yellow-focused progression to red
- `White Hot`: cool tones -> white -> hot orange/red
- `Custom`: your own 6 color points

## Custom color workflow

- Use `Pick Color` beside each point to open a color picker.
- You can edit each point directly with a hex code (`#RRGGBB`).
- Each row has `Copy` and `Paste` buttons for fast color duplication.
- Each point defines a section of the RPM ramp.
- Picking a color automatically switches scheme to `Custom`.
- Hex boxes are copyable and support manual input.

## Response and threshold settings (plain-language)

- `Curve mode`
  - `Linear`: straightforward RPM-to-LED behavior.
  - `Progressive`: calmer early, ramps harder near top RPM.
  - `Aggressive`: lights up earlier for a punchier feel.
- `Brightness %`: overall LED intensity.
- `LED start RPM %`: where first LED appears.
- `LED full RPM %`: where full bar is lit before shift flash.
- `Response boost (ms)`: predicts RPM rise ahead to reduce perceived lag.
- `Jitter filter (ms)`: smooths noisy RPM changes.
- `Flicker guard (%)`: ignores tiny ratio changes to reduce LED flutter.

## Shift warning settings

- `Enable primary shift flash`: turns primary shift flash behavior on/off.
- `Primary RPM %`: threshold where primary shift warning starts (typically 95-99%).
- `Primary speed (ms)`: blink period; lower = faster blinking.
- `Primary mode` / `Secondary mode` options:
  - `White/Red Alternate`
  - `Red Pulse`
  - `White Pulse`
  - `Yellow/Red Alternate`
  - `Yellow Pulse`
  - `Custom Single Pulse`
  - `Custom Single Solid`
  - `Custom Dual Color`
- `Primary color A/B` and `Secondary color A/B`:
  - `Custom Single Pulse`: pulses color A brighter/dimmer
  - `Custom Single Solid`: holds color A while flash is active
  - `Custom Dual Color`: alternates between color A and color B
  - non-custom modes ignore these color pickers
- Flash colors can be edited by picker or hex box (`#RRGGBB`), with copy/paste buttons.
- Optional `Enable secondary shift flash (optional)`:
  - Independent secondary mode, RPM threshold, flash speed, and custom colors
  - Useful for cars that use a second, more urgent shift warning near limiter

## Live test controls

- `Preview Style + Colors`: runs an animated fill preview using current UI values so you can validate LED style and color scheme.
- `Shift Flash Test`: forces shift-warning flash using the currently selected shift flash mode.
- `All Off`: turns all LEDs off immediately.
- `Stop Test`: exits any active test mode and sends all LEDs off.
- `Run until stopped`: keeps preview/flash test running continuously until `Stop Test` is pressed.
- `Save Changes`: quick-save button in this section so users can test and commit immediately.

Important: preview/test uses your current on-screen values, even if you have not saved yet.

## Live diagnostics

- Connected state
- Device path
- Telemetry source in use
- Raw vs processed RPM ratio
- Raw RPM / Max RPM
- Last HID write success

## Exposed SimHub properties

- `PolsimerLeds.Connected` (bool)
- `PolsimerLeds.RpmRatio` (raw 0.0..1.0)
- `PolsimerLeds.DisplayRatio` (post-processed 0.0..1.0)
- `PolsimerLeds.LastWriteOk` (bool)
- `PolsimerLeds.DevicePath` (string)
- `PolsimerLeds.ActivePreset` (string)
- `PolsimerLeds.TelemetrySource` (string)
- `PolsimerLeds.RawRpm` (double)
- `PolsimerLeds.MaxRpm` (double)
- `PolsimerLeds.Style` (string)
- `PolsimerLeds.ColorScheme` (string)
- `PolsimerLeds.BrightnessPercent` (int)
- `PolsimerLeds.FlashEnabled` (bool)
- `PolsimerLeds.FlashMode` (string)
- `PolsimerLeds.CurveMode` (string)
- `PolsimerLeds.TestMode` (string)

## Exposed SimHub actions

- `PolsimerLeds.Test.Pattern`
- `PolsimerLeds.Test.Flash`
- `PolsimerLeds.Test.AllOff`

## Files in this folder

- `Plugin.cs` - runtime LED logic
- `PluginSettings.cs` - preset model + persistence
- `SettingsControl.xaml` / `.cs` - plugin settings UI
- `build-and-install.ps1` - build and install locally
- `install-to-simhub.ps1` - copy built DLL to SimHub
- `install-from-package.ps1` - install from prebuilt package
- `package-release.ps1` - create release zip

## Notes

- Presets are saved in SimHub common storage:
  - `RaceDex.Polsimer.Plugin.settings.txt` (JSON content)
- Plugin is designed for confirmed Polsimer HID signature above.
