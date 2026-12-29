# osshot

**English** | [Türkçe](README.tr.md)

A fast, minimal screenshot tool for Windows. Press a shortcut, select an area, draw on it, then copy or save. It can also join two separate areas into one image, even when they are on different monitors.

**[⬇ Download osshot](https://github.com/osmanakbas/osshot/releases/latest/download/osshot-setup.exe)** (Windows 10 / 11, 64-bit)

![A selected area marked up with a box, an arrow, blur and numbers](docs/gorseller/duzenleme.en.png)

## What it does

- **Opens instantly.** The screen freezes the moment you press the shortcut, and you can select across all monitors.
- **Lets you draw on the shot.** Box, ellipse, arrow, pen, highlighter, text, numbers and blur.
- **Joins two areas.** Side by side or stacked, with a preview.
- **Never asks for a folder.** Saved shots go straight to `Pictures\osshot`.
- **Remembers the last 10 shots.** Copy them again, edit them, or drag them out as files.
- **Speaks English and Turkish.** It opens in Turkish if Windows is in Turkish, otherwise in English. You can switch in the settings.
- **Stays on your computer.** No account, no cloud, no telemetry; osshot never sends your shots anywhere.

## Installation

1. Download [osshot-setup.exe](https://github.com/osmanakbas/osshot/releases/latest/download/osshot-setup.exe).
2. Run it and follow the steps. No administrator rights or other software needed.
3. Press `Ctrl+Alt+S` to take your first shot.

> The installer is not code-signed, so Windows may show a "Windows protected your PC" warning. Choose **More info → Run anyway** to continue. The file is built [on GitHub](.github/workflows/release.yml) from the code in this repository.

- **Update:** download and run the new installer. Your settings are kept.
- **Uninstall:** Windows Settings → Apps → osshot. This removes the settings and the last-10 history, but leaves `Pictures\osshot` alone.

## Usage

| Shortcut | Action |
|---|---|
| `Ctrl+Alt+S` | Take a shot |
| `Ctrl+Alt+D` | Last 10 shots |
| `Ctrl+C` / `Ctrl+S` | Copy / save |
| `E` | Add / remove a second area |
| `1`–`9` | Pick a tool |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `Shift` + drag | Square, circle, 45° arrow, straight line |
| `Esc` | Cancel |

Clicking instead of dragging selects the whole monitor. The language, the first two shortcuts, starting with Windows and the right-click menu entry can be changed in the settings: right-click the tray icon and choose **Settings**.

### Comparing two areas

![Two areas selected on two monitors, with a preview of the joined image](docs/gorseller/iki-alan.en.png)

1. Select the first area and press **2nd area** (or `E`).
2. A box of the same size sticks to your cursor. Move it where you want, on another monitor if you like, and click.
3. Choose side by side or stacked, check the preview, then copy or save.

To draw a second area of a different size, hold `Shift` and drag while the box follows the cursor. If the sizes differ, the smaller shot is enlarged in proportion to match the larger one.

## How it works

osshot has two parts, so that it takes up almost nothing while you are not using it.

| Part | Role |
|---|---|
| `osshot.exe` (`agent/`, C++) | The small resident part, using a few MB of private memory. Handles the shortcuts and the tray icon, freezes the screen, and draws the selection itself until the interface has loaded. |
| `osshot.UI.exe` (`src/`, C# / WPF) | Selection, drawing, the panel and the settings. Starts only when needed, then exits and gives its memory back. |

They talk through window messages and shared memory; that layout must stay the same in `agent/agent.cpp` and `src/Agent.cs`. Interface texts are written in both languages side by side: `T("Kaydet", "Save")` in C# and C++, `{local:T 'Kaydet', 'Save'}` in XAML. Settings, history and the error log live in `%LOCALAPPDATA%\osshot`, shortcuts under `HKCU\Software\osshot`. Design notes (in Turkish): [docs/tasarim.md](docs/tasarim.md).

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Visual Studio or Build Tools](https://visualstudio.microsoft.com/downloads/) with the "Desktop development with C++" workload.

```powershell
git clone https://github.com/osmanakbas/osshot.git
cd osshot
powershell -ExecutionPolicy Bypass -File kur.ps1               # build and install (add -Kaldir to uninstall)
powershell -ExecutionPolicy Bypass -File kurulum\paketle.ps1   # produce cikti\osshot-setup.exe
```

Self test (results in `test\result.txt`):

```powershell
dotnet build src\osshot.csproj -c Release -o test\ui
Start-Process test\ui\osshot.UI.exe -ArgumentList '--selftest', 'test', 'en' -Wait   # without 'en': Turkish
```

New release: raise `Version` in `src/osshot.csproj` and push a tag with the same number (such as `v1.0.1`). GitHub builds the installer, tries it and publishes it.

## Contributing

Open an [issue](https://github.com/osmanakbas/osshot/issues) for bugs and ideas, or a pull request for code.

## License

[MIT](LICENSE). You may use, change and share it, as long as you keep the copyright and license text.
