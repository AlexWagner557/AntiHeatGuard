using Microsoft.Management.Infrastructure;

namespace SysTempControl;

/// <summary>
/// Транспорт фирменного интерфейса MSI_ACPI в root\WMI через CIM
/// (Microsoft.Management.Infrastructure): все вызовы — 32-байтные пакеты
/// класса Package_32. Байт 0 входа — номер подфункции, байт 0 выхода — статус.
/// Требует прав администратора (ACPI WMI-провайдер).
/// </summary>
internal static class MsiAcpiWmi
{
    internal const int PackageSize = 32;
    private const string Namespace = @"root\WMI";
    private const string ClassName = "MSI_ACPI";
    private const string PackageClassName = "Package_32";
    private const string ArrayProperty = "Bytes";
    private const string ParameterName = "Data";

    /// <summary>
    /// Вызывает метод MSI_ACPI с 32-байтным пакетом и возвращает 32-байтный ответ.
    /// Методы, объявленные в MOF как OUT-only (Get_WMI, Get_EC), могут отвергать
    /// входной пакет — тогда вызов повторяется без него.
    /// При любой ошибке возвращает null и заполняет <paramref name="error"/>.
    /// </summary>
    internal static byte[]? Invoke(string method, byte[] payload, out string error)
    {
        var result = TryInvoke(method, payload, withInput: true, out var firstError);
        if (result is not null)
        {
            error = "";
            return result;
        }

        if (method is not ("Get_WMI" or "Get_EC"))
        {
            error = firstError;
            return null;
        }

        result = TryInvoke(method, payload, withInput: false, out error);
        if (result is not null) return result;

        if (!string.IsNullOrEmpty(firstError) && firstError != error)
            error = $"{error} | с входным пакетом: {firstError}";
        return null;
    }

    private static byte[]? TryInvoke(string method, byte[] payload, bool withInput, out string error)
    {
        error = "";
        try
        {
            using var session = CimSession.Create(null);
            var instance = session.EnumerateInstances(Namespace, ClassName).FirstOrDefault();
            if (instance is null)
            {
                error = $"{ClassName}: нет экземпляров (интерфейс не зарегистрирован)";
                return null;
            }

            using var parameters = new CimMethodParametersCollection();
            if (withInput)
            {
                var buffer = new byte[PackageSize];
                Array.Copy(payload, buffer, Math.Min(payload.Length, PackageSize));

                var package = new CimInstance(PackageClassName, Namespace);
                package.CimInstanceProperties.Add(
                    CimProperty.Create(ArrayProperty, buffer, CimFlags.None));
                parameters.Add(CimMethodParameter.Create(
                    ParameterName, package, CimType.Instance, CimFlags.In));
            }

            using var result = session.InvokeMethod(Namespace, instance, method, parameters);
            if (result.OutParameters[ParameterName]?.Value is CimInstance data
                && data.CimInstanceProperties[ArrayProperty]?.Value is byte[] bytes)
                return bytes;

            error = $"{method}: ответ без пакета {ParameterName}";
            return null;
        }
        catch (CimException exception)
        {
            error = $"{method}: {exception.Message}";
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            error = $"{method}: отказано в доступе — нужен запуск от администратора";
            return null;
        }
    }

    /// <summary>Пакет-запрос с заданной подфункцией; остальные байты нулевые.</summary>
    internal static byte[] Request(byte subFunction)
    {
        var request = new byte[PackageSize];
        request[0] = subFunction;
        return request;
    }
}
