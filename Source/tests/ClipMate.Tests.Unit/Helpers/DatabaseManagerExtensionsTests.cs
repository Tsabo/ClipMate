using ClipMate.App.Helpers;
using ClipMate.Core.Models.Configuration;
using ClipMate.Data.Services;
using FakeItEasy;

namespace ClipMate.Tests.Unit.Helpers;

public class DatabaseManagerExtensionsTests
{
    private readonly DatabaseConfiguration _database = new() { Name = "Work", FilePath = @"D:\Clips\work.db" };
    private readonly IDatabaseManager _databaseManager = A.Fake<IDatabaseManager>();

    private ClipMateConfiguration Configuration => new() { Databases = new Dictionary<string, DatabaseConfiguration> { ["work"] = _database } };

    [Test]
    public async Task OpenDatabase_IsClosedForTheWorkAndOpenedAgainEvenWhenItFails()
    {
        A.CallTo(() => _databaseManager.GetLoadedDatabases()).Returns([_database]);
        var work = A.Fake<Func<Task>>();
        A.CallTo(() => work()).ThrowsAsync(new InvalidDataException());

        await Assert.That(async () => await _databaseManager.WhileClosedAsync(Configuration, _database, work)).Throws<InvalidDataException>();

        A.CallTo(() => _databaseManager.UnloadDatabase("work")).MustHaveHappenedOnceExactly()
            .Then(A.CallTo(() => work()).MustHaveHappenedOnceExactly())
            .Then(A.CallTo(() => _databaseManager.LoadDatabaseAsync("work", A<CancellationToken>._)).MustHaveHappenedOnceExactly());
    }

    [Test]
    public async Task ClosedDatabase_StaysClosed()
    {
        A.CallTo(() => _databaseManager.GetLoadedDatabases()).Returns([]);
        var worked = false;

        await _databaseManager.WhileClosedAsync(Configuration, _database, () =>
        {
            worked = true;
            return Task.CompletedTask;
        });

        await Assert.That(worked).IsTrue();
        A.CallTo(() => _databaseManager.LoadDatabaseAsync(A<string>._, A<CancellationToken>._)).MustNotHaveHappened();
    }
}
