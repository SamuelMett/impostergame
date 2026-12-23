namespace Spoofed.Server.Game;

// Snapshots sent to clients. The host view is projected on the board, so it never
// shows who the Spoofer is or the real question until the right phase.

public sealed record PlayerSummary(
    string Id,
    string Name,
    bool Connected,
    int Score,
    bool InRound,
    bool HasAnswered,
    bool HasVoted);

public sealed record AnswerView(string PlayerId, string Name, string Text);

public sealed record VoteTallyView(string PlayerId, string Name, int Votes);

public sealed record VoteOption(string PlayerId, string Name);

public sealed record ScoreEntry(int Rank, string PlayerId, string Name, int Score);

public sealed record RoundResultView(
    int RoundNumber,
    string RealQuestion,
    string SpooferQuestion,
    string? Answer,
    string? Explanation,
    string SpooferId,
    string SpooferName,
    bool SpooferCaught,
    bool SpooferLeft,
    IReadOnlyList<VoteTallyView> Tally);

public sealed record HostView(
    string Code,
    string SetId,
    string SetTitle,
    GamePhase Phase,
    int RoundNumber,
    int TotalRounds,
    bool TellSpooferUpFront,
    int MinPlayers,
    IReadOnlyList<PlayerSummary> Players,
    int ParticipantCount,
    int AnsweredCount,
    int VotedCount,
    string? RealQuestion,
    IReadOnlyList<AnswerView> Answers,
    RoundResultView? Result,
    IReadOnlyList<ScoreEntry> Scoreboard,
    bool CanStartRound,
    bool IsLastRound);

public sealed record PlayerView(
    string Code,
    string PlayerId,
    string Name,
    string SetTitle,
    GamePhase Phase,
    int RoundNumber,
    int TotalRounds,
    bool InRound,
    string? Question,
    bool? IsSpoofer,
    string? RealQuestion,
    string? MyAnswer,
    IReadOnlyList<AnswerView> Answers,
    IReadOnlyList<VoteOption> VoteOptions,
    string? MyVoteId,
    RoundResultView? Result,
    int PointsThisRound,
    int Score,
    int Rank,
    IReadOnlyList<ScoreEntry> Scoreboard);
