namespace MauiMVVMbtDemo.Model;

public class SolarBoard
{
    // Set calibration values
    public double zero = 1542;
    public double scale = 16.67;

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

    // Build control packet and calculate checksum
    public static string ControlPacket(bool led1On, bool led2On,
        bool d08High = true, bool d09High = true)
    {
        //convert settings into bits
        string bits = $"{(led1On ? '0' : '1')}{(led2On ? '0' : '1')}{(d08High ? '1' : '0')}{(d09High ? '1' : '0')}";

        int checksum = 0;

        //add bits to calculate checksum
        foreach (char c in bits)
            checksum += c;
        //return packet with checksum
        return $"###{bits}{checksum % 1000:D3}";
    }
}