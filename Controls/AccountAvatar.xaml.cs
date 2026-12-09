using System.Windows;
using System.Windows.Controls;

namespace GoogleAccountManager.Controls;

public partial class AccountAvatar : UserControl
{
    public static readonly DependencyProperty AvatarPathProperty = DependencyProperty.Register(
        nameof(AvatarPath), typeof(string), typeof(AccountAvatar), new PropertyMetadata(null));

    public static readonly DependencyProperty InitialsProperty = DependencyProperty.Register(
        nameof(Initials), typeof(string), typeof(AccountAvatar), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DiameterProperty = DependencyProperty.Register(
        nameof(Diameter), typeof(double), typeof(AccountAvatar), new PropertyMetadata(38d),
        value => value is double diameter && double.IsFinite(diameter) && diameter > 0);

    public string? AvatarPath
    {
        get => (string?)GetValue(AvatarPathProperty);
        set => SetValue(AvatarPathProperty, value);
    }

    public string Initials
    {
        get => (string)GetValue(InitialsProperty);
        set => SetValue(InitialsProperty, value);
    }

    public double Diameter
    {
        get => (double)GetValue(DiameterProperty);
        set => SetValue(DiameterProperty, value);
    }

    public AccountAvatar() => InitializeComponent();
}
