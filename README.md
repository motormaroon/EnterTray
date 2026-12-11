# Enter Tray

![Enter Tray icon with a sharp white return arrow on a solid blue square](docs/icon.png)

Enter Tray is a mouse-operated companion for speech-to-text tools. After you dictate, click the floating button to send **Enter**, **Shift+Enter**, or **Ctrl+Enter** to the active text field without reaching for the keyboard. Choose the keystroke your app uses to submit text or insert a line break.

![Dark dropdown with all three Enter shortcuts above a divider and Ctrl+Plus and Ctrl+Minus below it](docs/screenshot.png)

## Get it

Download from the [Releases](../../releases) page. Both need Windows 10 (version 1703) or later and nothing else.

- **EnterTray-Setup-x.y.z.exe**: installs for you alone, without an administrator prompt, into `%LocalAppData%\Programs\EnterTray`. It adds a Start menu entry and an uninstaller under **Settings > Apps > Installed apps**, and can start Enter Tray when you sign in.
- **EnterTray-x.y.z.zip**: just the program. Unzip it anywhere and run `EnterTray.exe`.

The files are not code-signed yet, so Windows SmartScreen may warn the first time you run one: choose **More info**, then **Run anyway**.

## Use it

- **Click the middle** of the button to press the keystroke in the window in front.
- **▾** opens the keystroke list and keeps focus in the active window. **Plain Enter**, **Shift+Enter**, and **Ctrl+Enter** appear above the divider. **Ctrl+Plus** and **Ctrl+Minus** appear below it and use the numeric keypad keys, often used to zoom in and out.
- **Drag** it by the `⠿` handle on the left. It remembers where you leave it.
- Use the arrow beside the drag handle to collapse the bar toward the nearest side of the screen. Click the floating icon to expand the bar from the same end, or drag the icon to move it.
- **×** hides it. Click the tray icon, or start Enter Tray again, to bring it back.
- **Right-click the tray icon** to choose a keystroke, pick a **Theme**, set how Enter Tray starts with Windows, or exit.

![The collapsed floating button showing the square blue Enter Tray icon and sharp white return arrow](docs/screenshot-collapsed.png)

![The tray menu with all five keystrokes grouped by the divider](docs/menu.png)

In the tray menu, **Start with Windows** controls what you see when you sign in.

- Choose **Off** to start Enter Tray yourself.
- Choose **Show full bar** to open the floating bar with all its controls.
- Choose **Show minimized icon** to start with a small floating icon. Click it to expand the bar.
- Choose **Keep hidden in tray** to start with just the system tray icon. Click it to show the floating bar.

**Theme** is **Dark** (the default: white on black) or **Light** (black on white), and applies to the button, its list and the tray menu. Both keep every label at 7:1 contrast or better. In Windows' high-contrast mode, Enter Tray uses your high-contrast colours instead.

![Light dropdown showing all five keystrokes, with Ctrl+Minus selected](docs/screenshot-light.png)

Enter Tray cannot press keys in a window that runs as administrator (Windows does not allow it), and says so if you try.

## Updates

Right-click the tray icon and choose **Check for updates** to look for a newer stable GitHub release. If you installed Enter Tray, you can confirm the upgrade from the tray. Enter Tray verifies the download against the GitHub release checksum, then Setup closes and restarts it. Portable copies can open the release page to download a new ZIP. The app checks only when you ask.

## Command line

| Command | What it does |
| --- | --- |
| `EnterTray.exe` | Starts Enter Tray, or shows the button of the copy already running. |
| `EnterTray.exe --startup` | Starts with just the system tray icon. |
| `EnterTray.exe --startup-visible` | Starts with the full bar visible. |
| `EnterTray.exe --startup-minimized` | Starts with the floating icon visible. |
| `EnterTray.exe --exit` | Closes the running copy and waits until it has gone. |

To install or upgrade without a progress window, run the installer from PowerShell:

`.\EnterTray-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-`

To uninstall from the default location without a progress window:

`& "$env:LOCALAPPDATA\Programs\EnterTray\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`

## Settings

The portable ZIP keeps the keystroke, theme, and button position in `EnterTray.settings.json` next to `EnterTray.exe`. Keep the file with the executable when you move the folder or replace the executable with a newer version. The first launch without a settings file copies any preferences from older versions into the file.

Installed copies keep preferences in `HKCU\Software\EnterTray`. Uninstalling preserves those preferences for a later install. To clear them, delete that key.

**Start with Windows** manages the Windows sign-in entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `EnterTray`) for either edition. Uninstalling removes the entry when it belongs to that installation.

Enter Tray reads the keystroke, theme and button position saved by ScreenEnter. If you switch using the installer, it preselects Start with Windows when ScreenEnter had it enabled and points the startup entry at Enter Tray when that option is selected.

## Build it

Everything uses the C# compiler that comes with Windows; there is no SDK to install.

```powershell
.\build.ps1                 # builds EnterTray.exe
.\release.ps1               # builds the zip and the installer into dist\ (needs Inno Setup 6)
.\release.ps1 -Publish      # ...and creates the GitHub release (needs gh)
.\installer\test-installer.ps1   # installs, upgrades and uninstalls a test copy, then checks the results
```

The version is set once, in the assembly attributes at the top of `EnterTray.cs`. `make-icon.ps1` redraws `EnterTray.ico` from the same code that draws the tray icon; run it only if the icon's look changes.

## License

[MIT](LICENSE). Use, change and share it freely; keep the license notice with any copy.
