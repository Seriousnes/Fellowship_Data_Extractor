using Fellowship.SDK.Documents;

namespace Fellowship.SDK.Tests;

public sealed class BuildVersionsFileTests
{
    private static readonly DateTimeOffset Live = new(2026, 10, 22, 8, 10, 50, TimeSpan.Zero);

    [Fact]
    public void A_written_file_reads_back_newest_build_first()
    {
        var text = BuildVersionsFile.Write(
        [
            new BuildVersion("999", "0.4.7.0"),
            new BuildVersion("1000", "0.5.0.0", Live, "Patch Notes - Weekly Update 0.5.0.0"),
        ]);

        Assert.Equal(
            [new BuildVersion("1000", "0.5.0.0", Live, "Patch Notes - Weekly Update 0.5.0.0"), new BuildVersion("999", "0.4.7.0")],
            BuildVersionsFile.Read(text));
        Assert.Contains("+00:00", text);
    }

    [Fact]
    public void Setting_a_listed_build_keeps_its_live_time_and_announcement()
    {
        var versions = BuildVersionsFile.With(
            [new BuildVersion("1000", "0.5.0.0", Live, "Patch Notes - Weekly Update 0.5.0.0")], "1000", "0.5.0.1");

        Assert.Equal([new BuildVersion("1000", "0.5.0.1", Live, "Patch Notes - Weekly Update 0.5.0.0")], versions);
    }

    [Fact]
    public void Setting_a_new_build_adds_it() =>
        Assert.Equal(
            ["1001", "1000"],
            BuildVersionsFile.Read(BuildVersionsFile.Write(
                BuildVersionsFile.With([new BuildVersion("1000", "0.5.0.0")], "1001", "0.5.1.0"))).Select(version => version.Build));
}
