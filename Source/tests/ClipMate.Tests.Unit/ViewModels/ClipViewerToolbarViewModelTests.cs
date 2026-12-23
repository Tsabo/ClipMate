using ClipMate.App.ViewModels;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

public class ClipViewerToolbarViewModelTests
{
    [Test]
    public async Task New_AsksForANewEmptyClip_LikeTheFileMenu()
    {
        // Arrange
        var messenger = new StrongReferenceMessenger();
        var requests = 0;
        messenger.Register<CreateNewClipRequestedEvent>(this, (_, _) => requests++);
        var toolbar = new ClipViewerToolbarViewModel(messenger, NullLogger<ClipViewerToolbarViewModel>.Instance);

        // Act
        toolbar.NewClipCommand.Execute(null);

        // Assert
        await Assert.That(requests).IsEqualTo(1);
    }
}
