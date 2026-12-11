# Enter Tray

A small floating button that presses **Enter**, **Shift+Enter**, **Ctrl+Enter**, **Ctrl+Plus** or **Ctrl+Minus** in the window you are typing in, without taking the focus away from it. Handy in chat boxes where Enter and Shift+Enter do different things, or when you would rather click than reach for the keyboard.

![Enter Tray in dark mode with the collapse arrow, keystroke button, dropdown, and close button](docs/screenshot.png)

## Get it

Download from the [Releases](../../releases) page. Both need Windows 10 (version 1703) or later and nothing else.

- **EnterTray-Setup-x.y.z.exe**: installs for you alone, without an administrator prompt, into `%LocalAppData%\Programs\EnterTray`. It adds a Start menu entry and an uninstaller under **Settings > Apps > Installed apps**, and can start Enter Tray when you sign in.
- **EnterTray-x.y.z.zip**: just the program. Unzip it anywhere and run `EnterTray.exe`.

The files are not code-signed yet, so Windows SmartScreen may warn the first time you run one: choose **More info**, then **Run anyway**.

## Use it

- **Click the middle** of the button to press the keystroke in the window in front.
- **▾** opens a list of keystrokes while leaving focus in the window you are typing in. **Ctrl+Plus** and **Ctrl+Minus** use the numeric keypad `+` and `−` keys.
- **Drag** it by the `⠿` handle on the left. It remembers where you leave it.
- **‹** beside the drag handle collapses the bar to one floating icon. Click the icon to expand it, or drag it to move it while collapsed.
- **×** hides it. Click the tray icon, or start Enter Tray again, to bring it back.
- **Right-click the tray icon** to choose the keystroke there too, pick a **Theme**, turn **Start with Windows** on or off, or exit.

![Enter Tray collapsed to its blue floating icon](docs/screenshot-collapsed.png)

![The tray menu with Keystroke expanded: Plain Enter, Shift+Enter (ticked) and Ctrl+Enter](docs/menu.png)

**Theme** is **Dark** (the default: white on black) or **Light** (black on white), and applies to the button, its list and the tray menu. Both keep every label at 7:1 contrast or better. In Windows' high-contrast mode, Enter Tray uses your high-contrast colours instead.

![Enter Tray in light mode with the collapse, dropdown, and close icons](docs/screenshot-light.png)

Enter Tray cannot press keys in a window that runs as administrator (Windows does not allow it), and says so if you try.

## Updates

Right-click the tray icon and choose **Check for updates** to look for a newer stable GitHub release. If you installed Enter Tray, you can confirm the upgrade from the tray. Enter Tray verifies the download against the GitHub release checksum, then Setup closes and restarts it. Portable copies can open the release page to download a new ZIP. The app checks only when you ask.

## Command line

| Command | What it does |
| --- | --- |
| `EnterTray.exe` | Starts Enter Tray, or shows the button of the copy already running. |
| `EnterTray.exe --startup` | Starts with the button hidden. Start with Windows uses this. |
| `EnterTray.exe --exit` | Closes the running copy and waits until it has gone. |

To install or upgrade without a progress window, run the installer from PowerShell:

`.\EnterTray-Setup-x.y.z.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-`

To uninstall from the default location without a progress window:

`& "$env:LOCALAPPDATA\Programs\EnterTray\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`

## Settings

Settings (keystroke, theme, button position) are kept in the registry under `HKCU\Software\EnterTray`, and Start with Windows under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `EnterTray`). Uninstalling removes the startup entry if it belongs to that install, and leaves your settings for a later install or a copy from the zip. To remove them too, delete `HKCU\Software\EnterTray`.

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
