using ClipMate.Core.Helpers;
using ClipMate.Core.Models.Configuration;
using Microsoft.Extensions.Logging;
using Tomlyn;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Tests that the shared Tomlyn options keep the on-disk format compatible with existing config files.
/// </summary>
public class TomlSerializationTests
{
    [Test]
    public async Task Serialize_WritesSnakeCaseKeysAndEnumNames()
    {
        // Act
        var toml = TomlSerializer.Serialize(new ClipMateConfiguration(), TomlSerialization.Options);

        // Assert
        await Assert.That(toml).Contains("[preferences]");
        await Assert.That(toml).Contains("log_level = \"Information\"");
        await Assert.That(toml).Contains("tray_icon_left_click_action = \"ShowExplorerWindow\"");
    }

    [Test]
    public async Task Deserialize_RemovedPowerPasteHideSetting_IsIgnored()
    {
        // Arrange - written by 1.2.0-beta.1, before PowerPaste Shield took over what the setting did
        const string toml = "[preferences]\npower_paste_shield = false\npower_paste_hide_from_other_programs = true\n";

        // Act
        var configuration = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert - the rest of the file still loads
        await Assert.That(configuration.Preferences.PowerPasteShield).IsFalse();
    }

    [Test]
    public async Task Deserialize_RemovedClassicStayOnTop_IsIgnoredAndClassicIsNormal()
    {
        // Arrange - written before View > Visibility, when Classic was always on top
        const string toml = "[preferences]\nclassic_stay_on_top = true\n";

        // Act
        var configuration = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert - ClipMate 7's defaults
        await Assert.That(configuration.Preferences.ClassicVisibility.Mode).IsEqualTo(WindowVisibility.Normal);
        await Assert.That(configuration.Preferences.ClassicHotkeyVisibility.Mode).IsEqualTo(WindowVisibility.AutoHide);
    }

    [Test]
    public async Task Deserialize_RemovedTaskbarIconClickSetting_IsIgnored()
    {
        // Arrange - it never did anything: Windows decides what a click on a taskbar button does
        const string toml = "[preferences]\ntaskbar_icon_left_click_action = \"ShowClassWindow\"\nmousewheel_selects_clip = true\n";

        // Act
        var configuration = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert - the rest of the file still loads
        await Assert.That(configuration.Preferences.MousewheelSelectsClip).IsTrue();
    }

    [Test]
    public async Task Deserialize_RemovedEncryptionAndDatabaseSettings_AreIgnored()
    {
        // Arrange - written when these could be set, though nothing read them
        const string toml = """
                            [preferences]
                            html_use_pictures_from_cache = true
                            [databases.db_1]
                            name = "My Clips"
                            temp_file_location = "SystemTmp"
                            purge_days = 9
                            [encryption]
                            pbkdf_iterations = 100000
                            default_key_retention_minutes = 15
                            """;

        // Act
        var configuration = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert - the rest of the file still loads
        await Assert.That(configuration.Encryption.DefaultKeyRetentionMinutes).IsEqualTo(15);
        await Assert.That(configuration.Databases["db_1"].PurgeDays).IsEqualTo(9);
    }

    [Test]
    public async Task WindowVisibility_RoundTrips()
    {
        // Arrange
        var config = new ClipMateConfiguration();
        config.Preferences.ExplorerVisibility.Mode = WindowVisibility.AlwaysOnTop;
        config.Preferences.ExplorerVisibility.Alpha = 120;
        config.Preferences.QuickPasteGoBack = true;

        // Act
        var toml = TomlSerializer.Serialize(config, TomlSerialization.Options);
        var roundTripped = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert
        await Assert.That(toml).Contains("[preferences.explorer_visibility]");
        await Assert.That(toml).Contains("mode = \"AlwaysOnTop\"");
        await Assert.That(roundTripped.Preferences.ExplorerVisibility.Mode).IsEqualTo(WindowVisibility.AlwaysOnTop);
        await Assert.That(roundTripped.Preferences.ExplorerVisibility.Alpha).IsEqualTo(120);
        await Assert.That(roundTripped.Preferences.ClassicHotkeyVisibility.Mode).IsEqualTo(WindowVisibility.AutoHide);
        await Assert.That(roundTripped.Preferences.QuickPasteGoBack).IsTrue();
    }

