using System.Reflection;
using FluentAssertions;
using Xunit;

namespace Portlotse.Core.Tests;

public class CoreAssemblyTests
{
    private static readonly Assembly Core = typeof(CoreAssembly).Assembly;

    [Fact]
    public void Core_targets_plain_net_without_platform_suffix()
    {
        var framework = Core.GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>();

        framework.Should().NotBeNull();
        framework!.FrameworkName.Should().StartWith(".NETCoreApp,");
        Core.GetCustomAttribute<System.Runtime.Versioning.TargetPlatformAttribute>()
            .Should().BeNull("Portlotse.Core must not target a specific OS");
    }

    [Fact]
    public void Core_does_not_reference_windows_or_winui_assemblies()
    {
        var forbidden = new[] { "Microsoft.WindowsAppSDK", "Microsoft.WinUI", "Microsoft.Windows.", "WinRT", "Portlotse.Windows", "Portlotse.App" };

        var references = Core.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty);

        references.Should().NotContain(name => forbidden.Any(f => name.StartsWith(f, StringComparison.Ordinal)));
    }
}
