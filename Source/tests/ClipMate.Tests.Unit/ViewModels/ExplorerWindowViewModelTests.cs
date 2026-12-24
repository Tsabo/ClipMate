using ClipMate.App.Models.TreeNodes;
using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// Unit tests for ExplorerWindowViewModel.
/// Following TDD: Tests written FIRST, then implementation.
/// </summary>
public class ExplorerWindowViewModelTests
{
    private ExplorerWindowViewModel CreateViewModel(ICollectionTreeBuilder? collectionTreeBuilder = null, IConfigurationService? configurationService = null)
    {
        var mockMessenger = A.Fake<IMessenger>();
        var mockClipService = A.Fake<IClipService>();
        var mockFolderService = A.Fake<IFolderService>();
        var mockCollectionService = A.Fake<ICollectionService>();
        var mockConfigurationService = A.Fake<IConfigurationService>();
        var mockSearchService = A.Fake<ISearchService>();
        var mockDatabases = A.Fake<IDatabases>();
        var mockQuickPasteService = A.Fake<IQuickPasteService>();
        var mockLogger = A.Fake<ILogger<ClipListViewModel>>();
        var mockTreeLogger = A.Fake<ILogger<CollectionTreeViewModel>>();
        var mockMainLogger = A.Fake<ILogger<ExplorerWindowViewModel>>();
        var mockCollectionTreeBuilder = collectionTreeBuilder ?? A.Fake<ICollectionTreeBuilder>();

        var collectionTreeVm = new CollectionTreeViewModel(
            mockCollectionService,
            mockFolderService,
            mockClipService,
            mockConfigurationService,
            mockMessenger,
            mockCollectionTreeBuilder,
            mockTreeLogger,
            new SearchResultsCache(),
            A.Fake<IDatabaseIdService>(),
            A.Fake<IRemoteDatabaseService>(),
            A.Fake<IDatabases>(),
            A.Fake<ISharedDatabaseService>(),
            A.Fake<ClipMate.App.Services.IPeerDialogService>());

        var clipListVm = new ClipListViewModel(
            mockCollectionService,
            mockFolderService,
            mockClipService,
            A.Fake<ICurrentClipWriter>(),
            mockQuickPasteService,
            new PowerPasteStatus(),
            mockDatabases,
            A.Fake<IRemoteDatabaseService>(),
            mockMessenger,
            mockLogger);

        var previewVm = new PreviewPaneViewModel(mockMessenger);
        var searchVm = new SearchViewModel(
            mockSearchService,
            mockCollectionService,
            mockClipService,
            mockMessenger,
            new SearchResultsCache(),
            A.Fake<IDatabases>(),
            new RemoteSearchResultsCache(),
            A.Fake<ISearchTargetSource>(),
            A.Fake<ICollectionTreeBuilder>(),
            NullLogger<SearchViewModel>.Instance);

        // Create QuickPasteToolbarViewModel mock
        var mockQuickPasteServiceForToolbar = A.Fake<IQuickPasteService>();
        var mockConfigService = A.Fake<IConfigurationService>();
        var mockQuickPasteConfig = new PreferencesConfiguration();
        var mockConfig = new ClipMateConfiguration { Preferences = mockQuickPasteConfig };
        A.CallTo(() => mockConfigService.Configuration).Returns(mockConfig);
        var mockQuickPasteLogger = A.Fake<ILogger<QuickPasteToolbarViewModel>>();
        var quickPasteToolbarVm = new QuickPasteToolbarViewModel(
            mockQuickPasteServiceForToolbar,
            A.Fake<IPasteTarget>(),
            A.Fake<IPasteTargetTracker>(),
            mockConfigService,
            mockMessenger,
            mockQuickPasteLogger);

        var mockServiceProvider = A.Fake<IServiceProvider>();
        A.CallTo(() => mockServiceProvider.GetService(typeof(ICollectionService))).Returns(mockCollectionService);
        A.CallTo(() => mockServiceProvider.GetService(typeof(IFolderService))).Returns(mockFolderService);
        var mockUpdateCheckService = A.Fake<IUpdateCheckService>();
        var mockAboutLogger = A.Fake<ILogger<AboutDialogViewModel>>();
        var aboutDialogViewModel = new AboutDialogViewModel(mockUpdateCheckService, mockAboutLogger);
        A.CallTo(() => mockServiceProvider.GetService(typeof(AboutDialogViewModel))).Returns(aboutDialogViewModel);
        A.CallTo(() => mockServiceProvider.GetService(typeof(IActiveWindowService))).Returns(A.Fake<IActiveWindowService>());
        A.CallTo(() => mockServiceProvider.GetService(typeof(IDatabaseManager))).Returns(A.Fake<IDatabaseManager>());
        A.CallTo(() => mockServiceProvider.GetService(typeof(IConfigurationService))).Returns(MainMenuViewModelDatabaseTestsHelpers.CreateConfigServiceMock());

        var mockMenuMessenger = A.Fake<IMessenger>();
        var mockClipViewerWindowManager = A.Fake<IClipViewerWindowManager>();
        var mainMenuViewModel = new MainMenuViewModel(
            mockMenuMessenger,
            A.Fake<IUndoService>(),
            mockClipViewerWindowManager,
            A.Fake<IClipboardService>(),
            A.Fake<IAppendMode>(),
            A.Fake<IPowerPaste>(),
            A.Fake<IQuickPasteService>(),
            A.Fake<IPasteTarget>(),
            A.Fake<IPasteTargetTracker>(),
            mockServiceProvider);

        return new ExplorerWindowViewModel(
            collectionTreeVm,
            clipListVm,
            previewVm,
            searchVm,
            quickPasteToolbarVm,
            mainMenuViewModel,
            mockCollectionService,
            mockFolderService,
            A.Fake<ITemplateService>(),
            mockMessenger, // Use the existing mockMessenger from earlier
            configurationService ?? CreateConfigServiceMock(),
            mockMainLogger);
    }

