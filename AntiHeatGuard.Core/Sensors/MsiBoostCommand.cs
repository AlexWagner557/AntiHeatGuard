using Microsoft.Win32;

namespace SysTempControl;

internal static class MsiBoostCommand
{
    // Проверенная комбинация платы и BIOS. На других моделях оставляем обычные 100%.
    internal static bool IsSupported()
    {
        using var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
        return bios?.GetValue("SystemProductName") as string == "Katana 17 HX B14WGK"
            && bios?.GetValue("BaseBoardProduct") as string == "MS-17L7"
            && bios?.GetValue("BIOSVersion") as string == "E17L7IMS.108";
    }

    // MSI Center, UserScenario.IsCoolerBoost. Этот флаг независим от кривых Set_AP.
    internal static byte Read()
    {
        var data = Invoke("Get_Thermal", MsiAcpiWmi.Request(3));
        return data[1];
    }

    internal static void Write(byte flags)
    {
        var request = MsiAcpiWmi.Request(0x98);
        request[1] = flags;
        Invoke("Set_Data", request);
    }

    private static byte[] Invoke(string method, byte[] request)
    {
        var data = MsiAcpiWmi.Invoke(method, request, out var error);
        if (data is null) throw new InvalidOperationException(error);
        if (data is not { Length: MsiAcpiWmi.PackageSize } || data[0] != 1)
            throw new InvalidOperationException($"{method} — неверный ответ MSI.");
        return data;
    }
}
