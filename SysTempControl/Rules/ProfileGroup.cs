namespace SysTempControl;

/// <summary>
/// Группа программ: если запущен хотя бы один процесс из списка,
/// активируется привязанный режим охлаждения. Группа привязана ровно
/// к одному профилю; к одному профилю можно привязать много групп.
/// При одновременном совпадении нескольких групп побеждает первая в списке.
/// </summary>
public sealed class ProfileGroup
{
    public string Name { get; set; } = "";

    /// <summary>Имена программ: процесс («game.exe») или путь — сравнение по имени файла.</summary>
    public List<string> Programs { get; set; } = new();

    /// <summary>Имя режима охлаждения (CoolingProfile.Name), который включается этой группой.</summary>
    public string ProfileName { get; set; } = "";
}
