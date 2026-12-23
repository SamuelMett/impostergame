using System.Text.Json;

namespace Spoofed.Server.Questions;

/// <summary>
/// Reads question sets from *.json files in one folder. Files are read on every call, so a
/// teacher can add or edit a set and it shows up without restarting the server.
/// Invalid files are skipped and logged rather than taking the whole app down.
/// </summary>
public sealed class QuestionSetRepository(string folder, ILogger<QuestionSetRepository> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public string Folder { get; } = folder;

    public IReadOnlyList<QuestionSet> GetAll()
    {
        if (!Directory.Exists(Folder))
        {
            logger.LogWarning("Question set folder {Folder} does not exist", Folder);
            return [];
        }

        var sets = new List<QuestionSet>();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(Folder, "*.json").Order(StringComparer.Ordinal))
        {
            var set = TryLoad(file);
            if (set is null) continue;

            if (!seenIds.Add(set.Id))
            {
                logger.LogWarning("Skipping {File}: another file already uses id {Id}", file, set.Id);
                continue;
            }

            sets.Add(set);
        }

        return sets;
    }

    public IReadOnlyList<QuestionSetSummary> GetSummaries() =>
        GetAll().Select(s => new QuestionSetSummary(s.Id, s.Title, s.Unit, s.Description, s.Pairs.Count)).ToList();

    public QuestionSet? Get(string id) =>
        GetAll().FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

    private QuestionSet? TryLoad(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var raw = JsonSerializer.Deserialize<QuestionSet>(stream, JsonOptions);
            var errors = Validate(raw);
            if (errors.Count > 0)
            {
                logger.LogWarning("Skipping {File}: {Errors}", file, string.Join("; ", errors));
                return null;
            }

            return Clean(raw!);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Skipping {File}: could not read it as a question set", file);
            return null;
        }
    }

    /// <summary>Returns a list of problems; empty means the set is usable.</summary>
    public static IReadOnlyList<string> Validate(QuestionSet? set)
    {
        var errors = new List<string>();
        if (set is null)
        {
            errors.Add("file is empty");
            return errors;
        }

        if (string.IsNullOrWhiteSpace(set.Id)) errors.Add("missing \"id\"");
        if (string.IsNullOrWhiteSpace(set.Title)) errors.Add("missing \"title\"");
        if (set.Pairs is null || set.Pairs.Count == 0)
        {
            errors.Add("needs at least one entry in \"pairs\"");
            return errors;
        }

        for (var i = 0; i < set.Pairs.Count; i++)
        {
            var pair = set.Pairs[i];
            if (pair is null)
            {
                errors.Add($"pair {i + 1} is empty");
                continue;
            }
            if (string.IsNullOrWhiteSpace(pair.Question)) errors.Add($"pair {i + 1} is missing \"question\"");
            if (string.IsNullOrWhiteSpace(pair.SpooferQuestion)) errors.Add($"pair {i + 1} is missing \"spooferQuestion\"");
        }

        return errors;
    }

    private static QuestionSet Clean(QuestionSet set) => set with
    {
        Id = set.Id.Trim(),
        Title = set.Title.Trim(),
        Unit = NullIfBlank(set.Unit),
        Description = NullIfBlank(set.Description),
        Pairs = set.Pairs.Select(p => new QuestionPair(
            p.Question.Trim(),
            p.SpooferQuestion.Trim(),
            NullIfBlank(p.Answer),
            NullIfBlank(p.Explanation))).ToList(),
    };

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
