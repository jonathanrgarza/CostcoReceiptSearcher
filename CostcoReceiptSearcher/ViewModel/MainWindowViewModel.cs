using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using CostcoReceiptSearcher.Model;
using CostcoReceiptSearcher.Preferences;
using Microsoft.Extensions.Logging;
using Ncl.Common.Core.Preferences;
using Ncl.Common.Core.UI;
using Ncl.Common.Wpf.Infrastructure;
using Ncl.Common.Wpf.ViewModels;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace CostcoReceiptSearcher.ViewModel;

/// <summary>
/// Represents interface for the view model for the main window of the application.
/// </summary>
public interface IMainWindowViewModel : INotifyPropertyChanged
{
    /// <summary>
    /// Gets or sets the total number of files searched during the search operation.
    /// </summary>
    int TotalFilesSearched { get; set; }

    /// <summary>
    /// Gets the number of files skipped during the search operation because they could not be read.
    /// </summary>
    int SkippedFileCount { get; }

    /// <summary>
    /// Gets the number of folders skipped during the search operation because they could not be read.
    /// </summary>
    int SkippedFolderCount { get; }

    /// <summary>
    /// Gets or sets the text used for searching within the PDF files.
    /// </summary>
    string SearchText { get; set; }

    /// <summary>
    /// Gets or sets the collection of PDF files that match the search criteria.
    /// </summary>
    ObservableCollection<PdfFile> MatchingPdfFiles { get; set; }

    /// <summary>
    /// Gets the number of PDF files that match the search criteria.
    /// </summary>
    int MatchCount { get; }

    /// <summary>
    /// Gets a value indicating whether the application is currently searching for matching PDF files.
    /// </summary>
    bool IsSearching { get; }

    /// <summary>
    /// Gets or sets the currently selected PDF file.
    /// </summary>
    PdfFile? SelectedPdfFile { get; set; }

    /// <summary>
    /// Gets the command for exiting the application.
    /// </summary>
    ICommand MenuExitCommand { get; }

    /// <summary>
    /// Gets the command for opening the preferences window.
    /// </summary>
    ICommand MenuPreferencesCommand { get; }

    /// <summary>
    /// Gets the command for opening the about window.
    /// </summary>
    ICommand MenuAboutCommand { get; }

    /// <summary>
    /// Gets the command for executing the search operation.
    /// </summary>
    ICommand SearchCommand { get; }

    /// <summary>
    /// Gets the command for opening a PDF file.
    /// </summary>
    ICommand OpenFileCommand { get; }

    /// <summary>
    /// Gets the command for opening the folder containing a PDF file.
    /// </summary>
    ICommand OpenFolderCommand { get; }

    /// <summary>
    /// Performs initialization tasks when the main window is loaded.
    /// </summary>
    void OnLoaded();
}

/// <summary>
/// Represents the view model for the main window of the application.
/// </summary>
public class MainWindowViewModel : ViewModelBase, IMainWindowViewModel
{
    /// <summary>
    /// The logger.
    /// </summary>
    private readonly ILogger<MainWindowViewModel> _logger;

    /// <summary>
    /// The dialog service used for displaying dialogs.
    /// </summary>
    private readonly IDialogService _dialogService;

    /// <summary>
    /// The dictionary that stores the PDF files and their corresponding file path.
    /// </summary>
    private readonly ConcurrentDictionary<string, PdfFile> _pdfFiles = new();

    /// <summary>
    /// The command for executing the search operation.
    /// </summary>
    private readonly RelayCommandAsync _searchCommand;

    /// <summary>
    /// Incremented each time a PDF cache clear is requested, so a running search can clear it when it ends.
    /// </summary>
    private int _cacheVersion;

    /// <summary>
    /// The preference service used for managing application preferences.
    /// </summary>
    private readonly IPreferenceService _preferenceService;

    /// <summary>
    /// The general preferences of the application.
    /// </summary>
    private GeneralPreferences _generalPreferences;

    /// <summary>
    /// Indicates whether the application is currently searching for matching PDF files.
    /// </summary>
    private bool _isSearching;

    /// <summary>
    /// The collection of PDF files that match the search criteria.
    /// </summary>
    private ObservableCollection<PdfFile> _matchingPdfFiles = [];

    /// <summary>
    /// The text used for searching within the PDF files.
    /// </summary>
    private string _searchText = string.Empty;

