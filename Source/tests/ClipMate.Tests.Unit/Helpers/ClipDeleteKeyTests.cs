using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using ClipMate.App.Helpers;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// The Delete key deletes clips only when it doesn't come from text being edited (issue #65).
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ClipDeleteKeyTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsFromTextEditor_HostedWindow_IsTrue()
    {
        // Arrange: the Monaco editor is a WebView2, which is a hosted window
        var host = new FakeHwndHost();
        _ = new StackPanel { Children = { host } };

        // Act & Assert
        await Assert.That(ClipDeleteKey.IsFromTextEditor(host)).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsFromTextEditor_InsideAHostedWindow_IsTrue()
    {
        // Arrange
        var inner = new Border();
        var host = new FakeHwndHost();
        host.AddChild(inner);

        // Act & Assert
        await Assert.That(ClipDeleteKey.IsFromTextEditor(inner)).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsFromTextEditor_TextBoxAndPasswordBox_AreTrue()
    {
        // Act & Assert
        await Assert.That(ClipDeleteKey.IsFromTextEditor(new TextBox())).IsTrue();
        await Assert.That(ClipDeleteKey.IsFromTextEditor(new RichTextBox())).IsTrue();
        await Assert.That(ClipDeleteKey.IsFromTextEditor(new PasswordBox())).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task IsFromTextEditor_ClipListAndOtherControls_IsFalse()
    {
        // Arrange
        var button = new Button();
        _ = new StackPanel { Children = { button } };

        // Act & Assert
        await Assert.That(ClipDeleteKey.IsFromTextEditor(button)).IsFalse();
        await Assert.That(ClipDeleteKey.IsFromTextEditor(null)).IsFalse();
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
