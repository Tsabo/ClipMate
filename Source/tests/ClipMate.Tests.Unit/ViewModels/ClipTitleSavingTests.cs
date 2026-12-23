using ClipMate.App.ViewModels;
using ClipMate.Core.Models;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data;
using ClipMate.Data.Services;
using ClipMate.Tests.Unit.Fakes;
using CommunityToolkit.Mvvm.Messaging;
using FakeItEasy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ClipMate.Tests.Unit.ViewModels;

/// <summary>
/// What Rename and Clip Properties store as the title of a clip, with and without a shortcut.
/// </summary>
public class ClipTitleSavingTests
{
    private const string _databaseKey = "db_titles";
    private const string _oldTitle = "Old title";
    private const string _newTitle = "New title";
    private const string _encryptedTitle = "ZW5jcnlwdGVk";

    private readonly RecordingLogger<ShortcutService> _serviceLogger = new();
    private readonly RecordingLogger<RenameClipDialogViewModel> _dialogLogger = new();
    private SqliteConnection _connection = null!;
    private ShortcutService _shortcuts = null!;

    [Before(Test)]
    public async Task SetupDatabaseAsync()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        await _connection.OpenAsync();
        await using (var context = CreateContext())
            await context.Database.EnsureCreatedAsync();

        var databases = A.Fake<IDatabaseManager>();
        A.CallTo(() => databases.CreateDatabaseContext(_databaseKey)).ReturnsLazily(() => CreateContext());
        _shortcuts = new ShortcutService(databases, _serviceLogger);
    }

    [After(Test)]
    public async Task CloseDatabaseAsync() => await _connection.DisposeAsync();

    [Test]
    [Arguments(null, false)]
    [Arguments(null, true)]
    [Arguments(".test", false)]
    [Arguments(".test", true)]
    public async Task Rename_SavesTheNewTitle_WithOrWithoutAShortcut(string? shortcut, bool encrypted)
    {
        // Arrange
        var clip = await AddClipAsync(encrypted);
        var dialog = await OpenRenameAsync(clip);

        // Act
        dialog.Title = _newTitle;
        dialog.ShortCut = shortcut;
        await dialog.OkCommand.ExecuteAsync(null);

        // Assert
        var stored = await GetStoredAsync(clip.Id);
        await Assert.That(stored.Title).IsEqualTo(_newTitle);
        await Assert.That(stored.CustomTitle).IsTrue();
    }

    [Test]
    public async Task Rename_RemovingTheShortcut_SavesTheNewTitle()
    {
        // Arrange
        var clip = await AddClipAsync(false);
        await _shortcuts.UpdateClipShortcutAsync(_databaseKey, clip.Id, ".test");
        var dialog = await OpenRenameAsync(clip);

        // Act
        dialog.Title = _newTitle;
        dialog.ShortCut = string.Empty;
        await dialog.OkCommand.ExecuteAsync(null);

        // Assert
        await Assert.That((await GetStoredAsync(clip.Id)).Title).IsEqualTo(_newTitle);
        await Assert.That(await _shortcuts.GetByClipIdAsync(_databaseKey, clip.Id)).IsNull();
    }

    [Test]
    [Arguments(null, false)]
    [Arguments(null, true)]
    [Arguments(".test", false)]
    [Arguments(".test", true)]
    public async Task Rename_WithTheTitleUnchanged_LeavesItAlone(string? shortcut, bool encrypted)
    {
        // Arrange
        var clip = await AddClipAsync(encrypted);
        var before = (await GetStoredAsync(clip.Id)).Title;
        var dialog = await OpenRenameAsync(clip);

        // Act
        dialog.ShortCut = shortcut;
        await dialog.OkCommand.ExecuteAsync(null);

        // Assert: still an automatic title, which follows the clip's text
        var stored = await GetStoredAsync(clip.Id);
        await Assert.That(stored.Title).IsEqualTo(before);
        await Assert.That(stored.CustomTitle).IsFalse();
    }

    [Test]
    [Arguments(_oldTitle, false)]
    [Arguments(_newTitle, true)]
    public async Task Properties_MakesTheTitleCustom_OnlyWhenItWasChanged(string title, bool custom)
    {
        // Arrange
        var clip = await AddClipAsync(false);
        var collections = A.Fake<ICollectionService>();
        A.CallTo(() => collections.GetActiveDatabaseKey()).Returns(_databaseKey);
        var configuration = A.Fake<IConfigurationService>();
        A.CallTo(() => configuration.Configuration).Returns(new ClipMateConfiguration());
        var clips = A.Fake<IClipService>();
        A.CallTo(() => clips.GetClipFormatsAsync(A<string>._, A<Guid>._, A<CancellationToken>._)).Returns([]);
        var properties = new ClipPropertiesViewModel(clips, A.Fake<IFolderService>(), collections, _shortcuts, configuration, A.Fake<IMessenger>());
        await properties.LoadClipAsync(clip);

        // Act
        properties.Title = title;
        await properties.OkCommand.ExecuteAsync(null);

        // Assert: the clip in the list agrees, as saving it again would store what it holds
        var stored = await GetStoredAsync(clip.Id);
        await Assert.That(stored.Title).IsEqualTo(title);
        await Assert.That(stored.CustomTitle).IsEqualTo(custom);
        await Assert.That(clip.Title).IsEqualTo(title);
        await Assert.That(clip.CustomTitle).IsEqualTo(custom);
    }

    [Test]
    [Arguments(null)]
    [Arguments(".test")]
    public async Task Rename_OfAnEncryptedClip_LogsItsIdAndNoTitle(string? shortcut)
    {
        // Arrange
        var clip = await AddClipAsync(true);
        var dialog = await OpenRenameAsync(clip);

        // Act
        dialog.Title = _newTitle;
        dialog.ShortCut = shortcut;
        await dialog.OkCommand.ExecuteAsync(null);

        // Assert
        var messages = _serviceLogger.Entries.Concat(_dialogLogger.Entries).Select(p => p.Message).ToList();
        await Assert.That(messages.Any(p => p.Contains(clip.Id.ToString()))).IsTrue();
        await Assert.That(messages.Any(p => p.Contains(_oldTitle) || p.Contains(_newTitle))).IsFalse();
    }

    private ClipMateDbContext CreateContext() => new(new DbContextOptionsBuilder<ClipMateDbContext>().UseSqlite(_connection).Options);

    // The clip as the clip list has it: an encrypted one is unlocked, with its readable title
    private async Task<Clip> AddClipAsync(bool encrypted)
    {
        var clip = new Clip
        {
            Id = Guid.NewGuid(),
            Title = encrypted ? _encryptedTitle : _oldTitle,
            CapturedAt = DateTimeOffset.Now,
            ContentHash = string.Empty,
            Encrypted = encrypted,
        };

        await using var context = CreateContext();
        context.Clips.Add(clip);
        await context.SaveChangesAsync();
        clip.Title = _oldTitle;
        clip.IsDecrypted = encrypted;

        return clip;
    }

    private async Task<RenameClipDialogViewModel> OpenRenameAsync(Clip clip)
    {
        var dialog = new RenameClipDialogViewModel(_shortcuts, A.Fake<IMessenger>(), _dialogLogger);
        await dialog.InitializeAsync(clip.Id, _databaseKey, clip.DisplayTitle, null);

        return dialog;
    }

    private async Task<Clip> GetStoredAsync(Guid clipId)
    {
        await using var context = CreateContext();
        return await context.Clips.AsNoTracking().FirstAsync(p => p.Id == clipId);
    }
}
