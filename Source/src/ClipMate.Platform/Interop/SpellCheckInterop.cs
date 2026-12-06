using System.Runtime.InteropServices;

namespace ClipMate.Platform.Interop;

/// <summary>
/// COM declarations for the Windows Spell Checking API (spellcheck.h, Windows 8 and later), as WPF declares them for its
/// own spell checking. Members are in vtable order; ones ClipMate does not call keep their place with simple types.
/// </summary>
internal static class SpellCheckInterop
{
    /// <summary>CLSID of SpellCheckerFactory.</summary>
    public static readonly Guid SpellCheckerFactoryClsid = new("7AB36653-1796-484B-BDFA-E74F1DB7C1DC");

    public enum CorrectiveAction
    {
        None = 0,
        GetSuggestions = 1,
        Replace = 2,
        Delete = 3,
    }

    [ComImport]
    [Guid("B7C82D61-FBE8-4B47-9B27-6C0D2E0DE0A3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpellingError
    {
        uint StartIndex { get; }

        uint Length { get; }

        CorrectiveAction CorrectiveAction { get; }

        string Replacement
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }
    }

    [ComImport]
    [Guid("803E3BD4-2828-4410-8290-418D1D73C762")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumSpellingError
    {
        /// <summary>The next error, or null (S_FALSE) when there are no more.</summary>
        [return: MarshalAs(UnmanagedType.Interface)]
        ISpellingError? Next();
    }

    [ComImport]
    [Guid("00000101-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumString
    {
        void RemoteNext([In] uint celt, [MarshalAs(UnmanagedType.LPWStr)] out string rgelt, out uint pceltFetched);

        void Skip([In] uint celt);

        void Reset();

        void Clone([MarshalAs(UnmanagedType.Interface)] out IEnumString ppenum);
    }

    [ComImport]
    [Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpellChecker
    {
        string LanguageTag
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }

        [return: MarshalAs(UnmanagedType.Interface)]
        IEnumSpellingError Check([In, MarshalAs(UnmanagedType.LPWStr)] string text);

        [return: MarshalAs(UnmanagedType.Interface)]
        IEnumString Suggest([In, MarshalAs(UnmanagedType.LPWStr)] string word);

        void Add([In, MarshalAs(UnmanagedType.LPWStr)] string word);

        void Ignore([In, MarshalAs(UnmanagedType.LPWStr)] string word);

        void AutoCorrect([In, MarshalAs(UnmanagedType.LPWStr)] string from, [In, MarshalAs(UnmanagedType.LPWStr)] string to);

        byte GetOptionValue([In, MarshalAs(UnmanagedType.LPWStr)] string optionId);

        IEnumString OptionIds
        {
            [return: MarshalAs(UnmanagedType.Interface)]
            get;
        }

        string Id
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }

        string LocalizedName
        {
            [return: MarshalAs(UnmanagedType.LPWStr)]
            get;
        }

        // add_SpellCheckerChanged(ISpellCheckerChangedEventHandler*, DWORD*), not used
        uint add_SpellCheckerChanged([In] IntPtr handler);

        void remove_SpellCheckerChanged([In] uint eventCookie);

        // GetOptionDescription(LPCWSTR, IOptionDescription**), not used
        IntPtr GetOptionDescription([In, MarshalAs(UnmanagedType.LPWStr)] string optionId);

        [return: MarshalAs(UnmanagedType.Interface)]
        IEnumSpellingError ComprehensiveCheck([In, MarshalAs(UnmanagedType.LPWStr)] string text);
    }

    [ComImport]
    [Guid("8E018A9D-2415-4677-BF08-794EA61F94BB")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ISpellCheckerFactory
    {
        IEnumString SupportedLanguages
        {
            [return: MarshalAs(UnmanagedType.Interface)]
            get;
        }

        int IsSupported([In, MarshalAs(UnmanagedType.LPWStr)] string languageTag);

        [return: MarshalAs(UnmanagedType.Interface)]
        ISpellChecker CreateSpellChecker([In, MarshalAs(UnmanagedType.LPWStr)] string languageTag);
    }

    /// <summary>
    /// Reads every string from an IEnumString.
    /// </summary>
    public static List<string> ReadAll(IEnumString? strings)
    {
        var result = new List<string>();
        if (strings == null)
            return result;

        while (true)
        {
            strings.RemoteNext(1, out var item, out var fetched);
            if (fetched == 0)
                break;

            result.Add(item);
        }

        return result;
    }
}
