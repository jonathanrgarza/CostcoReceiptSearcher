using System.IO;
using Ncl.Common.Wpf.Infrastructure;

namespace CostcoReceiptSearcher.Tests;

/// <summary>
/// A temporary directory that is deleted at the end of the test.
/// </summary>
public abstract class TempDirectoryTest : IDisposable
{
    protected string TempDirectory { get; } = Directory.CreateTempSubdirectory("costco-tests-").FullName;

    public void Dispose()
    {
        Directory.Delete(TempDirectory, true);
        GC.SuppressFinalize(this);
    }
}

/// <summary>
/// Records the dialogs instead of showing them.
/// </summary>
public sealed class FakeDialogService : IDialogService
{
    public List<object> Shown { get; } = [];

    public bool? ShowDialog<TViewModel>(TViewModel dataContext) where TViewModel : class
    {
        Shown.Add(dataContext);
        return true;
    }

    public bool? ShowDialog<TViewModel>() where TViewModel : class => throw new NotSupportedException();

    public bool IsRegistered<TViewModel>() where TViewModel : class => true;
}
