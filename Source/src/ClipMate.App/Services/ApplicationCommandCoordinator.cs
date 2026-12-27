using System.Windows;
using ClipMate.App.Helpers;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Events;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace ClipMate.App.Services;

/// <summary>
/// Carries out the commands that belong to no window: Options, Text Tools and Exit. It listens from startup, so they
/// work from the tray menu and Classic whether or not Explorer has been opened.
/// </summary>
public sealed class ApplicationCommandCoordinator : IRecipient<OpenOptionsDialogEvent>, IRecipient<OpenTextToolsDialogEvent>,
    IRecipient<ExitApplicationEvent>, IDisposable
{
    private readonly IActiveWindowService _activeWindowService;
    private readonly ILogger<ApplicationCommandCoordinator> _logger;
    private readonly IMessenger _messenger;
    private readonly IServiceProvider _serviceProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApplicationCommandCoordinator" /> class and starts listening.
    /// </summary>
    public ApplicationCommandCoordinator(IServiceProvider serviceProvider,
        IActiveWindowService activeWindowService,
        IMessenger messenger,
        ILogger<ApplicationCommandCoordinator> logger)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _activeWindowService = activeWindowService ?? throw new ArgumentNullException(nameof(activeWindowService));
        _messenger = messenger ?? throw new ArgumentNullException(nameof(messenger));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _messenger.RegisterAll(this);
    }

    /// <inheritdoc />
    public void Dispose() => _messenger.UnregisterAll(this);

    /// <summary>
    /// Opens the Options dialog, on the tab asked for.
    /// </summary>
    public void Receive(OpenOptionsDialogEvent message) => ShowDialog("Options", () =>
    {
        var dialog = _serviceProvider.GetRequiredService<OptionsDialog>();
        if (!string.IsNullOrEmpty(message.TabName) && dialog.DataContext is OptionsViewModel viewModel)
            viewModel.SelectTab(message.TabName);

        return dialog;
    });

    /// <summary>
    /// Opens the Text Tools dialog.
    /// </summary>
    public void Receive(OpenTextToolsDialogEvent message) => ShowDialog("Text Tools", _serviceProvider.GetRequiredService<TextToolsDialog>);

    /// <summary>
    /// Exits ClipMate, once what was typed in the editors is saved. The windows save their positions as they close.
    /// </summary>
    public void Receive(ExitApplicationEvent message)
    {
        _logger.LogInformation("Exit - shutting down application");
        ClipEditsAtExit.Save(_messenger);
        Application.Current.Shutdown();
    }

    private void ShowDialog(string name, Func<Window> create)
    {
        try
        {
            var dialog = create();
            dialog.CenterOnOwnerOrScreen(_activeWindowService.DialogOwner);
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to show the {Dialog} dialog", name);
            MessageBox.Show($"Failed to open {name}: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
