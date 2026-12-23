using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Networking;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using ClipMate.Tests.Unit.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

public class ClipViewerViewModelTests
{
    [Test]
    public async Task LoadClipCommand_RemoteClip_ReadsItFromThePeerWithoutOpeningALocalDatabase()
    {
        // Arrange
        var databaseManager = A.Fake<IDatabaseManager>();
        var databases = new FakeDatabases();
        var remote = databases.AddRemote(new RemoteDatabase(new RemoteDatabaseAddress(DeviceId.FromCertificateBytes([3]), Guid.NewGuid()), "Notes", "DESKTOP",
            PeerConnectionStatus.Online, null));
        var key = remote.Key;
        var clip = new Clip { Id = Guid.NewGuid(), Title = "Remote note", CapturedAt = DateTimeOffset.Now };
        remote.WithContent(new ClipContent(clip, [], [], [], [], []));
        var viewModel = new ClipViewerViewModel(databaseManager, databases, A.Fake<IClipService>(), new StrongReferenceMessenger(), NullLogger<ClipViewerViewModel>.Instance);

        // Act
        await viewModel.LoadClipCommand.ExecuteAsync((clip.Id, key));

        // Assert
        await Assert.That(viewModel.CurrentClip).IsSameReferenceAs(clip);
        A.CallTo(databaseManager).MustNotHaveHappened();
    }

    [Test]
    public async Task ClipLocked_WindowTitleDropsTheDecryptedTitle()
    {
        // Arrange - an unlocked clip is shown
        var databases = new FakeDatabases();
        var remote = databases.AddRemote(new RemoteDatabase(new RemoteDatabaseAddress(DeviceId.FromCertificateBytes([3]), Guid.NewGuid()), "Notes", "DESKTOP",
            PeerConnectionStatus.Online, null));
        var clip = new Clip { Id = Guid.NewGuid(), Title = "ciphertext", Encrypted = true };
        remote.WithContent(new ClipContent(clip, [], [], [], [], []));
        var isUnlocked = true;
        var clipService = A.Fake<IClipService>();
        A.CallTo(() => clipService.ShowLockState(A<IEnumerable<Clip>>._)).Invokes((IEnumerable<Clip> clips) =>
        {
            if (isUnlocked)
                clips.Single().ShowUnlocked("Bank PIN");
            else
                clips.Single().ShowLocked();
        });
        var messenger = new StrongReferenceMessenger();
        var viewModel = new ClipViewerViewModel(A.Fake<IDatabaseManager>(), databases, clipService, messenger, NullLogger<ClipViewerViewModel>.Instance);
        await viewModel.LoadClipCommand.ExecuteAsync((clip.Id, remote.Key));
        await Assert.That(viewModel.WindowTitle).Contains("Bank PIN");

        // Act
        isUnlocked = false;
        messenger.Send(new ClipCacheExpiredMessage(clip.Id));

        // Assert
        await Assert.That(viewModel.WindowTitle).DoesNotContain("Bank PIN");
        await Assert.That(viewModel.WindowTitle).DoesNotContain("ciphertext");
    }
}
