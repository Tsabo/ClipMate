using ClipMate.Platform.Services;
using FakeItEasy;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Tests for <see cref="StartupManager" />. Each uses a registry key of its own, never the one Windows starts programs from,
/// so running them can't change whether the developer's ClipMate starts with Windows.
/// </summary>
public class StartupManagerTests
{
    private const string _valueName = "ClipMate";

    private readonly string _keyPath = $@"Software\ClipMate.Tests.Unit.{Guid.NewGuid():N}";

    [Before(Test)]
    public void CreateKey() => Registry.CurrentUser.CreateSubKey(_keyPath).Dispose();

    [After(Test)]
    public void DeleteKey() => Registry.CurrentUser.DeleteSubKeyTree(_keyPath, false);

    [Test]
    public async Task Constructor_WithNullLogger_ThrowsArgumentNullException()
    {
        await Assert.That(() => new StartupManager(null!, _keyPath))
            .Throws<ArgumentNullException>();
    }

    [Test]
    public async Task IsEnabledAsync_WithoutEntry_ReturnsFalse()
    {
        var result = await CreateManager().IsEnabledAsync();

        await Assert.That(result).IsEqualTo((true, false, (string?)null));
    }

    [Test]
    public async Task EnableAsync_WritesQuotedPathOfThisProgram()
    {
        var manager = CreateManager();

        var result = await manager.EnableAsync();

        await Assert.That(result).IsEqualTo((true, (string?)null));
        await Assert.That(ReadEntry()).IsEqualTo($"\"{Environment.ProcessPath}\"");
        await Assert.That((await manager.IsEnabledAsync()).isEnabled).IsTrue();
    }

    [Test]
    public async Task DisableAsync_RemovesOnlyClipMatesEntry()
    {
        var manager = CreateManager();
        await manager.EnableAsync();
        using (var key = Registry.CurrentUser.OpenSubKey(_keyPath, true)!)
            key.SetValue("Another program", "other.exe");

        var result = await manager.DisableAsync();

        await Assert.That(result).IsEqualTo((true, (string?)null));
        await Assert.That(ReadEntry()).IsNull();
        await Assert.That(ReadEntry("Another program")).IsEqualTo("other.exe");
        await Assert.That((await manager.IsEnabledAsync()).isEnabled).IsFalse();
    }

    [Test]
    public async Task DisableAsync_WithoutEntry_Succeeds()
    {
        var result = await CreateManager().DisableAsync();

        await Assert.That(result).IsEqualTo((true, (string?)null));
    }

    [Test]
    public async Task MissingKey_ReportsFailure()
    {
        DeleteKey();
        var manager = CreateManager();

        await Assert.That((await manager.IsEnabledAsync()).success).IsFalse();
        await Assert.That((await manager.EnableAsync()).success).IsFalse();
        await Assert.That((await manager.DisableAsync()).success).IsFalse();
    }

    private StartupManager CreateManager() => new(A.Fake<ILogger<StartupManager>>(), _keyPath);

    private string? ReadEntry(string name = _valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        return key?.GetValue(name) as string;
    }
}
