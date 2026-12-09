using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace GoogleAccountManager.Controls;

public partial class SocialProfileAvatar : UserControl
{
    public static readonly DependencyProperty AvatarPathProperty = DependencyProperty.Register(
        nameof(AvatarPath), typeof(string), typeof(SocialProfileAvatar), new PropertyMetadata(null));
    public static readonly DependencyProperty IconKeyProperty = DependencyProperty.Register(
        nameof(IconKey), typeof(string), typeof(SocialProfileAvatar), new PropertyMetadata("LinkIcon"));
    public static readonly DependencyProperty PreviewImageProperty = DependencyProperty.Register(
        nameof(PreviewImage), typeof(ImageSource), typeof(SocialProfileAvatar), new PropertyMetadata(null));
    public static readonly DependencyProperty DiameterProperty = DependencyProperty.Register(
        nameof(Diameter), typeof(double), typeof(SocialProfileAvatar), new PropertyMetadata(34d),
        value => value is double diameter && double.IsFinite(diameter) && diameter > 0);

    public string? AvatarPath { get => (string?)GetValue(AvatarPathProperty); set => SetValue(AvatarPathProperty, value); }
    public string IconKey { get => (string)GetValue(IconKeyProperty); set => SetValue(IconKeyProperty, value); }
    public ImageSource? PreviewImage { get => (ImageSource?)GetValue(PreviewImageProperty); set => SetValue(PreviewImageProperty, value); }
    public double Diameter { get => (double)GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }

    public SocialProfileAvatar() => InitializeComponent();
}

public sealed class SocialAvatarImageConverter : IMultiValueConverter
{
    private readonly AvatarImageConverter _files = new();
    public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture) =>
        values.FirstOrDefault() is ImageSource preview ? preview
            : values.Length > 1 ? _files.Convert(values[1], targetType, parameter, culture) : null;
    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) =>
        targetTypes.Select(_ => Binding.DoNothing).ToArray();
}
