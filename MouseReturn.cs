using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

// The one place the version is set: the installer and release script read it from the built exe.
[assembly: AssemblyTitle("Mouse Return")]
[assembly: AssemblyProduct("Mouse Return")]
[assembly: AssemblyDescription("A floating button that presses Enter in the window you are typing in")]
[assembly: AssemblyVersion("1.1.1.0")]
[assembly: AssemblyFileVersion("1.1.1.0")]
[assembly: AssemblyInformationalVersion("1.1.1")]

internal enum StartupMode { Off, Visible, Minimized, Hidden }

internal sealed class PortableSettings
{
    internal const string FileName = "MouseReturn.settings.json";
    public int? Mode { get; set; }
    public int? Theme { get; set; }
    public int? IdleMinutes { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
}

internal static class MouseReturn
{
    // Ordered by StartupMode. --startup starts hidden in the tray.
    internal static readonly string[] StartupArguments = { "", "--startup-visible", "--startup-minimized", "--startup" };

    [STAThread]
    private static int Main(string[] args)
    {
        StartupMode startup = StartupMode.Off;
        for (int i = 1; i < StartupArguments.Length; i++)
        {
            if (Array.IndexOf(args, StartupArguments[i]) >= 0)
            {
                startup = (StartupMode)i;
                break;
            }
        }
        bool exit = Array.IndexOf(args, "--exit") >= 0;
        bool firstInstance;
        using (var instance = new Mutex(true, @"Local\MouseReturn.Instance", out firstInstance))
        using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MouseReturn.Show"))
        using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MouseReturn.Exit"))
        {
            if (!firstInstance)
            {
                if (exit)
                {
                    quit.Set();
                    return WaitForExit(instance) ? 0 : 1;
                }
                if (startup == StartupMode.Off)
                    show.Set();
                return 0;
            }
            if (exit)
                return 0; // Nothing was running.

            Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); // Per-monitor DPI awareness v2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app = new TrayApp(startup, show, quit))
                Application.Run(app);
            instance.ReleaseMutex(); // Lets a waiting --exit know this copy has finished.
            return 0;
        }
    }

    // The running copy holds the mutex until it ends, so getting it means it has gone.
    private static bool WaitForExit(Mutex instance)
    {
        try
        {
            if (!instance.WaitOne(10000))
                return false;
        }
        catch (AbandonedMutexException)
        {
            // It ended without letting go (it was killed): gone all the same, and the mutex is now ours.
        }
        instance.ReleaseMutex();
        return true;
    }
}

internal sealed class TrayApp : ApplicationContext
{
    private const string Title = "Mouse Return";
    private const string SettingsPath = @"Software\MouseReturn";
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "MouseReturn";
    private const int FirstZoomMode = 3;

    // The index is saved as "Mode".
    private readonly ToolStripMenuItem[] modes = {
        new ToolStripMenuItem("Plain Enter"),
        new ToolStripMenuItem("Shift+Enter"),
        new ToolStripMenuItem("Ctrl+Enter"),
        new ToolStripMenuItem("Ctrl+Plus"),
        new ToolStripMenuItem("Ctrl+Minus")
    };
    private readonly Keys[] shortcuts = {
        Keys.Enter, Keys.Shift | Keys.Enter, Keys.Control | Keys.Enter,
        Keys.Control | Keys.Add, Keys.Control | Keys.Subtract
    };
    // Saved as "Theme": 0 Dark (the default, also when unset), 1 Light.
    private readonly Theme[] themes = { Theme.Dark, Theme.Light };
    private readonly ToolStripMenuItem[] themeItems = {
        new ToolStripMenuItem("Dark"),
        new ToolStripMenuItem("Light")
    };
    // Saved as "IdleMinutes": after this long without use the bar collapses to its icon, and
    // after the same time again it hides in the tray, so nothing stays lit in one spot on an
    // OLED screen. 0 turns it off.
    private const int DefaultIdleMinutes = 10;
    private readonly int[] idleChoices = { 0, 5, 10, 15, 30, 60 };
    private readonly ToolStripMenuItem idleMenu = new ToolStripMenuItem("Tuck away when unused");
    private readonly System.Windows.Forms.Timer idleTimer = new System.Windows.Forms.Timer { Interval = 5000 };
    private readonly ToolStripMenuItem visibility = new ToolStripMenuItem();
    private readonly ToolStripMenuItem autoStart = new ToolStripMenuItem("Start with Windows");
    private readonly ToolStripMenuItem[] startupItems = {
        new ToolStripMenuItem("Off"),
        new ToolStripMenuItem("Show full bar"),
        new ToolStripMenuItem("Show minimized icon"),
        new ToolStripMenuItem("Keep hidden in tray")
    };
    private readonly ToolStripMenuItem checkForUpdates = new ToolStripMenuItem("Check for updates");
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly ButtonWindow button;
    private readonly ModeList list = new ModeList(FirstZoomMode);
    private readonly NotifyIcon tray;
    private readonly Icon icon;
    private readonly IntPtr iconHandle;
    private readonly RegisteredWaitHandle showWait;
    private readonly RegisteredWaitHandle exitWait;
    private readonly bool selfElevated = Native.IsElevated(Native.GetCurrentProcess()) == true;
    private readonly string portableSettingsPath;
    private readonly PortableSettings portableSettings;
    private int mode;
    private int theme;
    private int idleMinutes;
    private int lastUsed = Environment.TickCount;
    private bool idleCollapsed; // The idle timer, not the user, collapsed the bar.

