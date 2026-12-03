namespace TestProofStudio.Core.Services;

public sealed class AppPaths
{
    public string RootDirectory { get; }
    public string DatabasePath => Path.Combine(RootDirectory, "testproof.db");
    public string CapturesDirectory => Path.Combine(RootDirectory, "captures");
    public string WorkbooksDirectory => Path.Combine(RootDirectory, "workbooks");
    public string ExportsDirectory => Path.Combine(RootDirectory, "exports");

    public AppPaths(string? rootDirectory = null)
    {
        RootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TestProofStudio")
            : rootDirectory;

        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(CapturesDirectory);
        Directory.CreateDirectory(WorkbooksDirectory);
        Directory.CreateDirectory(ExportsDirectory);
    }

    public string GetSessionCapturesDirectory(string sessionId)
    {
        var dir = Path.Combine(CapturesDirectory, sessionId);
        Directory.CreateDirectory(dir);
        return dir;
    }
}
