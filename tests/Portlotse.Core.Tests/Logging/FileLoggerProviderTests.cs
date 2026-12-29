// Tests call the logger extension methods directly on purpose.
#pragma warning disable CA1848, CA1873

using FluentAssertions;
using Microsoft.Extensions.Logging;
using Portlotse.Core.Logging;
using Xunit;

namespace Portlotse.Core.Tests.Logging;

public sealed class FileLoggerProviderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "portlotse-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void Writes_entries_with_level_category_and_exception()
    {
        string path;
        using (var provider = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory }))
        {
            var logger = provider.CreateLogger("Test.Category");
            logger.LogInformation("hello {Name}", "world");
            logger.LogError(new InvalidOperationException("boom"), "failed");
            logger.LogDebug("not written");
            path = provider.CurrentFilePath;
        }

        var text = File.ReadAllText(path);
        text.Should().Contain("[INF] Test.Category: hello world");
        text.Should().Contain("[ERR] Test.Category: failed");
        text.Should().Contain("System.InvalidOperationException: boom");
        text.Should().NotContain("not written");
        Path.GetFileName(path).Should().MatchRegex(@"^portlotse-\d{8}\.log$");
    }

    [Fact]
    public void Minimum_level_is_configurable()
    {
        using var provider = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory, MinimumLevel = LogLevel.Debug });
        var logger = provider.CreateLogger("x");

        logger.IsEnabled(LogLevel.Debug).Should().BeTrue();
        logger.IsEnabled(LogLevel.Trace).Should().BeFalse();
        logger.IsEnabled(LogLevel.None).Should().BeFalse();
    }

    [Fact]
    public void Appends_to_an_existing_file()
    {
        string path;
        using (var first = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory }))
        {
            first.CreateLogger("a").LogWarning("first");
            path = first.CurrentFilePath;
        }

        using (var second = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory }))
        {
            second.CreateLogger("a").LogWarning("second");
        }

        File.ReadAllText(path).Should().Contain("first").And.Contain("second");
    }

    [Fact]
    public void Deletes_files_beyond_retention()
    {
        Directory.CreateDirectory(_directory);
        foreach (var day in new[] { "20000101", "20000102", "20000103" })
        {
            File.WriteAllText(Path.Combine(_directory, $"portlotse-{day}.log"), "old");
        }

        File.WriteAllText(Path.Combine(_directory, "other.txt"), "keep");

        using (var provider = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory, RetainedFileCount = 2 }))
        {
            provider.CreateLogger("a").LogInformation("today");
        }

        Directory.GetFiles(_directory).Select(Path.GetFileName).Should().BeEquivalentTo(
            "other.txt", "portlotse-20000103.log", FileLoggerProvider.FileName(DateTimeOffset.Now));
    }

    [Fact]
    public void Two_instances_do_not_overwrite_each_other()
    {
        using var first = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory });
        using var second = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory });

        first.CreateLogger("first").LogInformation("one");
        second.CreateLogger("second").LogInformation("two, a longer line");
        first.CreateLogger("first").LogInformation("three");
        second.CreateLogger("second").LogInformation("four");
        var path = first.CurrentFilePath;
        first.Dispose();
        second.Dispose();

        File.ReadAllLines(path).Select(line => line[(line.LastIndexOf(": ", StringComparison.Ordinal) + 2)..])
            .Should().Equal("one", "two, a longer line", "three", "four");
    }

    [Fact]
    public void Logging_after_dispose_is_ignored()
    {
        var provider = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory });
        var logger = provider.CreateLogger("a");
        provider.Dispose();

        var act = () => logger.LogInformation("late");

        act.Should().NotThrow();
    }

    [Fact]
    public void Same_category_returns_same_logger()
    {
        using var provider = new FileLoggerProvider(new FileLoggerOptions { Directory = _directory });

        provider.CreateLogger("a").Should().BeSameAs(provider.CreateLogger("a"));
    }
}
