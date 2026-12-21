using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace ArcticFoxHub;

public partial class MainWindow : Window
{
    private const int WH_KEYBOARD_LL = 13;

    private const int WM_KEYDOWN = 0x0100;
    private const int VK_LWIN = 0x5B;
    private const int VK_D = 0x44;

    private const uint SPI_SETMOUSESPEED = 0x0071;
    private const uint SPIF_SENDCHANGE = 0x02;

    private const byte VK_VOLUME_MUTE = 0xAD;
    private const byte VK_MEDIA_PLAY_PAUSE = 0xB3;
    private const byte VK_L = 0x4C;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    private delegate IntPtr LowLevelHookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelHookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();

    private static readonly Guid BatteryServiceUuid = Guid.Parse("0000180F-0000-1000-8000-00805f9b34fb");
    private static readonly Guid BatteryLevelCharUuid = Guid.Parse("00002A19-0000-1000-8000-00805f9b34fb");

    private readonly DispatcherTimer _batteryTimer;
    private bool _exiting;
    private bool _winDown;

    private IntPtr _keyboardHook = IntPtr.Zero;
    private LowLevelHookProc? _keyboardProcKeepAlive;
    private Forms.NotifyIcon? _trayIcon;
    private Drawing.Icon? _trayMenuIcon;

    public MainWindow()
    {
        InitializeComponent();
        Resources.MergedDictionaries.Add(_palette);
        InitializeDpi();
        RestoreSelection(BossActionCombo, "boss-action.txt", item => item.Tag as string);

        _batteryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _batteryTimer.Tick += async (_, _) =>
        {
            StartConnectionWatchers();
            if (_connection == Connection.Bluetooth && RefreshBatteryBtn.IsEnabled)
                await RefreshBatteryStatusAsync();
        };
        _batteryTimer.Start();

        InitializeTrayIcon();
        RestoreSelection(ThemeColors, "theme.txt", item => item.Content as string, ApplyTheme);
        RestoreSelection(VariantCombo, "mouse-variant.txt", item => item.Tag as string, ApplyMouseVariant);
        PreviewMouseDown += (_, _) =>
        {
            if (!ThemeMenu.IsMouseOver) ThemeToggle.IsChecked = false;
        };

        Loaded += (_, _) =>
        {
            InstallKeyboardHook();
            StartConnectionWatchers();
        };
        Closing += (_, e) =>
        {
            if (_exiting) return;
            e.Cancel = true;
            Dispatcher.InvokeAsync(HideToTray);
        };
        StateChanged += OnWindowStateChanged;
        Closed += (_, _) => CleanupAndShutdown();
    }

