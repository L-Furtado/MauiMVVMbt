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
using Plugin.BLE.Abstractions.Contracts;
using System.Collections.ObjectModel;
using Plugin.BLE.Abstractions.EventArgs;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    readonly IBluetoothLE bluetoothBLE = CrossBluetoothLE.Current;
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
        BleStatus = $"Bluetooth: {bluetoothBLE.State}";
        bluetoothBLE.StateChanged += (s, e) =>
            MainThread.BeginInvokeOnMainThread(() => BleStatus = $"Bluetooth: {e.NewState}");

        adapter.ScanTimeout = BleConstants.SCAN_TIMEOUT_MS;
        adapter.ScanMode = ScanMode.LowLatency;
        adapter.DeviceDiscovered += Adapter_DeviceDiscovered;

    }

    //[BLUETOOTH] scan
    [RelayCommand]
    async Task ScanAsync()
    {
        if (isScanning)
            return;
        if (!await MyBluetoothPermission.RequestAsync())
        {
            BleStatus = "Bluetooth permission was not granted";
            return;
        }
        if (!bluetoothBLE.IsOn)
        {
            BleStatus = "Bluetooth is off. Please turn it on.";
            return;
        }
    }

    void Adapter_DeviceDiscovered(object? sender, DeviceEventArgs e)
    {
        throw new NotImplementedException();
    }
}
