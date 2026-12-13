using ClipMate.Data.Services;

namespace ClipMate.Tests.Unit.Services;

public partial class DatabaseMaintenanceServiceTests
{
    private const long _pageSize = 4096;
    private const long _tenMegabytesOfPages = 10L * 1024 * 1024 / _pageSize;

    [Test]
    [Category("Compaction")]
    public async Task IsWorthCompacting_QuarterOfFileAndOverTenMegabytesFree_IsTrue()
    {
        var freePages = _tenMegabytesOfPages * 2;

        await Assert.That(DatabaseMaintenanceService.IsWorthCompacting(freePages * 4, freePages, _pageSize)).IsTrue();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsWorthCompacting_LessThanQuarterOfFileFree_IsFalse()
    {
        // 50 MB free in a 250 MB file: plenty of bytes, but only a fifth of the file
        var freePages = _tenMegabytesOfPages * 5;

        await Assert.That(DatabaseMaintenanceService.IsWorthCompacting(freePages * 5, freePages, _pageSize)).IsFalse();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsWorthCompacting_UnderTenMegabytesFree_IsFalse()
    {
        // Half of a small file is free, but that is under 10 MB
        var freePages = _tenMegabytesOfPages - 1;

        await Assert.That(DatabaseMaintenanceService.IsWorthCompacting(freePages * 2, freePages, _pageSize)).IsFalse();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsWorthCompacting_EmptyDatabase_IsFalse()
    {
        await Assert.That(DatabaseMaintenanceService.IsWorthCompacting(0, 0, _pageSize)).IsFalse();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsCompactionDue_NeverCompacted_IsTrue()
    {
        await Assert.That(DatabaseMaintenanceService.IsCompactionDue(null, new DateTime(2026, 12, 13))).IsTrue();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsCompactionDue_CompactedSixDaysAgo_IsFalse()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0);

        await Assert.That(DatabaseMaintenanceService.IsCompactionDue(now.AddDays(-6), now)).IsFalse();
    }

    [Test]
    [Category("Compaction")]
    public async Task IsCompactionDue_CompactedSevenDaysAgo_IsTrue()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0);

        await Assert.That(DatabaseMaintenanceService.IsCompactionDue(now.AddDays(-7), now)).IsTrue();
    }
}