    /// <summary>
    /// The currently selected PDF file.
    /// </summary>
    private PdfFile? _selectedPdfFile;

    /// <summary>
    /// The total number of files searched during the search operation.
    /// </summary>
    private int _totalFilesSearched;

    /// <summary>
    /// The number of files skipped during the search operation because they could not be read.
    /// </summary>
    private int _skippedFileCount;

    /// <summary>
    /// The number of folders skipped during the search operation because they could not be read.
    /// </summary>
    private int _skippedFolderCount;

    /// <summary>
    /// Initializes a new instance of the <see cref="MainWindowViewModel"/> class.
    /// </summary>
    /// <param name="logger">The logger to be used.</param>
    /// <param name="dialogService">The dialog service used for displaying dialogs.</param>
    /// <param name="preferenceService">The preference service used for managing application preferences.</param>
    public MainWindowViewModel(ILogger<MainWindowViewModel> logger, IDialogService dialogService, IPreferenceService preferenceService)
    {
        _logger = logger;
        _dialogService = dialogService;
        _preferenceService = preferenceService;

        _generalPreferences = new GeneralPreferences();

        _searchCommand = new RelayCommandAsync(SearchExecute, () => !IsSearching);
        OpenFileCommand = new RelayCommand(OpenFileExecute);
        OpenFolderCommand = new RelayCommand(OpenFolderExecute);
        MenuExitCommand = new RelayCommand(() => Application.Current.Shutdown());
        MenuPreferencesCommand = new RelayCommand(() => { _dialogService.ShowDialog<IPreferencesWindowViewModel>(); });
        MenuAboutCommand = new RelayCommand(() => { _dialogService.ShowDialog<IAboutWindowViewModel>(); });

        MatchingPdfFiles.CollectionChanged += OnMatchingPdfFilesOnCollectionChanged;
    }

