using CUE4Parse.UE4.Exceptions;
using FellowshipExtractor;
using FellowshipExtractor.Blueprints;
using FellowshipExtractor.Dump;
using FellowshipExtractor.Extraction;
using FellowshipExtractor.Output;
using FellowshipExtractor.Usmap;

using Fellowship.SDK.Documents;
using Fellowship.Storage;

ReadFailureLog.EnableIfRequested();

const string OutputFlag = "--output";
const string ConnectionStringFlag = "--connection-string";
const string BucketFlag = "--bucket";
const string UsmapFlag = "--usmap";
const string ConnectionStringVariable = "ConnectionStrings__icons";
const string BucketVariable = "S3__Bucket";

var command = args.Length > 0 && !args[0].StartsWith('-') ? args[0].ToLowerInvariant() : "export";
var options = new ExtractorOptions
{
    InstallDir = Argument(args, ExtractorOptions.InstallFlag),
    MappingsFile = Environment.GetEnvironmentVariable("FELLOWSHIP_USMAP"),
    Game = ExtractorOptions.ParseGame(Environment.GetEnvironmentVariable("FELLOWSHIP_UE_VERSION")),
};

try
{
    return await RunAsync();
}
catch (MappingException)
{
    Console.Error.WriteLine(
        """
        This package uses unversioned properties and no mappings are loaded.
        Run with --usmap to recover them, or set FELLOWSHIP_USMAP to a .usmap file for this build.
        """);
    return 2;
}
catch (InstallNotFoundException missing)
{
    Console.Error.WriteLine(missing.Message);
    return 2;
}

