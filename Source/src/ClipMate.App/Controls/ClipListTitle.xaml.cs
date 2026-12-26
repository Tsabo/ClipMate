using System.Windows;

namespace ClipMate.App.Controls;

/// <summary>
/// The title above each of Classic's two clip lists: its collection, highlighted while the list is in use. Clicking it
/// chooses another collection.
/// </summary>
public partial class ClipListTitle
{
    /// <summary>
    /// Dependency property for the collection's name.
    /// </summary>
    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(ClipListTitle), new PropertyMetadata(string.Empty));

    /// <summary>
    /// Dependency property for the emoji before the name.
    /// </summary>
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(string), typeof(ClipListTitle), new PropertyMetadata(string.Empty));

    /// <summary>
    /// Dependency property for the tooltip.
    /// </summary>
    public static readonly DependencyProperty HintProperty =
        DependencyProperty.Register(nameof(Hint), typeof(string), typeof(ClipListTitle), new PropertyMetadata(string.Empty));

    /// <summary>
    /// Dependency property for whether the list is in use.
    /// </summary>
    public static readonly DependencyProperty IsInUseProperty =
        DependencyProperty.Register(nameof(IsInUse), typeof(bool), typeof(ClipListTitle), new PropertyMetadata(false));

    /// <summary>
    /// Creates the title.
    /// </summary>
    public ClipListTitle() => InitializeComponent();

    /// <summary>
    /// Raised when the title is clicked.
    /// </summary>
    public event RoutedEventHandler? Click;

    /// <summary>
    /// Gets the clickable name, for a menu to open under: the title itself spans the whole window.
    /// </summary>
    public FrameworkElement Anchor => TitleButton;

    /// <summary>
    /// Gets or sets the collection's name.
    /// </summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>
    /// Gets or sets the emoji before the name.
    /// </summary>
    public string Icon
    {
        get => (string)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>
    /// Gets or sets the tooltip.
    /// </summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    /// <summary>
    /// Gets or sets whether the list is in use.
    /// </summary>
    public bool IsInUse
    {
        get => (bool)GetValue(IsInUseProperty);
        set => SetValue(IsInUseProperty, value);
    }

    private void Title_Click(object sender, RoutedEventArgs e) => Click?.Invoke(this, e);
}
