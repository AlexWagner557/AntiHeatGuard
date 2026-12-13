namespace SysTempControl;

public enum HardwareKind
{
    Cpu,
    Memory,
    Gpu,
    Storage,
    Motherboard
}

/// <summary>Неизменяемая запись обнаруженного устройства; не содержит аппаратного дескриптора.</summary>
public sealed record HardwareDevice(HardwareKind Kind, string Name);
