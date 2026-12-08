using System.Diagnostics;
using ClipMate.App.Views.Dialogs;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace ClipMate.App.ViewModels;

/// <summary>
/// ViewModel for Collection Properties dialog.
/// Supports Normal, Folder, Trashcan, and Virtual collection types.
/// </summary>
public partial class CollectionPropertiesViewModel : ObservableObject
{
    private readonly Collection _collection;
    private readonly ICollectionService? _collectionService;
    private readonly IConfigurationService _configurationService;
    private readonly string? _databaseKey;

    [ObservableProperty]
    private bool _acceptDuplicates;

    [ObservableProperty]
    private bool _acceptNewClips = true;

    [ObservableProperty]
    private UiCollectionType _collectionType = UiCollectionType.Normal;

    [ObservableProperty]
    private string _databaseInfo = string.Empty;

    [ObservableProperty]
    private string _icon = "📁";

    [ObservableProperty]
    private Guid _id;

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private bool _isReadOnly;

    [ObservableProperty]
    private int _itemCount;

    [ObservableProperty]
    private Guid? _parentId;

    [ObservableProperty]
    private int _purgingValue = 200;

    [ObservableProperty]
    private PurgingRule _selectedPurgingRule = PurgingRule.ByNumberOfItems;

    [ObservableProperty]
    private int _sortKey = 100;

    [ObservableProperty]
    private string _sqlQuery = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    public CollectionPropertiesViewModel(Collection collection, IConfigurationService configurationService, ICollectionService? collectionService = null, string? databaseKey = null)
    {
        _collection = collection;
        _configurationService = configurationService;
        _collectionService = collectionService;
        _databaseKey = databaseKey;

        LoadFromModel();
    }

    /// <summary>
    /// Whether purging rules are visible (Normal, Folder, Trashcan only).
    /// </summary>
    public bool ShowPurgingRules => CollectionType == UiCollectionType.Normal;

    /// <summary>
    /// Whether SQL editor is visible (Virtual collections only).
    /// </summary>
    public bool ShowSqlEditor => CollectionType == UiCollectionType.Virtual;

    /// <summary>
    /// Whether garbage avoidance options are visible (Normal collections only).
    /// </summary>
    public bool ShowGarbageAvoidance => CollectionType == UiCollectionType.Normal;

    /// <summary>
    /// Whether the purging value textbox should be enabled.
    /// </summary>
    public bool IsPurgingValueEnabled => SelectedPurgingRule != PurgingRule.Never;

    /// <summary>
    /// Label for purging value textbox (changes based on rule type).
    /// </summary>
    public string PurgingValueLabel => SelectedPurgingRule == PurgingRule.ByAge
        ? "Days:"
        : "Items:";

    /// <summary>
    /// Load properties from the Collection model.
    /// </summary>
    private void LoadFromModel()
    {
        Id = _collection.Id;
        ParentId = _collection.ParentId;
        Title = _collection.Title;
        Icon = _collection.Icon ?? "📁";
        IsFavorite = _collection.Favorite;
        SortKey = _collection.SortKey;
        AcceptNewClips = _collection.AcceptNewClips;
        AcceptDuplicates = _collection.AcceptDuplicates;
        IsReadOnly = _collection.ReadOnly;
        SqlQuery = _collection.Sql ?? string.Empty;

        // Determine collection type
        if (_collection.IsVirtual)
            CollectionType = UiCollectionType.Virtual;
        else if (_collection.IsFolder)
            CollectionType = UiCollectionType.Folder;
        else if (_collection.Role == CollectionRole.Trashcan)
            CollectionType = UiCollectionType.Trashcan;
        else
            CollectionType = UiCollectionType.Normal;

        // Determine purging rule: an age limit (MaxAgeDays) or an item limit (RetentionLimit), else never
        if (_collection.MaxAgeDays > 0)
        {
            SelectedPurgingRule = PurgingRule.ByAge;
            PurgingValue = _collection.MaxAgeDays;
        }
        else if (_collection.RetentionLimit > 0)
        {
            SelectedPurgingRule = PurgingRule.ByNumberOfItems;
            PurgingValue = _collection.RetentionLimit;
        }
        else
        {
            SelectedPurgingRule = PurgingRule.Never;
            PurgingValue = 200; // Default value
        }

        // Cached count until LoadItemCountAsync reads the real one
        ItemCount = _collection.LastKnownCount ?? 0;

        // Load database info from configuration
        DatabaseInfo = LoadDatabaseInfo();
    }

