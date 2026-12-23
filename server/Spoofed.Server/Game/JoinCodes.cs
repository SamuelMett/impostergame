using System.Security.Cryptography;

namespace Spoofed.Server.Game;

/// <summary>
/// Four-letter join codes. No vowels (so codes can't spell words) and no Y, so there's
/// nothing to misread on a projector. 20^4 = 160,000 possible codes.
/// </summary>
public static class JoinCodes
{
    public const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ";
    public const int Length = 4;

    public static string Generate() =>
        string.Create(Length, 0, static (span, _) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        });

    /// <summary>Uppercases and strips spaces and dashes so "bc-df" matches "BCDF".</summary>
    public static string Normalize(string? input) =>
        new((input ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
