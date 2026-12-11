# Mouse Return

![Mouse Return icon with a sharp white return arrow on a solid blue square](docs/icon.png)

Mouse Return is a mouse-operated companion for speech-to-text tools. After you dictate, click the floating button to send **Enter**, **Shift+Enter**, or **Ctrl+Enter** to the active text field without reaching for the keyboard. Choose the keystroke your app uses to submit text or insert a line break.

Mouse Return used to be called **Enter Tray**. Updating keeps your settings, and an installed Enter Tray updates itself to Mouse Return from **Check for updates**.

![Dark dropdown with all three Enter shortcuts above a divider and Ctrl+Plus and Ctrl+Minus below it](docs/screenshot.png)

## Get it

Download one of these from the [Releases](../../releases) page. Both need Windows 10 (version 1703) or later and nothing else.

- **MouseReturn-Setup-x.y.z.exe**: installs for you alone, without an administrator prompt, into `%LocalAppData%\Programs\MouseReturn` (an install upgraded from Enter Tray stays in `Programs\EnterTray`). It adds a Start menu entry and an uninstaller under **Settings > Apps > Installed apps**, and can start Mouse Return when you sign in.
- **MouseReturn-x.y.z.zip**: just the program. Unzip it anywhere and run `MouseReturn.exe`.

The files are not code-signed yet, so Windows SmartScreen may warn the first time you run one: choose **More info**, then **Run anyway**.

## Use it

- **Click the middle** of the button to press the keystroke in the window in front.
- **▾** opens the keystroke list and keeps focus in the active window. **Plain Enter**, **Shift+Enter**, and **Ctrl+Enter** appear above the divider. **Ctrl+Plus** and **Ctrl+Minus** appear below it and use the numeric keypad keys, often used to zoom in and out.
- **Drag** it by the `⠿` handle on the left. It remembers where you leave it.
- Use the arrow beside the drag handle to collapse the bar toward the nearest side of the screen. Click the floating icon to expand the bar from the same end, or drag the icon to move it.
- **×** hides it. Click the tray icon, or start Mouse Return again, to bring it back.
- **Right-click the tray icon** to choose a keystroke, pick a **Theme**, set how Mouse Return starts with Windows, or exit.

![The collapsed floating button showing the square blue Mouse Return icon and sharp white return arrow](docs/screenshot-collapsed.png)

![The tray menu with all five keystrokes grouped by the divider](docs/menu.png)

In the tray menu, **Start with Windows** controls what you see when you sign in.

- Choose **Off** to start Mouse Return yourself.
- Choose **Show full bar** to open the floating bar with all its controls.
- Choose **Show minimized icon** to start with a small floating icon. Click it to expand the bar.
- Choose **Keep hidden in tray** to start with just the system tray icon. Click it to show the floating bar.

**Theme** is **Dark** (the default: white on black) or **Light** (black on white), and applies to the button, its list and the tray menu. Both keep every label at 7:1 contrast or better. In Windows' high-contrast mode, Mouse Return uses your high-contrast colours instead.

![Light dropdown showing all five keystrokes, with Ctrl+Minus selected](docs/screenshot-light.png)

Mouse Return cannot press keys in a window that runs as administrator (Windows does not allow it), and says so if you try.

## Updates

Right-click the tray icon and choose **Check for updates** to look for a newer stable GitHub release. If you installed Mouse Return, you can confirm the upgrade from the tray. Mouse Return verifies the download against the GitHub release checksum, then Setup closes and restarts it. Portable copies can open the release page to download a new ZIP. The app checks only when you ask.

## Command line

| Command | What it does |
| --- | --- |
| `MouseReturn.exe` | Starts Mouse Return, or shows the button of the copy already running. |
| `MouseReturn.exe --startup` | Starts with just the system tray icon. |
| `MouseReturn.exe --startup-visible` | Starts with the full bar visible. |
| `MouseReturn.exe --startup-minimized` | Starts with the floating icon visible. |
| `MouseReturn.exe --exit` | Closes the running copy and waits until it has gone. |

To install or upgrade without a progress window, run the installer from PowerShell:

`.\MouseReturn-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-`

To uninstall from the default location without a progress window:

`& "$env:LOCALAPPDATA\Programs\MouseReturn\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`

## Settings

The portable ZIP keeps the keystroke, theme, and button position in `MouseReturn.settings.json` next to `MouseReturn.exe`. Keep the file with the executable when you move the folder or replace the executable with a newer version. The first launch without a settings file copies any preferences from older versions into the file, including an `EnterTray.settings.json` left in the same folder by Enter Tray.

Installed copies keep preferences in `HKCU\Software\EnterTray` (named after Enter Tray, the app's old name). Uninstalling preserves those preferences for a later install. To clear them, delete that key.

**Start with Windows** manages the Windows sign-in entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `EnterTray`, kept from the old name) for either edition. Uninstalling removes the entry when it belongs to that installation.

Mouse Return reads the keystroke, theme and button position saved by ScreenEnter. If you switch using the installer, it preselects Start with Windows when ScreenEnter had it enabled and points the startup entry at Mouse Return when that option is selected.

## Build it

Everything uses the C# compiler that comes with Windows; there is no SDK to install.

```powershell
.\build.ps1                 # builds MouseReturn.exe
.\release.ps1               # builds the zip and the installer into dist\ (needs Inno Setup 6)
.\release.ps1 -Publish      # ...and creates the GitHub release (needs gh)
.\installer\test-installer.ps1   # installs, upgrades and uninstalls a test copy, then checks the results
```

The version is set once, in the assembly attributes at the top of `MouseReturn.cs`. `make-icon.ps1` redraws `MouseReturn.ico` from the same code that draws the tray icon; run it only if the icon's look changes.

## License

[MIT](LICENSE). Use, change and share it freely; keep the license notice with any copy.
