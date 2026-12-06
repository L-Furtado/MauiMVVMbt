using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MauiMVVMbt.Helpers;
using MauiMVVMbt.Utils;
using MauiMVVMbt.ViewModel;
using MauiMVVMbtDemo.Model;
using Plugin.BLE;
using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using Plugin.BLE.Abstractions.EventArgs;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    // ---------- [DATA] ----------
    public SolarData SolarData { get; } = new SolarData();
    SolarBoard solar = new SolarBoard();
    [ObservableProperty] int goodPackets;// packet numbers that arrived in order
    [ObservableProperty] int badPackets; // packet numbers that failed the checksum test
    [ObservableProperty] int skippedPackets; // packet numbers that never arrived
    [ObservableProperty] int duplicatePackets; // the same packet twice in a row
    [ObservableProperty] double packetsPerSecond;
    int lastPacketNumber = -1; // 000-999, then wraps back to 000
    int packetsThisSecond; // counts good packets for the current second
    readonly Stopwatch rateTimer = new(); // counts the milliseconds for the current second
    // Six live analog graphs
    readonly ObservableCollection<double>[] channelData =
    new ObservableCollection<double>[6];

    readonly SKColor[] channelColors =
    {
    SKColors.Red,
    SKColors.Green,
    SKColors.Blue,
    SKColors.Orange,
    SKColors.Gold,
    SKColors.Purple
};

    [ObservableProperty]
    int numberOfPoints = 1000;

    public ISeries[] SeriesCollection { get; private set; } =
        Array.Empty<ISeries>();

    void SetupGraphView()
    {
        var series = new ISeries[6];

        for (int i = 0; i < 6; i++)
        {
            channelData[i] = new ObservableCollection<double>();

            series[i] = new LineSeries<double>
            {
                Name = $"A0{i}",
                Values = channelData[i],
                Stroke = new SolidColorPaint(channelColors[i])
                {
                    StrokeThickness = 3
                },
                GeometryFill = null,
                GeometryStroke = null,
                Fill = null
            };
        }

        SeriesCollection = series;
    }

    void UpdateGraph()
    {
        for (int i = 0; i < 6; i++)
        {
            channelData[i].Add(SolarData.analogVoltage[i]);

            while (channelData[i].Count > NumberOfPoints)
                channelData[i].RemoveAt(0);
        }
    }

    // ---------- [BLUETOOTH] ----------
    readonly IBluetoothLE bluetoothLE = CrossBluetoothLE.Current; // the Bluetooth radio
    readonly IAdapter adapter = CrossBluetoothLE.Current.Adapter; // the Bluetooth adapter (the radio's software interface)
    readonly List<IDevice> devices = new(); //devices found during scanning

    public ObservableCollection<string> DeviceNames { get; } = new(); // the names of the devices found during scanning, for the Picker
    [ObservableProperty] 

    int selectedDeviceIndex = -1;// the index of the device picked in the Picker, -1 = none
    [ObservableProperty]
    bool isScanning; // true while scanning for devices, false when done

    [ObservableProperty]
    string bleStatus = "Not connected"; // the text shown under the Scan button, and when connecting

    public MainViewModel()
    {
        SetupGraphView();
        BleStatus = $"Bluetooth: {bluetoothLE.State}"; // show the initial state of the Bluetooth radio
        bluetoothLE.StateChanged += (s, e) => // update the status when the radio is turned on or off
            MainThread.BeginInvokeOnMainThread(() => BleStatus = $"Bluetooth: {e.NewState}");

        adapter.ScanTimeout = BleConstants.SCAN_TIMEOUT_MS; // stop scanning after this many milliseconds
        adapter.ScanMode = ScanMode.LowLatency; // Android: scan as fast as possible
        adapter.DeviceDiscovered += Adapter_DeviceDiscovered; // called for every device found during scanning
        adapter.DeviceDisconnected += Adapter_DeviceDisconnected; // called when a device disconnects (for example, the Meadow is turned off)
        adapter.DeviceConnectionLost += Adapter_DeviceConnectionLost; // called when a device disconnects unexpectedly (for example, the Meadow goes out of range)

    }

    //[BLUETOOTH] scan
    [RelayCommand]
    async Task ScanAsync() // bound to the Scan button
    {
        if (IsScanning || IsConnected) // don't scan while already scanning or connected
            return;
        if (!await MyBluetoothPermission.RequestAsync()) // ask the user for permission to use Bluetooth (Android 12+)
        {
            BleStatus = "Bluetooth permission was not granted";
            return;
        }

        if (!bluetoothLE.IsOn) // check if the Bluetooth radio is on (the user may have turned it off in Settings)
        {
            BleStatus = "Bluetooth is off. Please turn it on.";
            return;
        }
        devices.Clear(); // clear the list of devices found during the previous scan
        DeviceNames.Clear(); // clear the list of device names shown in the Picker
        SelectedDeviceIndex = -1; // clear the Picker selection
        IsScanning = true;   // show the progress indicator and disable the Scan button
        BleStatus = "Scanning for devices...";
        try // start scanning for devices
        {
            //returns after ScanTimeout ms or when StopScanningForDevicesAsync is called
            await adapter.StartScanningForDevicesAsync();
        }
        catch (Exception ex) // the scan may fail if the user turns off Bluetooth while scanning
        {
            BleStatus = $"Scan failed: {ex.Message}";
            return;
        }
        finally // the scan is done, either because it timed out or because StopScanningForDevicesAsync was called
        {
            IsScanning = false;
        }
        BleStatus = SelectedDeviceIndex>= 0 // a Meadow was found and selected
            ? $"Found {DeviceNames[SelectedDeviceIndex]} - press Connect"
            : $"Found {DeviceNames.Count} device(s)";
    }

    void Adapter_DeviceDiscovered(object? sender, DeviceEventArgs e) // called for every device found during scanning
    {
        IDevice device = e.Device; // the device found during scanning
        if (string.IsNullOrEmpty(device.Name)) // ignore devices with no name (for example, some Android phones)
            return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (devices.Any(d => d.Id == device.Id)) // ignore duplicates (the same device may be found multiple times during scanning)
                return;
            devices.Add(device); // add the device to the list of devices found during scanning
            DeviceNames.Add(device.Name); // add the device name to the list of device names shown in the Picker

            //stop as soon as a Meadow shows up, and select it
            if (SelectedDeviceIndex < 0 && device.Name.Contains(BleConstants.DEVICE_NAME_FILTER))
            {
                SelectedDeviceIndex = devices.Count - 1; // select the Meadow in the Picker
                await adapter.StopScanningForDevicesAsync(); //stop scanning as soon as a Meadow is found, to save battery and time
            }
        });
    }

    // ---------- [BLUETOOTH] connect / disconnect ----------
    IDevice? connectedDevice; // the Meadow we are connected to
    ICharacteristic? packetCharacteristic; // "newBTpacket" on the Meadow
    [ObservableProperty]
    bool isConnected; // true when connected to a Meadow, false when disconnected
    [ObservableProperty]
    string connectText = "Connect"; // the text on the Connect button, changes to "Disconnect" when connected
    [RelayCommand]
    async Task ConnectDisconnectAsync()
    {
        // the button is a toggle: when already connected, this press means "Disconnect"
        if (IsConnected)
        {
            await DisconnectAsync("Disconnected");
            return;
        }
        // no device picked yet (the picker's index is -1): there is nothing to connect to
        IDevice? device = devices.ElementAtOrDefault(SelectedDeviceIndex);
        if (device == null)
        {
            BleStatus = "Scan and pick a device first";
            return;
        }
        try
        {
            // a scan may still be running: stop it before connecting
            if (adapter.IsScanning)
                await adapter.StopScanningForDevicesAsync();
            // Apple keeps trying to connect forever, so give up after CONNECT_TIMEOUT_MS
            using var timeout = new CancellationTokenSource(BleConstants.CONNECT_TIMEOUT_MS);
            BleStatus = $"Connecting to {device.Name}...";
            await adapter.ConnectToDeviceAsync(device, cancellationToken: timeout.Token);
            connectedDevice = device;
            // connected, but this isn't a Meadow running meadowBTport: give up cleanly
            packetCharacteristic = await FindPacketCharacteristicAsync(device);
            if (packetCharacteristic == null)
            {
                await DisconnectAsync("Packet characteristic not found");
                return;
            }

            if (!packetCharacteristic.CanUpdate)  
            {
                await DisconnectAsync("No Notify on the Meadow - deploy the latest meadowBTport");
                return;
            }
            IsConnected = true;
            ConnectText = "Disconnect";
            BleStatus = $"Connected to {device.Name}";
            ResetCounters();
            await StartNotificationsAsync();
        }
        catch (OperationCanceledException)
        {
            await DisconnectAsync("Connect timed out - is the Meadow on, and free of other apps?");
        }
        catch (Exception ex)
        {
            await DisconnectAsync($"Connect failed: {ex.Message}");
        }
    }
    // find service 125, then the packet characteristic inside it
    async Task<ICharacteristic?> FindPacketCharacteristicAsync(IDevice device)
    {
        Guid packetId = Guid.Parse(BleConstants.PACKET_CHARACTERISTIC);
        foreach (IService service in await device.GetServicesAsync())
        {
            // "0000007d-0000-1000-8000-00805f9b34fb" -> 0x007d = 125
            int shortId = int.Parse(service.Id.ToString().Substring(4, 4), System.Globalization.NumberStyles.HexNumber);
            // skip the standard services every BLE device has, until we reach the Meadow's service 125
            if (shortId == BleConstants.SERVICE_ID)
                return await service.GetCharacteristicAsync(packetId);
        }
        return null;
    }
    async Task DisconnectAsync(string status)
    {
        await StopNotificationsAsync(); //DisconnectAsync
        IDevice? device = connectedDevice;
        ClearConnection(status);
        // the connect never got that far (for example, it timed out): there is no link to close
        if (device == null)
            return;
        try
        {
            await adapter.DisconnectDeviceAsync(device);
        }
        catch (Exception) { } // the link may already be gone
    }
    void ClearConnection(string status)
    {
        DetachNotifications(); //ClearConnection
        connectedDevice = null;
        packetCharacteristic = null;
        IsConnected = false;
        ConnectText = "Connect";
        BleStatus = status;
    }
    void Adapter_DeviceDisconnected(object? sender, DeviceEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            // the adapter reports any device that disconnects: react only when it's ours
            if (e.Device.Id == connectedDevice?.Id)
                ClearConnection("Disconnected by device");
        });
    }
    void Adapter_DeviceConnectionLost(object? sender, DeviceErrorEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(() => ClearConnection($"Connection lost: {e.ErrorMessage}"));
    }

    // ---------- [BLUETOOTH] notifications: the Meadow pushes each packet ----------
    bool notificationsOn;

    [ObservableProperty]
    string rawPacket = "";

    [ObservableProperty]
    int packetCount;

    [ObservableProperty]
    string sendText = "###1111196"; //[SEND] bound to the Entry on the Raw Data Page

    [ObservableProperty]
    string sendStatus = ""; //[SEND] shown under the Send button

    async Task StartNotificationsAsync()
    {
        ICharacteristic? characteristic = packetCharacteristic;
        if (characteristic == null)
            return;
        characteristic.ValueUpdated += PacketCharacteristic_ValueUpdated;
        await characteristic.StartUpdatesAsync(); // subscribe: writes the Meadow's descriptor called the CCCD (Client Characteristic Configuration Descriptor, UUID 0x2902)
        notificationsOn = true;
    }
    // unsubscribe while still connected
    async Task StopNotificationsAsync()
    {
        if (packetCharacteristic != null && notificationsOn)
        {
            try { await packetCharacteristic.StopUpdatesAsync(); }
            catch (Exception ex) { Debug.WriteLine($"StopUpdates failed: {ex.Message}"); }
        }
    }
    // unhook the event (also used when the link is already gone)
    void DetachNotifications()
    {
        if (packetCharacteristic != null)
            packetCharacteristic.ValueUpdated -= PacketCharacteristic_ValueUpdated;
        notificationsOn = false;
    }
    // runs on a Bluetooth thread for every notification, 10 times a second
    void PacketCharacteristic_ValueUpdated(object? sender, CharacteristicUpdatedEventArgs e)
    {
        byte[] data = e.Characteristic.Value;
        if (data == null || data.Length == 0)
            return;
        // turn it into a string now: Value changes again with the next notification
        string newPacket = Encoding.UTF8.GetString(data);
        MainThread.BeginInvokeOnMainThread(() => ProcessPacket(newPacket));
    }

    // ---------- [BLUETOOTH] [SEND] send a control packet to the Meadow ----------
    // bound to the Send button on the Raw Data page; sends the text in the Entry (SendText)
    [RelayCommand]
    async Task SendAsync()
    {
        // [SEND] 1. check there is a connection and something to send
        ICharacteristic? characteristic = packetCharacteristic;
        if (characteristic == null)
        {
            SendStatus = "Not connected - connect first";
            return;
        }
        if (string.IsNullOrWhiteSpace(SendText))
        {
            SendStatus = "Nothing to send";
            return;
        }
        // [SEND] 2. add \r\n like the USB version and convert to ASCII bytes
        string messageOut = SendText.Trim() + "\r\n";
        byte[] messageBytes = Encoding.ASCII.GetBytes(messageOut);
        if (messageBytes.Length > BleConstants.MAX_WRITE_LENGTH)
        {
            SendStatus = $"Too long - the Meadow accepts up to {BleConstants.MAX_WRITE_LENGTH} characters";
            return;
        }
        // [SEND] 3. write it - the Meadow runs BluetoothMessage_Received on every write
        try
        {
            await characteristic.WriteAsync(messageBytes);
            SendStatus = $"Sent {messageOut.TrimEnd()}";
        }
        catch (Exception ex)
        {
            SendStatus = $"Send failed: {ex.Message}";
        }
    }

    // LED states
    bool led1On = false;
    bool led2On = false;

    [RelayCommand]
    async Task ToggleLed1Async()
    {
        led1On = !led1On;
        await UpdateLeds();
    }

    [RelayCommand]
    async Task ToggleLed2Async()
    {
        led2On = !led2On;
        await UpdateLeds();
    }

    // Send the correct packet for both LEDs
    async Task UpdateLeds()
    {
        if (led1On && led2On)
            SendText = "###0011194";
        else if (led1On)
            SendText = "###0111195";
        else if (led2On)
            SendText = "###1011195";
        else
            SendText = "###1111196";

        await SendAsync();
    }

    // [DATA] check, count, parse and display a packet (runs on the UI thread)
    void ProcessPacket(string newPacket)
    {
        PacketCount++;
        RawPacket = newPacket.TrimEnd('\r', '\n', '\0');
        if (!SolarData.IsValidPacket(newPacket) ||
        !int.TryParse(newPacket.Substring(3, 3), out int packetNumber))
        {
            BadPackets++;
            return;
        }
        // packet numbers count 000-999, then wrap back to 000
        if (packetNumber == lastPacketNumber)
        {
            DuplicatePackets++; // already shown
            return;
        }
        if (lastPacketNumber >= 0)
        SkippedPackets += (packetNumber - lastPacketNumber + 1000) % 1000 - 1;
        lastPacketNumber = packetNumber;
        GoodPackets++;
        UpdatePacketRate();
        SolarData.ValidPacket = RawPacket;
        SolarData.ParseSolarData(newPacket);
        SolarData.SolarVoltage = SolarData.GetVoltage(SolarData.analogVoltage[0]);
        // Calculate battery voltage
        SolarData.BatteryVoltage = SolarData.GetVoltage(
            solar.BatteryVoltage(SolarData.analogVoltage[1],
                                 SolarData.analogVoltage[2]));

        // Calculate battery current
        SolarData.BatteryCurrent = solar.BatteryCurrent(
            SolarData.analogVoltage[5]).ToString("0.00 mA");

        // Calculate LED currents
        SolarData.Led1Current = solar.LedCurrent(
            SolarData.analogVoltage[1],
            SolarData.analogVoltage[4]).ToString("0.00 mA");

        SolarData.Led2Current = solar.LedCurrent(
            SolarData.analogVoltage[1],
            SolarData.analogVoltage[3]).ToString("0.00 mA");

        // Display all six analog inputs in mV
        SolarData.AnalogReadings = "";

        for (int i = 0; i < 6; i++)
        {
            SolarData.AnalogReadings +=
                $"A{i}: {SolarData.analogVoltage[i]:0} mV\n";
        }
        UpdateGraph(); // update the six live graphs with the new analog readings
    }
    // [DATA] good packets per second, published once a second
    void UpdatePacketRate()
    {
        if (!rateTimer.IsRunning)
            rateTimer.Start();
        packetsThisSecond++;
        if (rateTimer.ElapsedMilliseconds >= 1000)
        {
            PacketsPerSecond = Math.Round(packetsThisSecond * 1000.0 / rateTimer.ElapsedMilliseconds, 1);
            packetsThisSecond = 0;
            rateTimer.Restart();
        }
    }
    void ResetCounters()
    {
        PacketCount = 0;
        GoodPackets = 0;
        BadPackets = 0;
        SkippedPackets = 0;
        DuplicatePackets = 0;
        PacketsPerSecond = 0;
        lastPacketNumber = -1;
        packetsThisSecond = 0;
        rateTimer.Reset();
    }

}
