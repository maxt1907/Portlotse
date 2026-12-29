using FluentAssertions;
using Portlotse.Core.Platform;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.Platform;

public class WindowsPathTests
{
    [Theory]
    [InlineData(@"C:\Program Files", "a.exe", @"C:\Program Files\a.exe")]
    [InlineData(@"C:\Program Files\", "a.exe", @"C:\Program Files\a.exe")]
    [InlineData(@"C:\tools/", "a.exe", @"C:\tools\a.exe")]
    public void Join_uses_a_single_backslash(string directory, string file, string expected) =>
        WindowsPath.Join(directory, file).Should().Be(expected);

    [Fact]
    public void SplitPathList_trims_quotes_and_skips_empty_entries() =>
        WindowsPath.SplitPathList(@"C:\a; ""C:\b c"" ;;C:\d;").Should().Equal(@"C:\a", @"C:\b c", @"C:\d");

    [Fact]
    public void SplitPathList_of_null_is_empty() => WindowsPath.SplitPathList(null).Should().BeEmpty();

    [Fact]
    public void System32_prefers_the_absolute_path()
    {
        var env = new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows").WithFile(@"C:\Windows\System32\wsl.exe");

        WindowsPath.System32(env, "wsl.exe").Should().Be(@"C:\Windows\System32\wsl.exe");
    }

    [Fact]
    public void System32_falls_back_to_the_file_name()
    {
        WindowsPath.System32(new FakeSystemEnvironment(), "wsl.exe").Should().Be("wsl.exe");
        WindowsPath.System32(new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows"), "wsl.exe").Should().Be("wsl.exe");
    }
}
