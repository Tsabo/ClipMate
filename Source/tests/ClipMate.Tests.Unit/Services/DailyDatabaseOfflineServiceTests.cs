using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Data.Services;
using ClipMate.Platform;
using FakeItEasy;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClipMate.Tests.Unit.Services;

public class DailyDatabaseOfflineServiceTests
{
    private static readonly DateTime _day = new(2026, 12, 5);
    private readonly ClipMateConfiguration _configuration = new();
    private readonly IWin32IdleDetector _idleDetector = A.Fake<IWin32IdleDetector>();
    private int _closeCount;

    [Test]
    [Arguments("23:59", "00:01", "00:00", false)]
    [Arguments("00:00", "00:01", "00:01", true)]
    [Arguments("00:01", "00:01", "00:02", false)]
    [Arguments("23:59", "00:01", "00:05", true)]
    public async Task HasPassed_WithinTheSameNight(string previous, string timeOfDay, string now, bool expected)
    {
        // Arrange - the clock runs from previous to now, crossing midnight when now is earlier
        var previousTime = _day + TimeSpan.Parse(previous);
        var nowTime = _day + TimeSpan.Parse(now);
        if (nowTime < previousTime)
            nowTime = nowTime.AddDays(1);

        // Act
        var result = DailyDatabaseOfflineService.HasPassed(TimeSpan.Parse(timeOfDay), previousTime, nowTime);

        // Assert
        await Assert.That(result).IsEqualTo(expected);
    }

    [Test]
    public async Task HasPassed_AfterTheComputerSleptForDays_CountsOnce()
    {
        // Act
        var result = DailyDatabaseOfflineService.HasPassed(new TimeSpan(0, 1, 0), _day.AddHours(22), _day.AddDays(3).AddHours(9));

        // Assert
        await Assert.That(result).IsTrue();
    }

    [Test]
    public async Task Check_OfflineTimePasses_ClosesTheDatabases()
    {
        // Arrange
        _configuration.Preferences.SetOfflineDaily = true;
        _configuration.Preferences.SetOfflineDailyAt = new TimeSpan(0, 1, 0);
        A.CallTo(() => _idleDetector.IsIdle(A<TimeSpan>._)).Returns(true);
        var service = CreateService();
        service.Check(_day.AddSeconds(30));

        // Act
        service.Check(_day.AddSeconds(90));

        // Assert
        await Assert.That(_closeCount).IsEqualTo(1);
        await Assert.That(service.IsOffline).IsTrue();
    }

    [Test]
    public async Task Check_Disabled_LeavesTheDatabasesOpen()
    {
        // Arrange
        _configuration.Preferences.SetOfflineDaily = false;
        _configuration.Preferences.SetOfflineDailyAt = new TimeSpan(0, 1, 0);
        var service = CreateService();
        service.Check(_day.AddSeconds(30));

        // Act
        service.Check(_day.AddSeconds(90));

        // Assert
        await Assert.That(_closeCount).IsEqualTo(0);
        await Assert.That(service.IsOffline).IsFalse();
    }

    [Test]
    public async Task Check_UserIsBack_EndsTheOfflineTime()
    {
        // Arrange
        _configuration.Preferences.SetOfflineDaily = true;
        _configuration.Preferences.SetOfflineDailyAt = new TimeSpan(0, 1, 0);
        A.CallTo(() => _idleDetector.IsIdle(A<TimeSpan>._)).Returns(true);
        var service = CreateService();
        service.Check(_day.AddSeconds(30));
        service.Check(_day.AddSeconds(90));

        // Act
        A.CallTo(() => _idleDetector.IsIdle(A<TimeSpan>._)).Returns(false);
        service.Check(_day.AddHours(8));

        // Assert
        await Assert.That(service.IsOffline).IsFalse();
        await Assert.That(_closeCount).IsEqualTo(1);
    }

    private DailyDatabaseOfflineService CreateService()
    {
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(_configuration);

        return new DailyDatabaseOfflineService(configurationService, _idleDetector,
            NullLogger<DailyDatabaseOfflineService>.Instance, () => _closeCount++);
    }
}
