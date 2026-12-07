using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ClipMate.App.Helpers;
using TUnit.Core.Executors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// Esc puts the Classic and Explorer windows away, as in ClipMate 7, unless something else used the key (issue #75).
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class WindowEscapeKeyTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Handle_PlainEscape_HidesWindowAndHandlesKey()
    {
        // Arrange
        var hidden = false;
        var e = KeyDown(Key.Escape, new Button());

        // Act
        var result = WindowEscapeKey.Handle(e, () => hidden = true);

        // Assert
        await Assert.That(result).IsTrue();
        await Assert.That(hidden).IsTrue();
        await Assert.That(e.Handled).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Handle_KeyAlreadyHandled_LeavesWindow()
    {
        // Arrange: shortcut mode, an in-place edit or a dropdown used the Esc
        var hidden = false;
        var e = KeyDown(Key.Escape, new Button());
        e.Handled = true;

        // Act
        var result = WindowEscapeKey.Handle(e, () => hidden = true);

        // Assert
        await Assert.That(result).IsFalse();
        await Assert.That(hidden).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Handle_OtherKey_LeavesWindow()
    {
        // Arrange
        var hidden = false;
        var e = KeyDown(Key.Enter, new Button());

        // Act
        var result = WindowEscapeKey.Handle(e, () => hidden = true);

        // Assert
        await Assert.That(result).IsFalse();
        await Assert.That(hidden).IsFalse();
        await Assert.That(e.Handled).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Handle_EscapeFromHostedWindow_LeavesItForTheEditor()
    {
        // Arrange: the clip editor is a WebView2, whose find box and suggestions close on Esc
        var hidden = false;
        var e = KeyDown(Key.Escape, new FakeHwndHost());

        // Act
        var result = WindowEscapeKey.Handle(e, () => hidden = true);

        // Assert
        await Assert.That(result).IsFalse();
        await Assert.That(hidden).IsFalse();
        await Assert.That(e.Handled).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsFromHostedWindow_InsideAHostedWindow_IsTrue()
    {
        // Arrange
        var inner = new Border();
        var host = new FakeHwndHost();
        host.AddChild(inner);

        // Act & Assert
        await Assert.That(WindowEscapeKey.IsFromHostedWindow(inner)).IsTrue();
        await Assert.That(WindowEscapeKey.IsFromHostedWindow(new TextBox())).IsFalse();
        await Assert.That(WindowEscapeKey.IsFromHostedWindow(null)).IsFalse();
    }

    private static KeyEventArgs KeyDown(Key key, object source) =>
        new(Keyboard.PrimaryDevice, new FakePresentationSource(), 0, key)
        {
            RoutedEvent = Keyboard.KeyDownEvent,
            Source = source,
        };

    /// <summary>
    /// A presentation source with no window, enough to build key events.
    /// </summary>
    private sealed class FakePresentationSource : System.Windows.PresentationSource
    {
        public override Visual? RootVisual { get; set; }

        public override bool IsDisposed => false;

        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }

    /// <summary>
    /// A hosted window that never creates its window, standing in for WebView2.
    /// </summary>
    private sealed class FakeHwndHost : HwndHost
    {
        public void AddChild(object child) => AddLogicalChild(child);

        protected override HandleRef BuildWindowCore(HandleRef hwndParent) => new(this, IntPtr.Zero);

        protected override void DestroyWindowCore(HandleRef hwnd)
        {
        }
    }
}
