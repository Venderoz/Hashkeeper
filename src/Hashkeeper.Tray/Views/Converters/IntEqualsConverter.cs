using System.Globalization;
using System.Windows.Data;

namespace Hashkeeper.Tray.Views.Converters;

/// <summary>
/// Binds radio buttons (chips) to a number: <c>true</c> when the value equals the converter parameter;
/// checking the chip sets the value to that number.
/// </summary>
public sealed class IntEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int number && parameter is string text
        && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var expected)
        && number == expected;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string text
        && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            ? number
            : Binding.DoNothing;
}
