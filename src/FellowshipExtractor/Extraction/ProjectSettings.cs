using CUE4Parse.FileProvider;

namespace FellowshipExtractor.Extraction;

public static class ProjectSettings
{
    public const string Section = "/Script/EngineSettings.GeneralProjectSettings";

    public const string VersionKey = "ProjectVersion";

    public static string Version(AbstractFileProvider provider) =>
        ConfigIni.Read(provider, ItemSettings.ConfigPath, Section).Text(VersionKey);
}
