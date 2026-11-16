namespace MauiMVVMbt.Utils
{
    public static class BleConstants
    {
        public const string DEVICE_NAME_FILTER = "MeadowSolarLF";

        public const ushort SERVICE_ID = 125;

        public const string PACKET_CHARACTERISTIC = "5a5a5a56-69ab-4a49-a2f2-de5b292458f3";

        public const int SCAN_TIMEOUT_MS = 5000; //5 seconds

        public const int CONNECT_DELAY_MS = 500; //Android: pause after the scan stops

        public const int CONNECT_ATTEMPTS = 3; //number of connection attempts before giving up

        public const int CONNECT_TIMEOUT_MS = 10000;

        public const int CONNECT_RETRY_DELAY_MS = 1000; //delay between connection attempts

        //a notification carries at most MTU (Maximum Transmission Unit) - 3 bytes: the 39-byte packet needs MTU 42
        public const int REQUESTED_MTU = 100;

        public const int MIN_MTU_FOR_PACKET = 42;

        public const int MIN_PACKET_LENGTH = 37; //a whole packet without its \r\n

        public const int MAX_WRITE_LENGTH = 40; //[SEND] maxLength of the characteristic in meadowBTport
    }
}
