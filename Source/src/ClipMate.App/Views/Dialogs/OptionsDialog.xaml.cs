using System.Windows.Input;
using ClipMate.App.ViewModels;
using DevExpress.Xpf.Editors;

namespace ClipMate.App.Views.Dialogs;

/// <summary>
/// Options dialog for configuring application settings.
/// </summary>
public partial class OptionsDialog
{
    public OptionsDialog(OptionsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        Loaded += OnLoaded;
        PreviewMouseLeftButtonDown += OnPreviewMouseLeftButtonDown;
    }

    // An editor keeps typed text to itself until it loses focus, and the OK button doesn't take focus, so a number
    // typed into a box and followed straight by OK was never saved. Commit the editor being typed in before any click.
    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (Keyboard.FocusedElement is DependencyObject focused && BaseEdit.GetOwnerEdit(focused) is { } editor)
            editor.DoValidate();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var viewModel = (OptionsViewModel)DataContext;
            await viewModel.LoadConfigurationAsync();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Failed to load configuration: {ex.Message}",
                "Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
