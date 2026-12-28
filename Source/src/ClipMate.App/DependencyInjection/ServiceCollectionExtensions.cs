using System.Diagnostics.CodeAnalysis;
using ClipMate.App.Services;
using ClipMate.App.Services.Initialization;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using PrintPreviewDialog = ClipMate.App.Views.Dialogs.PrintPreviewDialog;

namespace ClipMate.App.DependencyInjection;

/// <summary>
/// Extension methods for registering ClipMate.App layer services.
/// </summary>
[ExcludeFromCodeCoverage]
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all ClipMate.App layer services including ViewModels, Windows, Coordinators, and Initialization steps.
    /// </summary>
    public static IServiceCollection AddClipMateApp(this IServiceCollection services)
    {
        // Application Host
        services.AddHostedService<ApplicationHostService>();

        // Register Dialog service (App-layer implementation for Platform layer)
        services.AddSingleton<IDialogService, DialogService>();

        // Register active window tracking service
        services.AddSingleton<IActiveWindowService, ActiveWindowService>();

        // Register Update Checker as hosted service
        services.AddHostedService<UpdateCheckerService>();

        // Passive Outbound Filtering, when ClipMate loses focus
        services.AddHostedService<PassiveOutboundFilter>();
        // Register Peer networking lifecycle (starts the Peer host only when networking is enabled)
        services.AddSingleton<NetworkingService>();
        services.AddHostedService(p => p.GetRequiredService<NetworkingService>());
        // This Device's networking state lives apart from NetworkingService: Remote Databases and Pairing read it, and the
        // Peer host NetworkingService owns reaches those services, so depending on NetworkingService would be a cycle.
        services.AddSingleton<LocalDevice>();
        services.AddSingleton<ILocalDevice>(p => p.GetRequiredService<LocalDevice>());

        // Pairing: the approval prompt (tray notification and dialog) and the requesting side's dialog.
        // Registered after the networking default, so the prompt replaces the decline-all handler.
        services.AddSingleton<IPairingApprovalHandler, PairingApprovalService>();
        services.AddSingleton<IPairingDialogService, PairingDialogService>();
        services.AddSingleton<IPeerDialogService, PeerDialogService>();

        // Register MVVM Toolkit Messenger as singleton
        // Using StrongReferenceMessenger to ensure subscribers aren't GC'd unexpectedly
        // Subscribers must properly unregister in Dispose to prevent memory leaks
        services.AddSingleton<IMessenger>(new StrongReferenceMessenger());

        // Register ClipBar (quick paste picker) as hosted service
        services.AddSingleton<ClassicWindowCoordinator>();
        services.AddHostedService(p => p.GetRequiredService<ClassicWindowCoordinator>());

        // View > Visibility (Always On Top / Normal / Auto-Hide) for Classic, Explorer and the clip viewer
        services.AddSingleton<WindowVisibilityControllerFactory>();

        // Register ExplorerWindow as singleton (always exists, just hidden/shown)
        services.AddSingleton<ExplorerWindow>();
        services.AddSingleton<IWindow, ExplorerWindow>(p => p.GetRequiredService<ExplorerWindow>());
        services.AddSingleton<Func<IExplorerWindow>>(p => p.GetRequiredService<ExplorerWindow>);
        services.AddSingleton<ExplorerWindowCoordinator>();
        services.AddSingleton<ApplicationCommandCoordinator>();

        // Register TrayIconWindow (system tray icon)
        services.AddTransient<TrayIconWindow>();
        services.AddSingleton<TrayTooltipViewModel>();

        // Register ClipBar (quick paste picker) components
        services.AddTransient<ClassicViewModel>();
        services.AddTransient<ClassicWindow>();

        // Register Collection Tree Builder
        services.AddTransient<ICollectionTreeBuilder, CollectionTreeBuilder>();

        // Register ViewModels
        services.AddSingleton<MainMenuViewModel>(); // Shared menu ViewModel
        services.AddSingleton<ExplorerWindowViewModel>();
        services.AddSingleton<CollectionTreeViewModel>();
        services.AddSingleton<ISearchTargetSource>(p => p.GetRequiredService<CollectionTreeViewModel>());
        services.AddSingleton<ClipListViewModel>();
        services.AddSingleton<TackedClipListViewModel>();
        services.AddSingleton(p => new ClipLists(p.GetRequiredService<ClipListViewModel>(), p.GetRequiredService<IMessenger>(),
            p.GetRequiredService<TackedClipListViewModel>()));
        services.AddSingleton<PreviewPaneViewModel>();
        services.AddSingleton<SearchViewModel>();
        services.AddSingleton<QuickPasteToolbarViewModel>();
        services.AddTransient<ClipViewerToolbarViewModel>();
        services.AddTransient<MarkdownViewerViewModel>();
        services.AddTransient<ClipPropertiesViewModel>();
        services.AddTransient<RenameClipDialogViewModel>();
        services.AddTransient<ClipViewerViewModel>();
        services.AddTransient<EncryptionKeyDialogViewModel>();

        // Register RTF to HTML converter (used by the Markdown viewer tab)
        services.AddSingleton<IRtfToHtmlConverter, DevExpressRtfToHtmlConverter>();

        // Register Clip Viewer factory and manager
        services.AddSingleton<Func<ClipViewerViewModel>>(p => p.GetRequiredService<ClipViewerViewModel>);
        services.AddSingleton<IClipViewerWindowManager, ClipViewerWindowManager>();

        // Register Text Tools components
        services.AddTransient<TextToolsViewModel>();
        services.AddTransient<TextToolsDialog>();

        // Register Diagnostic ViewModels
        services.AddTransient<ClipboardDiagnosticsViewModel>();
        services.AddTransient<EventLogViewModel>();
        services.AddTransient<PasteTraceViewModel>();
        services.AddTransient<SqlMaintenanceViewModel>();
        services.AddTransient<AboutDialogViewModel>();

        // Register Text Cleanup dialog (no ViewModel - uses code-behind)
        services.AddTransient<TextCleanupDialogViewModel>();
        services.AddTransient<TextCleanupDialog>();

        // Register Print Preview dialog (uses code-behind, no ViewModel)
        services.AddTransient<PrintPreviewDialog>();

        // Register Options dialog components
        services.AddTransient<GeneralOptionsViewModel>();
        services.AddTransient<AppearanceOptionsViewModel>();
        services.AddTransient<FontsOptionsViewModel>();
        services.AddTransient<PowerPasteOptionsViewModel>();
        services.AddTransient<OutboundFilterOptionsViewModel>();
        services.AddTransient<QuickPasteOptionsViewModel>();
        services.AddTransient<EditorOptionsViewModel>();
        services.AddTransient<CapturingOptionsViewModel>();
        services.AddTransient<ApplicationProfilesOptionsViewModel>();
        services.AddTransient<SoundsOptionsViewModel>();
        services.AddTransient<HotkeysOptionsViewModel>();
        services.AddTransient<DatabaseOptionsViewModel>();
        services.AddTransient<EncryptionOptionsViewModel>();
        services.AddTransient<PrintOptionsViewModel>();
        services.AddTransient<PrintPreviewViewModel>();
        services.AddTransient<AdvancedOptionsViewModel>();
        services.AddTransient<DevicesOptionsViewModel>();
        services.AddTransient<OptionsViewModel>();
        services.AddTransient<OptionsDialog>();

        // Register coordinators
        services.AddSingleton<HotkeyCoordinator>();
        services.AddSingleton<ClipDescriber>();
        services.AddSingleton<IClipPopupNotifications, ClipPopupNotifications>();
        services.AddSingleton<HotkeyNavigationPopup>();
        services.AddSingleton<ClipHintReader>();
        services.AddSingleton<ClipThumbnailReader>();
        services.AddSingleton<DatabaseMaintenanceCoordinator>();
        services.AddSingleton<ClipOperationsCoordinator>();
        services.AddSingleton<CollectionOperationsCoordinator>();
        services.AddSingleton<IClipPrinter, ClipPrinter>();
        services.AddSingleton<ScreenCaptureCoordinator>();
        services.AddTransient<HotkeyWindow>();

        // Register orchestration services
        services.AddSingleton<SingleInstanceManager>();
        services.AddSingleton<BackupOrchestrationService>();
        services.AddSingleton<StartupOrchestrationService>();

        // Register initialization pipeline and steps
        services.AddSingleton<StartupInitializationPipeline>();
        services.AddSingleton<IStartupInitializationStep, ConfigurationLoadingStep>();
        services.AddSingleton<IStartupInitializationStep, DatabaseSchemaInitializationStep>();
        services.AddSingleton<IStartupInitializationStep, DatabaseLoadingStep>();
        services.AddSingleton<IStartupInitializationStep, DefaultDataInitializationStep>();
        services.AddSingleton<IStartupInitializationStep, HotkeyInitializationStep>();
        services.AddSingleton<IStartupInitializationStep, HotkeyRegistrationStep>();
        services.AddSingleton<IStartupInitializationStep, ClipOperationsInitializationStep>();
        services.AddSingleton<IStartupInitializationStep, PasteTargetTrackingStep>();
        services.AddSingleton<IStartupInitializationStep, ScreenCaptureInitializationStep>();

        return services;
    }
}