    internal TrayApp(StartupMode startup, EventWaitHandle show, EventWaitHandle quit)
    {
        if (UpdateRelease.GetInstalledDirectory(Application.ExecutablePath) == null)
        {
            portableSettingsPath = Path.Combine(Application.StartupPath, PortableSettings.FileName);
            portableSettings = LoadPortableSettings(portableSettingsPath);
        }

        mode = (portableSettings == null ? ReadSetting("Mode") : portableSettings.Mode) ?? 0;
        if (mode < 0 || mode >= modes.Length)
            mode = 0;
        theme = (portableSettings == null ? ReadSetting("Theme") : portableSettings.Theme) ?? 0;
        if (theme < 0 || theme >= themes.Length)
            theme = 0;
        idleMinutes = (portableSettings == null ? ReadSetting("IdleMinutes") : portableSettings.IdleMinutes)
            ?? DefaultIdleMinutes;
        if (idleMinutes < 0 || idleMinutes > 24 * 60)
            idleMinutes = DefaultIdleMinutes;

        button = new ButtonWindow(RestoredPosition());
        button.SendPressed += Send;
        button.HidePressed += HideButton;
        button.MenuPressed += ToggleList;
        button.DragStarted += list.HideList;
        button.Collapsed += list.HideList;
        button.Collapsed += () => idleCollapsed = false;
        // Pointing at or clicking the bar or its list counts as using it.
        button.MouseMove += (sender, e) => MarkUsed();
        button.MouseDown += (sender, e) => MarkUsed();
        list.MouseMove += (sender, e) => MarkUsed();
        list.MouseDown += (sender, e) => MarkUsed();
        button.PositionChanged += SavePosition;
        button.FormClosing += (sender, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideButton();
            }
        };
        list.ItemChosen += SetMode;

        visibility.Click += (sender, e) =>
        {
            if (button.IsShown)
                HideButton();
            else
                ShowButton();
        };
        menu.Items.Add(visibility);
        var modeMenu = new ToolStripMenuItem("Keystroke");
        for (int i = 0; i < modes.Length; i++)
        {
            if (i == FirstZoomMode)
                modeMenu.DropDownItems.Add(new ToolStripSeparator());
            int selected = i;
            modes[i].Click += (sender, e) => SetMode(selected);
            modeMenu.DropDownItems.Add(modes[i]);
        }
        menu.Items.Add(modeMenu);
        var themeMenu = new ToolStripMenuItem("Theme");
        for (int i = 0; i < themeItems.Length; i++)
        {
            int selected = i;
            themeItems[i].Click += (sender, e) => SetTheme(selected);
            themeMenu.DropDownItems.Add(themeItems[i]);
        }
        menu.Items.Add(themeMenu);
        foreach (int minutes in idleChoices)
        {
            int selected = minutes;
            var item = new ToolStripMenuItem(minutes == 0 ? "Never" : "After " + IdleText(minutes));
            item.Tag = minutes;
            item.Click += (sender, e) => SetIdleMinutes(selected);
            idleMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(idleMenu);
        for (int i = 0; i < startupItems.Length; i++)
        {
            StartupMode selected = (StartupMode)i;
            startupItems[i].Click += (sender, e) => SetStartupMode(selected);
            autoStart.DropDownItems.Add(startupItems[i]);
        }
        menu.Items.Add(autoStart);
        menu.Items.Add(new ToolStripSeparator());
        checkForUpdates.Click += async (sender, e) => await CheckForUpdates();
        menu.Items.Add(checkForUpdates);
        menu.Items.Add("Exit", null, (sender, e) => ExitThread());
        menu.Opening += (sender, e) =>
        {
            visibility.Text = button.IsShown ? "Hide button" : "Show button";
            StartupMode selected = GetStartupMode(ReadStartupCommand());
            for (int i = 0; i < startupItems.Length; i++)
                startupItems[i].Checked = i == (int)selected;
        };

        icon = DrawIcon(out iconHandle);
        tray = new NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (sender, e) =>
        {
            if (e.Button == MouseButtons.Left)
                ShowButton();
        };

        // Another copy signals these events: to show the button, or (--exit) to close.
        // Windows waits on them for us; the callbacks hand the work to the UI thread.
        IntPtr created = button.Handle; // BeginInvoke needs the window to exist
        showWait = ThreadPool.RegisterWaitForSingleObject(show,
            (state, timedOut) => OnUiThread(ShowButton), null, Timeout.Infinite, false);
        exitWait = ThreadPool.RegisterWaitForSingleObject(quit,
            (state, timedOut) => OnUiThread(ExitThread), null, Timeout.Infinite, false);

        // Turning Windows' high-contrast mode on or off changes the colours to draw with.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        RepairStartupPath();
        RefreshMode();
        RefreshIdle();
        ApplyTheme();
        if (startup == StartupMode.Minimized)
            button.SetCollapsed(true);
        if (startup != StartupMode.Hidden)
            button.ShowAtSavedPosition();
        idleTimer.Tick += IdleTick;
        idleTimer.Start();
    }

    private static string IdleText(int minutes)
    {
        if (minutes % 60 == 0)
            return minutes == 60 ? "1 hour" : (minutes / 60) + " hours";
        return minutes + " minutes";
    }

    private void MarkUsed()
    {
        lastUsed = Environment.TickCount;
    }

    // Show the bar from the tray, the menu or another copy. A bar the idle timer collapsed
    // comes back full size, as the user left it.
    private void ShowButton()
    {
        if (idleCollapsed)
        {
            idleCollapsed = false;
            button.SetCollapsed(false);
        }
        MarkUsed();
        button.ShowAtSavedPosition();
    }

    private void IdleTick(object sender, EventArgs e)
    {
        if (idleMinutes == 0 || !button.IsShown)
            return;
        // An open keystroke list or a drag in progress is use, even with the pointer elsewhere.
        if (list.IsShown || Control.MouseButtons != MouseButtons.None && button.Bounds.Contains(Control.MousePosition))
        {
            MarkUsed();
            return;
        }
        // Unchecked subtraction stays right when the tick count wraps after 49.7 days.
        long idle = unchecked((uint)(Environment.TickCount - lastUsed));
        long limit = idleMinutes * 60000L;
        if (idle >= 2 * limit)
            HideButton();
        else if (idle >= limit && !button.IsCollapsed)
        {
            button.SetCollapsed(true);
            idleCollapsed = true;
        }
    }

