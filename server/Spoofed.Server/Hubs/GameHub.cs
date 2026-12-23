using Microsoft.AspNetCore.SignalR;
using Spoofed.Server.Game;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Hubs;

public sealed record CreateGameRequest(string SetId, int Rounds = 8, bool TellSpooferUpFront = false);
public sealed record HostSession(string Code, string HostToken);
public sealed record PlayerSession(string Code, string PlayerId, string PlayerToken);

/// <summary>Names of the messages the server pushes to clients.</summary>
public static class ClientEvents
{
    public const string HostState = "hostState";
    public const string PlayerState = "playerState";
    /// <summary>The player was removed by the teacher, or the game is gone.</summary>
    public const string Removed = "removed";
    /// <summary>The same host or player opened the game in another tab; this tab should stop.</summary>
    public const string SessionReplaced = "sessionReplaced";
}

/// <summary>
/// Real-time endpoint for both the teacher (host) and students (players).
/// Every change sends a fresh snapshot to everyone in the game: the host gets the board view,
/// and each player gets their own view (only the Spoofer sees the Spoofer's question).
/// </summary>
public sealed class GameHub(GameStore store, QuestionSetRepository sets, ILogger<GameHub> logger) : Hub
{
    private const string CodeKey = "code";
    private const string RoleKey = "role";
    private const string PlayerIdKey = "playerId";
    private const string HostRole = "host";
    private const string PlayerRole = "player";

    // ───────────────────────────── Host ─────────────────────────────

    public async Task<HostSession> CreateGame(CreateGameRequest request)
    {
        var set = sets.Get(request.SetId ?? "") ?? throw new HubException("That topic wasn't found.");
        var room = Run(() => store.Create(set, new GameSettings(request.Rounds, request.TellSpooferUpFront)));

        lock (room.Sync) room.HostConnectionId = Context.ConnectionId;
        BindHost(room.Code);
        logger.LogInformation("Game {Code} created with set {SetId}", room.Code, set.Id);

        await Broadcast(room);
        return new HostSession(room.Code, room.HostToken);
    }

    public async Task<bool> RejoinHost(string code, string hostToken)
    {
        var room = store.Get(code);
        if (room is null) return false;

        string? previous;
        lock (room.Sync)
        {
            if (!room.IsHostToken(hostToken)) return false;
            previous = room.HostConnectionId;
            room.HostConnectionId = Context.ConnectionId;
            room.Touch();
        }

        BindHost(room.Code);
        if (previous is not null && previous != Context.ConnectionId)
            await Clients.Client(previous).SendAsync(ClientEvents.SessionReplaced);

        await Broadcast(room);
        return true;
    }

    public Task StartRound() => HostAction(r => r.StartRound());
    public Task RevealAnswers() => HostAction(r => r.RevealAnswers());
    public Task StartVoting() => HostAction(r => r.StartVoting());
    public Task CloseVoting() => HostAction(r => r.CloseVoting());
    public Task EndGame() => HostAction(r => r.EndGame());

    public async Task KickPlayer(string playerId)
    {
        string? kickedConnection = null;
        await HostAction(room =>
        {
            kickedConnection = room.FindPlayer(playerId)?.ConnectionId;
            room.RemovePlayer(playerId);
        });

        if (kickedConnection is not null)
            await Clients.Client(kickedConnection).SendAsync(ClientEvents.Removed, "The teacher removed you from the game.");
    }

    // ───────────────────────────── Players ─────────────────────────────

    public async Task<PlayerSession> JoinGame(string code, string name)
    {
        var room = store.Get(code) ?? throw new HubException("No game with that code. Check the board and try again.");

        Player player;
        lock (room.Sync)
        {
            player = Run(() => room.AddPlayer(name));
            player.ConnectionId = Context.ConnectionId;
            room.Touch();
        }

        BindPlayer(room.Code, player.Id);
        await Broadcast(room);
        return new PlayerSession(room.Code, player.Id, player.Token);
    }

