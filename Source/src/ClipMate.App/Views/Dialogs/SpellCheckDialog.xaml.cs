using System.Windows.Input;
using ClipMate.App.ViewModels;

namespace ClipMate.App.Views.Dialogs;

/// <summary>
/// ClipMate 7's Check Spelling dialog: shows each misspelling of the clip being edited, with suggestions, and closes
/// when there are none left.
/// </summary>
public partial class SpellCheckDialog
{
    private readonly SpellCheckViewModel _viewModel;

    public SpellCheckDialog(SpellCheckViewModel viewModel)
    {
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = _viewModel;
        InitializeComponent();

        _viewModel.Finished += (_, _) => Close();
        Loaded += (_, _) => ChangeToTextBox.Focus();
    }

    private void Suggestions_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_viewModel.ChangeCommand.CanExecute(null))
            _viewModel.ChangeCommand.Execute(null);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