    private void SetIdleMinutes(int minutes)
    {
        idleMinutes = minutes;
        MarkUsed();
        if (portableSettings != null)
        {
            portableSettings.IdleMinutes = minutes;
            SavePortableSettings();
        }
        else if (!TryWrite(SettingsPath, key => key.SetValue("IdleMinutes", minutes)))
            Warn("Windows did not save the auto-hide setting.");
        RefreshIdle();
    }

    private void RefreshIdle()
    {
        foreach (ToolStripMenuItem item in idleMenu.DropDownItems)
            item.Checked = (int)item.Tag == idleMinutes;
    }

    private static string StartupCommand(StartupMode startup)
    {
        return "\"" + Application.ExecutablePath + "\" " + MouseReturn.StartupArguments[(int)startup];
    }

    private static StartupMode GetStartupMode(string command)
    {
        for (int i = 1; i < MouseReturn.StartupArguments.Length; i++)
            if (string.Equals(command, StartupCommand((StartupMode)i), StringComparison.OrdinalIgnoreCase))
                return (StartupMode)i;
        return StartupMode.Off;
    }

    private void OnUiThread(MethodInvoker action)
    {
        try
        {
            button.BeginInvoke(action);
        }
        catch (InvalidOperationException)
        {
            // The button is already gone: Mouse Return is exiting.
        }
    }

    private void SetStartupMode(StartupMode startup)
    {
        bool saved = TryWrite(RunPath, key =>
        {
            if (startup != StartupMode.Off)
                key.SetValue(RunName, StartupCommand(startup));
            else if (GetStartupMode(key.GetValue(RunName) as string) != StartupMode.Off)
                key.DeleteValue(RunName, false);
        });
        if (!saved)
            Warn("Windows did not save the startup setting.");
    }

    // If Mouse Return was set to start with Windows and then its folder was moved, the old
    // entry points at nothing. Point it here instead. A copy run from elsewhere while the
    // old one still exists (a test build, say) leaves the entry alone.
    private void RepairStartupPath()
    {
        string command = ReadStartupCommand();
        if (command == null || GetStartupMode(command) != StartupMode.Off || !command.StartsWith("\"", StringComparison.Ordinal))
            return;
        int end = command.IndexOf('"', 1);
        if (end > 1 && !File.Exists(command.Substring(1, end - 1)))
        {
            int startupIndex = Array.IndexOf(MouseReturn.StartupArguments, command.Substring(end + 1).Trim());
            if (startupIndex > 0)
                TryWrite(RunPath, key => key.SetValue(RunName, StartupCommand((StartupMode)startupIndex)));
        }
    }

    private void Send(IntPtr target)
    {
        if (target == IntPtr.Zero || target == button.Handle || target != Native.GetForegroundWindow())
            return;
        // Windows silently drops keystrokes sent to a window running as administrator
        // from a program that is not, so say so instead of appearing to work.
        if (!selfElevated && Native.IsWindowElevated(target) == true)
        {
            Warn("Mouse Return cannot press keys in a window that runs as administrator.");
            return;
        }
        if (!Native.SendShortcut(shortcuts[mode]))
            Warn("Windows could not send the keystroke.");
    }

    private void HideButton()
    {
        list.HideList();
        button.HideButton();
    }

    // The arrow on the button: open the keystroke list under it, or close it if it is open.
    private void ToggleList()
    {
        if (list.IsShown)
        {
            list.HideList();
            return;
        }
        var names = new string[modes.Length];
        for (int i = 0; i < modes.Length; i++)
            names[i] = modes[i].Text;
        list.ShowFor(button.MenuOnScreen, button.Width, button.Font, names, mode);
    }

    private void SetMode(int selected)
    {
        list.HideList();
        mode = selected;
        if (portableSettings != null)
        {
            portableSettings.Mode = mode;
            SavePortableSettings();
        }
        else if (!TryWrite(SettingsPath, key => key.SetValue("Mode", mode)))
            Warn("Windows did not save the keystroke setting.");
        RefreshMode();
    }

    private void SetTheme(int selected)
    {
        theme = selected;
        if (portableSettings != null)
        {
            portableSettings.Theme = theme;
            SavePortableSettings();
        }
        else if (!TryWrite(SettingsPath, key => key.SetValue("Theme", theme)))
            Warn("Windows did not save the theme setting.");
        ApplyTheme();
    }

