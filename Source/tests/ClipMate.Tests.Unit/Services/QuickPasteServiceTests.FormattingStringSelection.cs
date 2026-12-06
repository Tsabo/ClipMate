using ClipMate.Core.Events;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Services;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Services;

public partial class QuickPasteServiceTests
{
    [Test]
    public async Task SelectFormattingString_AnotherOne_SelectsItAndTellsTheToolbar()
    {
        // Arrange
        var (service, received) = CreateServiceWithRealMessenger();
        var excel = _testConfiguration.Preferences.QuickPasteFormattingStrings[1];

        // Act
        service.SelectFormattingString(excel);

        // Assert
        await Assert.That(service.GetSelectedFormattingString()).IsSameReferenceAs(excel);
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].FormattingString).IsSameReferenceAs(excel);
    }

    [Test]
    public async Task SelectFormattingString_TheSelectedOne_SendsNothing()
    {
        // Arrange - the default (TitleTrigger "*") is selected to start with
        var (service, received) = CreateServiceWithRealMessenger();
        var selected = service.GetSelectedFormattingString();

        // Act
        service.SelectFormattingString(selected);

        // Assert
        await Assert.That(received).IsEmpty();
    }

    [Test]
    public async Task QuickPasteSettingsChanged_TellsTheToolbarWhichOneIsSelected()
    {
        // Arrange
        var (service, received) = CreateServiceWithRealMessenger(out var messenger);

        // Act
        messenger.Send(new QuickPasteConfigurationChangedEvent());

        // Assert
        await Assert.That(received.Count).IsEqualTo(1);
        await Assert.That(received[0].FormattingString).IsSameReferenceAs(service.GetSelectedFormattingString());
    }

    private (QuickPasteService Service, List<QuickPasteFormattingStringSelectedEvent> Received) CreateServiceWithRealMessenger() =>
        CreateServiceWithRealMessenger(out _);

    private (QuickPasteService Service, List<QuickPasteFormattingStringSelectedEvent> Received) CreateServiceWithRealMessenger(
        out IMessenger messenger)
    {
        // Sets up the test configuration and fakes
        _ = CreateService();

        messenger = new StrongReferenceMessenger();
        var received = new List<QuickPasteFormattingStringSelectedEvent>();
        messenger.Register<QuickPasteFormattingStringSelectedEvent>(received, (list, message) => list.Add(message));

        var service = new QuickPasteService(
            _mockWin32,
            CreateMockPasteTarget(),
            _mockCurrentClipWriter,
            A.Fake<IDatabases>(),
            _mockConfigurationService,
            messenger,
            _mockMacroExecutionService,
            _mockTemplateService,
            _mockDialogService,
            _mockLogger);

        return (service, received);
    }
}
