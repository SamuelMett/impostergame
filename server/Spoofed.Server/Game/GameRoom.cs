using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Game;

/// <summary>
/// One live game: the players, the current round and the scores. This class is the whole
/// rulebook and has no networking in it, so it can be tested directly.
/// It is not thread-safe on its own: callers lock <see cref="Sync"/> around every use.
/// </summary>
public sealed partial class GameRoom
{
    private readonly Random _random;
    private readonly TimeProvider _time;
    private readonly List<Player> _players = [];
    private readonly Queue<QuestionPair> _deck;
    private Round? _round;
    private string? _lastSpooferId;

    public GameRoom(string code, QuestionSet set, GameSettings settings, Random? random = null, TimeProvider? time = null)
    {
        if (set.Pairs.Count == 0) throw new ArgumentException("A question set needs at least one pair.", nameof(set));

        _random = random ?? Random.Shared;
        _time = time ?? TimeProvider.System;

        Code = code;
        Set = set;
        HostToken = NewToken();
        TotalRounds = Math.Clamp(settings.Rounds, 1, set.Pairs.Count);
        Settings = settings with { Rounds = TotalRounds };

        var shuffled = set.Pairs.ToArray();
        _random.Shuffle(shuffled);
        _deck = new Queue<QuestionPair>(shuffled.Take(TotalRounds));

        LastActivity = _time.GetUtcNow();
    }

    /// <summary>Lock this object around any read or write of the room.</summary>
    public object Sync { get; } = new();

    public string Code { get; }
    public string HostToken { get; }
    public QuestionSet Set { get; }
    public GameSettings Settings { get; }
    public int TotalRounds { get; }
    public GamePhase Phase { get; private set; } = GamePhase.Lobby;
    public int RoundNumber => _round?.Number ?? 0;
    public string? HostConnectionId { get; set; }
    public DateTimeOffset LastActivity { get; private set; }
    public IReadOnlyList<Player> Players => _players;

    /// <summary>The current Spoofer's id. Only for tests and server-side logic; never send it to the host view early.</summary>
    internal string? CurrentSpooferId => _round?.SpooferId;

    public void Touch() => LastActivity = _time.GetUtcNow();

    // ───────────────────────────── Players ─────────────────────────────