    private void ApplyTheme()
    {
        Theme colors = Theme.Effective(themes[theme]);
        for (int i = 0; i < themeItems.Length; i++)
            themeItems[i].Checked = i == theme;
        button.SetTheme(colors);
        list.SetTheme(colors);
        var renderer = new ThemedMenuRenderer(colors);
        menu.Renderer = renderer;
        // Each submenu is its own window and keeps the renderer it first opened with: set them too.
        foreach (ToolStripItem item in menu.Items)
        {
            var parent = item as ToolStripMenuItem;
            if (parent != null && parent.HasDropDownItems)
                parent.DropDown.Renderer = renderer;
        }
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Accessibility || e.Category == UserPreferenceCategory.Color)
            ApplyTheme();
    }

    private void RefreshMode()
    {
        for (int i = 0; i < modes.Length; i++)
            modes[i].Checked = i == mode;
        string label = mode == 0 ? "Enter" : modes[mode].Text;
        button.SetLabel(label);
        tray.Text = Title + " \u2014 " + label;
    }

    private void Warn(string message)
    {
        tray.ShowBalloonTip(3000, Title, message, ToolTipIcon.Warning);
    }

    private async Task CheckForUpdates()
    {
        checkForUpdates.Enabled = false;
        checkForUpdates.Text = "Checking for updates\u2026";
        try
        {
            UpdateRelease release = await UpdateRelease.GetLatest();
            if (button.IsDisposed)
                return;

            Version current = typeof(MouseReturn).Assembly.GetName().Version;
            if (!release.IsNewerThan(current))
            {
                MessageBox.Show("No update is available.\n\nThis copy: " + current.ToString(3)
                    + "\nLatest GitHub release: " + release.Version, Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string installedDirectory = UpdateRelease.GetInstalledDirectory(Application.ExecutablePath);
            bool canInstall = installedDirectory != null && release.CanInstall;
            string action = canInstall ? "Install it now?" : "Open the release page to download it?";
            DialogResult choice = MessageBox.Show("Mouse Return " + release.Version + " is available.\n\n" + action,
                Title, MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2);
            if (choice != DialogResult.Yes || button.IsDisposed)
                return;

            if (!canInstall)
            {
                using (Process browser = Process.Start(release.PageUrl)) { }
                return;
            }

            checkForUpdates.Text = "Downloading update\u2026";
            string installer = await release.DownloadInstaller();
            if (button.IsDisposed)
                return;

            checkForUpdates.Text = "Installing update\u2026";
            using (Process setup = UpdateRelease.StartInstaller(installer, installedDirectory))
            {
                await Task.Run(() => setup.WaitForExit());
                if (!button.IsDisposed && setup.ExitCode != 0)
                    throw new InvalidOperationException("Setup exited with code " + setup.ExitCode + ".");
            }
        }
        catch (Exception error)
        {
            if (!button.IsDisposed)
                MessageBox.Show("Mouse Return could not complete the update.\n\n" + error.Message, Title,
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!button.IsDisposed)
            {
                checkForUpdates.Text = "Check for updates";
                checkForUpdates.Enabled = true;
            }
        }
    }

    private Point RestoredPosition()
    {
        int? x = portableSettings == null ? ReadSetting("X") : portableSettings.X;
        int? y = portableSettings == null ? ReadSetting("Y") : portableSettings.Y;
        if (x.HasValue && y.HasValue)
            return new Point(x.Value, y.Value);
        Rectangle area = Screen.PrimaryScreen.WorkingArea;
        return new Point(area.Right - 190, area.Top + 20);
    }

    private void SavePosition(Point location)
    {
        if (portableSettings != null)
        {
            portableSettings.X = location.X;
            portableSettings.Y = location.Y;
            SavePortableSettings();
            return;
        }

        // Losing the position is harmless: the button just starts at the default spot.
        TryWrite(SettingsPath, key =>
        {
            key.SetValue("X", location.X);
            key.SetValue("Y", location.Y);
        });
    }

    private void SavePortableSettings()
    {
        if (!TryWritePortableSettings(portableSettingsPath, portableSettings))
            Warn("Mouse Return could not save " + PortableSettings.FileName + ". Check that its folder is writable.");
    }

    private static PortableSettings LoadPortableSettings(string path)
    {
        try
        {
            return new JavaScriptSerializer().Deserialize<PortableSettings>(File.ReadAllText(path))
                ?? new PortableSettings();
        }
        catch (FileNotFoundException)
        {
            return new PortableSettings(); // The first change writes the file.
        }
        catch (Exception error)
        {
            if (!IsSettingsError(error) && !(error is ArgumentException) && !(error is InvalidOperationException))
                throw;
            return new PortableSettings();
        }
    }

    private static bool TryWritePortableSettings(string path, PortableSettings settings)
    {
        // Keep the last complete settings file if the app or filesystem stops mid-write.
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, new JavaScriptSerializer().Serialize(settings));
            if (File.Exists(path))
                File.Replace(temporary, path, null);
            else
                File.Move(temporary, path);
            return true;
        }
        catch (Exception error)
        {
            if (!IsSettingsError(error))
                throw;
            return false;
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception error)
            {
                if (!IsSettingsError(error))
                    throw;
            }
        }
    }

    private static int? ReadSetting(string name)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SettingsPath))
            {
                object value = key == null ? null : key.GetValue(name);
                if (value == null)
                    return null;
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }
        catch (Exception error)
        {
            if (!IsSettingsError(error))
                throw;
            return null; // A damaged value counts as unset.
        }
    }

    private static string ReadStartupCommand()
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunPath))
                return key == null ? null : key.GetValue(RunName) as string;
        }
        catch (Exception error)
        {
            if (!IsSettingsError(error))
                throw;
            return null;
        }
    }

    private static bool TryWrite(string path, Action<RegistryKey> write)
    {
        try
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(path))
            {
                if (key == null)
                    return false;
                write(key);
                return true;
            }
        }
        catch (Exception error)
        {
            if (!IsSettingsError(error))
                throw;
            return false;
        }
    }

    private static bool IsSettingsError(Exception error)
    {
        return error is FormatException || error is InvalidCastException || error is OverflowException
            || error is IOException || error is SecurityException || error is UnauthorizedAccessException;
    }

    private static Icon DrawIcon(out IntPtr handle)
    {
        using (Bitmap bitmap = IconArt.Draw(SystemInformation.SmallIconSize.Width))
        {
            handle = bitmap.GetHicon();
            return Icon.FromHandle(handle);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged; // a static event: unhook or leak
            showWait.Unregister(null);
            exitWait.Unregister(null);
            idleTimer.Dispose();
            tray.Visible = false;
            tray.Dispose();
            icon.Dispose();
            Native.DestroyIcon(iconHandle);
            menu.Dispose();
            list.Dispose();
            button.Dispose();
        }
        base.Dispose(disposing);
    }
}

// A blue square with a sharp white return arrow. The tray icon is drawn at run time at
// the exact size Windows wants; make-icon.ps1 draws the same art into MouseReturn.ico.
internal static class IconArt
{
    internal static Bitmap Draw(int size)
    {
        return DrawWithColors(size, Color.FromArgb(0, 103, 192), Color.White);
    }