async Task<int> RunAsync()
{
switch (command)
{
    case "export":
    {
        var connectionString = Argument(args, ConnectionStringFlag)
            ?? Environment.GetEnvironmentVariable(ConnectionStringVariable);

        var bucket = Argument(args, BucketFlag)
            ?? Environment.GetEnvironmentVariable(BucketVariable);

        string? read = null;
        string Build() => read ??= GameBuild.Read(options);

        var remote = connectionString is not null || bucket is not null;

        var folder = Argument(args, OutputFlag)
            ?? (remote ? null : options.ResolvedOutputDir);

        if (Array.Exists(args, a => a.Equals(UsmapFlag, StringComparison.OrdinalIgnoreCase)))
        {
            if (!await UsmapGenerateCommand.RunAsync(options)) return 1;
        }

        List<IExportTarget> destinations = [];
        if (folder is not null) destinations.Add(new FolderTarget(folder, Build()));
        if (connectionString is not null)
            destinations.Add(new StorageTarget(AzureStorage.FromConnectionString(connectionString), Build()));
        if (bucket is not null)
            destinations.Add(new StorageTarget(S3Storage.FromBucket(bucket), Build()));

        var exported = folder is null ? null : Path.Combine(folder, ExportFolders.Name(Build()));
        var previous = exported is not null && File.Exists(Path.Combine(exported, ExportLayout.EntitiesFile))
            ? await File.ReadAllBytesAsync(Path.Combine(exported, ExportLayout.EntitiesFile))
            : null;

        string version;

        await using (IExportTarget target = new VariantTarget(destinations.Count == 1
            ? destinations[0]
            : new CompositeTarget(destinations)))
        {
            version = await ExportRun.RunAsync(options, target);
        }

        if (folder is not null)
        {
            if (previous is not null)
            {
                var recorded = ExtractionChanges.Record(
                    exported!,
                    ExportLines.Group(previous),
                    await PatchNoteWriter.GroupAsync(new DirectoryInfo(exported!), CancellationToken.None));

                Console.WriteLine($"{ExportFolders.Name(Build())}: {recorded} extraction changes recorded.");
            }

            SettingsEnums.Publish(folder, Build());
            BuildVersionWriter.Record(Build(), version);
            await PatchNoteWriter.WriteAsync(folder, CancellationToken.None);
        }

        return 0;
    }
    case "documents":
    {
        var keys = new HashSet<DocumentKey>();

        for (var at = 1; at < args.Length; at++)
        {
            if (args[at].Equals(ExtractorOptions.InstallFlag, StringComparison.OrdinalIgnoreCase))
            {
                at++;
                continue;
            }

            var parts = args[at].Split(':');

            if (parts.Length != 2 || !EntityTypes.TryParse(parts[0], out var type) || !int.TryParse(parts[1], out var id))
            {
                Console.Error.WriteLine(
                    $"'{args[at]}' is not a document. A document is <type>:<id>, such as effect:2205. " +
                    $"Types: {string.Join(", ", Enum.GetValues<EntityType>().Select(EntityTypes.Slug))}.");
                return 2;
            }

            keys.Add(new DocumentKey(EntityTypes.Slug(type), id));
        }

        var documents = Console.Out;
        Console.SetOut(Console.Error);

        var printed = new PrintTarget(keys, documents);

        await using (printed)
        {
            await ExportRun.RunAsync(options, printed);
        }

        foreach (var absent in printed.Absent) Console.Error.WriteLine($"{absent.Slug} {absent.Id} is not in the export.");

        return printed.Absent.Count > 0 ? 1 : 0;
    }
    case "patch-notes":
        await PatchNoteWriter.WriteAsync(Argument(args, OutputFlag) ?? options.ResolvedOutputDir, CancellationToken.None);
        return 0;
    case "usmap":
        return await UsmapGenerateCommand.RunAsync(options) ? 0 : 1;
    case "dump":
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("dump needs a path filter, e.g. dump BP_DS_ButtonStyle_TalentTreeNode");
            return 2;
        }

        var limit = args.Length > 2 && int.TryParse(args[2], out var many) ? many : 1;

        await DumpCommand.RunAsync(options, args[1], limit);
        return 0;
    }
    case "blueprints":
        return await BlueprintsCommand.RunAsync(options, args.Length > 1 ? args[1] : null);
    case "dump-all":
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("dump-all needs a destination folder. That folder must not be output/.");
            return 2;
        }

        return await DumpAll.RunAsync(options, Path.GetFullPath(args[1]));
    }
    default:
        Console.Error.WriteLine(
            $"""
             Unknown command '{command}'.

             With no command, the extractor writes the whole export: every entity as its type's
             document under export-<steam build id>/, and every image under ui/.

               --usmap                      recover the mappings first, and stop before exporting if
                                            they come back short
               --output <path>              a folder laid out like the store, holding
                                            export-<steam build id>/ and ui/, output/ unless a
                                            remote store is named
               --connection-string <value>  an Azure Blob container, '{StorageDefaults.Name}' unless the
                                            string names another, also read from the
                                            {ConnectionStringVariable} variable
               --bucket <name>              an S3 bucket, its region and credentials from the AWS SDK's
                                            own configuration chain, also read from the {BucketVariable}
                                            variable

               --install <path>             the game's install folder, otherwise the
                                            {ExtractorOptions.InstallVariable} variable, otherwise
                                            found in the Steam libraries

             Commands:
               documents [<type>:<id> ...]
                                     run the export with no file written, and print each named
                                     document as its line of entities.jsonl, or every document with
                                     none named; the run's counts go to the error stream
               usmap                 recover the mappings without exporting
               patch-notes           write each export folder's {PatchNotesFile.FileName} against the
                                     build before it, with no game install
               dump <filter> [count] write every export of the matching cooked assets as JSON under
                                     output/dump, for reading an asset the export does not carry
               blueprints [filter]   write every cooked blueprint under blueprints/, one folder per
                                     package: defaults.json holds the class defaults and components,
                                     and each function or ubergraph is a pseudo-code .txt; a filter
                                     names the packages to write and keeps the rest of the folder
               dump-all <folder>     write the whole evidence base for every ability and gameplay
                                     effect the export carries into the named folder: property trees,
                                     expanded modifier magnitudes, Blueprint bytecode, the constants
                                     and tag tables, every curve table, the locres and the config

             Environment:
               FELLOWSHIP_INSTALL    the game's install folder, otherwise found in the Steam libraries
               FELLOWSHIP_USMAP      a .usmap for this build, otherwise the one the usmap command wrote
               FELLOWSHIP_BUILD      names the build the export folder is filed under, otherwise the
                                     Steam appmanifest for the install supplies it
               FELLOWSHIP_UE_VERSION engine version override, e.g. 5.6 or GAME_UE5_6
             """);
        return 1;
}
}

static string? Argument(string[] args, string name)
{
    var at = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
    return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
}
