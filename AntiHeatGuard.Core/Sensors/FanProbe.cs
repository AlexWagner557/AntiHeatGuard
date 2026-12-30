using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.Hardware;

namespace SysTempControl;

/// <summary>
/// Разведка возможностей: что видит LibreHardwareMonitor и что отвечает
/// фирменный интерфейс MSI_ACPI (WMI). Результат пишется в указанный файл
/// инкрементально — каждая секция попадает на диск сразу, поэтому зависший
/// вызов виден в отчёте как последняя записанная строка.
/// Разведка только читает — ничего не записывает в контроллер.
/// </summary>
internal sealed class FanProbe
{
    private readonly string _path;

    internal FanProbe(string path)
    {
        _path = path;
        var header = new StringBuilder()
            .AppendLine("=== Разведка вентиляторов Anti Heat Guard ===")
            .AppendLine($"Запуск с правами администратора: {(IsElevated() ? "да" : "НЕТ — повторите с админом")}")
            .AppendLine();
        File.WriteAllText(path, header.ToString());
    }

    internal void Run()
    {
        Step("--- LibreHardwareMonitor ---");
        DumpLhm();

        Step("");
        Step("--- MSI ACPI WMI ---");
        DumpWmi();

        Step("=== Конец отчёта ===");
    }

    private void Step(string text) => File.AppendAllText(_path, text + Environment.NewLine);

    private static bool IsElevated() =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private void DumpLhm()
    {
        var computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsControllerEnabled = true
        };

        computer.Open();
        try
        {
            foreach (var hardware in computer.Hardware)
                DumpHardware(hardware, depth: 0);
        }
        finally
        {
            computer.Close();
        }
    }

    private void DumpWmi()
    {
        var version = Invoke("Get_WMI", 0, out var versionError);
        if (version is null)
        {
            Step($"Интерфейс MSI_ACPI недоступен: {versionError}");
            return;
        }
        Step($"Get_WMI: версия интерфейса {version[1]}.{version[2]}");

        var ec = Invoke("Get_EC", 0, out var ecError);
        if (ec is not null)
        {
            var text = Encoding.ASCII.GetString(ec.Skip(2).Take(28).ToArray()).Trim('\0', ' ');
            Step($"Get_EC: версия EC \"{text}\", флаги 0x{ec[1]:X2}");
        }
        else
        {
            Step($"Get_EC: {ecError}");
        }

        DumpTachometers();

        for (var fan = 1; fan <= 4; fan++)
        {
            var table = Invoke("Get_Fan", (byte)fan, out var error);
            Step(table is null
                ? $"Get_Fan({fan}): {error}"
                : $"Get_Fan({fan}) таблица: {Hex(table)}");
        }

        var flag = Invoke("Get_AP", 1, out var flagError);
        Step(flag is null
            ? $"Get_AP(1): {flagError}"
            : $"Get_AP(1) флаг кривой: {Hex(flag)}  (байт1&0x80={(flag[1] & 0x80) != 0})");
    }

    private void DumpTachometers()
    {
        var tacho = Invoke("Get_Fan", 0, out var error);
        if (tacho is null)
        {
            Step($"Get_Fan(0) тахометры: {error}");
            return;
        }

        Step($"Get_Fan(0) тахометры: {Hex(tacho)}");
        for (var index = 0; index < 4; index++)
        {
            var reading = (ushort)((tacho[1 + index * 2] << 8) | tacho[2 + index * 2]);
            var rpm = reading == 0 ? 0 : 480000f / reading;
            Step($"  вентилятор {index + 1}: raw={reading}, RPM={rpm:F0}");
        }
    }

    private static byte[]? Invoke(string method, byte subFunction, out string error)
    {
        using var wmi = new MsiAcpiWmi();
        return wmi.Invoke(method, MsiAcpiWmi.Request(subFunction), out error);
    }

    private static string Hex(byte[] bytes) =>
        string.Join(" ", bytes.Take(16).Select(value => value.ToString("X2")));

    private void DumpHardware(IHardware hardware, int depth)
    {
        hardware.Update();
        var indent = new string(' ', depth * 2);
        Step($"{indent}[{hardware.HardwareType}] {hardware.Name}  ({hardware.Identifier})");

        foreach (var sensor in hardware.Sensors)
        {
            var isFan = sensor.SensorType == SensorType.Fan;
            var hasControl = sensor.Control is not null;
            if (!isFan && !hasControl) continue;

            var value = sensor.Value?.ToString("F1") ?? "-";
            Step($"{indent}  {(isFan ? "FAN" : "CTRL")} {sensor.Name}  id={sensor.Identifier}  value={value}");

            if (sensor.Control is { } control)
                Step($"{indent}    {DescribeControl(control)}");
        }

        foreach (var child in hardware.SubHardware)
            DumpHardware(child, depth + 1);
    }

    private static string DescribeControl(IControl control)
    {
        var parts = new List<string> { $"type={control.GetType().Name}" };
        foreach (var property in control.GetType().GetProperties())
        {
            if (property.GetGetMethod() is null) continue;
            try
            {
                var value = property.GetValue(control);
                parts.Add($"{property.Name}={value}");
            }
            catch (Exception error)
            {
                parts.Add($"{property.Name}=<ошибка: {error.GetType().Name}>");
            }
        }
        return string.Join("  ", parts);
    }
}
