using System.Globalization;
using System.Runtime.InteropServices;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using ClipMate.Platform.Interop;
using Microsoft.Extensions.Logging;

namespace ClipMate.Platform.Services;

/// <summary>
/// <see cref="ISpellCheckService" /> using the Windows Spell Checking API, the spell checker WPF and Windows' own text
/// boxes use. It checks in the user's language when Windows has a dictionary for it, otherwise in English. Nothing is
/// bundled: languages are the ones installed in Windows, and Add to Dictionary uses Windows' custom dictionary.
/// </summary>
/// <remarks>Created on first use; use it from the UI thread.</remarks>
public sealed class WindowsSpellCheckService : ISpellCheckService
{
    private readonly ILogger<WindowsSpellCheckService> _logger;
    private SpellCheckInterop.ISpellChecker? _checker;
    private bool _created;

    public WindowsSpellCheckService(ILogger<WindowsSpellCheckService> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public bool IsAvailable => GetChecker() != null;

    /// <inheritdoc />
    public string? LanguageTag => GetChecker()?.LanguageTag;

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
        if (_created)
            return _checker;

        _created = true;
        try
        {
            var factoryType = Type.GetTypeFromCLSID(SpellCheckInterop.SpellCheckerFactoryClsid, true)!;
            var factory = (SpellCheckInterop.ISpellCheckerFactory)Activator.CreateInstance(factoryType)!;

            var language = PickLanguage(factory);
            if (language == null)
            {
                _logger.LogWarning("No spell checking dictionary is installed in Windows");
                return null;
            }

            _checker = factory.CreateSpellChecker(language);
            _logger.LogInformation("Spell checking in {Language}", language);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException)
        {
            _logger.LogWarning(ex, "Windows spell checking is not available");
            _checker = null;
        }

        return _checker;
    }

    // The user's language, then English, then any language Windows can check
    private static string? PickLanguage(SpellCheckInterop.ISpellCheckerFactory factory)
    {
        var candidates = new[] { CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.Name, "en-US" };
        foreach (var item in candidates.Where(p => !string.IsNullOrEmpty(p)))
        {
            if (factory.IsSupported(item) != 0)
                return item;
        }

        return SpellCheckInterop.ReadAll(factory.SupportedLanguages).FirstOrDefault();
    }
}
