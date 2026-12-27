using ClipMate.App.Services;
using ClipMate.Core.Events;
using CommunityToolkit.Mvvm.Messaging;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Each recipient of <see cref="ShowSearchWindowEvent" /> opens a search window, one after the other.
/// </summary>
public class SearchWindowRecipientTests
{
    [Test]
    public async Task ShowSearchWindowEvent_HasOneRecipient()
    {
        // Act
        var recipients = typeof(ClipOperationsCoordinator).Assembly.GetTypes()
            .Where(p => p.IsAssignableTo(typeof(IRecipient<ShowSearchWindowEvent>)))
            .ToList();

        // Assert
        await Assert.That(recipients).IsEquivalentTo([typeof(ClipOperationsCoordinator)]);
    }
}
