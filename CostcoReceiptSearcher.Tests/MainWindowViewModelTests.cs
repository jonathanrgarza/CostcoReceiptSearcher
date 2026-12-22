using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using CostcoReceiptSearcher.Infrastructure;
using CostcoReceiptSearcher.Model;
using CostcoReceiptSearcher.Preferences;
using CostcoReceiptSearcher.ViewModel;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace CostcoReceiptSearcher.Tests;

public class MainWindowViewModelTests : TempDirectoryTest
{
    private readonly FakeDialogService _dialogs = new();

    private MainWindowViewModel CreateViewModel(GeneralPreferences preferences)
    {
        var service = new PreferenceService(Path.Combine(TempDirectory, "Preferences"));
        service.RegisterDefaultPreferences([preferences]);
        var viewModel = new MainWindowViewModel(NullLogger<MainWindowViewModel>.Instance, _dialogs, service);
        viewModel.OnLoaded();
        return viewModel;
    }

    [Fact]
    public void OpenFile_WhenFileIsGone_ShowsError()
    {
        // CopyOnOpenFile is off so the test leaves the clipboard alone
        var viewModel = CreateViewModel(new GeneralPreferences { CopyOnOpenFile = false });
        viewModel.SelectedPdfFile = new PdfFile(Path.Combine(TempDirectory, "deleted.pdf"));

        viewModel.OpenFileCommand.Execute(null);

        Assert.Single(_dialogs.Shown);
    }

    private string Receipts => Path.Combine(TempDirectory, "Receipts");

    private string WritePdf(string relativePath, string text)
    {
        string path = Path.Combine(Receipts, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(PageSize.A4).AddText(text, 12, new PdfPoint(25, 700), font);
        File.WriteAllBytes(path, builder.Build());
        return path;
    }

    /// <summary>
    /// Runs a search to its end on a dispatcher, as the window does.
    /// </summary>
    private static void Search(MainWindowViewModel viewModel, string text)
    {
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        try
        {
            var frame = new DispatcherFrame();
            var timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
            timeout.Tick += (_, _) => frame.Continue = false;
            timeout.Start();
            viewModel.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(viewModel.IsSearching) && !viewModel.IsSearching) frame.Continue = false;
            };
            viewModel.SearchText = text;
            viewModel.SearchCommand.Execute(null);
            Dispatcher.PushFrame(frame);
            timeout.Stop();
            Assert.False(viewModel.IsSearching, "The search did not finish.");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    private MainWindowViewModel CreateSearch(params string[] directories) => CreateViewModel(new GeneralPreferences
    {
        PdfDirectories = [.. directories], SearchInSubdirectories = true, AllowWildcardSearch = true
    });

    [Fact]
    public void Search_WhenLastFileMatches_CountsEveryFile()
    {
        WritePdf("1.pdf", "bread");
        WritePdf("2.pdf", "milk");
        var viewModel = CreateSearch(Receipts);

        Search(viewModel, "milk");

        Assert.Equal(1, viewModel.MatchCount);
        Assert.Equal(2, viewModel.TotalFilesSearched);
    }

    [Fact]
    public void Search_WithOverlappingFolders_ListsEachFileOnce()
    {
        WritePdf(@"2025\1.pdf", "milk");
        var viewModel = CreateSearch(Receipts, Path.Combine(Receipts, "2025"), Receipts.ToUpperInvariant() + @"\");

        Search(viewModel, "milk");

        Assert.Equal(1, viewModel.MatchCount);
        Assert.Equal(1, viewModel.TotalFilesSearched);
    }

    [Fact]
    public void Search_DoesNotFollowFolderLinks()
    {
        WritePdf(@"2025\1.pdf", "milk");
        // A junction needs no admin rights, unlike a symbolic link
        string link = Path.Combine(Receipts, "2025", "loop");
        using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{Receipts}\"")
                   { CreateNoWindow = true })!)
        {
            mklink.WaitForExit();
        }

        Assert.NotNull(new DirectoryInfo(link).LinkTarget);
        try
        {
            var viewModel = CreateSearch(Receipts);

            Search(viewModel, "milk");

            Assert.Equal(1, viewModel.MatchCount);
            Assert.Equal(0, viewModel.SkippedFolderCount);
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [Fact]
    public void Search_WithMissingFolder_CountsItAsSkipped()
    {
        WritePdf("1.pdf", "milk");
        var viewModel = CreateSearch(Path.Combine(TempDirectory, "offline"), Receipts);

        Search(viewModel, "milk");

        Assert.Equal(1, viewModel.SkippedFolderCount);
        Assert.Equal(1, viewModel.MatchCount);
    }

    [Fact]
    public void Search_WithManyWildcards_Finishes()
    {
        WritePdf("1.pdf", new string('a', 200));
        var viewModel = CreateSearch(Receipts);

        Search(viewModel, "a*a*a*a*a*a*b");

        Assert.Equal(0, viewModel.MatchCount);
        Assert.Equal(1, viewModel.TotalFilesSearched);
    }

    [Theory]
    [InlineData("milk", true)]
    [InlineData("w*milk", true)]
    [InlineData("^whole*2%$", true)]
    [InlineData("^milk", false)]
    [InlineData("milk$", false)]
    [InlineData("^", false)]
    public void Search_WithWildcards_Matches(string query, bool matches)
    {
        WritePdf("1.pdf", "whole milk 2%");
        var viewModel = CreateSearch(Receipts);

        Search(viewModel, query);

        Assert.Equal(matches ? 1 : 0, viewModel.MatchCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Search_AfterFileChanges_ReadsItAgain(bool enableCaching)
    {
        string path = WritePdf("1.pdf", "bread");
        var viewModel = CreateViewModel(new GeneralPreferences
            { PdfDirectories = [Receipts], EnableCaching = enableCaching });
        Search(viewModel, "bread");
        Assert.Equal(enableCaching, viewModel.MatchingPdfFiles.Single().FileHash.Length > 0);
        WritePdf("1.pdf", "milk");

        Search(viewModel, "milk");

        Assert.Equal(path, viewModel.MatchingPdfFiles.Single().FilePath);
    }
}
