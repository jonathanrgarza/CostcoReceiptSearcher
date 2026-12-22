using System.IO;
using CostcoReceiptSearcher.Infrastructure;
using CostcoReceiptSearcher.Model;
using CostcoReceiptSearcher.Preferences;
using CostcoReceiptSearcher.ViewModel;
using Microsoft.Extensions.Logging.Abstractions;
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
}
