using System.Globalization;
using System.Windows.Data;
using GoogleAccountManager.Services;

namespace GoogleAccountManager.Controls;

/// <summary>Loads each requested file without URI caching and lets an unreadable avatar fall back to initials.</summary>
public sealed class AvatarImageConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path)) return null;
        try { return new AvatarService().LoadPreview(path); }
        catch (AccountRepositoryException) { return null; }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
