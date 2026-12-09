using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GoogleAccountManager.Controls;

public partial class OutlineIcon : UserControl
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(OutlineIcon), new PropertyMetadata(null));

    public Geometry? Data
    {
        get => (Geometry?)GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public OutlineIcon() => InitializeComponent();
}
