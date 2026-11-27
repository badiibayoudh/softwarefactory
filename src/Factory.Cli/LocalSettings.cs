namespace Factory;

internal sealed record LocalSettings(string Gateway, IReadOnlyList<Tool> Tools)
{
    public static LocalSettings Read()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var tools = Path.Combine(local, "software-factory", "tools");
        return new(Environment.GetEnvironmentVariable("FACTORY_GATEWAY_URL") ?? "http://127.0.0.1:18790/v1", [
            new("git", "git", "--version", null),
            new("node", "node", "--version", null),
            new("dotnet", "dotnet", "--version", null),
            new("dagu", Path.Combine(tools, "dagu-2.27.0", "dagu.exe"), "version", "2.27.0"),
            new("gh", Path.Combine(tools, "gh-2.106.0", "bin", "gh.exe"), "--version", "2.106.0"),
            new("cline", Path.Combine(tools, "cline-3.0.76", "node_modules", "@cline", "cli-windows-x64", "bin", "cline.exe"), "--version", "3.0.76")
        ]);
    }
}

internal sealed record Tool(string Id, string Executable, string VersionArgument, string? PinnedVersion);
internal sealed record Check(string Name, bool Ready, string Code, string? Version = null, string? Transport = null);
