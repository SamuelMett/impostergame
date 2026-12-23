using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Tests;

public class QuestionSetTests
{
    private static string BundledFolder() =>
        Path.Combine(TestData.RepoRoot(), "server", "Spoofed.Server", "QuestionSets");

    [Fact]
    public void BundledSets_AllLoad()
    {
        var folder = BundledFolder();
        var repo = new QuestionSetRepository(folder, NullLogger<QuestionSetRepository>.Instance);

        var fileCount = Directory.GetFiles(folder, "*.json").Length;
        Assert.Equal(fileCount, repo.GetAll().Count);
    }

    [Fact]
    public void Topic31_HasCompletePairs()
    {
        var repo = new QuestionSetRepository(BundledFolder(), NullLogger<QuestionSetRepository>.Instance);
        var set = repo.Get("3.1");

        Assert.NotNull(set);
        Assert.True(set.Pairs.Count >= 10);
        Assert.All(set.Pairs, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Answer));
            Assert.False(string.IsNullOrWhiteSpace(p.Explanation));
            Assert.NotEqual(p.Question, p.SpooferQuestion);
        });
        Assert.Equal(set.Pairs.Count, set.Pairs.Select(p => p.Question).Distinct().Count());
    }

    [Fact]
    public void InvalidFiles_AreSkippedNotFatal()
    {
        var folder = Directory.CreateTempSubdirectory("spoofed-sets-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "a-good.json"), JsonSerializer.Serialize(new
            {
                id = "good",
                title = "Good",
                pairs = new[] { new { question = "Q?", spooferQuestion = "S?" } },
            }));
            File.WriteAllText(Path.Combine(folder, "b-broken.json"), "{ not json");
            File.WriteAllText(Path.Combine(folder, "c-missing.json"), """{ "id": "x", "title": "X", "pairs": [ { "question": "Q?" } ] }""");
            File.WriteAllText(Path.Combine(folder, "d-dupe.json"), """{ "id": "GOOD", "title": "Dupe", "pairs": [ { "question": "Q?", "spooferQuestion": "S?" } ] }""");

            var repo = new QuestionSetRepository(folder, NullLogger<QuestionSetRepository>.Instance);

            var set = Assert.Single(repo.GetAll());
            Assert.Equal("good", set.Id);
            Assert.NotNull(repo.Get("GOOD"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void MissingFolder_ReturnsNoSets()
    {
        var repo = new QuestionSetRepository("/does/not/exist", NullLogger<QuestionSetRepository>.Instance);
        Assert.Empty(repo.GetAll());
    }
}
