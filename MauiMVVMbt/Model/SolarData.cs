using CommunityToolkit.Mvvm.ComponentModel;
namespace MauiMVVMbtDemo.Model;
// [DATA] one solar data packet: checksum test, parsing and display text
public partial class SolarData : ObservableObject
{
    //store packet status
    [ObservableProperty]
    string validPacket = "";
    //store solar voltage
    [ObservableProperty]
    string solarVoltage = "";
    //store analog readings
    [ObservableProperty]
    string analogReadings = "";
    //store battery voltage
    [ObservableProperty]
    string batteryVoltage = "";
    //store battery current
    [ObservableProperty]
    string batteryCurrent = "";
    //store LED 1 current
    [ObservableProperty]
    string led1Current = "";
    //store LED 2 current
    [ObservableProperty]
    string led2Current = "";

    public double[] analogVoltage = new double[6]; // A00-A05 in millivolts
                                                   // checksum = sum of characters 3 to 33, mod 1000, sent as characters 34-36
//check if packet is valid
    public bool IsValidPacket(string packet)
    {
        //check length and header
        if (packet.Length < 37 || !packet.StartsWith("###")) 
            return false;
        int calChkSum = 0;
        //calculate checksum,
        for (int i = 3; i < 34; i++)
            calChkSum += (byte)packet[i];
        //keep checksum within 3 digits
        calChkSum %= 1000;
        //compare calculated and receieved
        return int.TryParse(packet.Substring(34, 3), out int recChkSum) && recChkSum == calChkSum;
    }
    //read solar data voltage
    public void ParseSolarData(string packet)
    {
        //read 6 values
        for (int i = 0; i < 6; i++)
            analogVoltage[i] = double.Parse(packet.Substring(6 + i * 4, 4));
    }
    //convert millivolts to volts
    public string GetVoltage(double milliVolts) => (milliVolts / 1000.0).ToString("0.00 V");
    // Calculate supercapacitor voltage in mV
    public double GetSupercapMilliVolts() =>
        SolarBoard.SupercapMilliVolts(
            analogVoltage[SolarBoard.SupercapPlusIndex],
            analogVoltage[SolarBoard.ShuntTopIndex]);

    // Calculate calibrated battery current
    public double GetBatteryCurrent() =>
        CurrentCalibration.BatteryMilliAmps(analogVoltage);

    // Calculate LED current
    public double GetLedCurrent(int anodeIndex)
    {
        double milliAmps = SolarBoard.LedMilliAmps(
            analogVoltage[SolarBoard.SupercapPlusIndex],
            analogVoltage[anodeIndex]);

        return Math.Max(0, milliAmps);
    }
}