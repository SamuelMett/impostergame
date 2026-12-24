using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Spoofed.Server.Game;
using Spoofed.Server.Hubs;
using Spoofed.Server.Network;
using Spoofed.Server.Questions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GameOptions>(builder.Configuration.GetSection("Game"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GameStore>();
builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<GameOptions>>().Value;
    var env = sp.GetRequiredService<IWebHostEnvironment>();
    var folder = Path.IsPathRooted(options.QuestionSetsPath)
        ? options.QuestionSetsPath
        : Path.Combine(env.ContentRootPath, options.QuestionSetsPath);
    return new QuestionSetRepository(folder, sp.GetRequiredService<ILogger<QuestionSetRepository>>());
});
builder.Services.AddHostedService<RoomCleanupService>();

builder.Services
    .AddSignalR(o => o.MaximumReceiveMessageSize = 8 * 1024)
    .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

builder.Services.ConfigureHttpJsonOptions(o =>
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

var app = builder.Build();

// The built React app (client/ → npm run build) lands in wwwroot and is served from here.
app.UseDefaultFiles();
app.UseStaticFiles();

var api = app.MapGroup("/api");

api.MapGet("/health", () => Results.Ok(new { status = "ok" }));

api.MapGet("/question-sets", (QuestionSetRepository sets) => sets.GetSummaries());

// Lets the host screen show a join address students can type, e.g. http://192.168.1.20:5080/play.
api.MapGet("/server-info", () => Results.Ok(new { lanAddresses = LanAddresses.Find() }));

app.MapHub<GameHub>("/hubs/game");

app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed so integration tests can boot the app with WebApplicationFactory.</summary>
public partial class Program;
