using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using ClipMate.App.Helpers;
using ClipMate.App.Services;
using DevExpress.Xpf.Grid;
using TUnit.Core.Executors;
using WpfHexaEditor.Core;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Classic is a new window each time it opens, so what outlives it must not keep a closed one, or part of it, in memory.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ReleasedFromMemoryTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task ActiveWindowService_LastWindowClosed_LetsGoOfIt()
    {
        // Arrange
        var service = new ActiveWindowService();

        // Act
        var window = UseWindow(service);

        // Assert
        await Assert.That(IsReleased(window)).IsTrue();
        GC.KeepAlive(service);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task GridControlSelectionSync_GridGone_CollectionLetsGoOfIt()
    {
        // Arrange
        ObservableCollection<string> selectedClips = [];

        // Act
        var grid = ShowSelectionInGrid(selectedClips);

        // Assert
        await Assert.That(IsReleased(grid)).IsTrue();
        GC.KeepAlive(selectedClips);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Caret_WindowClosed_StopsBlinking(bool wasShown)
    {
        // Act
        var caret = CreateCaret(wasShown);

        // Assert
        await Assert.That(IsReleased(caret)).IsTrue();
    }

    // Each in a method of its own, so that no local variable of the test keeps the object
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UseWindow(ActiveWindowService service)
    {
        var window = new Window();
        service.DialogOwner = window;
        window.Close();

        return new WeakReference(window);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowSelectionInGrid(ObservableCollection<string> selectedClips)
    {
        var grid = new GridControl { SelectedItems = new ObservableCollection<object>() };
        GridControlSelectionSync.SetSelectedItems(grid, selectedClips);
        selectedClips.Add("clip");
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        return new WeakReference(grid);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateCaret(bool isShown)
    {
        var caret = new Caret();
        if (!isShown)
            return new WeakReference(caret);

        using var window = new HwndSource(new HwndSourceParameters("Caret", 100, 100) { WindowStyle = 0 });
        window.RootVisual = caret;
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.RootVisual = null;

        return new WeakReference(caret);
    }

    private static bool IsReleased(WeakReference reference)
    {
        for (var i = 0; i < 10 && reference.IsAlive; i++)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        return !reference.IsAlive;
    }
}
