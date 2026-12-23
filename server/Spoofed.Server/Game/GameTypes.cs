namespace Spoofed.Server.Game;

/// <summary>The stages a game moves through. Every round goes Answering → Reveal → Voting → Results.</summary>
public enum GamePhase
{
    Lobby,
    Answering,
    Reveal,
    Voting,
    Results,
    Finished,
}

/// <summary>Thrown when a request breaks the game rules. The message is safe to show to players.</summary>
public sealed class GameException(string message) : Exception(message);

/// <summary>Options the teacher picks when creating a game.</summary>
/// <param name="Rounds">How many rounds to play. Clamped to the number of question pairs in the set.</param>
/// <param name="TellSpooferUpFront">
/// When false (default) the Spoofer only learns their role when answers are revealed.
/// When true they see "You're the Spoofer" while answering.
/// </param>
public sealed record GameSettings(int Rounds = 8, bool TellSpooferUpFront = false);

public static class GameRules
{
    public const int MinPlayers = 3;
    public const int MaxPlayers = 60;
    public const int MaxNameLength = 16;
    public const int MaxAnswerLength = 80;

    /// <summary>Points for each player who votes for the Spoofer.</summary>
    public const int CorrectVotePoints = 100;

    /// <summary>Points for the Spoofer when the class doesn't catch them.</summary>
    public const int EscapePoints = 200;
}

public sealed class Player
{
    public required string Id { get; init; }
    public required string Token { get; init; }
    public required string Name { get; init; }
    public string? ConnectionId { get; set; }
    public bool Connected => ConnectionId is not null;
    public int Score { get; set; }
    public int TimesSpoofer { get; set; }
}

internal sealed class Round
{
    public required int Number { get; init; }
    public required Questions.QuestionPair Pair { get; init; }
    public required string SpooferId { get; init; }
    public required string SpooferName { get; init; }
    public required List<string> ParticipantIds { get; init; }
    public Dictionary<string, string> Answers { get; } = new();
    public Dictionary<string, string> Votes { get; } = new();
    public RoundOutcome? Outcome { get; set; }

    public bool IsParticipant(string playerId) => ParticipantIds.Contains(playerId);
}

internal sealed record RoundOutcome(
    bool SpooferCaught,
    bool SpooferLeft,
    IReadOnlyDictionary<string, int> VoteCounts,
    IReadOnlyDictionary<string, int> PointsAwarded);
