using Microsoft.Build.Locator;

namespace Contoso.Discovery;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        MSBuildLocator.RegisterDefaults();
        return await Runner.RunAsync(args);
    }
}
