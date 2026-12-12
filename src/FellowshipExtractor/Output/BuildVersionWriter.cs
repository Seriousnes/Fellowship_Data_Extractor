using Fellowship.SDK.Documents;

using FellowshipExtractor.Extraction;

namespace FellowshipExtractor.Output;

/// <summary>Sets a build's project version in the codex's <see cref="BuildVersionsFile.FileName" />.</summary>
public static class BuildVersionWriter
{
    public static string File() =>
        Path.Combine(SettingsEnums.RepositoryRoot(), "src", "Fellowship.Codex", BuildVersionsFile.FileName);

    public static void Record(string build, string version)
    {
        var file = File();
        var versions = System.IO.File.Exists(file) ? BuildVersionsFile.Read(System.IO.File.ReadAllText(file)) : [];

        System.IO.File.WriteAllText(file, BuildVersionsFile.Write(BuildVersionsFile.With(versions, build, version)));

        Console.WriteLine($"wrote {file}: build {build} is {version}");
    }
}
