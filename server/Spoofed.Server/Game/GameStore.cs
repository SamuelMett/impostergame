using System.Collections.Concurrent;
using Microsoft.Extensions.Options;
using Spoofed.Server.Questions;

namespace Spoofed.Server.Game;

public sealed class GameOptions
{
    public string QuestionSetsPath { get; set; } = "QuestionSets";
    public int RoomIdleMinutes { get; set; } = 240;
    public int MaxRooms { get; set; } = 500;
}

/// <summary>
/// Keeps live games in memory. Games are short-lived (one class period), so there's no
/// database: restarting the server ends any games in progress.
/// </summary>
public sealed class GameStore(IOptions<GameOptions> options, TimeProvider time)
{
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _rooms.Count;

    public GameRoom Create(QuestionSet set, GameSettings settings)
    {
        if (_rooms.Count >= options.Value.MaxRooms)
            throw new GameException("The server is running too many games right now. Try again soon.");

        for (var attempt = 0; attempt < 50; attempt++)
        {
            var room = new GameRoom(JoinCodes.Generate(), set, settings, time: time);
            if (_rooms.TryAdd(room.Code, room)) return room;
        }

        throw new GameException("Couldn't make a join code. Try again.");
    }

    public GameRoom? Get(string? code)
    {
        var normalized = JoinCodes.Normalize(code);
        return normalized.Length == JoinCodes.Length && _rooms.TryGetValue(normalized, out var room) ? room : null;
    }

    public bool Remove(string code) => _rooms.TryRemove(code, out _);

    /// <summary>Drops games nobody has touched for a while. Returns how many were removed.</summary>
    public int RemoveIdle()
    {
        var cutoff = time.GetUtcNow() - TimeSpan.FromMinutes(options.Value.RoomIdleMinutes);
        var removed = 0;
        foreach (var (code, room) in _rooms)
        {
            DateTimeOffset last;
            lock (room.Sync) last = room.LastActivity;
            if (last < cutoff && _rooms.TryRemove(code, out _)) removed++;
        }
        return removed;
    }
}

public sealed class RoomCleanupService(GameStore store, ILogger<RoomCleanupService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            var removed = store.RemoveIdle();
            if (removed > 0) logger.LogInformation("Removed {Count} idle game(s)", removed);
        }
    }
}
