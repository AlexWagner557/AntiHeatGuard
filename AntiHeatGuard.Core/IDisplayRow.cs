using System.ComponentModel;

namespace SysTempControl;

/// <summary>
/// Строка отображения в виджете и трее: имя, текущее значение, цветовые пороги
/// и готовые подписи для всех форматов. Реализуют датчики температуры
/// и вентиляторы — рендер не различает их тип.
/// </summary>
public interface IDisplayRow : INotifyPropertyChanged
{
    string DisplayName { get; }
    string ShortName { get; }
    bool Enabled { get; set; }

    /// <summary>Текущее значение: температура °C или обороты RPM; null, если недоступно.</summary>
    float? Value { get; }

    /// <summary>Пять опорных точек градиента цвета для значения.</summary>
    float[] Thresholds { get; }

    /// <summary>Полная подпись значения: «52,5 °C», «3582 RPM · 80%».</summary>
    string ValueText { get; }

    /// <summary>Компактная подпись для однострочного виджета: «52,5 C», «3582».</summary>
    string CompactValueText { get; }

    /// <summary>Короткий текст на иконке трея: «52», «36», «80».</summary>
    string IconLabel { get; }
}
