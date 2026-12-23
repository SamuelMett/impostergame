using Spoofed.Server.Game;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Tests;

internal static class TestData
{
    public static QuestionSet Set(int pairs = 5) => new(
        "test",
        "Test set",
        null,
        null,
        Enumerable.Range(1, pairs)
            .Select(i => new QuestionPair($"Real question {i}?", $"Spoofer question {i}?", $"Answer {i}", null))
            .ToList());

    public static GameRoom Room(int pairs = 5, int rounds = 5, bool tellUpFront = false, int seed = 42) =>
        new("TEST", Set(pairs), new GameSettings(rounds, tellUpFront), new Random(seed));

    /// <summary>Adds connected players named P1..Pn.</summary>
    public static List<Player> AddPlayers(GameRoom room, int count)
    {
        var players = new List<Player>();
        for (var i = 1; i <= count; i++)
        {
            var p = room.AddPlayer($"P{i}");
            p.ConnectionId = $"conn-{i}";
            players.Add(p);
        }
        return players;
    }

    public static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Spoofed.sln"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Couldn't find Spoofed.sln above the test output folder.");
    }
}
