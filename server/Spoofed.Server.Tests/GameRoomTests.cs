using Spoofed.Server.Game;

namespace Spoofed.Server.Tests;

public class GameRoomTests
{
    // ───── Joining ─────

    [Fact]
    public void AddPlayer_TrimsAndCollapsesSpaces()
    {
        var room = TestData.Room();
        var p = room.AddPlayer("  Ada   Lovelace ");
        Assert.Equal("Ada Lovelace", p.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ThisNameIsWayTooLong")]
    public void AddPlayer_RejectsBadNames(string name)
    {
        var room = TestData.Room();
        Assert.Throws<GameException>(() => room.AddPlayer(name));
    }

    [Fact]
    public void AddPlayer_RejectsDuplicateNamesIgnoringCase()
    {
        var room = TestData.Room();
        room.AddPlayer("Sam");
        Assert.Throws<GameException>(() => room.AddPlayer("sAM"));
    }

    [Fact]
    public void Tokens_AreUniqueAndFindable()
    {
        var room = TestData.Room();
        var a = room.AddPlayer("A");
        var b = room.AddPlayer("B");

        Assert.NotEqual(a.Token, b.Token);
        Assert.Same(b, room.FindPlayerByToken(b.Token));
        Assert.Null(room.FindPlayerByToken("nope"));
        Assert.True(room.IsHostToken(room.HostToken));
        Assert.False(room.IsHostToken(a.Token));
    }

    [Fact]
    public void Rounds_AreClampedToTheNumberOfPairs()
    {
        var room = TestData.Room(pairs: 3, rounds: 10);
        Assert.Equal(3, room.TotalRounds);
    }

    // ───── Starting a round ─────

    [Fact]
    public void StartRound_NeedsThreeConnectedPlayers()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 3);
        players[2].ConnectionId = null;

        Assert.False(room.CanStartRound);
        Assert.Throws<GameException>(room.StartRound);
    }

