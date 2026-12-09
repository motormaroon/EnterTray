# Enter Tray

A small floating button that presses **Enter**, **Shift+Enter** or **Ctrl+Enter** in the window you are typing in, without taking the focus away from it. Handy in chat boxes where Enter and Shift+Enter do different things, or when you would rather click than reach for the keyboard.

![The Enter Tray button in its dark theme over a chat window, its list open to choose Plain Enter, Shift+Enter (ticked) or Ctrl+Enter](docs/screenshot.png)

## Get it

Download from the [Releases](../../releases) page. Both need Windows 10 (version 1703) or later and nothing else.

- **EnterTray-Setup-x.y.z.exe**: installs for you alone, without an administrator prompt, into `%LocalAppData%\Programs\EnterTray`. It adds a Start menu entry and an uninstaller under **Settings > Apps > Installed apps**, and can start Enter Tray when you sign in.
- **EnterTray-x.y.z.zip**: just the program. Unzip it anywhere and run `EnterTray.exe`.

The files are not code-signed yet, so Windows SmartScreen may warn the first time you run one: choose **More info**, then **Run anyway**.

## Use it

- **Click the middle** of the button to press the keystroke in the window in front.
- **▾** opens a list to switch between **Plain Enter**, **Shift+Enter** and **Ctrl+Enter**. Like the button, it leaves the focus in the window you are typing in.
- **Drag** it by the `⠿` handle on the left. It remembers where you leave it.
- **×** hides it. Click the tray icon, or start Enter Tray again, to bring it back.
- **Right-click the tray icon** to choose the keystroke there too, pick a **Theme**, turn **Start with Windows** on or off, or exit.

![The tray menu with Keystroke expanded: Plain Enter, Shift+Enter (ticked) and Ctrl+Enter](docs/menu.png)

**Theme** is **Dark** (the default: white on black) or **Light** (black on white), and applies to the button, its list and the tray menu. Both keep every label at 7:1 contrast or better. In Windows' high-contrast mode, Enter Tray uses your high-contrast colours instead.

![The Enter Tray button in its light theme, its list open](docs/screenshot-light.png)

Enter Tray cannot press keys in a window that runs as administrator (Windows does not allow it), and says so if you try.

## Command line

| Command | What it does |
| --- | --- |
| `EnterTray.exe` | Starts Enter Tray, or shows the button of the copy already running. |
| `EnterTray.exe --startup` | Starts with the button hidden. Start with Windows uses this. |
| `EnterTray.exe --exit` | Closes the running copy and waits until it has gone. |

## Settings

Settings (keystroke, theme, button position) are kept in the registry under `HKCU\Software\EnterTray`, and Start with Windows under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `EnterTray`). Uninstalling removes the startup entry if it belongs to that install, and leaves your settings for a later install or a copy from the zip. To remove them too, delete `HKCU\Software\EnterTray`.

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
