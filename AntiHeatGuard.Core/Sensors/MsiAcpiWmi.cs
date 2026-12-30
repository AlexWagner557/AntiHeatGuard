using System.Management;
using System.Runtime.InteropServices;

namespace SysTempControl;

/// <summary>Один сеанс MSI_ACPI на последовательный цикл вентиляторов. Все пакеты содержат 32 байта.</summary>
internal sealed class MsiAcpiWmi : IDisposable
{
    internal const int PackageSize = 32;
    private const string Namespace = @"\\.\root\WMI";
    private ManagementObject? _device;
    private ManagementClass? _package;

    internal byte[]? Invoke(string method, byte[] payload, out string error)
    {
        error = "";
        try
        {
            if (_device is null)
            {
                var scope = new ManagementScope(Namespace);
                using var search = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM MSI_ACPI"));
                using var devices = search.Get();
                _device = devices.Cast<ManagementObject>().FirstOrDefault();
                if (_device is null)
                {
                    error = "MSI_ACPI: нет экземпляров";
                    return null;
                }
                _package = new ManagementClass(scope, new ManagementPath("Package_32"), null);
            }

            // У методов только с выходным параметром WMI возвращает пустую входную сигнатуру.
            using var input = _device.GetMethodParameters(method);
            using var package = input is null ? null : _package!.CreateInstance();
            if (input is not null)
            {
                if (payload.Length != PackageSize) throw new ArgumentException("Неверная длина пакета MSI.");
                package!["Bytes"] = payload;
                input["Data"] = package;
            }
            else if (method is not ("Get_WMI" or "Get_EC"))
            {
                error = $"{method}: нет входного параметра Data";
                return null;
            }

            using var result = _device.InvokeMethod(method, input, null);
            using var reply = result?["Data"] as ManagementBaseObject;
            if (reply?["Bytes"] is byte[] { Length: >= PackageSize } bytes) return bytes;
            error = $"{method}: ответ без пакета Data";
        }
        catch (Exception exception) when (exception is ManagementException or COMException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            // Следующий вызов заново откроет провайдер. Запись с потерянным ответом не повторяем.
            Dispose();
            error = $"{method}: {exception.Message}";
        }
        return null;
    }

    public void Dispose()
    {
        _device?.Dispose();
        _device = null;
        _package?.Dispose();
        _package = null;
    }

    internal static byte[] Request(byte subFunction)
    {
        var request = new byte[PackageSize];
        request[0] = subFunction;
        return request;
    }
}
