using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace MauiMVVMbt.ViewModel;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    string bleStatus = "Not Connected";

    int clickCount = 0;

    [RelayCommand]

    void Test()
    {
        clickCount++;
        BleStatus = $"Clicked {clickCount} times";
    }
}