    /// <summary>Reconnects a student after a refresh or Wi-Fi drop. Returns null if the game or player is gone.</summary>
    public async Task<PlayerSession?> RejoinPlayer(string code, string playerToken)
    {
        var room = store.Get(code);
        if (room is null) return null;

        Player? player;
        string? previous;
        lock (room.Sync)
        {
            player = room.FindPlayerByToken(playerToken);
            if (player is null) return null;
            previous = player.ConnectionId;
            player.ConnectionId = Context.ConnectionId;
            room.Touch();
        }

        BindPlayer(room.Code, player.Id);
        if (previous is not null && previous != Context.ConnectionId)
            await Clients.Client(previous).SendAsync(ClientEvents.SessionReplaced);

        await Broadcast(room);
        return new PlayerSession(room.Code, player.Id, player.Token);
    }

    public Task SubmitAnswer(string answer) => PlayerAction((room, playerId) => room.SubmitAnswer(playerId, answer));

    public Task SubmitVote(string targetPlayerId) => PlayerAction((room, playerId) => room.SubmitVote(playerId, targetPlayerId));

    public async Task LeaveGame()
    {
        await PlayerAction((room, playerId) => room.RemovePlayer(playerId));
        Context.Items.Clear();
    }

    // ───────────────────────────── Connection lifecycle ─────────────────────────────

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var room = store.Get(Context.Items[CodeKey] as string);
        if (room is not null)
        {
            var changed = false;
            lock (room.Sync)
            {
                if (IsRole(HostRole) && room.HostConnectionId == Context.ConnectionId)
                {
                    room.HostConnectionId = null;
                }
                else if (IsRole(PlayerRole) && Context.Items[PlayerIdKey] is string playerId)
                {
                    var player = room.FindPlayer(playerId);
                    if (player?.ConnectionId == Context.ConnectionId)
                    {
                        player.ConnectionId = null;
                        changed = true;
                    }
                }
            }

            if (changed) await Broadcast(room);
        }

        await base.OnDisconnectedAsync(exception);
    }

    // ───────────────────────────── Plumbing ─────────────────────────────

    private async Task HostAction(Action<GameRoom> action)
    {
        var room = store.Get(Context.Items[CodeKey] as string);
        if (room is null || !IsRole(HostRole)) throw new HubException("You're not hosting a game.");

        lock (room.Sync)
        {
            if (room.HostConnectionId != Context.ConnectionId)
                throw new HubException("This game is open as host in another tab.");
            Run(() => action(room));
            room.Touch();
        }

        await Broadcast(room);
    }

    private async Task PlayerAction(Action<GameRoom, string> action)
    {
        var room = store.Get(Context.Items[CodeKey] as string);
        if (room is null || !IsRole(PlayerRole) || Context.Items[PlayerIdKey] is not string playerId)
            throw new HubException("You're not in a game. Join with the code on the board.");

        lock (room.Sync)
        {
            var player = room.FindPlayer(playerId);
            if (player is null) throw new HubException("You're no longer in this game.");
            if (player.ConnectionId != Context.ConnectionId)
                throw new HubException("You're playing in another tab.");
            Run(() => action(room, playerId));
            room.Touch();
        }

        await Broadcast(room);
    }

    /// <summary>Builds every view under the lock, then sends them without holding it.</summary>
    private Task Broadcast(GameRoom room)
    {
        var sends = new List<Task>();
        lock (room.Sync)
        {
            if (room.HostConnectionId is { } host)
                sends.Add(Clients.Client(host).SendAsync(ClientEvents.HostState, room.ToHostView()));

            foreach (var player in room.Players)
            {
                if (player.ConnectionId is { } connection)
                    sends.Add(Clients.Client(connection).SendAsync(ClientEvents.PlayerState, room.ToPlayerView(player)));
            }
        }
        return Task.WhenAll(sends);
    }

    private void BindHost(string code)
    {
        Context.Items[CodeKey] = code;
        Context.Items[RoleKey] = HostRole;
        Context.Items.Remove(PlayerIdKey);
    }

    private void BindPlayer(string code, string playerId)
    {
        Context.Items[CodeKey] = code;
        Context.Items[RoleKey] = PlayerRole;
        Context.Items[PlayerIdKey] = playerId;
    }

    private bool IsRole(string role) => Context.Items[RoleKey] as string == role;

    /// <summary>Turns rule violations into messages the client can show.</summary>
    private static T Run<T>(Func<T> action)
    {
        try { return action(); }
        catch (GameException ex) { throw new HubException(ex.Message); }
    }

    private static void Run(Action action) => Run(() => { action(); return 0; });
}
