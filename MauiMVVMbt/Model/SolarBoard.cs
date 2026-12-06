namespace MauiMVVMbtDemo.Model;

public class SolarBoard
{
    // Amplifier calibration values
    public double zero = 1500;
    public double scale = 15;

    // Calculate battery voltage in mV
    public double BatteryVoltage(double a1, double a2)
    {
        return a1 - a2;
    }

    // Calculate battery current in mA
    public double BatteryCurrent(double a5)
    {
        return (a5 - zero) / scale;
    }

    // Calculate LED current in mA
    public double LedCurrent(double a1, double anode)
    {
        return Math.Max(0, (a1 - anode) / 100);
    }
}