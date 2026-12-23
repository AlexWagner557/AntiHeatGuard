namespace SysTempControl;

/// <summary>Оба интерфейса держат один именованный объект до завершения работы с оборудованием.</summary>
internal static class SingleInstance
{
    internal static Mutex? TryAcquire(string name = @"Global\SysTempControl.SingleInstance")
    {
        try
        {
            // Нужен только факт создания, без привязки владения к потоку после await.
            var mutex = new Mutex(false, name, out bool created);
            if (created) return mutex;
            mutex.Dispose();
        }
        catch (UnauthorizedAccessException)
        {
            // Объект уже существует в другом контексте безопасности.
        }
        return null;
    }
}
