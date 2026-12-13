using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Content.Tests._FT14;

/// <summary>
/// The main and fork resource roots are mounted at the same virtual path, and the main root silently
/// wins when both hold a file. No path may therefore exist in both.
/// </summary>
[TestFixture]
public sealed class ResourceRootOverlapTest
{
    [Test]
    public void ResourceRootsDoNotOverlap()
    {
        var repository = FindRepository();
        var main = Path.Combine(repository, "Resources");
        var fork = Path.Combine(repository, "Content.FT14", "Resources");

        var shadowed = Directory.EnumerateFiles(fork, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(fork, file))
            .Where(file => File.Exists(Path.Combine(main, file)))
            .Order()
            .ToList();

        Assert.That(shadowed, Is.Empty, "these files exist in both Resources/ and Content.FT14/Resources/");
    }

    private static string FindRepository()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "Content.FT14", "Resources")))
                return dir.FullName;
        }

        throw new DirectoryNotFoundException("Could not find Content.FT14/Resources above the test binaries.");
    }
}
