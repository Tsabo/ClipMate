using System.ComponentModel;
using ClipMate.App.ViewModels;

namespace ClipMate.App.Views.Dialogs;

/// <summary>
/// The window shown when Shift is held while ClipMate starts. Its dialog result is true to go on starting ClipMate.
/// </summary>
public partial class StartupRecoveryDialog
{
    private readonly StartupRecoveryViewModel _viewModel;

    /// <summary>
    /// Initializes a new instance of the <see cref="StartupRecoveryDialog" /> class.
    /// </summary>
    public StartupRecoveryDialog(StartupRecoveryViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;
        Loaded += (_, _) =>
        {
            Activate();
            StartButton.Focus();
        };
    }

    /// <inheritdoc />
    protected override void OnClosing(CancelEventArgs e)
    {
        // Closing now would exit ClipMate in the middle of a repair or backup
        if (_viewModel.IsBusy)
            e.Cancel = true;

        base.OnClosing(e);
    }

    private void StartButton_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
