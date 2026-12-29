using Obriy.Core;

namespace Obriy.Tests;

public class UpdateTests
{
    private static readonly Uri Feed = new(UpdateFeed.Latest);
    private static readonly Version Current = new(0, 3, 0, 0);
    private static readonly string Hash = new('a', 64);

    private static string Release(string tag, string url = "https://github.com/codmlifer/obriy/releases/download/x", string? digest = null, string extra = "") => $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":false{{extra}},"assets":[
          {"name":"Obriy-0.4.0-setup.exe","size":5,"digest":"{{digest ?? "sha256:" + Hash}}","browser_download_url":"{{url}}/s.exe"},
          {"name":"Obriy-0.4.0-portable.zip","size":7,"digest":"sha256:{{Hash}}","browser_download_url":"{{url}}/p.zip"}]}
        """;

    [Fact]
    public void Picks_file_for_the_way_the_browser_was_installed()
    {
        Assert.Equal("Obriy-0.4.0-setup.exe", UpdateFeed.Parse(Release("v0.4.0"), Feed, Current, installed: true)!.FileName);
        Assert.Equal(7, UpdateFeed.Parse(Release("v0.4.0"), Feed, Current, installed: false)!.Size);
    }

    [Theory]
    [InlineData("v0.3.0")]
    [InlineData("v0.2.9")]
    public void Ignores_same_and_older_versions(string tag) => Assert.Null(UpdateFeed.Parse(Release(tag), Feed, Current, true));

    [Fact]
    public void Compares_versions_as_numbers() =>
        Assert.Null(UpdateFeed.Parse(Release("v0.4.0"), Feed, new Version(0, 10, 0, 0), true));

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://github.com")]
    [InlineData("https://github.com.evil.example")]
    [InlineData("http://127.0.0.1:8000")]
    public void Rejects_files_from_other_sites(string url) =>
        Assert.Throws<FormatException>(() => UpdateFeed.Parse(Release("v0.4.0", url), Feed, Current, true));

    [Fact]
    public void Rejects_missing_checksum_and_odd_versions()
    {
        Assert.Throws<FormatException>(() => UpdateFeed.Parse(Release("v0.4.0", digest: ""), Feed, Current, true));
        Assert.Throws<FormatException>(() => UpdateFeed.Parse(Release("nightly"), Feed, Current, true));
        Assert.Throws<FormatException>(() => UpdateFeed.Parse(Release("v0.5.0"), Feed, Current, true)); // файла цієї версії немає
    }

    [Fact]
    public void Checks_downloaded_file()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abc");
            var good = new UpdatePackage(Current, "x", Feed, 3, "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD");
            Assert.True(UpdateFeed.Matches(path, good));
            File.WriteAllText(path, "abd");
            Assert.False(UpdateFeed.Matches(path, good));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Replaces_files_and_rolls_back_on_failure()
    {
        var root = Directory.CreateTempSubdirectory("obriy-test").FullName;
        try
        {
            string At(params string[] parts) => Path.Combine([root, .. parts]);
            Directory.CreateDirectory(At("new", "pages"));
            Directory.CreateDirectory(At("app", "pages"));
            File.WriteAllText(At("new", "a.txt"), "2");
            File.WriteAllText(At("new", "b.txt"), "2");
            File.WriteAllText(At("new", "pages", "c.txt"), "2");
            File.WriteAllText(At("app", "a.txt"), "1");
            File.WriteAllText(At("app", "pages", "c.txt"), "1");
            File.WriteAllText(At("app", "mine.txt"), "моє");

            using (File.Open(At("app", "pages", "c.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.ThrowsAny<IOException>(() => FolderUpdate.Apply(At("new"), At("app"), At("old")));
            Assert.Equal("1", File.ReadAllText(At("app", "a.txt")));
            Assert.False(File.Exists(At("app", "b.txt")));

            FolderUpdate.Apply(At("new"), At("app"), At("old"));
            Assert.Equal("222", File.ReadAllText(At("app", "a.txt")) + File.ReadAllText(At("app", "b.txt")) + File.ReadAllText(At("app", "pages", "c.txt")));
            Assert.Equal("моє", File.ReadAllText(At("app", "mine.txt")));
        }
        finally { Directory.Delete(root, true); }
    }
}
