namespace SysTempControl;

/// <summary>Владеет только тем включением Cooler Boost, которое запросил AHG.</summary>
internal sealed class MsiCoolerBoost(Func<byte> read, Action<byte> write, Action<string>? log)
{
    private const byte Boost = 0x80;
    private bool _owned;
    private bool _attempted;

    internal static MsiCoolerBoost? Create(MsiAcpiWmi wmi, Action<string>? log)
    {
        try
        {
            if (MsiBoostCommand.IsSupported())
                return new(() => MsiBoostCommand.Read(wmi), flags => MsiBoostCommand.Write(wmi, flags), log);
        }
        catch (Exception error)
        {
            log?.Invoke($"Проверка совместимости Cooler Boost: {error.Message}");
        }
        return null;
    }

    // Один запрос за аварию. При ручном отключении не спорим с MSI Center.
    internal bool TryEnable()
    {
        try
        {
            var flags = read();
            if ((flags & Boost) != 0)
            {
                if (!_attempted) log?.Invoke("MSI Cooler Boost уже включён.");
                _attempted = true;
                return true;
            }
            if (_attempted)
            {
                _owned = false;
                return false;
            }

            _attempted = true;
            // Даже при потере ответа команда могла дойти до контроллера.
            _owned = true;
            write((byte)(flags | Boost));
            if (!Confirmed(enabled: true))
            {
                log?.Invoke("MSI Cooler Boost не подтвердился, запрошены 100% по кривым.");
                return false;
            }
            log?.Invoke("MSI Cooler Boost включён для аварийного охлаждения.");
            return true;
        }
        catch (Exception error)
        {
            log?.Invoke($"MSI Cooler Boost недоступен, запрошены 100% по кривым. {error.Message}");
            return false;
        }
    }

    private bool Confirmed(bool enabled)
    {
        if (((read() & Boost) != 0) == enabled) return true;
        // На стенде состояние проверялось через 250 мс. Повторяем только чтение
        // при запаздывании прошивки, на рабочем потоке вентиляторов.
        Thread.Sleep(250);
        return ((read() & Boost) != 0) == enabled;
    }

    internal bool RestoreOnExit()
    {
        for (var attempt = 0; attempt < 3; attempt++)
            if (TryRestore()) return true;
        log?.Invoke("Проверьте Cooler Boost в MSI Center — отключение не подтверждено.");
        return false;
    }

    internal bool TryRestore()
    {
        _attempted = false;
        if (!_owned) return true;
        try
        {
            // За время аварии остальные флаги могли измениться.
            var flags = read();
            if ((flags & Boost) != 0)
            {
                write((byte)(flags & ~Boost));
                if (!Confirmed(enabled: false))
                    throw new InvalidOperationException("Режим всё ещё активен.");
            }
            _owned = false;
            log?.Invoke("MSI Cooler Boost выключен.");
            return true;
        }
        catch (Exception error)
        {
            log?.Invoke($"Не подтверждено отключение MSI Cooler Boost. {error.Message}");
            return false;
        }
    }
}
