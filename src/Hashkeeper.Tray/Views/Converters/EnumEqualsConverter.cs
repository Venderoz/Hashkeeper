using System.Globalization;
using System.Windows.Data;

namespace Hashkeeper.Tray.Views.Converters;

/// <summary>
/// Binds radio buttons to an enum: <c>true</c> when the value equals the converter parameter
/// (the enum member's name); checking the button sets the value to that member.
/// </summary>
public sealed class EnumEqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name ? Enum.Parse(targetType, name) : Binding.DoNothing;
}