    private static IConfigurationService CreateConfigServiceMock()
    {
        var mock = A.Fake<IConfigurationService>();
        A.CallTo(() => mock.Configuration).Returns(new ClipMateConfiguration());
        return mock;
    }

    [Test]
    public async Task Constructor_ShouldInitializeWithDefaultValues()
    {
        // Arrange & Act
        var viewModel = CreateViewModel();

        // Assert
        await Assert.That(viewModel).IsNotNull();
        await Assert.That(viewModel.Title).IsEqualTo("ClipMate");
        await Assert.That(viewModel.WindowWidth).IsGreaterThan(0);
        await Assert.That(viewModel.WindowHeight).IsGreaterThan(0);
        await Assert.That(viewModel.IsBusy).IsFalse();
        await Assert.That(viewModel.StatusMessage).IsEmpty();
    }

    [Test]
    public async Task WindowWidth_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.WindowWidth))
                propertyChangedRaised = true;
        };

        // Act - set to a DIFFERENT value
        viewModel.WindowWidth = 1500;

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.WindowWidth).IsEqualTo(1500);
    }

    [Test]
    public async Task WindowHeight_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.WindowHeight))
                propertyChangedRaised = true;
        };

        // Act - set to a DIFFERENT value
        viewModel.WindowHeight = 900;

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.WindowHeight).IsEqualTo(900);
    }

    [Test]
    public async Task IsBusy_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.IsBusy))
                propertyChangedRaised = true;
        };

        // Act
        viewModel.IsBusy = true;

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.IsBusy).IsTrue();
    }

    [Test]
    public async Task StatusMessage_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.StatusMessage))
                propertyChangedRaised = true;
        };

        // Act
        viewModel.StatusMessage = "Loading clips...";

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.StatusMessage).IsEqualTo("Loading clips...");
    }

    [Test]
    [Arguments("?", 2, 0, "QuickPick: type 2 more characters of a title.")]
    [Arguments("?j", 1, 0, "QuickPick: type 1 more character of a title.")]
    [Arguments("?jo", 0, 3, "(3) All matches on '?jo' are retrieved and displayed.")]
    public async Task Receive_QuickPickStatus_SaysWhatIsMissingOrFound(string filter, int charactersNeeded, int matches, string expected)
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.Receive(new ShortcutModeStatusMessage(true, filter, matches, charactersNeeded));

        // Assert
        await Assert.That(viewModel.StatusMessage).IsEqualTo(expected);
    }

    [Test]
    public async Task SetStatus_ShouldUpdateStatusMessage()
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.SetStatus("Ready");

        // Assert
        await Assert.That(viewModel.StatusMessage).IsEqualTo("Ready");
    }

    [Test]
    public async Task SetBusy_WithTrue_ShouldSetIsBusyAndShowMessage()
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.SetBusy(true, "Processing...");

        // Assert
        await Assert.That(viewModel.IsBusy).IsTrue();
        await Assert.That(viewModel.StatusMessage).IsEqualTo("Processing...");
    }

    [Test]
    public async Task SetBusy_WithFalse_ShouldClearIsBusyAndMessage()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.SetBusy(true, "Processing...");

        // Act
        viewModel.SetBusy(false);

        // Assert
        await Assert.That(viewModel.IsBusy).IsFalse();
        await Assert.That(viewModel.StatusMessage).IsEmpty();
    }

    [Test]
    public async Task LeftPaneWidth_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.LeftPaneWidth))
                propertyChangedRaised = true;
        };

        // Act - set to a DIFFERENT value
        viewModel.LeftPaneWidth = 300;

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.LeftPaneWidth).IsEqualTo(300);
    }

    [Test]
    public async Task RightPaneWidth_WhenSet_ShouldRaisePropertyChanged()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var propertyChangedRaised = false;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ExplorerWindowViewModel.RightPaneWidth))
                propertyChangedRaised = true;
        };

        // Act
        viewModel.RightPaneWidth = 350;

        // Assert
        await Assert.That(propertyChangedRaised).IsTrue();
        await Assert.That(viewModel.RightPaneWidth).IsEqualTo(350);
    }

    [Test]
    public async Task ShowsThumbnails_Changed_IsSavedOnce()
    {
        // Arrange
        var configurationService = CreateConfigServiceMock();
        var viewModel = CreateViewModel(configurationService: configurationService);
        var changed = new List<string>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? string.Empty);

        // Act
        viewModel.ShowsThumbnails = true;
        viewModel.ShowsThumbnails = true;

        // Assert
        await Assert.That(configurationService.Configuration.Preferences.ExplorerShowsThumbnails).IsTrue();
        await Assert.That(changed).IsEquivalentTo([nameof(ExplorerWindowViewModel.ShowsThumbnails)]);
        A.CallTo(() => configurationService.SaveAsync(A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task InitializeAsync_CalledAgain_LoadsCollectionsOnce()
    {
        // Arrange: startup loads the collections and clips, then the Explorer window asks again when first shown
        var treeBuilder = A.Fake<ICollectionTreeBuilder>();
        var viewModel = CreateViewModel(treeBuilder);

        // Act
        await viewModel.InitializeAsync();
        await viewModel.InitializeAsync();

        // Assert
        A.CallTo(() => treeBuilder.BuildTreeAsync(A<TreeNodeType>._, A<CancellationToken>._)).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task Receive_StatusKeptUntilTheUserSelects_SurvivesTheListLoadingAndItsFirstClipUntilTheUserPicksOne()
    {
        // Arrange: an "All Databases" summary, sent after the tree selected a Search Results node
        var viewModel = CreateViewModel();
        var first = new Clip { Id = Guid.NewGuid(), Title = "Report 1", Type = ClipType.Text };
        var second = new Clip { Id = Guid.NewGuid(), Title = "Report 2", Type = ClipType.Text };

        // Act: the clip list loads and selects its first clip itself
        viewModel.Receive(new StatusUpdateEvent("2 matches in 2 Databases") { KeepUntilUserSelects = true });
        viewModel.PrimaryClipList.Clips.Add(first);
        viewModel.PrimaryClipList.Clips.Add(second);
        viewModel.Receive(new ClipSelectedEvent(first, "db_mine", false));
        var afterLoading = viewModel.StatusMessage;
        viewModel.Receive(new ClipSelectedEvent(second, "db_mine"));

        // Assert
        await Assert.That(afterLoading).IsEqualTo("2 matches in 2 Databases");
        await Assert.That(viewModel.StatusMessage).IsEqualTo("📋Clip Item [Report 2]");
    }

    [Test]
    public async Task ClipListGrowsByAPage_KeepsTheSelectedClipsStatistics()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var selected = new Clip { Id = Guid.NewGuid(), Title = "Report", Type = ClipType.Text, Size = 100 };
        viewModel.PrimaryClipList.Clips.AddRange([selected]);
        viewModel.Receive(new ClipSelectedEvent(selected, "db_mine"));

        // Act
        viewModel.PrimaryClipList.Clips.AddRange([new Clip { Id = Guid.NewGuid(), Title = "Later", Type = ClipType.Text, Size = 4 }]);

        // Assert
        await Assert.That(viewModel.TotalBytes).IsEqualTo(100);
    }
}
