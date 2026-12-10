// Reference: Wayne Mayes
// Meadow Solar V6 - Sliding Window Average
// ECET230 course resources on D2L

//responsible for packet parsing and averaging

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
    //store panel current
    [ObservableProperty]
    string solarCurrent = "";
    //store LED 1 current
    [ObservableProperty]
    string led1Current = "";
    //store LED 2 current
    [ObservableProperty]
    string led2Current = "";

    public double[] analogVoltage = new double[6]; // A00-A05 in millivolts

    // Sliding window average
    public const int MaxSamples = 100;
    double[,] slidingWindowVoltage = new double[6, MaxSamples];
    int currentIndex = 0;
    readonly double[] newReading = new double[6];
    bool windowStarted = false;

    [ObservableProperty]
    int numberOfSamples = 10;

    // Limit the window size and refill when changed
    partial void OnNumberOfSamplesChanged(int value)
    {
        if (value < 1)
            NumberOfSamples = 1;
        else if (value > MaxSamples)
            NumberOfSamples = MaxSamples;
        else if (windowStarted)
            FillWindow();
    }

    // Add a new reading and calculate the average
    public double averageVoltage(double voltageToAverage, int indexOfAnalog)
    {
        double sum;

        if (currentIndex >= NumberOfSamples)
        {
            currentIndex = 0;
        }

        slidingWindowVoltage[indexOfAnalog, currentIndex] = voltageToAverage;

        sum = 0;

        for (int i = 0; i < NumberOfSamples; i++)
        {
            sum += slidingWindowVoltage[indexOfAnalog, i];
        }

        if (indexOfAnalog == 5)
        {
            currentIndex++;
        }

        return sum / NumberOfSamples;
    }

    // Fill the window with the latest readings
    void FillWindow()
    {
        for (int a = 0; a < 6; a++)
            for (int i = 0; i < MaxSamples; i++)
                slidingWindowVoltage[a, i] = newReading[a];

        currentIndex = 0;
    }

    // Reset the window for a new connection
    public void ResetAverage() => windowStarted = false;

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
        // Read all six analog inputs
        for (int i = 0; i < 6; i++)
            newReading[i] = double.Parse(packet.Substring(6 + i * 4, 4));

        // Fill the window on the first packet
        if (!windowStarted)
        {
            FillWindow();
            windowStarted = true;
        }

        // Store the averaged readings
        for (int i = 0; i < 6; i++)
            analogVoltage[i] = averageVoltage(newReading[i], i);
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