    [Test]
    public async Task Deserialize_ReadsEnumFromIntegerOrName()
    {
        // Act
        var fromInteger = TomlSerializer.Deserialize<ClipMateConfiguration>("[preferences]\nlog_level = 3\n", TomlSerialization.Options)!;
        var fromName = TomlSerializer.Deserialize<ClipMateConfiguration>("[preferences]\nlog_level = \"Debug\"\n", TomlSerialization.Options)!;

        // Assert
        await Assert.That(fromInteger.Preferences.LogLevel).IsEqualTo(LogLevel.Warning);
        await Assert.That(fromName.Preferences.LogLevel).IsEqualTo(LogLevel.Debug);
    }

    [Test]
    public async Task Deserialize_InvalidEnumName_ThrowsTomlException()
    {
        // Act & Assert
        await Assert.That(() => TomlSerializer.Deserialize<ClipMateConfiguration>("[preferences]\nlog_level = \"Bogus\"\n", TomlSerialization.Options))
            .Throws<TomlException>();
    }

    [Test]
    public async Task Deserialize_IgnoresUnknownKeys()
    {
        // Act
        var config = TomlSerializer.Deserialize<ClipMateConfiguration>("version = 1\nremoved_setting = true\n", TomlSerialization.Options)!;

        // Assert
        await Assert.That(config.Version).IsEqualTo(1);
    }

    [Test]
    [Arguments(DateTimeKind.Unspecified)]
    [Arguments(DateTimeKind.Local)]
    [Arguments(DateTimeKind.Utc)]
    public async Task Serialize_DateTime_WritesLocalDateTimeWithMilliseconds(DateTimeKind kind)
    {
        // Arrange
        var config = new ClipMateConfiguration();
        config.Export.DateLastExport = new DateTime(2026, 10, 1, 0, 15, 0, 316, kind);

        // Act
        var toml = TomlSerializer.Serialize(config, TomlSerialization.Options);
        var roundTripped = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert
        await Assert.That(toml).Contains("date_last_export = 2026-10-01T00:15:00.316\n");
        await Assert.That(roundTripped.Export.DateLastExport).IsEqualTo(new DateTime(2026, 10, 1, 0, 15, 0, 316));
    }

    [Test]
    public async Task Deserialize_ReplacesDefaultCollectionsInsteadOfAppending()
    {
        // Arrange
        var defaults = new ClipMateConfiguration();
        var toml = TomlSerializer.Serialize(defaults, TomlSerialization.Options);

        // Act
        var roundTripped = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert
        await Assert.That(roundTripped.Preferences.QuickPasteFormattingStrings.Count)
            .IsEqualTo(defaults.Preferences.QuickPasteFormattingStrings.Count);
    }

    [Test]
    public async Task Networking_DefaultsToOffWithComputerNameAndRoundTrips()
    {
        // Arrange
        var defaults = new ClipMateConfiguration();
        var changed = new ClipMateConfiguration { Networking = { Enabled = true, Port = 50123, DeviceName = "Office PC" } };

        // Act
        var toml = TomlSerializer.Serialize(changed, TomlSerialization.Options);
        var roundTripped = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;

        // Assert
        await Assert.That(defaults.Networking.Enabled).IsFalse();
        await Assert.That(defaults.Networking.DeviceName).IsEqualTo(Environment.MachineName);
        await Assert.That(defaults.Networking.Port).IsEqualTo(NetworkingConfiguration.DefaultPort);
        await Assert.That(toml).Contains("[networking]");
        await Assert.That(roundTripped.Networking.Enabled).IsTrue();
        await Assert.That(roundTripped.Networking.Port).IsEqualTo(50123);
        await Assert.That(roundTripped.Networking.DeviceName).IsEqualTo("Office PC");
    }

    [Test]
    public async Task Deserialize_OldSingleItemPerPage_IsReadButNeverWritten()
    {
        // Arrange - written before the print reports, version 5
        const string toml = "[print]\nsingle_item_per_page = true\n";

        // Act
        var configuration = TomlSerializer.Deserialize<ClipMateConfiguration>(toml, TomlSerialization.Options)!;
        var written = TomlSerializer.Serialize(configuration, TomlSerialization.Options);

        // Assert
        await Assert.That(configuration.Print.LegacySingleItemPerPage).IsTrue();
        await Assert.That(written).DoesNotContain("single_item_per_page");
    }
}
