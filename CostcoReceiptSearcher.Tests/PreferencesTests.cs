using System.IO;
using CostcoReceiptSearcher.Infrastructure;
using CostcoReceiptSearcher.Preferences;
using CostcoReceiptSearcher.ViewModel;
using Microsoft.Extensions.Logging.Abstractions;
using Ncl.Common.Wpf.Infrastructure;
using Xunit;

namespace CostcoReceiptSearcher.Tests;

public class PreferencesTests : TempDirectoryTest
{
    private readonly FakeDialogService _dialogs = new();
    private readonly FakeWindow _window = new();

    private string PreferenceDirectory => Path.Combine(TempDirectory, "App", "Preferences");

    private PreferenceService CreateService()
    {
        var service = new PreferenceService(PreferenceDirectory);
        service.RegisterDefaultPreferences([new GeneralPreferences()]);
        return service;
    }

    private void ClickOk(PreferenceService service)
    {
        var viewModel = new PreferencesWindowViewModel(NullLogger<PreferencesWindowViewModel>.Instance, service, _dialogs);
        viewModel.PdfDirectories.Add(@"C:\Receipts");
        viewModel.OkCommand.Execute(_window);
    }

    [Fact]
    public void Ok_OnFreshInstall_SavesToDisk()
    {
        ClickOk(CreateService());

        Assert.Empty(_dialogs.Shown);
        Assert.True(_window.Closed);
        Assert.Equal([@"C:\Receipts"], CreateService().GetPreference<GeneralPreferences>().PdfDirectories);
    }

    [Fact]
    public void Ok_WhenSavingFails_ShowsErrorAndStaysOpen()
    {
        var service = CreateService();
        Directory.Delete(PreferenceDirectory);

        ClickOk(service);

        Assert.Single(_dialogs.Shown);
        Assert.False(_window.Closed);
    }

    private sealed class FakeWindow : ICloseableDialog
    {
        public bool Closed { get; private set; }

        public void Close() => Closed = true;

        public void CloseDialog(bool? dialogResult = null) => Closed = true;
    }
}
