using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MauiMVVMbt.Helpers;
using MauiMVVMbt.Utils;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plugin.BLE;
using Plugin.BLE.Abstractions;
using Plugin.BLE.Abstractions.Contracts;
using System.Collections.ObjectModel;
using Plugin.BLE.Abstractions.EventArgs;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    readonly IBluetoothLE bluetoothLE = CrossBluetoothLE.Current;
    readonly IAdapter adapter = CrossBluetoothLE.Current.Adapter;
    readonly List<IDevice> devices = new(); //devices found during scanning

    public ObservableCollection<string> DeviceNames { get; } = new();
    [ObservableProperty]

    int selectedDeviceIndex = -1;
    [ObservableProperty]
    bool isScanning;

    [ObservableProperty]
    string bleStatus = "Not connected";

    public MainViewModel()
    {
        BleStatus = $"Bluetooth: {bluetoothLE.State}";
        bluetoothLE.StateChanged += (s, e) =>
            MainThread.BeginInvokeOnMainThread(() => BleStatus = $"Bluetooth: {e.NewState}");

        adapter.ScanTimeout = BleConstants.SCAN_TIMEOUT_MS;
        adapter.ScanMode = ScanMode.LowLatency;
        adapter.DeviceDiscovered += Adapter_DeviceDiscovered;

    }

    //[BLUETOOTH] scan
    [RelayCommand]
    async Task ScanAsync()
    {
        if (IsScanning)
            return;
        if (!await MyBluetoothPermission.RequestAsync())
        {
            BleStatus = "Bluetooth permission was not granted";
            return;
        }

        if (!bluetoothLE.IsOn)
        {
            BleStatus = "Bluetooth is off. Please turn it on.";
            return;
        }
        devices.Clear();
        DeviceNames.Clear();
        SelectedDeviceIndex = -1;
        IsScanning = true;  
        BleStatus = "Scanning for devices...";
        try
        {
            //returns after ScanTimeout ms or when StopScanningForDevicesAsync is called
            await adapter.StartScanningForDevicesAsync();
        }
        catch (Exception ex)
        {
            BleStatus = $"Scan failed: {ex.Message}";
            return;
        }
        finally
        {
            IsScanning = false;
        }
        BleStatus = SelectedDeviceIndex>=0
            ? $"Found {DeviceNames[SelectedDeviceIndex]} - press Connect"
            : $"Found {DeviceNames.Count} device(s)";
    }

    void Adapter_DeviceDiscovered(object? sender, DeviceEventArgs e)
    {
        IDevice device = e.Device;
        if (string.IsNullOrEmpty(device.Name))
            return;
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (devices.Any(d => d.Id == device.Id))
                return;
            devices.Add(device);
            DeviceNames.Add(device.Name);

            //stop as soon as a Meadow shows up, and select it
            if (SelectedDeviceIndex < 0 && device.Name.Contains(BleConstants.DEVICE_NAME_FILTER))
            {
                SelectedDeviceIndex = devices.Count - 1;
                await adapter.StopScanningForDevicesAsync();
            }
        });
    }
}
