// Copyright (c) Chris Wolfgang. All rights reserved. SPDX-License-Identifier: LicenseRef-TBD

using System.Xml.Linq;

namespace Wolfgang.Wms.UnitTests.Architecture;

/// <summary>
/// Locates the repository checkout the tests run from, so architecture tests can read project files.
/// </summary>
internal static class RepositoryFiles
{
    private const string SolutionFileName = "Wolfgang.Wms.slnx";



    /// <summary>
    /// The top-level folders that hold projects. Anything else under the root may be another checkout (a worktree in
    /// <c>.claude/worktrees</c>, an extracted archive) whose projects are not this one's.
    /// </summary>
    private static readonly string[] SourceFolders = ["src", "tests", "benchmarks", "examples"];



    /// <summary>
    /// The repository root: the nearest ancestor of the test output directory that holds the solution file.
    /// </summary>
    public static string Root { get; } = FindRoot(AppContext.BaseDirectory);



    /// <summary>
    /// Walks up from <paramref name="startDirectory"/> to the directory holding the solution file.
    /// </summary>
    /// <exception cref="InvalidOperationException">No ancestor of <paramref name="startDirectory"/> holds the solution file.</exception>
    public static string FindRoot(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"{SolutionFileName} not found above {startDirectory}");
    }



    /// <summary>
    /// Every project file under the repository (source, tests, benchmarks), as repository-relative paths
    /// with forward slashes, sorted.
    /// </summary>
    public static IReadOnlyList<string> ProjectPaths()
    {
        return SourceFolders
            .Select(folder => Path.Combine(Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.csproj", SearchOption.AllDirectories))
            .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(p => Path.GetRelativePath(Root, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
    }



    /// <summary>
    /// The files MSBuild adds to every project by itself (<c>Directory.Build.props</c> and its like): a reference in one
    /// of them reaches projects whose own file does not name it, so every reference rule covers them too.
    /// </summary>
    public static IReadOnlyList<string> SharedBuildFiles()
    {
        return Directory
            .EnumerateFiles(Root, "Directory.*", SearchOption.TopDirectoryOnly)
            .Concat(SourceFolders.Where(folder => Directory.Exists(Path.Combine(Root, folder))).SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root, folder), "Directory.*", SearchOption.AllDirectories)))
            .Where(p => p.EndsWith(".props", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".targets", StringComparison.OrdinalIgnoreCase))
            .Select(p => Path.GetRelativePath(Root, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();
    }



    /// <summary>
    /// Loads a project file by repository-relative path.
    /// </summary>
    public static XDocument LoadProject(string relativeProjectPath)
    {
        return XDocument.Load(Path.Combine(Root, relativeProjectPath));
    }
}
