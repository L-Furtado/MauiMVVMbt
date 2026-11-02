using static Microsoft.Maui.ApplicationModel.Permissions;

namespace MauiMVVMbt.Helpers;

// Android asks the user at runtime, Windows uses the manifest capability

internal class MyBluetoothPermission : BasePlatformPermission
{
#if ANDROID

   public override (string androidPermission, bool isRuntime)[] RequiredPermissions =>
        new (string, bool)[]
        {
            ("android.permission.BLUETOOTH_SCAN", true),
            ("android.permission.BLUETOOTH_CONNECT", true),
        };
#endif

    public static async Task<bool> RequestAsync()
    {
        if (DeviceInfo.Platform != DevicePlatform.Android)
            return true;

        PermissionStatus status;
        if (DeviceInfo.Version.Major >= 12)
            status = await Permissions.RequestAsync<MyBluetoothPermission>();
        else
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        return status == PermissionStatus.Granted;
    }

}