using ClipMate.App.Services;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.Services;

public sealed class ExplorerWindowCoordinatorTests : IDisposable
{
    private readonly ExplorerWindowCoordinator _coordinator;
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly IExplorerWindow _window = A.Fake<IExplorerWindow>();
    private int _requests;

    public ExplorerWindowCoordinatorTests()
    {
        _coordinator = new ExplorerWindowCoordinator(() =>
        {
            _requests++;
            return _window;
        }, _messenger, NullLogger<ExplorerWindowCoordinator>.Instance);
    }

    public void Dispose() => _coordinator.Dispose();

    [Test]
    public async Task ShowRequested_NothingLoadedOrShownAtStartup_CreatesAndShowsExplorer()
    {
        // Arrange - Load Explorer at startup is off, so no window exists yet
        _coordinator.Start(show: false, prepare: false);
        await Assert.That(_requests).IsEqualTo(0);

        // Act
        _messenger.Send(new ShowExplorerWindowEvent());

        // Assert
        await Assert.That(_requests).IsEqualTo(1);
        A.CallTo(() => _window.ShowAsBefore()).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task ShowRequested_WhileStarting_ShowsExplorerOnceStartupIsDone()
    {
        // Arrange - the hotkey is pressed twice before the databases are open
        _messenger.Send(new ShowExplorerWindowEvent());
        _messenger.Send(new ShowExplorerWindowEvent());
        await Assert.That(_requests).IsEqualTo(0);

        // Act
        _coordinator.Start(show: false, prepare: true);

        // Assert
        A.CallTo(() => _window.ShowAsBefore()).MustHaveHappenedOnceExactly();
        A.CallTo(() => _window.Prepare()).MustNotHaveHappened();
    }

    [Test]
    public void Start_ExplorerIsTheInitialWindow_ShowsItOnceWithoutPreparing()
    {
        // Arrange - also asked for while starting
        _messenger.Send(new ShowExplorerWindowEvent());

        // Act
        _coordinator.Start(show: true, prepare: true);

        // Assert
        A.CallTo(() => _window.ShowAsBefore()).MustHaveHappenedOnceExactly();
        A.CallTo(() => _window.Prepare()).MustNotHaveHappened();
    }

    [Test]
    public void Start_ExplorerIsLoadedButNotShown_PreparesItWithoutShowing()
    {
        // Act
        _coordinator.Start(show: false, prepare: true);

        // Assert
        A.CallTo(() => _window.Prepare()).MustHaveHappenedOnceExactly();
        A.CallTo(() => _window.ShowAsBefore()).MustNotHaveHappened();
    }

    [Test]
    public void ShowRequested_PreparingFailed_StillShowsExplorer()
    {
        // Arrange
        A.CallTo(() => _window.Prepare()).Throws<InvalidOperationException>();
        _coordinator.Start(show: false, prepare: true);

        // Act
        _messenger.Send(new ShowExplorerWindowEvent());

        // Assert
        A.CallTo(() => _window.ShowAsBefore()).MustHaveHappenedOnceExactly();
    }

    [Test]
    public async Task Start_ExplorerCannotBeShown_ReportsItToStartup()
    {
        // Arrange
        A.CallTo(() => _window.ShowAsBefore()).Throws<InvalidOperationException>();

        // Act & Assert
        await Assert.That(() => _coordinator.Start(show: true, prepare: false)).Throws<InvalidOperationException>();
    }
}
