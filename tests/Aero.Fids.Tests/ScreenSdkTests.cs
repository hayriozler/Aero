using System.ComponentModel;
using System.Diagnostics;

namespace Aero.Fids.Tests;

// The screen SDK is JavaScript: its tests are Sdk/*.test.js (language handling, route airport rotation), run here so that dotnet test covers them.
public class ScreenSdkTests
{
    [Fact]
    public async Task The_sdk_keeps_the_texts_of_every_language_and_follows_the_server()
    {
        var sdk = Path.Combine(RepositoryRoot.Path, "tests/Aero.Fids.Tests/Sdk");
        var scripts = new[] { "fids-client.test.js", "route-rotation.test.js" }.Select(f => Path.Combine(sdk, f));
        var start = new ProcessStartInfo("node", ["--test", "--test-reporter=spec", .. scripts])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        Process node;
        try
        {
            node = Process.Start(start)!;
        }
        catch (Win32Exception)
        {
            Assert.Skip("Node.js is not installed.");
            return;
        }

        using (node)
        {
            var output = node.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            var errors = node.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            await node.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(node.ExitCode == 0, await output + await errors);
        }
    }
}

internal static class RepositoryRoot
{
    public static string Path { get; } = Find();

    private static string Find()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(System.IO.Path.Combine(folder.FullName, "Aero.slnx")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Aero.slnx not found above the test folder.");
    }
}
