namespace AddisEats.Api.Services;

/// <summary>
/// Shared guard that rejects storage or notification output paths located inside
/// the application content root, the web root, or the Git repository root, so
/// generated artifacts never land inside source control.
/// </summary>
internal static class RepositoryPathGuard
{
    public static void EnsureOutsideRepositoryRoots(
        string path,
        string contentRootPath,
        string? webRootPath)
    {
        var fullPath = Path.GetFullPath(path);
        if (IsWithinDirectory(fullPath, contentRootPath) ||
            (!string.IsNullOrWhiteSpace(webRootPath) &&
             IsWithinDirectory(fullPath, webRootPath)) ||
            (FindRepositoryRoot(contentRootPath) is { } repositoryRoot &&
             IsWithinDirectory(fullPath, repositoryRoot)))
        {
            throw new InvalidOperationException(
                "The configured output path must be outside the application, web, and repository roots.");
        }
    }

    public static bool IsWithinDirectory(string path, string directory)
    {
        var fullDirectory = Path.GetFullPath(directory);
        var relativePath = Path.GetRelativePath(fullDirectory, path);
        return relativePath == "." ||
               (!Path.IsPathRooted(relativePath) &&
                relativePath != ".." &&
                !relativePath.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    public static string? FindRepositoryRoot(string directory)
    {
        DirectoryInfo? current = new(Path.GetFullPath(directory));
        while (current is not null)
        {
            if (Directory.Exists(Path.Combine(current.FullName, ".git")) ||
                File.Exists(Path.Combine(current.FullName, ".git")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }
}
