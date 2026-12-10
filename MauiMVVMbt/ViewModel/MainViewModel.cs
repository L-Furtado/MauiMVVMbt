// Based on the ECET230 Bluetooth application
// and solar power plant guides by Wayne Mayes.
// Extended with solar current calculation, automatic
// battery protection, LED images and CSV logging.
//Responsible for the primary program logic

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
using System.IO;
using Microsoft.Maui.Storage;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    // ---------- [DATA] ----------
    public SolarData SolarData { get; } = new SolarData();
    [ObservableProperty] int goodPackets;// packet numbers that arrived in order
    [ObservableProperty] int badPackets; // packet numbers that failed the checksum test
    [ObservableProperty] int skippedPackets; // packet numbers that never arrived
    [ObservableProperty] int duplicatePackets; // the same packet twice in a row
    [ObservableProperty] double packetsPerSecond;
    int lastPacketNumber = -1; // 000-999, then wraps back to 000
    int packetsThisSecond; // counts good packets for the current second
    readonly Stopwatch rateTimer = new(); // counts the milliseconds for the current second

    // Graphs for the six analog inputs
    readonly Graph[] graphs = new Graph[6];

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

    // Create the six graphs
    void SetupGraphView()
    {
        SeriesCollection = new ISeries[6];

        for (int i = 0; i < 6; i++)
        {
            graphs[i] = new Graph($"A0{i}", channelColors[i]);
            SeriesCollection[i] = graphs[i].Series;
        }
    }

    // Update each graph with new data
    void UpdateGraph()
    {
        for (int i = 0; i < 6; i++)
        {
            graphs[i].AddPoint(
                SolarData.analogVoltage[i], NumberOfPoints);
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
        SelectedR7Index = Math.Clamp(Microsoft.Maui.Storage.Preferences.Default.Get(R7ChoiceKey, SolarBoard.DefaultR7Choice),
        0, SolarBoard.R7Choices.Length - 1);

        ApplyR7Choice();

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
        await SendPacketAsync(SendText);
    }

    public async Task<bool> SendPacketAsync(string messageOut)
    {
        ICharacteristic? characteristic = packetCharacteristic;

        if (characteristic == null)
        {
            SendStatus = "Not connected - connect first";
            return false;
        }

        if (string.IsNullOrWhiteSpace(messageOut))
        {
            SendStatus = "Nothing to send";
            return false;
        }

        messageOut = messageOut.Trim() + "\r\n";
        byte[] messageBytes = Encoding.ASCII.GetBytes(messageOut);

        if (messageBytes.Length > BleConstants.MAX_WRITE_LENGTH)
        {
            SendStatus = "Message too long";
            return false;
        }

        try
        {
            await characteristic.WriteAsync(messageBytes);
            SendStatus = $"Sent {messageOut.TrimEnd()}";
            return true;
        }
        catch (Exception ex)
        {
            SendStatus = $"Send failed: {ex.Message}";
            return false;
        }
    }

    // LED states
    bool led1On = false;
    bool led2On = false;

    // LED images by howardthegeek, Openclipart (CC0)
    // https://openclipart.org/detail/248021/red-led-lamp-on
    // https://openclipart.org/detail/248019/red-led-lamp

    [ObservableProperty]
    string led1Image = "ledoff.png";

    [ObservableProperty]
    string led2Image = "ledoff.png";

    // Battery protection
    [ObservableProperty]
    double minimumBatteryVoltage = 1.50;

    [ObservableProperty]
    string batteryProtectionStatus = "Waiting for data";

    // Data logging
    bool isLogging = false;
    DateTime lastLogTime = DateTime.MinValue;

    [ObservableProperty]
    string loggingStatus = "Logging stopped";

    [ObservableProperty]
    string logFilePath = "";

    bool updatingLeds = false;

    //controls LED 1 (active LOW)
    [RelayCommand]
    async Task ToggleLed1Async()
    {
        if (!IsConnected || updatingLeds || GoodPackets == 0)
            return;

        if (!led1On && SolarData.GetSupercapMilliVolts() / 1000.0
            < MinimumBatteryVoltage)
            return;

        await SetLedsAsync(!led1On, led2On);
    }

    //controls LED 2 (active LOW)
    [RelayCommand]
    async Task ToggleLed2Async()
    {
        if (!IsConnected || updatingLeds || GoodPackets == 0)
            return;

        if (!led2On && SolarData.GetSupercapMilliVolts() / 1000.0
            < MinimumBatteryVoltage)
            return;

        await SetLedsAsync(led1On, !led2On);
    }

    // Send LED states and update pictures
    //adapted from Waynes LED image control code to work with battery protection:
    //both manual control and auto protection use the same SetLEDsAsync method, so the images aer updated consistently
    async Task SetLedsAsync(bool led1, bool led2)
    {
        updatingLeds = true;

        try
        {
            SendText = SolarBoard.ControlPacket(led1, led2);

            if (await SendPacketAsync(SendText))
            {
                led1On = led1;
                led2On = led2;

                Led1Image = led1On ? "ledon.png" : "ledoff.png"; //if LED 1 is on, use the on image
                Led2Image = led2On ? "ledon.png" : "ledoff.png"; //othewise, use the off image
            }
        }
        finally
        {
            updatingLeds = false;
        }
    }

    // Automatically turn off loads when battery voltage is low
    //automatic battery protection : everytime a apcket is received, the program compares the battery V to the threshold.
    //if too low, auto turns both LEDs OFF
    async Task CheckBatteryProtectionAsync()
    {
        double voltage = SolarData.GetSupercapMilliVolts() / 1000.0; //converts mV to V

        if (voltage < MinimumBatteryVoltage) //checks if protection is required
        {
            BatteryProtectionStatus = "Low voltage - loads blocked";

            if (IsConnected && !updatingLeds && (led1On || led2On)) //checks bluetooth connection and checks if another LED command is transmitting
            {                                                       //also checks if an LED is already on
                await SetLedsAsync(false, false);   //switch both LEDS off
            }
        }
        else
        {
            BatteryProtectionStatus = "Battery voltage OK";
        }
    }

    // Start or stop CSV excel sheet data logging
    [RelayCommand]
    void ToggleLogging()
    {
        if (isLogging)
        {
            isLogging = false;
            LoggingStatus = "Logging stopped";
        }
        else
        {
            LogFilePath = Path.Combine(
                FileSystem.AppDataDirectory,
                $"Solar_{DateTime.Now:yyyyMMdd_HHmmss_fff}.csv");

            try
            {
                File.WriteAllText(LogFilePath, //creates excel file and writes headings
                    "Time,Solar Voltage (V),Battery Voltage (V)," +
                    "Solar Current (mA),Battery Current (mA)," +
                    "LED 1 Current (mA),LED 2 Current (mA)\n");

                isLogging = true;
                lastLogTime = DateTime.MinValue;
                LoggingStatus = "Recording data";
            }
            catch (Exception ex)
            {
                LoggingStatus = ex.Message;
            }
        }
    }

    // Record one set of measurements every second for the excel sheet data logging
    void LogData(double solarCurrent, double batteryCurrent,
                 double led1Current, double led2Current)
    {
        if (!isLogging) //prevent logging if logging is disabled or not at least 1 sec has passed
            return;

        if ((DateTime.Now - lastLogTime).TotalSeconds < 1)
            return;

        double solarVoltage = SolarData.analogVoltage[0] / 1000.0;
        double batteryVoltage = SolarData.GetSupercapMilliVolts() / 1000.0;

        string row = FormattableString.Invariant(
            $"{DateTime.Now:HH:mm:ss},{solarVoltage:0.000},{batteryVoltage:0.000},{solarCurrent:0.00},{batteryCurrent:0.00},{led1Current:0.00},{led2Current:0.00}\n");

        try
        {
            File.AppendAllText(LogFilePath, row); //append to not overwite the file and exiswting data
            lastLogTime = DateTime.Now;
        }
        catch (Exception ex)
        {
            isLogging = false;
            LoggingStatus = ex.Message;
        }
    }

    // ---------- [TRIM] [CALIBRATION] Vref (R6), the zero, the scale and the R7 gain (Raw Data page) ----------
    // With no current flowing (panel covered, both LEDs off), A05 = U1C gain x Vref.
    //   R6:        turn the trimmer until U1 reads 1000 mV (A05 = 1500 mV with R7 = 20k)
    //   Set zero:  saves A05 now as the zero
    //   Set scale: panel covered, LEDs on: scale (mV per mA) = (zero - A05) / LED current
    const string R7ChoiceKey = "V6R7Choice";

    [ObservableProperty] string trimSupplyText = "Supercap ---- mV";
    [ObservableProperty] string trimA5Text = "A05 ---- mV";
    [ObservableProperty] string trimU1Text = "U1 ---- mV";
    [ObservableProperty] string zeroText = "";
    [ObservableProperty] string scaleText = "";
    [ObservableProperty] string rangeText = "";
    [ObservableProperty] string r6TargetText = "";

    // [SOLAR] the R7 choices for the picker on the Raw Data page
    public R7Choice[] R7Choices => SolarBoard.R7Choices;

    [ObservableProperty] int selectedR7Index = SolarBoard.DefaultR7Choice;

    // a new R7 was picked: save the choice and use it
    partial void OnSelectedR7IndexChanged(int value)
    {
        if (value < 0 || value >= SolarBoard.R7Choices.Length)
            return;
        Microsoft.Maui.Storage.Preferences.Default.Set(R7ChoiceKey, value);
        ApplyR7Choice();
    }

    // use the chosen R7: new gain, and the zero and scale saved for it
    void ApplyR7Choice()
    {
        int index = Math.Clamp(SelectedR7Index, 0, SolarBoard.R7Choices.Length - 1);
        SolarBoard.R7Ohms = SolarBoard.R7Choices[index].Ohms;
        CurrentCalibration.Load();
        R6TargetText = $"R6 target: U1 = {SolarBoard.VrefMilliVolts:0} mV (A05 = {SolarBoard.NominalZeroMilliVolts:0} mV) with no current";
        UpdateCalibrationText();
    }

    // show the zero, the scale and the range they give
    void UpdateCalibrationText()
    {
        string zeroSource = CurrentCalibration.ZeroIsMeasured ? "measured" : "design value: press Set zero";
        ZeroText = $"Zero: A05 {CurrentCalibration.ZeroMilliVolts:0.0} mV ({zeroSource})";
        string scaleSource = CurrentCalibration.ScaleIsSetOnDevice ? "set on this device" : "design value: press Set scale";
        ScaleText = $"Scale: {CurrentCalibration.MilliVoltsPerMilliAmp:0.00} mV per mA, shunt path {CurrentCalibration.ShuntOhms * 1000:0.0} mohm ({scaleSource})";
        RangeText = $"Range: {CurrentCalibration.MinMilliAmps:0} to +{CurrentCalibration.MaxMilliAmps:0} mA";
    }

    // live readings for trimming R6 (called from ProcessPacket)
    void UpdateTrimDisplay()
    {
        double supply = SolarData.GetSupercapMilliVolts();
        double a5 = SolarData.analogVoltage[SolarBoard.CurrentIndex];
        TrimSupplyText = $"Supercap {supply:0} mV";
        TrimA5Text = $"A05 {a5:0.0} mV";
        TrimU1Text = $"U1 {a5 / SolarBoard.BufferGain:0.0} mV";    // A05 = U1C gain x U1
    }

    // [CALIBRATION] save A05 now as the zero; only allowed while no current flows
    [RelayCommand]
    void SetZero()
    {
        double[] mv = SolarData.analogVoltage;
        if (GoodPackets == 0)
        {
            ZeroText = "Set zero: connect to the board first";
            return;
        }
        if (!SolarBoard.IsZeroCurrent(mv[SolarBoard.PanelIndex], mv[SolarBoard.SupercapPlusIndex], led1On, led2On))
        {
            ZeroText = "Set zero: turn both LEDs off and cover the panel first";
            return;
        }
        CurrentCalibration.SetZero(mv[SolarBoard.CurrentIndex]);
        UpdateCalibrationText();
    }

    [RelayCommand]
    void ResetZero()
    {
        CurrentCalibration.ResetZero();
        UpdateCalibrationText();
    }

    // [CALIBRATION] set the scale from the LED current: panel covered, one or both LEDs on
    [RelayCommand]
    void SetScale()
    {
        double[] mv = SolarData.analogVoltage;
        if (GoodPackets == 0)
        {
            ScaleText = "Set scale: connect to the board first";
            return;
        }
        if (!led1On && !led2On)
        {
            ScaleText = "Set scale: turn one or both LEDs on first (panel covered)";
            return;
        }
        if (mv[SolarBoard.PanelIndex] - mv[SolarBoard.SupercapPlusIndex] >= SolarBoard.DiodeOffMilliVolts)
        {
            ScaleText = "Set scale: cover the panel first";
            return;
        }
        double ledMilliAmps = (led1On ? SolarData.GetLedCurrent(SolarBoard.Led1AnodeIndex) : 0) +
                              (led2On ? SolarData.GetLedCurrent(SolarBoard.Led2AnodeIndex) : 0);
        string? problem = CurrentCalibration.SetScale(mv[SolarBoard.CurrentIndex], ledMilliAmps);
        ScaleText = problem != null ? "Set scale: " + problem : ScaleText;
        if (problem == null)
            UpdateCalibrationText();
    }

    [RelayCommand]
    void ResetScale()
    {
        CurrentCalibration.ResetScale();
        UpdateCalibrationText();
    }

    // [DATA] check, count, parse and display a packet (runs on the UI thread)
    //main method for program
    //validates incoming packet, updates the packet counters, extracts the analog measurements, calculates the electrical values and updates the GUI
    //also calls graphing, logging, and auto protection methods
    void ProcessPacket(string newPacket)
    {
        //checks packet, if invalid increment the bad counter and exit the method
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
        //checks for duplicate/skipped packets, once acepted extract the measurements and calculate the average vals
        GoodPackets++;
        UpdatePacketRate();
        SolarData.ValidPacket = RawPacket;
        SolarData.ParseSolarData(newPacket);
        SolarData.SolarVoltage = SolarData.GetVoltage(SolarData.analogVoltage[0]);
        // Calculate battery voltage
        SolarData.BatteryVoltage = SolarData.GetVoltage(
            SolarData.GetSupercapMilliVolts());

        // Calculate currents in mA using Kirchoff's current law to get solar current
        double batteryCurrent = SolarData.GetBatteryCurrent();
        double led1Current = SolarData.GetLedCurrent(SolarBoard.Led1AnodeIndex);
        double led2Current = SolarData.GetLedCurrent(SolarBoard.Led2AnodeIndex);

        // Calculate solar current using KCL
        double solarCurrent = batteryCurrent + led1Current + led2Current;

        // Display currents from numerical value into a formatted string for the GUI
        SolarData.BatteryCurrent = batteryCurrent.ToString("0.00 mA");
        SolarData.Led1Current = led1Current.ToString("0.00 mA");
        SolarData.Led2Current = led2Current.ToString("0.00 mA");
        SolarData.SolarCurrent = solarCurrent.ToString("0.00 mA");
        //log data for excel
        LogData(solarCurrent, batteryCurrent, led1Current, led2Current);
        // Display all six analog inputs in mV
        SolarData.AnalogReadings = "";

        for (int i = 0; i < 6; i++)
        {
            SolarData.AnalogReadings +=
                $"A{i}: {SolarData.analogVoltage[i]:0} mV\n";
        }
        //every valid packet updates graph, calibration display, and battery  protection
        UpdateGraph(); // update the six live graphs with the new analog readings
        UpdateTrimDisplay();
        _ = CheckBatteryProtectionAsync(); //check battery protection voltage value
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
        SolarData.ResetAverage();
    }

}
