namespace Spoofed.Server.Questions;

/// <summary>One round's worth of questions.</summary>
/// <param name="Question">What everyone except the Spoofer is asked.</param>
/// <param name="SpooferQuestion">
/// What the Spoofer is asked instead. Write it so its answers could pass for answers to
/// <paramref name="Question"/>, e.g. "What port does HTTPS use?" vs "Pick a number between 20 and 500".
/// </param>
/// <param name="Answer">The expected answer to the real question, shown after voting.</param>
/// <param name="Explanation">One or two sentences that teach the idea, shown after voting.</param>
public sealed record QuestionPair(
    string Question,
    string SpooferQuestion,
    string? Answer = null,
    string? Explanation = null);

/// <summary>A topic the teacher can pick, loaded from a JSON file in the QuestionSets folder.</summary>
public sealed record QuestionSet(
    string Id,
    string Title,
    string? Unit,
    string? Description,
    IReadOnlyList<QuestionPair> Pairs);

public sealed record QuestionSetSummary(string Id, string Title, string? Unit, string? Description, int PairCount);