    /// <summary>
    /// Gets or sets the total number of files searched during the search operation.
    /// </summary>
    public int TotalFilesSearched
    {
        get => _totalFilesSearched;
        set
        {
            if (_totalFilesSearched == value) return;

            _totalFilesSearched = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the number of files skipped during the search operation because they could not be read.
    /// </summary>
    public int SkippedFileCount
    {
        get => _skippedFileCount;
        private set
        {
            if (_skippedFileCount == value) return;

            _skippedFileCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets the number of folders skipped during the search operation because they could not be read.
    /// </summary>
    public int SkippedFolderCount
    {
        get => _skippedFolderCount;
        private set
        {
            if (_skippedFolderCount == value) return;

            _skippedFolderCount = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the text used for searching within the PDF files.
    /// </summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Equals(value, _searchText))
            {
                return;
            }

            _searchText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets the collection of PDF files that match the search criteria.
    /// </summary>
    public ObservableCollection<PdfFile> MatchingPdfFiles
    {
        get => _matchingPdfFiles;
        set
        {
            if (Equals(value, _matchingPdfFiles))
            {
                return;
            }

            _matchingPdfFiles = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MatchCount));
        }
    }

    /// <summary>
    /// Gets the number of PDF files that match the search criteria.
    /// </summary>
    public int MatchCount => MatchingPdfFiles.Count;

    /// <summary>
    /// Gets or sets the currently selected PDF file.
    /// </summary>
    public PdfFile? SelectedPdfFile
    {
        get => _selectedPdfFile;
        set
        {
            if (Equals(value, _selectedPdfFile)) return;

            _selectedPdfFile = value;
            OnPropertyChanged();
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the application is currently searching for matching PDF files.
    /// </summary>
    public bool IsSearching
    {
        get => _isSearching;
        set
        {
            if (_isSearching == value) return;
            _isSearching = value;
            OnPropertyChanged();
            _searchCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>
    /// Gets the command for exiting the application.
    /// </summary>
    public ICommand MenuExitCommand { get; }

    /// <summary>
    /// Gets the command for opening the preferences window.
    /// </summary>
    public ICommand MenuPreferencesCommand { get; }

    /// <summary>
    /// Gets the command for opening the about window.
    /// </summary>
    public ICommand MenuAboutCommand { get; }

    /// <summary>
    /// Gets the command for executing the search operation.
    /// </summary>
    public ICommand SearchCommand => _searchCommand;

    /// <summary>
    /// Gets the command for opening a PDF file.
    /// </summary>
    public ICommand OpenFileCommand { get; }

    /// <summary>
    /// Gets the command for opening the folder containing a PDF file.
    /// </summary>
    public ICommand OpenFolderCommand { get; }

    /// <summary>
    /// Performs initialization tasks when the main window is loaded.
    /// </summary>
    public void OnLoaded()
    {
        _generalPreferences = _preferenceService.GetPreference<GeneralPreferences>();
        _preferenceService.PreferenceChanged += OnPreferenceChanged;
    }

    /// <summary>
    /// Handles the collection changed event of the matching PDF files.
    /// </summary>
    /// <param name="sender">The sender of the event.</param>
    /// <param name="args">The event arguments.</param>
    private void OnMatchingPdfFilesOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        OnPropertyChanged(nameof(MatchCount));
    }

    /// <summary>
    /// Handles the preference changed event.
    /// </summary>
    /// <param name="sender">The sender of the event.</param>
    /// <param name="e">The event arguments.</param>
    private void OnPreferenceChanged(object? sender, PreferenceChangedEventArgs e)
    {
        if (e.Type != typeof(GeneralPreferences)) return;

        var newPreferences = (GeneralPreferences)e.NewValue;
        _generalPreferences = newPreferences;

        var oldPreferences = (GeneralPreferences)e.OldValue;

        // Check if the caching preference has changed
        if (oldPreferences != null && newPreferences.EnableCaching == oldPreferences.EnableCaching) return;

        _cacheVersion++;

        // A running scan reads the cache unlocked; SearchExecute clears it when the scan ends
        if (!IsSearching)
        {
            ClearCache();
        }
    }

    /// <summary>
    /// Clears the cached content and hashes of all PDF files.
    /// </summary>
    private void ClearCache()
    {
        foreach (var pdfFile in _pdfFiles)
        {
            pdfFile.Value.Lines = null;
            pdfFile.Value.FileHash = [];
        }
    }

    /// <summary>
    /// Executes the search operation asynchronously.
    /// </summary>
    /// <returns>A task representing the asynchronous operation.</returns>
    private async Task SearchExecute()
    {
        if (IsSearching) return;

        // Implement the logic to search for the text string within the PDF files
        // Add the matching files to the PdfFiles collection
        string searchText = SearchText;
        if (string.IsNullOrWhiteSpace(searchText))
        {
            _dialogService.ShowDialog(
                MessageBoxDialogViewModel.CreateErrorDialog("Please enter a search string.", "Search Error"));
            return;
        }

        // Clear the existing list of matching PDF files
        MatchingPdfFiles.Clear();

        // Snapshot the settings so preference changes mid-scan do not affect this search
        var preferences = new GeneralPreferences(_generalPreferences);
        int cacheVersion = _cacheVersion;

        // Reports on this thread, in order, so every match is handled before the final count is set
        var matches = new Progress<(PdfFile File, int Searched)>(match =>
        {
            MatchingPdfFiles.Add(match.File);
            // Update the total files searched to show progress
            TotalFilesSearched = match.Searched;
        });

        IsSearching = true;
        try
        {
            TotalFilesSearched = await Task.Run(() => ProcessPdfFiles(searchText, preferences, matches));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while searching PDF files");
            _dialogService.ShowDialog(
                MessageBoxDialogViewModel.CreateErrorDialog("An error occurred while searching: " + ex.Message,
                    "Search Error"));
        }
        finally
        {
            // Apply a cache clear requested by a preference change during the scan
            if (cacheVersion != _cacheVersion)
            {
                ClearCache();
            }

            IsSearching = false;
        }
    }

    /// <summary>
    /// Processes the PDF files and searches for the specified text.
    /// </summary>
    /// <param name="searchText">The text to search for.</param>
    /// <param name="preferences">The preferences to search with.</param>
    /// <param name="matches">Receives each matching file with the number of files searched so far.</param>
    /// <returns>The total number of files searched.</returns>
    private int ProcessPdfFiles(string searchText, GeneralPreferences preferences,
        IProgress<(PdfFile File, int Searched)> matches)
    {
        var comparison = StringComparison.Ordinal;
        if (preferences.CaseInsensitiveSearch)
        {
            comparison = StringComparison.OrdinalIgnoreCase;
        }

        bool searchInSubdirectories = preferences.SearchInSubdirectories;
        bool allowWildcardSearch = preferences.AllowWildcardSearch;
        bool enableCaching = preferences.EnableCaching;

        Regex? regex = null;
        if (allowWildcardSearch)
        {
            // Convert wildcard search text to regex pattern
            string wildcardText = searchText;
            string patternStart = "";
            string patternEnd = "";
            if (wildcardText.StartsWith('^'))
            {
                patternStart = "^";
                wildcardText = wildcardText[1..];
            }

            if (wildcardText.EndsWith('$'))
            {
                patternEnd = "$";
                wildcardText = wildcardText[..^1];
            }

            // A query of only markers ("^", "$", "^$") would match every line, so search it literally
            if (wildcardText.Length == 0)
            {
                patternStart = patternEnd = "";
                wildcardText = searchText;
            }

            string regexPattern = patternStart + Regex.Escape(wildcardText).Replace("\\*", ".*") + patternEnd;
            var options = comparison == StringComparison.OrdinalIgnoreCase
                ? RegexOptions.IgnoreCase
                : RegexOptions.None;
            // Without backtracking, a query with many wildcards can't hang the search
            regex = new Regex(regexPattern, options | RegexOptions.NonBacktracking);
        }

        int totalFilesSearched = 0;
        TotalFilesSearched = 0;
        SkippedFileCount = 0;
        SkippedFolderCount = 0;
        // Source folders can overlap or repeat
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Perform the search
        foreach (string pdfDirectory in preferences.PdfDirectories)
        {
            try
            {
                // Get all the PDF files in the directory
                var pdfFiles = EnumeratePdfFiles(pdfDirectory, searchInSubdirectories);

                // Read the PDF file
                foreach (string pdfFilePath in pdfFiles)
                {
                    if (!seenPaths.Add(Path.GetFullPath(pdfFilePath))) continue;

                    // Reuse the file we have already processed, if any
                    var pdfFile = _pdfFiles.GetOrAdd(pdfFilePath, path => new PdfFile(path));

                    try
                    {
                        // Read PDF file if the hash is empty or different
                        string[]? lines = pdfFile.Lines;
                        byte[]? fileHash = enableCaching ? GetFileHash(pdfFile) : null;
                        if (fileHash == null || pdfFile.FileHash.Length == 0 ||
                            !pdfFile.FileHash.SequenceEqual(fileHash))
                        {
                            lines = ReadPdfFile(pdfFile, fileHash);
                        }

                        totalFilesSearched++;

                        // Search the PDF file
                        if (PdfContainsSearchText(lines, searchText, comparison, regex))
                        {
                            matches.Report((pdfFile, totalFilesSearched));
                        }
                    }
                    catch (Exception ex)
                    {
                        // Skip the unreadable file and continue with the rest of the directory
                        SkippedFileCount++;
                        _logger.LogError(ex, "An error occurred while processing PDF file '{pdfFilePath}'",
                            pdfFilePath);
                    }
                }
            }
            catch (Exception ex)
            {
                // Handle the exception and continue to the next directory
                SkippedFolderCount++;
                _logger.LogError(ex,
                    "An error occurred while processing PDF files in directory '{pdfDirectory}'", pdfDirectory);
            }
        }

        return totalFilesSearched;
    }

    /// <summary>
    /// Enumerates the PDF files in the specified directory, logging and skipping subdirectories that cannot be read.
    /// Links to other directories are not followed, since they can loop.
    /// Errors reading the root directory itself are thrown to the caller.
    /// </summary>
    /// <param name="rootDirectory">The directory to search.</param>
    /// <param name="searchInSubdirectories">Whether to also search subdirectories.</param>
    /// <returns>The paths of the PDF files found.</returns>
    private IEnumerable<string> EnumeratePdfFiles(string rootDirectory, bool searchInSubdirectories)
    {
        var directories = new Queue<string>();
        directories.Enqueue(rootDirectory);

        while (directories.TryDequeue(out string? directory))
        {
            string[] files;
            string[] subdirectories = [];
            try
            {
                // Not the ReparsePoint attribute, which OneDrive folders can also have
                if (directory != rootDirectory && new DirectoryInfo(directory).LinkTarget != null) continue;

                files = Directory.GetFiles(directory, "*.pdf");
                if (searchInSubdirectories)
                {
                    subdirectories = Directory.GetDirectories(directory);
                }
            }
            catch (Exception ex) when (directory != rootDirectory &&
                                       ex is UnauthorizedAccessException or IOException)
            {
                SkippedFolderCount++;
                _logger.LogError(ex, "Skipped subdirectory '{directory}' because it could not be read", directory);
                continue;
            }

            foreach (string file in files)
            {
                yield return file;
            }

            foreach (string subdirectory in subdirectories)
            {
                directories.Enqueue(subdirectory);
            }
        }
    }

    /// <summary>
    /// Gets the hash of the specified PDF file.
    /// </summary>
    /// <param name="pdfFile">The PDF file.</param>
    /// <returns>The hash of the PDF file.</returns>
    private static byte[] GetFileHash(PdfFile pdfFile)
    {
        // Implement the logic to get the hash of the PDF file
        if (!File.Exists(pdfFile.FilePath))
        {
            return [];
        }

        using var stream = File.OpenRead(pdfFile.FilePath);
        using var sha = SHA256.Create();

        byte[] hash = sha.ComputeHash(stream);
        return hash;
    }

    /// <summary>
    /// Reads the specified PDF file and extracts the lines of text.
    /// </summary>
    /// <param name="pdfFile">The PDF file.</param>
    /// <param name="cacheHash">The file's hash to cache the PDF content with, or <c>null</c> to not cache it.</param>
    /// <returns>The PDF content split into lines.</returns>
    private static string[] ReadPdfFile(PdfFile pdfFile, byte[]? cacheHash)
    {
        // Implement the logic to read the PDF file and return the lines
        if (!File.Exists(pdfFile.FilePath))
        {
            return [];
        }

        // Read the PDF file
        using var document = PdfDocument.Open(pdfFile.FilePath);
        int pageCount = document.NumberOfPages;

        List<string> lines = [];
        // Page number starts from 1, not 0.
        for (int i = 1; i <= pageCount; i++)
        {
            var page = document.GetPage(i);

            //string text = page.Text;
            string text = ContentOrderTextExtractor.GetText(page, true);
            lines.AddRange(text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries));
        }

        string[] lineArray = lines.ToArray();
        if (cacheHash == null) return lineArray;

        pdfFile.Lines = lineArray;
        pdfFile.FileHash = cacheHash;

        return lineArray;
    }

    /// <summary>
    /// Checks if the specified PDF lines contains the search text.
    /// </summary>
    /// <param name="lines">The lines of a PDF file.</param>
    /// <param name="searchText">The search text.</param>
    /// <param name="comparison">The string comparison method.</param>
    /// <param name="regex">The regular expression for wildcard search.</param>
    /// <returns><c>true</c> if the PDF lines contains the search text; otherwise, <c>false</c>.</returns>
    private static bool PdfContainsSearchText(string[]? lines, string searchText, StringComparison comparison,
        Regex? regex)
    {
        if (lines == null) return false;

        return regex == null
            ? lines.Any(line => line.Contains(searchText, comparison))
            : lines.Any(regex.IsMatch);
    }

    /// <summary>
    /// Opens the currently selected PDF file.
    /// </summary>
    private void OpenFileExecute()
    {
        if (_selectedPdfFile == null)
        {
            return;
        }

        if (_generalPreferences.CopyOnOpenFile)
        {
            try
            {
                if (!Clipboard.ContainsText(TextDataFormat.UnicodeText) ||
                    Clipboard.GetText(TextDataFormat.UnicodeText) != _searchText)
                {
                    Clipboard.SetText(_searchText, TextDataFormat.UnicodeText);
                }
            }
            catch (ExternalException ex)
            {
                _logger.LogError(ex, "An error occurred while accessing the Clipboard");
            }
            catch (ThreadStateException ex)
            {
                _logger.LogError(ex, "An error occurred due to thread state");
            }
        }

        try
        {
            Process.Start(new ProcessStartInfo(_selectedPdfFile.FilePath) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            // The file is gone, or no app is registered for PDF files
            _logger.LogError(ex, "An error occurred while opening '{filePath}'", _selectedPdfFile.FilePath);
            _dialogService.ShowDialog(MessageBoxDialogViewModel.CreateErrorDialog(
                $"Could not open '{_selectedPdfFile.FilePath}'.\n{ex.Message}", "Open Error"));
        }
    }


    /// <summary>
    /// Opens the folder containing the currently selected PDF file.
    /// </summary>
    private void OpenFolderExecute()
    {
        if (_selectedPdfFile == null)
        {
            return;
        }

        string argument = "/select, \"" + _selectedPdfFile.FilePath + "\"";
        Process.Start("explorer.exe", argument);
    }
}