    private void RestoreSelection(Selector selector, string fileName, Func<ListBoxItem, string?> key,
                                  Action<string>? apply = null)
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArcticFoxHub");
        var path = Path.Combine(directory, fileName);
        try
        {
            if (File.Exists(path))
            {
                string saved = File.ReadAllText(path).Trim();
                // Only restore known choices, never load an arbitrary image path from disk.
                var match = selector.Items.OfType<ListBoxItem>().FirstOrDefault(item => key(item) == saved);
                if (match != null) selector.SelectedItem = match;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine(ex);
        }

        // Apply before first paint, then save only subsequent user changes.
        if (selector.SelectedItem is ListBoxItem initial && key(initial) is string value)
            apply?.Invoke(value);

        selector.SelectionChanged += (_, _) =>
        {
            if (selector.SelectedItem is not ListBoxItem item || key(item) is not string selected) return;
            apply?.Invoke(selected);
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path + ".tmp", selected);
                File.Move(path + ".tmp", path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine(ex);
                MessageBox.Show(this, "This selection is active for this session, but could not be saved.",
                    "Arctic Fox Hub", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
    }

    private void ApplyMouseVariant(string fileName)
    {
        var uri = new Uri($"pack://application:,,,/Assets/Variants/{Uri.EscapeDataString(fileName)}", UriKind.Absolute);
        MouseVariantImage.Source = new BitmapImage(uri);
    }

    private void ThemeMenuChanged(object sender, RoutedEventArgs e)
    {
        bool open = ThemeToggle.IsChecked == true;
        SwatchReveal.IsEnabled = open;
        var strip = SwatchReveal.Children[0];
        strip.Measure(new Size(double.PositiveInfinity, ThemeMenu.ActualHeight));
        double target = open ? strip.DesiredSize.Width : 0;
        double current = SwatchReveal.ActualWidth;
        SwatchReveal.BeginAnimation(WidthProperty, null);
        SwatchReveal.Width = target;
        if (!SystemParameters.ClientAreaAnimation) return;

        SwatchReveal.BeginAnimation(WidthProperty, new DoubleAnimation(current, target,
            TimeSpan.FromMilliseconds(open ? 230 : 160))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }

    private sealed record Finish(string Studio, string Panel, string Text, string Muted,
                                 string Accent, string OnAccent, string Rail);

    private readonly ResourceDictionary _palette = new();

    private void ApplyTheme(string themeName)
    {
        Finish finish = themeName switch
        {
            "Space Grey" => new("#101113", "#191A1D", "#FAFAFA", "#BBBBBF", "#EEEFF1", "#151618", "#85888E"),
            "Space Blue" => new("#142842", "#1A3354", "#F0F7FF", "#B7CDE7", "#9CCFFF", "#0B233C", "#7999BB"),
            "Bean Paste Green" => new("#C8E1D2", "#E4F2E9", "#112F24", "#385B4C", "#196047", "#F5FFF9", "#5B806F"),
            "Vitality Orange" => new("#FFD1AB", "#FFE8D4", "#441E0E", "#76402A", "#A43907", "#FFF9F3", "#AC6744"),
            "Youth Powder" => new("#F7CDDC", "#FFE8F0", "#411A2A", "#754356", "#9F305B", "#FFF7FA", "#AA637F"),
            _ => new("#F7F8FA", "#FFFFFF", "#16181B", "#545960", "#23262B", "#FFFFFF", "#80858A")
        };

        // Derive translucent details from the finish so controls share its hue.
        Color Parse(string value) => (Color)ColorConverter.ConvertFromString(value);
        Color text = Parse(finish.Text);
        Color panel = Parse(finish.Panel);
        Color accent = Parse(finish.Accent);
        Color Tint(byte amount) => Color.FromRgb(
            (byte)(panel.R + (accent.R - panel.R) * amount / 255),
            (byte)(panel.G + (accent.G - panel.G) * amount / 255),
            (byte)(panel.B + (accent.B - panel.B) * amount / 255));

        void Set(string key, Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            _palette[key] = brush;
        }

        // A single surface stays in place while the mouse and settings move.
        var surface = new LinearGradientBrush(panel, Parse(finish.Studio), 90);
        surface.Freeze();
        _palette["Workspace"] = surface;
        Set("WindowBg", panel);
        Set("CardBg", panel);
        Set("TextPrimary", text);
        Set("TextMuted", Parse(finish.Muted));
        Set("AccentBrush", accent);
        Set("OnAccent", Parse(finish.OnAccent));
        Set("RailBg", Parse(finish.Rail));
        Set("ControlBg", Tint(17));
        Set("ControlHoverBg", Tint(36));
        Set("Divider", Tint(42));
        Set("ControlBorder", Tint(90));
        if (_trayIcon?.ContextMenuStrip is { } tray)
        {
            tray.BackColor = Drawing.Color.FromArgb(panel.R, panel.G, panel.B);
            tray.ForeColor = Drawing.Color.FromArgb(text.R, text.G, text.B);
        }
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);

    private void ToggleMaximize(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }

    private void CloseToTray(object sender, RoutedEventArgs e) => HideToTray();

    private void HideToTray()
    {
        // Keep the Boss key handler alive. Only the tray's Exit command shuts it down.
        Hide();
        ShowInTaskbar = false;
    }

    private void InstallKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero) return;
        _keyboardProcKeepAlive = KeyboardHookCallback;

        using Process curProcess = Process.GetCurrentProcess();
        using ProcessModule? curModule = curProcess.MainModule;
        IntPtr hMod = curModule != null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;

        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProcKeepAlive, hMod, 0);
    }

    private void RemoveKeyboardHook()
    {
        if (_keyboardHook != IntPtr.Zero) { UnhookWindowsHookEx(_keyboardHook); _keyboardHook = IntPtr.Zero; }
    }

    private void InitializeTrayIcon()
    {
        var resourceStream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/ArcticFoxHub.ico"))?.Stream;
        if (resourceStream != null)
        {
            using (resourceStream)
            {
                _trayMenuIcon = new Drawing.Icon(resourceStream);
            }
        }

        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Arctic Fox Hub", null, (_, _) => RestoreFromTray());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) =>
        {
            _exiting = true;
            Close();
        });

