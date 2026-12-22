using System.Text.RegularExpressions;

namespace Cauce.Payments.Tests;

internal static class RepositoryFiles
{
    public static string Root { get; } = Find(new DirectoryInfo(AppContext.BaseDirectory));

    private static string Find(DirectoryInfo folder) =>
        File.Exists(Path.Combine(folder.FullName, "Cauce.Payments.slnx")) ? folder.FullName : Find(folder.Parent!);
}

/// <summary>Documents that nobody checks end up lying. These are checked on every push.</summary>
public sealed partial class DocumentationTests
{
    private static readonly string[] Documents =
    [
        .. Directory.GetFiles(RepositoryFiles.Root, "*.md"),
        .. Directory.GetFiles(Path.Combine(RepositoryFiles.Root, "docs"), "*.md", SearchOption.AllDirectories),
    ];

    [Fact]
    public void Every_user_story_names_a_test_that_exists()
    {
        var stories = File.ReadAllText(Path.Combine(RepositoryFiles.Root, "docs", "product", "user-stories.md"));
        var tests = string.Join('\n', Directory
            .GetFiles(Path.Combine(RepositoryFiles.Root, "tests"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith("Tests.cs", StringComparison.Ordinal) || file.EndsWith("Contract.cs", StringComparison.Ordinal) || file.EndsWith(".spec.js", StringComparison.Ordinal))
            .Select(File.ReadAllText));
        var sections = StoryTitle().Split(stories)[1..];

        Assert.All(sections, story =>
        {
            var names = ProofName().Matches(story).Select(match => match.Groups[1].Value).ToList();
            Assert.NotEmpty(names);
            Assert.All(names, name => Assert.Contains(name, tests, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Every_link_between_documents_works()
    {
        var broken =
            from document in Documents
            from Match link in LocalLink().Matches(File.ReadAllText(document))
            let target = Path.GetFullPath(link.Groups[1].Value, Path.GetDirectoryName(document)!)
            where !File.Exists(target) && !Directory.Exists(target)
            select $"{Path.GetFileName(document)}: {link.Groups[1].Value}";

        Assert.Empty(broken);
    }

    [GeneratedRegex(@"^## (?=\d)", RegexOptions.Multiline)]
    private static partial Regex StoryTitle();

    [GeneratedRegex("^- Proof: `(.+)`$", RegexOptions.Multiline)]
    private static partial Regex ProofName();

    [GeneratedRegex(@"\]\((?!https?:|#)([^)#]+)")]
    private static partial Regex LocalLink();
}
