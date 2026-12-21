using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.HumanInterfaceDevice;

namespace ArcticFoxHub;

public partial class MainWindow
{
    private const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private const string PresentMouse = "System.Devices.Present:=System.StructuredQueryType.Boolean#True AND System.ItemNameDisplay:=\"Arcticfox-BTM\"";
    private readonly HashSet<string> _receivers = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _bluetoothMice = new(StringComparer.OrdinalIgnoreCase);
    private DeviceWatcher? _usbWatcher, _bluetoothWatcher;
    private bool _usbReady, _bluetoothReady;
    private Connection _connection = Connection.Unknown;
    private int _batteryVersion;

    private void StartConnectionWatchers()
    {
        if (_usbWatcher != null && _bluetoothWatcher != null) return;
        try
        {
            if (_usbWatcher == null)
            {
                var selector = HidDevice.GetDeviceSelector(1, 2, 0x32C2, 0x0018);
                Watch(DeviceInformation.CreateWatcher(selector), false);
            }
            // Pairing records survive a disconnect. Watch present BLE devices only.
            if (_bluetoothWatcher == null)
                Watch(DeviceInformation.CreateWatcher(PresentMouse, Array.Empty<string>(), DeviceInformationKind.Device), true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            UpdateConnection();
        }
    }

    private void Watch(DeviceWatcher watcher, bool bluetooth)
    {
        void Dispatch(Action update) => Dispatcher.InvokeAsync(() =>
        {
            // Ignore queued notifications after a manual refresh or shutdown.
            if (watcher == (bluetooth ? _bluetoothWatcher : _usbWatcher)) update();
        });

        watcher.Added += (_, device) => Dispatch(() => ChangeDevice(bluetooth, device.Id, true));
        watcher.Removed += (_, device) => Dispatch(() => ChangeDevice(bluetooth, device.Id, false));
        watcher.EnumerationCompleted += (_, _) => Dispatch(() =>
        {
            if (bluetooth) _bluetoothReady = true;
            else _usbReady = true;
            UpdateConnection();
        });
        watcher.Stopped += (_, _) => Dispatch(() =>
        {
            // A failed watcher is recreated on the next timer tick.
            if (bluetooth)
            {
                _bluetoothWatcher = null;
                _bluetoothReady = false;
                _bluetoothMice.Clear();
            }
            else
            {
                _usbWatcher = null;
                _usbReady = false;
                _receivers.Clear();
            }
            UpdateConnection();
        });
        watcher.Start();
        if (bluetooth) _bluetoothWatcher = watcher;
        else _usbWatcher = watcher;
    }

    private void StopConnectionWatchers()
    {
        var watchers = new[] { _usbWatcher, _bluetoothWatcher };
        _usbWatcher = _bluetoothWatcher = null;
        foreach (var watcher in watchers)
            if (watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                watcher.Stop();

        _usbReady = _bluetoothReady = false;
        _receivers.Clear();
        _bluetoothMice.Clear();
        _connection = Connection.Unknown;
        _batteryVersion++;
    }

    private void ChangeDevice(bool bluetooth, string id, bool added)
    {
        if (bluetooth && !id.StartsWith(@"BTHLE\", StringComparison.OrdinalIgnoreCase)) return;
        var devices = bluetooth ? _bluetoothMice : _receivers;
        if (added ? devices.Add(id) : devices.Remove(id)) UpdateConnection();
    }

    private void UpdateConnection()
    {
        bool usb = _receivers.Count > 0;
        var state = _bluetoothMice.Count > 0 ? Connection.Bluetooth :
            usb ? Connection.Receiver :
            _usbReady && _bluetoothReady ? Connection.Disconnected : Connection.Unknown;
        if (state == Connection.Unknown && _usbWatcher != null && _bluetoothWatcher != null) return;

        DeviceStatusText.Text = state switch
        {
            Connection.Bluetooth => usb ? "Arcticfox-BTM · Bluetooth and USB receiver" : "Arcticfox-BTM · Bluetooth",
            Connection.Receiver => "2.4 GHz USB receiver detected",
            Connection.Disconnected => "Mouse disconnected",
            _ => "Connection status unavailable"
        };
        ShowConnection(state);
        if (state == _connection && state != Connection.Unknown) return;
        _connection = state;
        _batteryVersion++;
        BatteryPercentText.Text = "—";
        BatteryProgressBar.Value = 0;
        BatteryPercentText.SetResourceReference(ForegroundProperty, "TextMuted");
        RefreshBatteryBtn.IsEnabled = true;
        BatteryStatusText.Text = state switch
        {
            Connection.Bluetooth => "Checking Bluetooth battery…",
            Connection.Receiver => "Switch to Bluetooth to see the battery level.",
            Connection.Disconnected => "Plug in the USB receiver or connect via Bluetooth.",
            _ => "Refresh to retry."
        };
        if (state == Connection.Bluetooth) _ = RefreshBatteryStatusAsync();
    }

    private async Task RefreshBatteryStatusAsync()
    {
        int version = ++_batteryVersion;
        RefreshBatteryBtn.IsEnabled = false;
        try
        {
            int? level = null;
            var selector = BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
            var endpoints = await DeviceInformation.FindAllAsync(selector).AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            foreach (var info in endpoints.Where(d => d.Name.StartsWith("Arcticfox-BTM", StringComparison.OrdinalIgnoreCase)))
            {
                if (version != _batteryVersion) return;
                try { level = await ReadBatteryAsync(info); }
                catch (Exception ex) { Debug.WriteLine(ex); }
                if (level.HasValue) break;
            }

            bool fromWindows = !level.HasValue;
            if (fromWindows && version == _batteryVersion)
            {
                var devices = await DeviceInformation.FindAllAsync(PresentMouse, new[] { BatteryKey },
                    DeviceInformationKind.Device).AsTask().WaitAsync(TimeSpan.FromSeconds(3));
                foreach (var device in devices)
                {
                    if (_bluetoothMice.Contains(device.Id) && device.Properties.TryGetValue(BatteryKey, out var value)
                        && int.TryParse(value?.ToString(), out int pct) && pct is >= 0 and <= 100)
                    {
                        level = pct;
                        break;
                    }
                }
            }

            if (version != _batteryVersion) return;
            BatteryPercentText.Text = level.HasValue ? $"{level}%" : "—";
            BatteryProgressBar.Value = level ?? 0;
            BatteryPercentText.SetResourceReference(ForegroundProperty, level.HasValue ? "AccentBrush" : "TextMuted");
            BatteryStatusText.Text = level switch
            {
                null => "Battery level unavailable",
                <= 15 => "Low battery · Bluetooth",
                _ => fromWindows ? "Battery level reported by Windows" : "Live battery level via Bluetooth"
            };
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex);
            if (version == _batteryVersion) BatteryStatusText.Text = "Bluetooth battery unavailable. Refresh to retry.";
        }
        finally
        {
            if (version == _batteryVersion) RefreshBatteryBtn.IsEnabled = true;
        }
    }
}