    [Fact]
    public void StartRound_GivesOnlyTheSpooferTheOtherQuestion()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 4);

        room.StartRound();

        Assert.Equal(GamePhase.Answering, room.Phase);
        var spooferId = room.CurrentSpooferId;
        foreach (var p in players)
        {
            var view = room.ToPlayerView(p);
            Assert.True(view.InRound);
            Assert.StartsWith(p.Id == spooferId ? "Spoofer question" : "Real question", view.Question);
            Assert.Null(view.IsSpoofer); // nobody knows their role while answering by default
        }
    }

    [Fact]
    public void TellSpooferUpFront_ShowsRoleWhileAnswering()
    {
        var room = TestData.Room(tellUpFront: true);
        var players = TestData.AddPlayers(room, 3);
        room.StartRound();

        var spoofer = players.Single(p => p.Id == room.CurrentSpooferId);
        Assert.True(room.ToPlayerView(spoofer).IsSpoofer);
        Assert.False(room.ToPlayerView(players.First(p => p != spoofer)).IsSpoofer);
    }

    [Fact]
    public void HostView_HidesTheRealQuestionAndSpooferWhileAnswering()
    {
        var room = TestData.Room();
        TestData.AddPlayers(room, 3);
        room.StartRound();

        var view = room.ToHostView();
        Assert.Null(view.RealQuestion);
        Assert.Empty(view.Answers);
        Assert.Null(view.Result);
    }

    [Fact]
    public void PlayerWhoJoinsMidRound_WaitsForTheNextRound()
    {
        var room = TestData.Room();
        TestData.AddPlayers(room, 3);
        room.StartRound();

        var late = room.AddPlayer("Late");
        late.ConnectionId = "late";

        Assert.False(room.ToPlayerView(late).InRound);
        Assert.Null(room.ToPlayerView(late).Question);
        Assert.Throws<GameException>(() => room.SubmitAnswer(late.Id, "hi"));
    }

    // ───── Answering ─────

    [Fact]
    public void SubmitAnswer_CanBeChangedUntilReveal()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 3);
        room.StartRound();

        room.SubmitAnswer(players[0].Id, "first");
        room.SubmitAnswer(players[0].Id, "  second  ");
        Assert.Equal("second", room.ToPlayerView(players[0]).MyAnswer);
        Assert.Equal(1, room.ToHostView().AnsweredCount);

        room.RevealAnswers();
        Assert.Throws<GameException>(() => room.SubmitAnswer(players[0].Id, "third"));
    }

    [Fact]
    public void SubmitAnswer_RejectsEmptyAndTooLong()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 3);
        room.StartRound();

        Assert.Throws<GameException>(() => room.SubmitAnswer(players[0].Id, "   "));
        Assert.Throws<GameException>(() => room.SubmitAnswer(players[0].Id, new string('x', GameRules.MaxAnswerLength + 1)));
    }

    [Fact]
    public void Reveal_ShowsRealQuestionAnswersAndRoles()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 3);
        room.StartRound();
        room.SubmitAnswer(players[0].Id, "443");
        room.RevealAnswers();

        var host = room.ToHostView();
        Assert.StartsWith("Real question", host.RealQuestion);
        Assert.Equal(3, host.Answers.Count);
        Assert.Contains(host.Answers, a => a.Text == "443");
        Assert.Contains(host.Answers, a => a.Text == "(no answer)");
        Assert.Null(host.Result); // the Spoofer is still secret on the board

        foreach (var p in players)
            Assert.Equal(p.Id == room.CurrentSpooferId, room.ToPlayerView(p).IsSpoofer);
    }

    [Fact]
    public void PhasesMustGoInOrder()
    {
        var room = TestData.Room();
        TestData.AddPlayers(room, 3);

        Assert.Throws<GameException>(room.RevealAnswers);
        room.StartRound();
        Assert.Throws<GameException>(room.StartVoting);
        Assert.Throws<GameException>(room.CloseVoting);
        Assert.Throws<GameException>(room.StartRound);
        Assert.Throws<GameException>(room.EndGame);
    }

    // ───── Voting and scoring ─────

    private static (GameRoom room, List<Player> players, Player spoofer, List<Player> crew) VotingRoom(int count = 4)
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, count);
        room.StartRound();
        room.RevealAnswers();
        room.StartVoting();
        var spoofer = players.Single(p => p.Id == room.CurrentSpooferId);
        return (room, players, spoofer, players.Where(p => p != spoofer).ToList());
    }

    [Fact]
    public void Vote_RulesAreEnforced()
    {
        var (room, players, _, _) = VotingRoom();

        Assert.Throws<GameException>(() => room.SubmitVote(players[0].Id, players[0].Id));
        Assert.Throws<GameException>(() => room.SubmitVote(players[0].Id, "nobody"));

        var options = room.ToPlayerView(players[0]).VoteOptions;
        Assert.Equal(3, options.Count);
        Assert.DoesNotContain(options, o => o.PlayerId == players[0].Id);
    }

    [Fact]
    public void Vote_CanBeChanged()
    {
        var (room, players, _, _) = VotingRoom();
        room.SubmitVote(players[0].Id, players[1].Id);
        room.SubmitVote(players[0].Id, players[2].Id);

        Assert.Equal(players[2].Id, room.ToPlayerView(players[0]).MyVoteId);
        Assert.Equal(1, room.ToHostView().VotedCount);
    }

    [Fact]
    public void CaughtSpoofer_CorrectVotersScoreAndSpooferGetsNothing()
    {
        var (room, _, spoofer, crew) = VotingRoom();
        room.SubmitVote(crew[0].Id, spoofer.Id);
        room.SubmitVote(crew[1].Id, spoofer.Id);
        room.SubmitVote(crew[2].Id, crew[0].Id);
        room.SubmitVote(spoofer.Id, crew[2].Id);

        room.CloseVoting();

        var result = room.ToHostView().Result!;
        Assert.True(result.SpooferCaught);
        Assert.Equal(spoofer.Name, result.SpooferName);
        Assert.Equal(GameRules.CorrectVotePoints, crew[0].Score);
        Assert.Equal(GameRules.CorrectVotePoints, crew[1].Score);
        Assert.Equal(0, crew[2].Score);
        Assert.Equal(0, spoofer.Score);
        Assert.Equal(GameRules.CorrectVotePoints, room.ToPlayerView(crew[0]).PointsThisRound);
        Assert.Equal(2, result.Tally.First().Votes);
    }

    [Fact]
    public void TieForMostVotes_SpooferEscapes()
    {
        var (room, _, spoofer, crew) = VotingRoom();
        room.SubmitVote(crew[0].Id, spoofer.Id);
        room.SubmitVote(crew[1].Id, crew[2].Id);

        room.CloseVoting();

        Assert.False(room.ToHostView().Result!.SpooferCaught);
        Assert.Equal(GameRules.EscapePoints, spoofer.Score);
        Assert.Equal(GameRules.CorrectVotePoints, crew[0].Score); // a correct vote still counts
    }

    [Fact]
    public void NoVotes_SpooferEscapes()
    {
        var (room, _, spoofer, _) = VotingRoom();
        room.CloseVoting();
        Assert.False(room.ToHostView().Result!.SpooferCaught);
        Assert.Equal(GameRules.EscapePoints, spoofer.Score);
    }

    [Fact]
    public void SpooferLeavingMidRound_EndsTheRoundWithNoPoints()
    {
        var (room, _, spoofer, crew) = VotingRoom();
        room.SubmitVote(crew[0].Id, spoofer.Id);

        room.RemovePlayer(spoofer.Id);

        Assert.Equal(GamePhase.Results, room.Phase);
        var result = room.ToHostView().Result!;
        Assert.True(result.SpooferLeft);
        Assert.Equal(spoofer.Name, result.SpooferName);
        Assert.All(crew, p => Assert.Equal(0, p.Score));
    }

    [Fact]
    public void RemovingAVotedForPlayer_DropsVotesForThem()
    {
        var (room, _, _, crew) = VotingRoom();
        room.SubmitVote(crew[0].Id, crew[1].Id);
        room.RemovePlayer(crew[1].Id);

        Assert.Null(room.ToPlayerView(crew[0]).MyVoteId);
        Assert.Equal(0, room.ToHostView().VotedCount);
    }

    // ───── Whole game ─────

    [Fact]
    public void EveryoneIsSpooferOnceBeforeAnyoneRepeats()
    {
        var room = TestData.Room(pairs: 8, rounds: 8, seed: 7);
        var players = TestData.AddPlayers(room, 4);
        var spoofers = new List<string>();

        for (var i = 0; i < 8; i++)
        {
            room.StartRound();
            spoofers.Add(room.CurrentSpooferId!);
            room.RevealAnswers();
            room.StartVoting();
            room.CloseVoting();
        }

        Assert.Equal(4, spoofers.Take(4).Distinct().Count());
        Assert.Equal(4, spoofers.Skip(4).Distinct().Count());
        Assert.All(players, p => Assert.Equal(2, p.TimesSpoofer));
        for (var i = 1; i < spoofers.Count; i++) Assert.NotEqual(spoofers[i - 1], spoofers[i]);
    }

    [Fact]
    public void QuestionsDontRepeatWithinAGame()
    {
        var room = TestData.Room(pairs: 5, rounds: 5);
        var players = TestData.AddPlayers(room, 3);
        var crewQuestions = new HashSet<string>();

        for (var i = 0; i < 5; i++)
        {
            room.StartRound();
            var crew = players.First(p => p.Id != room.CurrentSpooferId);
            crewQuestions.Add(room.ToPlayerView(crew).Question!);
            room.RevealAnswers();
            room.StartVoting();
            room.CloseVoting();
        }

        Assert.Equal(5, crewQuestions.Count);
        Assert.True(room.IsLastRound);
        Assert.False(room.CanStartRound);
        Assert.Throws<GameException>(room.StartRound);

        room.EndGame();
        Assert.Equal(GamePhase.Finished, room.Phase);
        Assert.Throws<GameException>(() => room.AddPlayer("Too late"));
    }

    [Fact]
    public void Scoreboard_SharesRanksOnTies()
    {
        var room = TestData.Room();
        var players = TestData.AddPlayers(room, 4);
        players[0].Score = 300;
        players[1].Score = 100;
        players[2].Score = 300;
        players[3].Score = 0;

        var board = room.BuildScoreboard();

        Assert.Equal([1, 1, 3, 4], board.Select(e => e.Rank));
        Assert.Equal(["P1", "P3", "P2", "P4"], board.Select(e => e.Name));
    }
}