    internal static Bitmap DrawWithColors(int size, Color background, Color foreground)
    {
        var bitmap = new Bitmap(size, size);
        using (Graphics graphics = Graphics.FromImage(bitmap))
        using (var arrow = new SolidBrush(foreground))
        {
            graphics.Clear(background);
            graphics.SmoothingMode = SmoothingMode.None;
            graphics.ScaleTransform(size / 24f, size / 24f);
            graphics.FillPolygon(arrow, new[] {
                new Point(17, 4), new Point(20, 4), new Point(20, 16),
                new Point(10, 16), new Point(10, 20), new Point(4, 14),
                new Point(10, 8), new Point(10, 12), new Point(17, 12)
            });
        }
        return bitmap;
    }
}

// The colours of the button, its list and the tray menu. Dark (the default) is true black with white
// text, Light true white with black text: no grey backgrounds. Text against its background is at least
// 7:1 (WCAG AAA) in every state; lines are at least 6.9:1. Windows' high-contrast mode overrides both
// with the user's own system colours.
internal sealed class Theme
{
    internal readonly Color Back, Text, Line, Hover, HoverText, Press, PressText;

    private Theme(Color back, Color text, Color line, Color hover, Color hoverText, Color press, Color pressText)
    {
        Back = back; Text = text; Line = line;
        Hover = hover; HoverText = hoverText;
        Press = press; PressText = pressText;
    }

    internal static readonly Theme Dark = new Theme(
        Color.FromArgb(0x00, 0x00, 0x00), Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0xA0, 0xA0, 0xA0),
        Color.FromArgb(0x1A, 0x3A, 0x5C), Color.FromArgb(0xFF, 0xFF, 0xFF),
        Color.FromArgb(0x00, 0x5A, 0x9E), Color.FromArgb(0xFF, 0xFF, 0xFF));

    internal static readonly Theme Light = new Theme(
        Color.FromArgb(0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0x00, 0x00), Color.FromArgb(0x5A, 0x5A, 0x5A),
        Color.FromArgb(0xCC, 0xE4, 0xF7), Color.FromArgb(0x00, 0x00, 0x00),
        Color.FromArgb(0x00, 0x5A, 0x9E), Color.FromArgb(0xFF, 0xFF, 0xFF));

    // The theme to draw with: the chosen one, unless Windows is in high-contrast mode.
    internal static Theme Effective(Theme chosen)
    {
        if (!SystemInformation.HighContrast)
            return chosen;
        return new Theme(SystemColors.Window, SystemColors.WindowText, SystemColors.WindowText,
            SystemColors.Highlight, SystemColors.HighlightText, SystemColors.Highlight, SystemColors.HighlightText);
    }
}

