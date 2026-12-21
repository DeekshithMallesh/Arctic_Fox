using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.HumanInterfaceDevice;
using Windows.Storage.Streams;

class Program
{
    static readonly Guid BatteryServiceUuid = Guid.Parse("0000180F-0000-1000-8000-00805f9b34fb");
    static readonly Guid BatteryLevelCharUuid = Guid.Parse("00002A19-0000-1000-8000-00805f9b34fb");

    // --- Win32 Raw Input Constants & P/Invoke ---
    const int WM_INPUT = 0x00FF;
    const uint RID_INPUT = 0x10000003;
    const uint RIM_TYPEMOUSE = 0;
    const uint RIM_TYPEKEYBOARD = 1;
    const uint RIM_TYPEHID = 2;

    const uint RIDEV_INPUTSINK = 0x00000100;
    const uint RIDI_DEVICENAME = 0x20000007;

    delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASS
    {
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszMenuName;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int pt_x;
        public int pt_y;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWINPUTHEADER
    {
        public uint dwType;
        public uint dwSize;
        public IntPtr hDevice;
        public IntPtr wParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWMOUSE
    {
        public ushort usFlags;
        public uint ulButtons;
        public ushort usButtonFlags;
        public ushort usButtonData;
        public uint ulRawButtons;
        public int lLastX;
        public int lLastY;
        public uint ulExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWKEYBOARD
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RAWHID
    {
        public uint dwSizeHid;
        public uint dwCount;
        // Followed by dwCount raw input blocks of dwSizeHid bytes
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern ushort RegisterClass([In] ref WNDCLASS lpWndClass);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(
        uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
        int x, int y, int nWidth, int nHeight,
        IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

    [DllImport("user32.dll")]
    static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    static extern sbyte GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

    static readonly Dictionary<IntPtr, string> DeviceNameCache = new();
    static WndProcDelegate? _wndProcKeepAlive;

    static async Task Main()
    {
        Console.WriteLine("=== ARCTIC FOX MOUSE DIAGNOSTIC + LIVE RAW INPUT ===\n");
        await RunBatteryAndEndpointCheck();

        Console.WriteLine("\n[5] Starting Live Raw Input Listener (Mouse, Keyboard, Consumer/Vendor HID)...");
        Console.WriteLine("    Press the DPI button or Boss Key now. Move mouse to verify stream.\n");

        StartRawInputLoop();
    }

    static async Task RunBatteryAndEndpointCheck()
    {
        Console.WriteLine("[1] Checking Windows PnP Battery Properties...");
        string[] requestedProperties = {
            "System.Devices.Aep.DeviceAddress",
            "System.Devices.Aep.IsConnected",
            "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"
        };

        var pnpDevices = await DeviceInformation.FindAllAsync(
            "System.Devices.DevObjectType:=5",
            requestedProperties);

        foreach (var dev in pnpDevices)
        {
            if (dev.Name.Contains("Mouse", StringComparison.OrdinalIgnoreCase) ||
                dev.Name.Contains("Arctic", StringComparison.OrdinalIgnoreCase) ||
                dev.Name.Contains("BT5.1", StringComparison.OrdinalIgnoreCase) ||
                dev.Name.Contains("2.4G", StringComparison.OrdinalIgnoreCase))
            {
                dev.Properties.TryGetValue("{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2", out var batteryObj);
                Console.WriteLine($"  Device: {dev.Name} | Battery: {(batteryObj != null ? batteryObj + "%" : "N/A")}");
            }
        }

        Console.WriteLine("\n[2] Checking Connected Bluetooth LE GATT Battery Service...");
        var bleDevices = await DeviceInformation.FindAllAsync(
            BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));

        foreach (var devInfo in bleDevices)
        {
            try
            {
                using var bleDevice = await BluetoothLEDevice.FromIdAsync(devInfo.Id);
                if (bleDevice == null) continue;

                var gattResult = await bleDevice.GetGattServicesForUuidAsync(BatteryServiceUuid, BluetoothCacheMode.Uncached);
                if (gattResult.Status == GattCommunicationStatus.Success && gattResult.Services.Count > 0)
                {
                    var charsResult = await gattResult.Services[0].GetCharacteristicsForUuidAsync(BatteryLevelCharUuid, BluetoothCacheMode.Uncached);
                    if (charsResult.Status == GattCommunicationStatus.Success && charsResult.Characteristics.Count > 0)
                    {
                        var readResult = await charsResult.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached);
                        if (readResult.Status == GattCommunicationStatus.Success)
                        {
                            var reader = DataReader.FromBuffer(readResult.Value);
                            Console.WriteLine($"  BLE '{devInfo.Name}' GATT Battery: {reader.ReadByte()}%");
                        }
                    }
                }
            }
            catch { /* Ignore unsupported GATT devices */ }
        }

        Console.WriteLine("\n[3] Enumerating HID Mouse & Vendor-Defined Endpoints...");
        var hidMice = await DeviceInformation.FindAllAsync(HidDevice.GetDeviceSelector(0x01, 0x02));
        foreach (var hid in hidMice)
        {
            Console.WriteLine($"  HID Mouse: {hid.Name} -> {hid.Id}");
        }

        var allDevices = await DeviceInformation.FindAllAsync();
        foreach (var d in allDevices.Where(x =>
            x.Id.Contains("HID#", StringComparison.OrdinalIgnoreCase) &&
            x.Id.Contains("UP:FF", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine($"  Vendor HID (UP:FFxx): {d.Name} -> {d.Id}");
        }
    }

    static void StartRawInputLoop()
    {
        _wndProcKeepAlive = WndProc;
        var wc = new WNDCLASS
        {
            lpfnWndProc = _wndProcKeepAlive,
            lpszClassName = "ArcticFoxRawInputWindow"
        };

        if (RegisterClass(ref wc) == 0)
        {
            Console.WriteLine($"RegisterClass failed: {Marshal.GetLastWin32Error()}");
            return;
        }

        IntPtr hwnd = CreateWindowEx(
            0, wc.lpszClassName, "RawInputHidden", 0,
            0, 0, 0, 0,
            IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        if (hwnd == IntPtr.Zero)
        {
            Console.WriteLine($"CreateWindowEx failed: {Marshal.GetLastWin32Error()}");
            return;
        }

        // Listen to Mouse (0x01/0x02), Keyboard (0x01/0x06), and Consumer Control (0x0C/0x01)
        var devices = new[]
        {
            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x02, dwFlags = RIDEV_INPUTSINK, hwndTarget = hwnd },
            new RAWINPUTDEVICE { usUsagePage = 0x01, usUsage = 0x06, dwFlags = RIDEV_INPUTSINK, hwndTarget = hwnd },
            new RAWINPUTDEVICE { usUsagePage = 0x0C, usUsage = 0x01, dwFlags = RIDEV_INPUTSINK, hwndTarget = hwnd },
        };

        if (!RegisterRawInputDevices(devices, (uint)devices.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
        {
            Console.WriteLine($"RegisterRawInputDevices failed: {Marshal.GetLastWin32Error()}");
            return;
        }

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }
    }

    static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_INPUT)
        {
            HandleRawInput(lParam);
        }
        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    static void HandleRawInput(IntPtr hRawInput)
    {
        uint size = 0;
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();

        if (GetRawInputData(hRawInput, RID_INPUT, IntPtr.Zero, ref size, headerSize) != 0 || size == 0)
            return;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (GetRawInputData(hRawInput, RID_INPUT, buffer, ref size, headerSize) != size)
                return;

            var header = Marshal.PtrToStructure<RAWINPUTHEADER>(buffer);
            string devName = GetDeviceName(header.hDevice);
            IntPtr payloadPtr = IntPtr.Add(buffer, (int)headerSize);

            if (header.dwType == RIM_TYPEMOUSE)
            {
                var mouse = Marshal.PtrToStructure<RAWMOUSE>(payloadPtr);
                // Print button presses/releases or wheel events (skip pure cursor motion spam unless desired)
                if (mouse.usButtonFlags != 0)
                {
                    Console.WriteLine($"[MOUSE] Flags=0x{mouse.usButtonFlags:X4} Data=0x{mouse.usButtonData:X4} Extra=0x{mouse.ulExtraInformation:X} | {devName}");
                }
            }
            else if (header.dwType == RIM_TYPEKEYBOARD)
            {
                var kbd = Marshal.PtrToStructure<RAWKEYBOARD>(payloadPtr);
                Console.WriteLine($"[KBD] VKey=0x{kbd.VKey:X2} Make=0x{kbd.MakeCode:X2} Flags=0x{kbd.Flags:X2} Msg=0x{kbd.Message:X3} | {devName}");
            }
            else if (header.dwType == RIM_TYPEHID)
            {
                var hid = Marshal.PtrToStructure<RAWHID>(payloadPtr);
                IntPtr rawBytesPtr = IntPtr.Add(payloadPtr, Marshal.SizeOf<RAWHID>());
                int totalBytes = (int)(hid.dwSizeHid * Math.Max(1u, hid.dwCount));
                byte[] bytes = new byte[totalBytes];
                Marshal.Copy(rawBytesPtr, bytes, 0, totalBytes);
                Console.WriteLine($"[HID] Count={hid.dwCount} Size={hid.dwSizeHid} Bytes=[{BitConverter.ToString(bytes)}] | {devName}");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    static string GetDeviceName(IntPtr hDevice)
    {
        if (hDevice == IntPtr.Zero) return "Unknown";
        if (DeviceNameCache.TryGetValue(hDevice, out string? cached)) return cached;

        uint nameChars = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, IntPtr.Zero, ref nameChars);
        if (nameChars == 0) return $"Handle(0x{hDevice:X})";

        IntPtr namePtr = Marshal.AllocHGlobal((int)(nameChars * 2));
        try
        {
            if (GetRawInputDeviceInfo(hDevice, RIDI_DEVICENAME, namePtr, ref nameChars) > 0)
            {
                string name = Marshal.PtrToStringUni(namePtr) ?? $"Handle(0x{hDevice:X})";
                DeviceNameCache[hDevice] = name;
                return name;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(namePtr);
        }

        return $"Handle(0x{hDevice:X})";
    }
}