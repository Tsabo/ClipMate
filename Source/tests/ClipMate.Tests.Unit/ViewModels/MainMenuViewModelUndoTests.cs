using ClipMate.App.Services;
using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// When Edit > Undo is offered.
/// </summary>
public class MainMenuViewModelUndoTests : TestFixtureBase
{
    private readonly Clip _clip = new() { Id = Guid.NewGuid(), Title = "Changed" };
    private readonly IMessenger _messenger = A.Fake<IMessenger>();
    private readonly UndoService _undo = new();
    private ClipListViewModel _clipList = null!;
    private MainMenuViewModel _menu = null!;

    [Before(Test)]
    public void Setup()
    {
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(new ClipMateConfiguration());
        var serviceProvider = A.Fake<IServiceProvider>();
        A.CallTo(() => serviceProvider.GetService(typeof(IConfigurationService))).Returns(configurationService);

        _clipList = new ClipListViewModel(A.Fake<ICollectionService>(), A.Fake<IFolderService>(), A.Fake<IClipService>(), A.Fake<ICurrentClipWriter>(),
            A.Fake<IQuickPasteService>(), new PowerPasteStatus(), A.Fake<IDatabases>(), A.Fake<IRemoteDatabaseService>(), A.Fake<IMessenger>(),
            A.Fake<ILogger<ClipListViewModel>>());

        _clipList.CurrentDatabaseKey = "db";

        _menu = new MainMenuViewModel(_messenger, _undo, A.Fake<IClipViewerWindowManager>(), A.Fake<IClipboardService>(), A.Fake<IAppendMode>(),
            A.Fake<IPowerPaste>(), A.Fake<IQuickPasteService>(), A.Fake<IPasteTarget>(), A.Fake<IPasteTargetTracker>(), serviceProvider, new ClipLists(_clipList, _messenger));
    }

    [After(Test)]
    public void Cleanup()
    {
        _menu.Dispose();
        _clipList.Dispose();
    }

    [Test]
    public async Task Undo_IsOfferedOnlyWhileTheChangedClipIsSelected()
    {
        // Arrange
        _clipList.SelectedClip = _clip;
        await Assert.That(_menu.UndoCommand.CanExecute(null)).IsFalse();

        // Act & Assert
        _undo.Record(new UndoableTextChange("db", [new ClipTextChange(_clip.Id, "before", null, null)]));
        await Assert.That(_menu.UndoCommand.CanExecute(null)).IsTrue();

        _clipList.SelectedClip = new Clip { Id = Guid.NewGuid() };
        await Assert.That(_menu.UndoCommand.CanExecute(null)).IsFalse();

        _clipList.SelectedClip = _clip;
        await Assert.That(_menu.UndoCommand.CanExecute(null)).IsTrue();
    }

    [Test]
    public async Task Undo_IsRefreshed_WhenAChangeIsRecordedAndWhenTheSelectionChanges()
    {
        // Arrange
        var refreshed = 0;
        _menu.UndoCommand.CanExecuteChanged += (_, _) => refreshed++;

        // Act
        _undo.Record(new UndoableTextChange("db", [new ClipTextChange(_clip.Id, "before", null, null)]));
        _clipList.SelectedClip = _clip;

        // Assert
        await Assert.That(refreshed).IsEqualTo(2);
    }
}
