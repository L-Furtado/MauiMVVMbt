using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Plugin.BLE;
using Plugin.BLE.Abstractions.Contracts;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    readonly IBluetoothLE bluetoothBLE = CrossBluetoothLE.Current;

    [ObservableProperty]
    string bleStatus = "Not Connected";

    public MainViewModel()
    {
        BleStatus = $"Bluetooth: {bluetoothBLE.State}";
        bluetoothBLE.StateChanged += (s, e) =>
        {
            MainThread.BeginInvokeOnMainThread(() => bleStatus = $"Bluetooth: {e.NewState}");
        };
    }

}
