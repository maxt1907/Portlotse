using System.Text;

namespace Portlotse.Core.Tests.TestSupport;

/// <summary>Reads files from tests/Fixtures (copied to the output directory) byte-exact.</summary>
internal static class Fixture
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Path(string relativePath) =>
        System.IO.Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));

    /// <summary>Text exactly as stored (no BOM stripping, no line ending conversion).</summary>
    public static string Read(string relativePath) => StrictUtf8.GetString(File.ReadAllBytes(Path(relativePath)));

    public static string WithLf(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    public static string WithBom(string text) => "\uFEFF" + text;
}
