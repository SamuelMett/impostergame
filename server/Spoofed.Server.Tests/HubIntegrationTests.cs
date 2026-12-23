using System.Collections.Concurrent;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Spoofed.Server.Game;
using Spoofed.Server.Hubs;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Tests;

/// <summary>Plays a full round over real SignalR connections against the in-memory test server.</summary>
public class HubIntegrationTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private HubConnection Connect() =>
        new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/game"), o => o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler())
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)))
            .Build();

    /// <summary>Remembers the latest state each connection received, and lets a test wait for a condition.</summary>
    private sealed class Latest<T>
    {
        private readonly object _gate = new();
        private T? _value;
        private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Set(T value)
        {
            lock (_gate)
            {
                _value = value;
                _changed.TrySetResult();
                _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        public async Task<T> WaitFor(Func<T, bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                Task changed;
                lock (_gate)
                {
                    if (_value is not null && condition(_value)) return _value;
                    changed = _changed.Task;
                }
                await changed.WaitAsync(timeout.Token);
            }
        }
    }

    [Fact]
    public async Task QuestionSetsEndpoint_ListsTopic31()
    {
        var client = factory.CreateClient();
        var sets = await client.GetFromJsonAsync<List<QuestionSetSummary>>("/api/question-sets");
        Assert.Contains(sets!, s => s.Id == "3.1" && s.PairCount > 0);
    }

    [Fact]
    public async Task FullRound_OverSignalR()
    {
        await using var host = Connect();
        var hostState = new Latest<HostView>();
        host.On<HostView>(ClientEvents.HostState, hostState.Set);
        await host.StartAsync();

        var session = await host.InvokeAsync<HostSession>("CreateGame", new CreateGameRequest("3.1", Rounds: 2));
        Assert.Equal(JoinCodes.Length, session.Code.Length);

        var players = new List<(HubConnection conn, Latest<PlayerView> state, PlayerSession session)>();
        foreach (var name in new[] { "Ana", "Ben", "Cal", "Dee" })
        {
            var conn = Connect();
            var state = new Latest<PlayerView>();
            conn.On<PlayerView>(ClientEvents.PlayerState, state.Set);
            await conn.StartAsync();
            var joined = await conn.InvokeAsync<PlayerSession>("JoinGame", session.Code.ToLowerInvariant(), name);
            players.Add((conn, state, joined));
        }

        await hostState.WaitFor(h => h.Players.Count == 4 && h.CanStartRound);

        // Students can't drive the game.
        await Assert.ThrowsAsync<HubException>(() => players[0].conn.InvokeAsync("StartRound"));

        await host.InvokeAsync("StartRound");
        var views = new List<PlayerView>();
        foreach (var p in players) views.Add(await p.state.WaitFor(v => v.Phase == GamePhase.Answering));

        Assert.Single(views, v => v.Question != views.GroupBy(x => x.Question).OrderByDescending(g => g.Count()).First().Key);

        foreach (var p in players) await p.conn.InvokeAsync("SubmitAnswer", "443");
        await hostState.WaitFor(h => h.AnsweredCount == 4);

        await host.InvokeAsync("RevealAnswers");
        var revealed = await players[0].state.WaitFor(v => v.Phase == GamePhase.Reveal);
        Assert.NotNull(revealed.RealQuestion);
        Assert.Equal(4, revealed.Answers.Count);

        await host.InvokeAsync("StartVoting");
        var spooferIndex = -1;
        for (var i = 0; i < players.Count; i++)
        {
            var v = await players[i].state.WaitFor(x => x.Phase == GamePhase.Voting);
            if (v.IsSpoofer == true) spooferIndex = i;
        }
        Assert.NotEqual(-1, spooferIndex);

        var spooferId = players[spooferIndex].session.PlayerId;
        foreach (var (p, i) in players.Select((p, i) => (p, i)).Where(x => x.i != spooferIndex))
            await p.conn.InvokeAsync("SubmitVote", spooferId);

        await host.InvokeAsync("CloseVoting");
        var results = await hostState.WaitFor(h => h.Phase == GamePhase.Results);
        Assert.True(results.Result!.SpooferCaught);
        Assert.Equal(spooferId, results.Result.SpooferId);

        // A refreshed tab gets its seat back with its token.
        await using var rejoin = Connect();
        var rejoinState = new Latest<PlayerView>();
        rejoin.On<PlayerView>(ClientEvents.PlayerState, rejoinState.Set);
        await rejoin.StartAsync();
        var back = await rejoin.InvokeAsync<PlayerSession?>("RejoinPlayer", session.Code, players[0].session.PlayerToken);
        Assert.Equal(players[0].session.PlayerId, back!.PlayerId);
        var rejoined = await rejoinState.WaitFor(v => v.Phase == GamePhase.Results);
        Assert.Equal(players[0].session.PlayerId, rejoined.PlayerId);

        foreach (var p in players) await p.conn.DisposeAsync();
    }

    [Fact]
    public async Task JoinWithUnknownCode_GivesAFriendlyError()
    {
        await using var conn = Connect();
        await conn.StartAsync();
        var ex = await Assert.ThrowsAsync<HubException>(() => conn.InvokeAsync<PlayerSession>("JoinGame", "ZZZZ", "Ana"));
        Assert.Contains("No game with that code", ex.Message);
    }

    [Fact]
    public async Task RejoinHost_WithWrongToken_Fails()
    {
        await using var host = Connect();
        await host.StartAsync();
        var session = await host.InvokeAsync<HostSession>("CreateGame", new CreateGameRequest("3.1"));

        await using var other = Connect();
        await other.StartAsync();
        Assert.False(await other.InvokeAsync<bool>("RejoinHost", session.Code, "wrong"));
        Assert.True(await other.InvokeAsync<bool>("RejoinHost", session.Code, session.HostToken));

        // The store is shared by the whole test server.
        Assert.NotNull(factory.Services.GetRequiredService<GameStore>().Get(session.Code));
    }
}
