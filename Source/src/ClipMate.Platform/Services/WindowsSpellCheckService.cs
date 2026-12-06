using System.Globalization;
using System.Runtime.InteropServices;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Interop;
using Microsoft.Extensions.Logging;

namespace ClipMate.Platform.Services;

/// <summary>
/// <see cref="ISpellCheckService" /> using the Windows Spell Checking API, the spell checker WPF and Windows' own text
/// boxes use. It checks in the first of the user's Windows languages that Windows has a dictionary for, otherwise in English. Nothing is
/// bundled: languages are the ones installed in Windows, and Add to Dictionary uses Windows' custom dictionary.
/// </summary>
/// <remarks>Created on first use and retried after a failure; use it from the UI thread.</remarks>
public sealed class WindowsSpellCheckService : ISpellCheckService
{
    private readonly ILogger<WindowsSpellCheckService> _logger;
    private SpellCheckInterop.ISpellChecker? _checker;

    public WindowsSpellCheckService(ILogger<WindowsSpellCheckService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public bool IsAvailable => GetChecker() != null;

    /// <inheritdoc />
    public string? LanguageTag => GetChecker()?.LanguageTag;

    /// <inheritdoc />
    public string? UnavailableReason { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<SpellingError> Check(string text)
    {
        var checker = GetChecker();
        if (checker == null || string.IsNullOrEmpty(text))
            return [];

        var errors = new List<SpellingError>();
        var found = checker.Check(text);
        while (found.Next() is { } error)
        {
            var start = (int)error.StartIndex;
            var length = (int)error.Length;
            if (start < 0 || length <= 0 || start + length > text.Length)
                continue;

            var action = error.CorrectiveAction switch
            {
                SpellCheckInterop.CorrectiveAction.Replace => SpellingAction.Replace,
                SpellCheckInterop.CorrectiveAction.Delete => SpellingAction.Delete,
                var _ => SpellingAction.GetSuggestions,
            };

            errors.Add(new SpellingError(start, length, text.Substring(start, length), action,
                action == SpellingAction.Replace ? error.Replacement : null));
        }

        return errors;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Suggest(string word)
    {
        var checker = GetChecker();
        if (checker == null || string.IsNullOrEmpty(word))
            return [];

        return SpellCheckInterop.ReadAll(checker.Suggest(word));
    }

    /// <inheritdoc />
    public void AddToDictionary(string word)
    {
        if (!string.IsNullOrEmpty(word))
            GetChecker()?.Add(word);
    }

    /// <inheritdoc />
    public void Ignore(string word)
    {
        if (!string.IsNullOrEmpty(word))
            GetChecker()?.Ignore(word);
    }

    private SpellCheckInterop.ISpellChecker? GetChecker()
    {
        // A failed attempt is tried again next time, so a language added in Windows works without restarting
        if (_checker != null)
            return _checker;

        try
        {
            var factoryType = Type.GetTypeFromCLSID(SpellCheckInterop.SpellCheckerFactoryClsid, true)!;
            var factory = (SpellCheckInterop.ISpellCheckerFactory)Activator.CreateInstance(factoryType)!;

            var asked = new List<string>();
            var failures = new List<string>();
            foreach (var language in CandidateLanguages(factory, asked, failures))
            {
                try
                {
                    _checker = factory.CreateSpellChecker(language);
                    UnavailableReason = null;
                    _logger.LogInformation("Spell checking in {Language}", language);

                    return _checker;
                }
                catch (Exception ex)
                {
                    failures.Add($"{language}: {Describe(ex)}");
                    _logger.LogWarning(ex, "Could not create a spell checker for {Language}", language);
                }
            }

            UnavailableReason = failures.Count > 0
                ? "Windows could not start its spell checker. " + string.Join("; ", failures)
                : $"Windows reports no spell checking dictionary for {string.Join(", ", asked)} or any other language.";
        }
        catch (Exception ex)
        {
            UnavailableReason = "Windows spell checking could not be started: " + Describe(ex);
        }

        _logger.LogWarning("Spell checking is not available: {Reason}", UnavailableReason);

        return null;
    }

    // The user's Windows display languages in order, then .NET's current cultures, then English, then any language
    // Windows can check. Each is asked separately, so one Windows rejects does not stop the rest.
    private static IEnumerable<string> CandidateLanguages(SpellCheckInterop.ISpellCheckerFactory factory, List<string> asked, List<string> failures)
    {
        var candidates = PreferredUiLanguages()
            .Concat([CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name, "en-US"])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var returned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in candidates)
        {
            asked.Add(item);
            bool supported;
            try
            {
                supported = factory.IsSupported(item) != 0;
            }
            catch (Exception ex)
            {
                failures.Add($"{item}: {Describe(ex)}");
                continue;
            }

            if (supported && returned.Add(item))
                yield return item;
        }

        List<string> others;
        try
        {
            others = SpellCheckInterop.ReadAll(factory.SupportedLanguages);
        }
        catch (Exception ex)
        {
            failures.Add("listing languages: " + Describe(ex));
            others = [];
        }

        foreach (var item in others.Where(returned.Add))
            yield return item;
    }

    private static List<string> PreferredUiLanguages()
    {
        try
        {
            uint size = 0;
            if (!GetUserPreferredUILanguages(MuiLanguageName, out _, null, ref size) || size == 0)
                return [];

            var buffer = new char[size];
            if (!GetUserPreferredUILanguages(MuiLanguageName, out _, buffer, ref size))
                return [];

            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return [];
        }
    }

    private static string Describe(Exception ex) => $"{ex.Message.Trim()} (0x{ex.HResult:X8})";

    private const uint MuiLanguageName = 0x8;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserPreferredUILanguages(uint flags, out uint numLanguages, char[]? languagesBuffer, ref uint bufferSize);
}