        _trayIcon = new Forms.NotifyIcon
        {
            Icon = _trayMenuIcon ?? Drawing.SystemIcons.Application,
            Text = "Arctic Fox Hub",
            ContextMenuStrip = menu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized)
        {
            HideToTray();
        }
    }

    internal void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void CleanupAndShutdown()
    {
        _batteryTimer.Stop();
        StopConnectionWatchers();
        RemoveKeyboardHook();

        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _trayMenuIcon?.Dispose();
        _trayMenuIcon = null;
    }

    private void RefreshBattery_Click(object sender, RoutedEventArgs e)
    {
        StopConnectionWatchers();
        StartConnectionWatchers();
    }

    private static async Task<int?> ReadBatteryAsync(DeviceInformation info)
    {
        // A saved Bluetooth endpoint can appear in the connected list after disconnect.
        using var mouse = await BluetoothLEDevice.FromIdAsync(info.Id).AsTask().WaitAsync(TimeSpan.FromSeconds(4));
        if (mouse?.ConnectionStatus != BluetoothConnectionStatus.Connected) return null;

        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(6));
        var result = await mouse.GetGattServicesForUuidAsync(BatteryServiceUuid, BluetoothCacheMode.Uncached)
                                .AsTask(timeout.Token);
        try
        {
            if (result.Status != GattCommunicationStatus.Success) return null;
            foreach (var service in result.Services)
            {
                var chars = await service.GetCharacteristicsForUuidAsync(BatteryLevelCharUuid).AsTask(timeout.Token);
                if (chars.Status != GattCommunicationStatus.Success) continue;
                foreach (var level in chars.Characteristics)
                {
                    var reading = await level.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(timeout.Token);
                    if (reading.Status != GattCommunicationStatus.Success || reading.Value.Length == 0) continue;
                    using var reader = DataReader.FromBuffer(reading.Value);
                    int percent = reader.ReadByte();
                    if (percent <= 100) return percent;
                }
            }
        }
        finally
        {
            foreach (var service in result.Services) service.Dispose();
        }
        return null;
    }

    private enum Connection { Unknown, Disconnected, Receiver, Bluetooth }

    private void ShowConnection(Connection state)
    {
        bool connected = state is Connection.Receiver or Connection.Bluetooth;
        ConnectionLabel.Text = state switch
        {
            Connection.Unknown => "Status unavailable",
            Connection.Disconnected => "Disconnected",
            _ => "Connected"
        };
        ConnectionGlow.Visibility = ConnectionMode.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        if (connected)
            ConnectionDot.Fill = new SolidColorBrush(Color.FromRgb(16, 172, 89));
        else if (state == Connection.Disconnected)
            ConnectionDot.Fill = new SolidColorBrush(Color.FromRgb(224, 76, 65));
        else
            ConnectionDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TextMuted");
        BluetoothSymbol.Visibility = state == Connection.Bluetooth ? Visibility.Visible : Visibility.Collapsed;
        UsbSymbol.Visibility = state == Connection.Receiver ? Visibility.Visible : Visibility.Collapsed;
        ConnectionBadge.ToolTip = state == Connection.Receiver
            ? "USB receiver connected. The receiver does not report whether the mouse is awake."
            : DeviceStatusText.Text;
        System.Windows.Automation.AutomationProperties.SetName(ConnectionLabel,
            state == Connection.Receiver ? "Connected via 2.4 GHz USB receiver" :
            state == Connection.Bluetooth ? "Connected via Bluetooth" : ConnectionLabel.Text);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            var kbd = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);

            if (kbd.vkCode == VK_LWIN)
            {
                _winDown = (msg == WM_KEYDOWN || msg == 0x0104); // WM_SYSKEYDOWN
            }
            else if (_winDown && kbd.vkCode == VK_D && (msg == WM_KEYDOWN || msg == 0x0104))
            {
                string action = Dispatcher.Invoke(() => BossActionCombo.SelectedValue as string ?? "desktop");
                if (action != "desktop")
                {
                    ExecuteBossAction(action);
                    _winDown = false;
                    return new IntPtr(1); // Suppress default Win+D when remapped
                }
            }
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static void ExecuteBossAction(string action)
    {
        switch (action)
        {
            case "mute":
                keybd_event(VK_VOLUME_MUTE, 0, 0, UIntPtr.Zero);
                keybd_event(VK_VOLUME_MUTE, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                break;
            case "media":
                keybd_event(VK_MEDIA_PLAY_PAUSE, 0, 0, UIntPtr.Zero);
                keybd_event(VK_MEDIA_PLAY_PAUSE, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                break;
            case "lock":
                LockWorkStation();
                break;
        }
    }
}