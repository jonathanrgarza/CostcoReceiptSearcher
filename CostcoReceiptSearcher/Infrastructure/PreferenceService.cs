using System.IO;
using Ncl.Common.Core.Preferences;
using Ncl.Common.Core.Xml;

namespace CostcoReceiptSearcher.Infrastructure;

/// <summary>
/// Represents a service for managing preferences.
/// </summary>
public sealed class PreferenceService : PreferenceServiceBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PreferenceService"/> class.
    /// </summary>
    public PreferenceService() : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CostcoReceiptSearcher", "Preferences"))
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PreferenceService"/> class that saves in the specified directory.
    /// </summary>
    /// <param name="defaultDirectory">The directory for preferences. Created if it doesn't exist.</param>
    internal PreferenceService(string defaultDirectory)
    {
        XmlSerializationService = new XmlSerializationService();
        FallbackDirectory = null;
        DefaultDirectory = defaultDirectory;
        // Saving doesn't create it
        Directory.CreateDirectory(DefaultDirectory);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="PreferenceService"/> class with the specified XML serialization service.
    /// </summary>
    /// <param name="xmlSerializationService">The XML serialization service.</param>
    public PreferenceService(IXmlSerializationService xmlSerializationService) : this()
    {
        XmlSerializationService =
            xmlSerializationService ?? throw new ArgumentNullException(nameof(xmlSerializationService));
    }

    /// <summary>
    /// Gets the XML serialization service.
    /// </summary>
    protected override IXmlSerializationService XmlSerializationService { get; }

    /// <summary>
    /// Gets the default directory for preferences.
    /// </summary>
    public override string DefaultDirectory { get; }

    /// <summary>
    /// Gets the fallback directory for preferences.
    /// </summary>
    public override string? FallbackDirectory { get; }
}