// Draws the tray menu in a Theme: the stock renderer's colours come from the table below, and the
// text, arrows and check marks (which it would draw in black) are drawn in the theme's text colour.
internal sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
{
    private const char Check = (char)0x2713;
    private readonly Theme theme;

    internal ThemedMenuRenderer(Theme theme) : base(new ThemedMenuColors(theme))
    {
        this.theme = theme;
        RoundedEdges = false;
    }

    private Color TextFor(ToolStripItem item)
    {
        return item != null && item.Selected ? theme.HoverText : theme.Text;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = TextFor(e.Item);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = TextFor(e.Item);
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        TextRenderer.DrawText(e.Graphics, Check.ToString(), e.Item.Font, e.ImageRectangle, TextFor(e.Item),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}

internal sealed class ThemedMenuColors : ProfessionalColorTable
{
    private readonly Theme theme;

    internal ThemedMenuColors(Theme theme)
    {
        this.theme = theme;
        UseSystemColors = false;
    }

    public override Color ToolStripDropDownBackground { get { return theme.Back; } }
    public override Color ImageMarginGradientBegin { get { return theme.Back; } }
    public override Color ImageMarginGradientMiddle { get { return theme.Back; } }
    public override Color ImageMarginGradientEnd { get { return theme.Back; } }
    public override Color MenuBorder { get { return theme.Line; } }
    public override Color MenuItemBorder { get { return theme.Hover; } }
    public override Color MenuItemSelected { get { return theme.Hover; } }
    public override Color MenuItemSelectedGradientBegin { get { return theme.Hover; } }
    public override Color MenuItemSelectedGradientEnd { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientBegin { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientMiddle { get { return theme.Hover; } }
    public override Color MenuItemPressedGradientEnd { get { return theme.Hover; } }
    public override Color SeparatorDark { get { return theme.Line; } }
    public override Color SeparatorLight { get { return theme.Back; } }
    public override Color CheckBackground { get { return theme.Back; } }
    public override Color CheckSelectedBackground { get { return theme.Hover; } }
    public override Color CheckPressedBackground { get { return theme.Hover; } }
}

// A borderless, always-on-top window that never takes the focus: clicking it leaves the
// window you are typing in active, so keystrokes still go there.
internal abstract class NoActivateWindow : Form
{
    private const uint KeepPositionAndSize = 0x0003;
    private const uint KeepZOrder = 0x0004;
    private const uint NoActivate = 0x0010;
    private const uint ShowWindowFlag = 0x0040;
    private const uint HideWindowFlag = 0x0080;
    private static readonly IntPtr Topmost = new IntPtr(-1);

    protected NoActivateWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        SetTheme(Theme.Dark);
    }

    protected Theme Colors { get; private set; }

    internal void SetTheme(Theme theme)
    {
        Colors = theme;
        BackColor = theme.Back;
        Invalidate();
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0021) // WM_MOUSEACTIVATE
        {
            message.Result = new IntPtr(3); // MA_NOACTIVATE
            return;
        }
        base.WndProc(ref message);
    }

    internal bool IsShown { get { return Native.IsWindowVisible(Handle); } }

    protected void ShowOnTop()
    {
        Native.SetWindowPos(Handle, Topmost, 0, 0, 0, 0, KeepPositionAndSize | NoActivate | ShowWindowFlag);
    }

    protected void HideWindow()
    {
        Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, KeepPositionAndSize | KeepZOrder | NoActivate | HideWindowFlag);
    }

    // Logical pixels (at 100% scaling) to this window's pixels on its monitor.
    protected int Scaled(int width)
    {
        return (int)Math.Round(width * Native.GetDpiForWindow(Handle) / 96.0);
    }
}

// The list the button's arrow opens, for choosing the keystroke. It is a NoActivateWindow too,
// so choosing leaves the focus where it was. It closes on a choice, on the arrow, or on a click
// anywhere else (checked every 50 ms while it is open: it never gets the focus to lose).
internal sealed class ModeList : NoActivateWindow
{
    private const char Check = (char)0x2713;
    private readonly System.Windows.Forms.Timer outsideClick = new System.Windows.Forms.Timer { Interval = 50 };
    private readonly int dividerBefore;
    private string[] items = new string[0];
    private int selected;
    private int hot = -1;
    private Rectangle opener;

    internal event Action<int> ItemChosen;

    internal ModeList(int dividerBefore)
    {
        this.dividerBefore = dividerBefore;
        Text = "Mouse Return keystroke";
        AccessibleName = Text;
        outsideClick.Tick += CloseOnOutsideClick;
    }

    // Shows the list under the opener (the arrow, in screen pixels), or above it if there is no room.
    internal void ShowFor(Rectangle opener, int width, Font font, string[] choices, int current)
    {
        this.opener = opener;
        items = choices;
        selected = current;
        hot = -1;
        Font = font;
        Rectangle area = Screen.FromRectangle(opener).WorkingArea;
        Location = new Point(opener.Right - width, opener.Bottom); // on the right monitor before scaling
        Size = new Size(width, RowHeight * items.Length + DividerHeight + 2);
        int top = opener.Bottom + Height <= area.Bottom ? opener.Bottom : opener.Top - Height;
        int left = Math.Max(area.Left, Math.Min(opener.Right - Width, area.Right - Width));
        Location = new Point(left, top);
        ShowOnTop();
        // Shown behind WinForms' back (to avoid activation), the window may not get a paint
        // request soon enough and appear blank; paint it now.
        Refresh();
        outsideClick.Start();
    }

    internal void HideList()
    {
        outsideClick.Stop();
        if (IsShown)
            HideWindow();
    }

    private int RowHeight { get { return Scaled(28); } }
    private int DividerHeight { get { return Scaled(7); } }

    private Rectangle Row(int index)
    {
        int offset = index >= dividerBefore ? DividerHeight : 0;
        return new Rectangle(1, 1 + index * RowHeight + offset, Width - 2, RowHeight);
    }

    private int RowAt(Point point)
    {
        for (int i = 0; i < items.Length; i++)
            if (Row(i).Contains(point))
                return i;
        return -1;
    }

    private void CloseOnOutsideClick(object sender, EventArgs e)
    {
        bool down = Native.GetAsyncKeyState(0x01) < 0 || Native.GetAsyncKeyState(0x02) < 0; // either mouse button
        Point mouse = Cursor.Position;
        if (down && !Bounds.Contains(mouse) && !opener.Contains(mouse))
            HideList();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int checkWidth = Scaled(26);
        for (int i = 0; i < items.Length; i++)
        {
            Rectangle row = Row(i);
            bool isHot = i == hot;
            if (isHot)
                using (var hover = new SolidBrush(Colors.Hover))
                    e.Graphics.FillRectangle(hover, row);
            Color color = isHot ? Colors.HoverText : Colors.Text;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            if (i == selected)
                TextRenderer.DrawText(e.Graphics, Check.ToString(), Font,
                    new Rectangle(row.Left, row.Top, checkWidth, row.Height), color, flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(e.Graphics, items[i], Font,
                new Rectangle(row.Left + checkWidth, row.Top, row.Width - checkWidth, row.Height), color, flags);
        }
        int dividerY = Row(dividerBefore).Top - DividerHeight / 2 - 1;
        int inset = Scaled(8);
        using (var pen = new Pen(Colors.Line))
            e.Graphics.DrawLine(pen, inset, dividerY, Width - inset - 1, dividerY);
        ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Colors.Line, ButtonBorderStyle.Solid);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int next = RowAt(e.Location);
        if (next != hot)
        {
            hot = next;
            Invalidate();
        }
        Cursor = next >= 0 ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hot = -1;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        int index = RowAt(e.Location);
        if (index < 0)
            return;
        HideList();
        if (ItemChosen != null)
            ItemChosen(index);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            outsideClick.Dispose();
        base.Dispose(disposing);
    }
}

// The floating controls share one window so collapsing and expanding leave the target focused.
internal sealed class ButtonWindow : NoActivateWindow
{
    private const int ExpandedWidth = 176;
    private const int ButtonHeight = 36;
    private readonly System.Windows.Forms.Timer dragTimer = new System.Windows.Forms.Timer { Interval = 15 };
    private readonly Font baseFont = SystemFonts.MessageBoxFont;
    private Font scaledFont;
    private Point dragOffset;
    private Point dragStart;
    private Point mouseDown;
    private Rectangle pressed;
    private IntPtr target;
    private string label;
    private bool collapsed;
    private bool anchorRight;
    private bool dragged;

    internal event Action<IntPtr> SendPressed;
    internal event Action HidePressed;
    internal event Action MenuPressed;
    internal event Action DragStarted;
    internal event Action Collapsed;
    internal event Action<Point> PositionChanged;

    internal ButtonWindow(Point location)
    {
        Text = "Mouse Return";
        AccessibleName = Text;
        Font = baseFont;
        Size = new Size(ExpandedWidth, ButtonHeight);
        Location = location;
        dragTimer.Tick += DragTick;
    }

    internal void SetLabel(string value)
    {
        label = value;
        if (!collapsed)
            AccessibleDescription = value;
        Invalidate();
    }

    internal void SetCollapsed(bool value)
    {
        if (collapsed == value)
            return;

        Point previousPosition = ExpandedPosition();
        if (value)
        {
            ResizeForDpi();
            KeepOnScreen();
            anchorRight = IsOnRightSide();
        }

        collapsed = value;
        AccessibleDescription = collapsed ? "Click to expand Mouse Return. Drag to move it." : label;
        ResizeForDpi(anchorRight);
        KeepOnScreen();
        Invalidate();
        Point position = ExpandedPosition();
        if (position != previousPosition && PositionChanged != null)
            PositionChanged(position);
        if (collapsed && Collapsed != null)
            Collapsed();
    }

    internal bool IsCollapsed { get { return collapsed; } }

    internal void ShowAtSavedPosition()
    {
        ResizeForDpi();
        KeepOnScreen();
        ShowOnTop();
    }

    internal void HideButton()
    {
        HideWindow();
    }

    // The arrow, in screen pixels: the keystroke list opens under it.
    internal Rectangle MenuOnScreen { get { return RectangleToScreen(MenuArea); } }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ResizeForDpi();
    }

    private void ResizeForDpi(bool keepRight = false)
    {
        int width = Scaled(collapsed ? ButtonHeight : ExpandedWidth);
        SetBounds(keepRight ? Right - width : Left, Top, width, Scaled(ButtonHeight));

        // Text is drawn at the scale Windows had at sign-in. On a monitor with a different
        // scale, grow or shrink the font to match the button.
        float points = baseFont.SizeInPoints * Native.GetDpiForWindow(Handle) / Native.GetDpiForSystem();
        if (Math.Abs(Font.SizeInPoints - points) < 0.01f)
            return;
        Font old = scaledFont;
        scaledFont = new Font(baseFont.FontFamily, points, baseFont.Style, GraphicsUnit.Point);
        Font = scaledFont;
        if (old != null)
            old.Dispose();
    }

    private Rectangle Grip { get { return new Rectangle(0, 0, Scaled(27), Height); } }
    private Rectangle CollapseArea { get { return new Rectangle(Grip.Right, 0, Scaled(18), Height); } }
    private Rectangle Dismiss { get { return new Rectangle(Width - Scaled(30), 0, Scaled(30), Height); } }
    private Rectangle MenuArea { get { return new Rectangle(Dismiss.Left - Scaled(24), 0, Scaled(24), Height); } }
    private Rectangle SendArea { get { return new Rectangle(CollapseArea.Right, 0, MenuArea.Left - CollapseArea.Right, Height); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Point mouse = PointToClient(Cursor.Position);
        Graphics graphics = e.Graphics;
        if (collapsed)
        {
            Color ink = PaintBackground(graphics, ClientRectangle, mouse);
            int size = Scaled(24);
            using (Bitmap art = SystemInformation.HighContrast
                ? IconArt.DrawWithColors(size, ink, Colors.Back)
                : IconArt.Draw(size))
                graphics.DrawImageUnscaled(art, (Width - size) / 2, (Height - size) / 2);
            ControlPaint.DrawBorder(graphics, ClientRectangle, Colors.Line, ButtonBorderStyle.Solid);
            return;
        }

        PaintText(graphics, Grip, "\u283F", mouse);
        PaintText(graphics, SendArea, label, mouse);
        Color collapseInk = PaintBackground(graphics, CollapseArea, mouse);
        Color menuInk = PaintBackground(graphics, MenuArea, mouse);
        Color dismissInk = PaintBackground(graphics, Dismiss, mouse);
        ControlPaint.DrawBorder(e.Graphics, ClientRectangle, Colors.Line, ButtonBorderStyle.Solid);
        using (var line = new Pen(Colors.Line))
        {
            foreach (int x in new[] { CollapseArea.Left, SendArea.Left, MenuArea.Left, Dismiss.Left })
                graphics.DrawLine(line, x, 1, x, Height - 2);
        }

        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        float tail = IsOnRightSide() ? -2.5f : 2.5f;
        DrawStroke(graphics, CollapseArea, collapseInk, new PointF(tail, -5), new PointF(-tail, 0), new PointF(tail, 5));
        DrawStroke(graphics, MenuArea, menuInk, new PointF(-6, -3), new PointF(0, 3), new PointF(6, -3));
        DrawStroke(graphics, Dismiss, dismissInk, new PointF(-5.5f, -5.5f), new PointF(5.5f, 5.5f));
        DrawStroke(graphics, Dismiss, dismissInk, new PointF(-5.5f, 5.5f), new PointF(5.5f, -5.5f));
    }

    private void DrawStroke(Graphics graphics, Rectangle area, Color color, params PointF[] points)
    {
        float scale = DeviceDpi / 96f;
        float centerX = area.Left + area.Width / 2f;
        float centerY = area.Top + area.Height / 2f;
        for (int i = 0; i < points.Length; i++)
            points[i] = new PointF(centerX + points[i].X * scale, centerY + points[i].Y * scale);
        using (var pen = new Pen(color, 2.25f * scale) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            graphics.DrawLines(pen, points);
    }

    // Hover tints an area; holding the mouse down on it fills it with the pressed colour.
    private Color PaintBackground(Graphics graphics, Rectangle area, Point mouse)
    {
        bool hot = area.Contains(mouse);
        if (!hot)
            return Colors.Text;

        bool down = area == pressed;
        using (var fill = new SolidBrush(down ? Colors.Press : Colors.Hover))
            graphics.FillRectangle(fill, area);
        return down ? Colors.PressText : Colors.HoverText;
    }

    private void PaintText(Graphics graphics, Rectangle area, string text, Point mouse)
    {
        Color ink = PaintBackground(graphics, area, mouse);
        TextRenderer.DrawText(graphics, text, Font, area, ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = (!collapsed && Grip.Contains(e.Location)) || (dragged && dragTimer.Enabled)
            ? Cursors.SizeAll : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        mouseDown = e.Location;
        target = !collapsed && SendArea.Contains(e.Location) ? Native.GetForegroundWindow() : IntPtr.Zero;
        dragged = false;
        pressed = Rectangle.Empty;
        if (collapsed || Grip.Contains(e.Location))
        {
            dragStart = Location;
            dragOffset = e.Location;
            dragTimer.Start();
            if (collapsed)
                pressed = ClientRectangle;
            else if (DragStarted != null)
                DragStarted();
        }
        else if (CollapseArea.Contains(e.Location))
            pressed = CollapseArea;
        else if (SendArea.Contains(e.Location))
            pressed = SendArea;
        else
            pressed = MenuArea.Contains(e.Location) ? MenuArea : Dismiss;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        Rectangle previousPress = pressed;
        pressed = Rectangle.Empty;
        Invalidate();
        if (collapsed)
        {
            if (dragTimer.Enabled)
                EndDrag();
            if (!dragged && previousPress == ClientRectangle && ClientRectangle.Contains(e.Location))
                SetCollapsed(false);
            Cursor = Cursors.Hand;
            return;
        }

        if (dragTimer.Enabled)
        {
            EndDrag();
            return;
        }

        Point down = mouseDown;
        IntPtr foreground = target;
        target = IntPtr.Zero;
        if (CollapseArea.Contains(down) && CollapseArea.Contains(e.Location))
            SetCollapsed(true);
        else if (Dismiss.Contains(down) && Dismiss.Contains(e.Location) && HidePressed != null)
            HidePressed();
        else if (MenuArea.Contains(down) && MenuArea.Contains(e.Location) && MenuPressed != null)
            MenuPressed();
        else if (SendArea.Contains(e.Location) && foreground != IntPtr.Zero && SendPressed != null)
            SendPressed(foreground);
    }

    private void DragTick(object sender, EventArgs e)
    {
        if ((MouseButtons & MouseButtons.Left) == 0)
        {
            EndDrag();
            return;
        }
        Point mouse = Cursor.Position;
        Point next = new Point(mouse.X - dragOffset.X, mouse.Y - dragOffset.Y);
        if (collapsed && !dragged)
        {
            Size threshold = SystemInformation.DragSize;
            var deadZone = new Rectangle(dragStart.X - threshold.Width / 2, dragStart.Y - threshold.Height / 2,
                threshold.Width, threshold.Height);
            if (deadZone.Contains(next))
                return;
            dragged = true;
            Cursor = Cursors.SizeAll;
        }
        if (Location != next)
            Location = next;
    }

    private void EndDrag()
    {
        dragTimer.Stop();
        if (collapsed && !dragged)
            return;
        KeepOnScreen();
        if (Location == dragStart)
            return;
        if (collapsed)
            anchorRight = IsOnRightSide();
        if (PositionChanged != null)
            PositionChanged(ExpandedPosition());
    }

    private bool IsOnRightSide()
    {
        Rectangle area = Screen.FromRectangle(Bounds).WorkingArea;
        return Left + Width / 2 >= area.Left + area.Width / 2;
    }

    // Save the full bar's position even when the user moves the smaller icon.
    private Point ExpandedPosition()
    {
        if (!collapsed)
            return Location;
        int width = Scaled(ExpandedWidth);
        return FitOnScreen(anchorRight ? Right - width : Left, width);
    }

    private void KeepOnScreen()
    {
        Location = FitOnScreen(Left, Width);
    }

    private Point FitOnScreen(int left, int width)
    {
        Rectangle area = Screen.FromRectangle(Bounds).WorkingArea;
        return new Point(
            Math.Max(area.Left, Math.Min(left, area.Right - width)),
            Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            dragTimer.Dispose();
            baseFont.Dispose();
            if (scaledFont != null)
                scaledFont.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal static class Native
{
    [DllImport("user32.dll")]
    internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForWindow(IntPtr window);

    [DllImport("user32.dll")]
    internal static extern uint GetDpiForSystem();

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    internal static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    internal static extern bool DestroyIcon(IntPtr icon);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("kernel32.dll")]
    internal static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll")]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll")]
    private static extern bool GetTokenInformation(IntPtr token, int type, out int value, int length, out int returned);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    // Whether the process that owns the window runs as administrator; null if Windows won't say.
    internal static bool? IsWindowElevated(IntPtr window)
    {
        const uint QueryLimitedInformation = 0x1000;
        uint processId;
        GetWindowThreadProcessId(window, out processId);
        if (processId == 0)
            return null;
        IntPtr process = OpenProcess(QueryLimitedInformation, false, processId);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            return IsElevated(process);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    internal static bool? IsElevated(IntPtr process)
    {
        const uint TokenQuery = 0x0008;
        const int TokenElevation = 20;
        IntPtr token;
        if (!OpenProcessToken(process, TokenQuery, out token))
            return null;
        try
        {
            int elevated, returned;
            if (!GetTokenInformation(token, TokenElevation, out elevated, sizeof(int), out returned))
                return null;
            return elevated != 0;
        }
        finally
        {
            CloseHandle(token);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        internal uint Type;
        internal InputData Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] internal KeyboardInput Keyboard;
        [FieldOffset(0)] internal MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort Key, Scan;
        internal uint Flags, Time;
        internal UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        internal int X, Y;
        internal uint MouseData, Flags, Time;
        internal UIntPtr ExtraInfo;
    }

    private static Input Key(ushort key, bool release)
    {
        return new Input
        {
            Type = 1,
            Data = new InputData { Keyboard = new KeyboardInput { Key = key, Flags = release ? 2U : 0U } }
        };
    }

    internal static bool SendShortcut(Keys shortcut)
    {
        ushort key = (ushort)(shortcut & Keys.KeyCode);
        Keys modifier = (shortcut & Keys.Control) != 0 ? Keys.ControlKey
            : (shortcut & Keys.Shift) != 0 ? Keys.ShiftKey : Keys.None;
        Input[] keys = modifier == Keys.None
            ? new[] { Key(key, false), Key(key, true) }
            : new[] { Key((ushort)modifier, false), Key(key, false), Key(key, true), Key((ushort)modifier, true) };
        return SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(Input))) == keys.Length;
    }
}