    public Player AddPlayer(string rawName)
    {
        if (Phase == GamePhase.Finished) throw new GameException("This game has ended.");
        if (_players.Count >= GameRules.MaxPlayers) throw new GameException("This game is full.");

        var name = CleanName(rawName);
        if (_players.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new GameException("Someone already has that name. Try another one.");

        var player = new Player { Id = NewId(), Token = NewToken(), Name = name };
        _players.Add(player);
        return player;
    }

    public Player? FindPlayer(string playerId) => _players.FirstOrDefault(p => p.Id == playerId);

    public Player? FindPlayerByToken(string token) =>
        string.IsNullOrEmpty(token) ? null : _players.FirstOrDefault(p => FixedTimeEquals(p.Token, token));

    public bool IsHostToken(string token) => !string.IsNullOrEmpty(token) && FixedTimeEquals(HostToken, token);

    /// <summary>Removes a player (kicked or left). If they were the Spoofer mid-round, the round ends with no points.</summary>
    public bool RemovePlayer(string playerId)
    {
        var player = FindPlayer(playerId);
        if (player is null) return false;

        _players.Remove(player);

        if (_round is null || !_round.IsParticipant(playerId)) return true;

        _round.ParticipantIds.Remove(playerId);
        _round.Answers.Remove(playerId);
        _round.Votes.Remove(playerId);
        foreach (var voter in _round.Votes.Where(v => v.Value == playerId).Select(v => v.Key).ToList())
            _round.Votes.Remove(voter);

        var inProgress = Phase is GamePhase.Answering or GamePhase.Reveal or GamePhase.Voting;
        if (inProgress && _round.SpooferId == playerId)
        {
            _round.Outcome = new RoundOutcome(
                SpooferCaught: false,
                SpooferLeft: true,
                VoteCounts: new Dictionary<string, int>(),
                PointsAwarded: new Dictionary<string, int>());
            Phase = GamePhase.Results;
        }

        return true;
    }

    // ───────────────────────────── Round flow ─────────────────────────────

    public bool CanStartRound =>
        Phase is GamePhase.Lobby or GamePhase.Results
        && _deck.Count > 0
        && _players.Count(p => p.Connected) >= GameRules.MinPlayers;

    public bool IsLastRound => _deck.Count == 0;

    public void StartRound()
    {
        if (Phase is not (GamePhase.Lobby or GamePhase.Results))
            throw new GameException("Finish the current round first.");
        if (_deck.Count == 0)
            throw new GameException("That was the last round. Show the final scores.");

        var participants = _players.Where(p => p.Connected).ToList();
        if (participants.Count < GameRules.MinPlayers)
            throw new GameException($"You need at least {GameRules.MinPlayers} players connected to start a round.");

        var spoofer = PickSpoofer(participants);
        spoofer.TimesSpoofer++;
        _lastSpooferId = spoofer.Id;

        _round = new Round
        {
            Number = RoundNumber + 1,
            Pair = _deck.Dequeue(),
            SpooferId = spoofer.Id,
            SpooferName = spoofer.Name,
            ParticipantIds = participants.Select(p => p.Id).ToList(),
        };
        Phase = GamePhase.Answering;
    }

    /// <summary>
    /// Picks fairly: only players who've been the Spoofer the fewest times are eligible,
    /// and last round's Spoofer is skipped when anyone else is eligible.
    /// </summary>
    private Player PickSpoofer(List<Player> participants)
    {
        var fewest = participants.Min(p => p.TimesSpoofer);
        var pool = participants.Where(p => p.TimesSpoofer == fewest).ToList();
        if (pool.Count > 1) pool.RemoveAll(p => p.Id == _lastSpooferId);
        return pool[_random.Next(pool.Count)];
    }

    public void SubmitAnswer(string playerId, string rawAnswer)
    {
        RequirePhase(GamePhase.Answering, "Answers are closed for this round.");
        RequireParticipant(playerId);

        var answer = CollapseWhitespace(rawAnswer ?? "");
        if (answer.Length == 0) throw new GameException("Type an answer first.");
        if (answer.Length > GameRules.MaxAnswerLength)
            throw new GameException($"Keep your answer under {GameRules.MaxAnswerLength} characters.");

        _round!.Answers[playerId] = answer;
    }

    public void RevealAnswers()
    {
        RequirePhase(GamePhase.Answering, "There are no answers to reveal right now.");
        Phase = GamePhase.Reveal;
    }

    public void StartVoting()
    {
        RequirePhase(GamePhase.Reveal, "Reveal the answers before voting.");
        Phase = GamePhase.Voting;
    }

    public void SubmitVote(string voterId, string targetId)
    {
        RequirePhase(GamePhase.Voting, "Voting isn't open right now.");
        RequireParticipant(voterId);
        if (voterId == targetId) throw new GameException("You can't vote for yourself.");
        if (!_round!.IsParticipant(targetId)) throw new GameException("That player isn't in this round.");

        _round.Votes[voterId] = targetId;
    }

    /// <summary>
    /// Counts the votes. The Spoofer is caught only with strictly the most votes;
    /// a tie for first means they slip away.
    /// </summary>
    public void CloseVoting()
    {
        RequirePhase(GamePhase.Voting, "Voting isn't open right now.");
        var round = _round!;

        var counts = round.Votes.Values
            .GroupBy(id => id)
            .ToDictionary(g => g.Key, g => g.Count());

        var spooferVotes = counts.GetValueOrDefault(round.SpooferId);
        var caught = spooferVotes > 0 && counts.Where(c => c.Key != round.SpooferId).All(c => c.Value < spooferVotes);

        var points = new Dictionary<string, int>();
        foreach (var (voter, target) in round.Votes)
        {
            if (target == round.SpooferId) points[voter] = GameRules.CorrectVotePoints;
        }
        if (!caught) points[round.SpooferId] = GameRules.EscapePoints;

        foreach (var (playerId, earned) in points)
        {
            var player = FindPlayer(playerId);
            if (player is not null) player.Score += earned;
        }

        round.Outcome = new RoundOutcome(caught, SpooferLeft: false, counts, points);
        Phase = GamePhase.Results;
    }

    public void EndGame()
    {
        if (Phase is GamePhase.Answering or GamePhase.Reveal or GamePhase.Voting)
            throw new GameException("Finish the current round first.");
        Phase = GamePhase.Finished;
    }

    // ───────────────────────────── Views ─────────────────────────────

    public HostView ToHostView()
    {
        var round = _round;
        var showAnswers = Phase is GamePhase.Reveal or GamePhase.Voting or GamePhase.Results;

        var players = _players.Select(p => new PlayerSummary(
            p.Id,
            p.Name,
            p.Connected,
            p.Score,
            InRound: round?.IsParticipant(p.Id) == true && Phase != GamePhase.Lobby,
            HasAnswered: round?.Answers.ContainsKey(p.Id) == true && Phase == GamePhase.Answering,
            HasVoted: round?.Votes.ContainsKey(p.Id) == true && Phase == GamePhase.Voting)).ToList();

        return new HostView(
            Code,
            Set.Id,
            Set.Title,
            Phase,
            RoundNumber,
            TotalRounds,
            Settings.TellSpooferUpFront,
            GameRules.MinPlayers,
            players,
            ParticipantCount: InRoundPhase ? round!.ParticipantIds.Count : 0,
            AnsweredCount: Phase == GamePhase.Answering ? round!.Answers.Count : 0,
            VotedCount: Phase == GamePhase.Voting ? round!.Votes.Count : 0,
            RealQuestion: showAnswers ? round!.Pair.Question : null,
            Answers: showAnswers ? BuildAnswers(round!) : [],
            Result: Phase == GamePhase.Results ? BuildResult(round!) : null,
            Scoreboard: BuildScoreboard(),
            CanStartRound,
            IsLastRound);
    }

    public PlayerView ToPlayerView(Player player)
    {
        var round = _round;
        var inRound = InRoundPhase && round!.IsParticipant(player.Id);
        var isSpoofer = inRound && round!.SpooferId == player.Id;
        var roleKnown = inRound && (Settings.TellSpooferUpFront || Phase != GamePhase.Answering);
        var showAnswers = inRound && Phase is GamePhase.Reveal or GamePhase.Voting or GamePhase.Results;
        var scoreboard = BuildScoreboard();

        string? question = null;
        if (inRound) question = isSpoofer ? round!.Pair.SpooferQuestion : round!.Pair.Question;

        var voteOptions = inRound && Phase == GamePhase.Voting
            ? round!.ParticipantIds
                .Where(id => id != player.Id)
                .Select(FindPlayer)
                .OfType<Player>()
                .Select(p => new VoteOption(p.Id, p.Name))
                .ToList()
            : [];

        var result = Phase == GamePhase.Results && round is not null ? BuildResult(round) : null;
        var pointsThisRound = result is not null ? round!.Outcome!.PointsAwarded.GetValueOrDefault(player.Id) : 0;

        return new PlayerView(
            Code,
            player.Id,
            player.Name,
            Set.Title,
            Phase,
            RoundNumber,
            TotalRounds,
            inRound,
            question,
            IsSpoofer: roleKnown ? isSpoofer : null,
            RealQuestion: showAnswers ? round!.Pair.Question : null,
            MyAnswer: inRound ? round!.Answers.GetValueOrDefault(player.Id) : null,
            Answers: showAnswers ? BuildAnswers(round!) : [],
            VoteOptions: voteOptions,
            MyVoteId: inRound && Phase is GamePhase.Voting or GamePhase.Results ? round!.Votes.GetValueOrDefault(player.Id) : null,
            Result: result,
            PointsThisRound: pointsThisRound,
            Score: player.Score,
            Rank: scoreboard.FirstOrDefault(s => s.PlayerId == player.Id)?.Rank ?? 0,
            Scoreboard: Phase is GamePhase.Results or GamePhase.Finished ? scoreboard : []);
    }

    private bool InRoundPhase => _round is not null && Phase is not (GamePhase.Lobby or GamePhase.Finished);

    private List<AnswerView> BuildAnswers(Round round) =>
        round.ParticipantIds
            .Select(FindPlayer)
            .OfType<Player>()
            .Select(p => new AnswerView(p.Id, p.Name, round.Answers.GetValueOrDefault(p.Id) ?? "(no answer)"))
            .ToList();

    private RoundResultView BuildResult(Round round)
    {
        var outcome = round.Outcome!;
        var tally = round.ParticipantIds
            .Select(FindPlayer)
            .OfType<Player>()
            .Select(p => new VoteTallyView(p.Id, p.Name, outcome.VoteCounts.GetValueOrDefault(p.Id)))
            .OrderByDescending(t => t.Votes)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new RoundResultView(
            round.Number,
            round.Pair.Question,
            round.Pair.SpooferQuestion,
            round.Pair.Answer,
            round.Pair.Explanation,
            round.SpooferId,
            round.SpooferName,
            outcome.SpooferCaught,
            outcome.SpooferLeft,
            tally);
    }

    /// <summary>Standard competition ranking: ties share a rank and the next rank is skipped (1, 1, 3).</summary>
    internal List<ScoreEntry> BuildScoreboard()
    {
        var ordered = _players
            .OrderByDescending(p => p.Score)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var entries = new List<ScoreEntry>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var rank = i > 0 && ordered[i].Score == ordered[i - 1].Score ? entries[i - 1].Rank : i + 1;
            entries.Add(new ScoreEntry(rank, ordered[i].Id, ordered[i].Name, ordered[i].Score));
        }
        return entries;
    }

    // ───────────────────────────── Helpers ─────────────────────────────

    private void RequirePhase(GamePhase phase, string message)
    {
        if (Phase != phase) throw new GameException(message);
    }

    private void RequireParticipant(string playerId)
    {
        if (_round is null || !_round.IsParticipant(playerId))
            throw new GameException("You're not in this round. You'll be in the next one.");
    }

    internal static string CleanName(string? rawName)
    {
        var name = CollapseWhitespace(rawName ?? "");
        if (name.Length == 0) throw new GameException("Enter a name.");
        if (name.Length > GameRules.MaxNameLength)
            throw new GameException($"Keep your name to {GameRules.MaxNameLength} characters or fewer.");
        if (name.Any(char.IsControl)) throw new GameException("That name has characters that aren't allowed.");
        return name;
    }

    private static string CollapseWhitespace(string value) => Whitespace().Replace(value, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    private static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(a),
            System.Text.Encoding.UTF8.GetBytes(b));
}