    /// <summary>
    /// Loads the actual item count from the database for this collection. Call before showing the dialog.
    /// Virtual collections have no clips of their own, so they keep the cached count.
    /// </summary>
    public async Task LoadItemCountAsync()
    {
        if (_collectionService == null || string.IsNullOrEmpty(_databaseKey) || _collection.IsVirtual)
            return;

        try
        {
            ItemCount = await _collectionService.GetCollectionItemCountAsync(_collection.Id, _databaseKey);
        }
        catch
        {
            // Keep the cached count
        }
    }

    /// <summary>
    /// Loads the database info string from configuration.
    /// </summary>
    private string LoadDatabaseInfo()
    {
        if (string.IsNullOrEmpty(_databaseKey))
            return "[Unknown]";

        try
        {
            var config = _configurationService.Configuration;
            if (config.Databases.TryGetValue(_databaseKey, out var dbConfig))
                return $"[{dbConfig.Name}]  {dbConfig.FilePath}";
        }
        catch
        {
            // Ignore errors
        }

        return "[Unknown]";
    }

    /// <summary>
    /// Save properties back to the Collection model.
    /// </summary>
    public void SaveToModel()
    {
        _collection.Title = Title;
        _collection.Icon = Icon;
        _collection.Favorite = IsFavorite;
        _collection.SortKey = SortKey;
        _collection.AcceptNewClips = AcceptNewClips;
        _collection.AcceptDuplicates = AcceptDuplicates;
        _collection.ReadOnly = IsReadOnly;

        // Set LmType based on collection type
        _collection.LmType = CollectionType switch
        {
            UiCollectionType.Virtual => CollectionLmType.Virtual,
            UiCollectionType.Folder => CollectionLmType.Folder,
            var _ => CollectionLmType.Normal, // Normal and Trashcan
        };

        // Set ListType for virtual collections
        if (CollectionType == UiCollectionType.Virtual)
        {
            _collection.ListType = CollectionListType.SqlBased;
            _collection.Sql = SqlQuery;
        }
        else
        {
            _collection.ListType = CollectionListType.Normal;
            _collection.Sql = null;
        }

        // Purging rule: only one limit applies at a time
        _collection.RetentionLimit = SelectedPurgingRule == PurgingRule.ByNumberOfItems ? PurgingValue : 0;
        _collection.MaxAgeDays = SelectedPurgingRule == PurgingRule.ByAge ? PurgingValue : 0;

        _collection.LastUpdateTime = DateTime.UtcNow;
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnCollectionTypeChanged(UiCollectionType value)
    {
        OnPropertyChanged(nameof(ShowPurgingRules));
        OnPropertyChanged(nameof(ShowSqlEditor));
        OnPropertyChanged(nameof(ShowGarbageAvoidance));
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnSelectedPurgingRuleChanged(PurgingRule value)
    {
        OnPropertyChanged(nameof(IsPurgingValueEnabled));
        OnPropertyChanged(nameof(PurgingValueLabel));
    }

    [RelayCommand]
    private void ChangeIcon()
    {
        var picker = new EmojiPickerWindow(_configurationService, Icon)
        {
            Owner = Application.Current.GetDialogOwner(),
        };

        if (picker.ShowDialog() == true && !string.IsNullOrEmpty(picker.SelectedEmoji))
            Icon = picker.SelectedEmoji;
    }

    [RelayCommand]
    private void Ok()
    {
        SaveToModel();
        // Dialog is closed by ThemedWindow.DialogButtons with DialogResult=OK
    }

    [RelayCommand]
    private void Cancel()
    {
        // Dialog is closed by ThemedWindow.DialogButtons with DialogResult=Cancel
    }

    [RelayCommand]
    private void Help()
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://jeremy.browns.info/ClipMate/advanced/data-management/",
            UseShellExecute = true,
        });
    }
}

/// <summary>
/// UI-level collection type for CollectionPropertiesViewModel.
/// Determines which UI sections are visible.
/// </summary>
public enum UiCollectionType
{
    Normal,
    Virtual,
    Folder,
    Trashcan,
}
