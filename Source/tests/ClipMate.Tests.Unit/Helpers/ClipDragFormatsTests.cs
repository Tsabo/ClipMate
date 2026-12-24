using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using ClipMate.App.Helpers;
using ClipMate.Core.Models;
using TUnit.Core.Executors;
using DataObject = System.Windows.DataObject;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// What another program gets from a drag, read through COM as it reads it.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ClipDragFormatsTests
{
    private const uint _unicodeText = 13;
    private const uint _files = 15;

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task AddTo_TextFormat_GivesOtherProgramsItsBytes()
    {
        // Arrange
        var bytes = Encoding.Unicode.GetBytes("Hello, wörld\0");
        var data = new DataObject();

        // Act
        ClipDragFormats.AddTo(data, [new ClipboardFormatData(_unicodeText, bytes)]);
        var read = ReadThroughCom(data, _unicodeText);

        // Assert
        await Assert.That(read.Take(bytes.Length)).IsEquivalentTo(bytes);
        await Assert.That(ClipDragFormats.HasFiles(data)).IsFalse();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task HasFiles_FileList_IsTrue()
    {
        // Arrange
        var data = new DataObject();

        // Act
        ClipDragFormats.AddTo(data, [new ClipboardFormatData(_files, new byte[24])]);

        // Assert
        await Assert.That(ClipDragFormats.HasFiles(data)).IsTrue();
    }

    private static byte[] ReadThroughCom(DataObject data, uint formatId)
    {
        var format = new FORMATETC { cfFormat = (short)formatId, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL };
        ((IDataObject)data).GetData(ref format, out var medium);
        var size = (int)GlobalSize(medium.unionmember);
        var bytes = new byte[size];
        Marshal.Copy(GlobalLock(medium.unionmember), bytes, 0, size);
        GlobalUnlock(medium.unionmember);
        Marshal.FreeHGlobal(medium.unionmember);
        return bytes;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint handle);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint handle);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalSize(nint handle);
}
