using Spoofed.Server.Game;

namespace Spoofed.Server.Tests;

public class JoinCodeTests
{
    [Fact]
    public void Generate_UsesFourLettersWithNoVowels()
    {
        for (var i = 0; i < 500; i++)
        {
            var code = JoinCodes.Generate();
            Assert.Equal(JoinCodes.Length, code.Length);
            Assert.All(code, c => Assert.Contains(c, JoinCodes.Alphabet));
            Assert.DoesNotContain(code, c => "AEIOUY".Contains(c));
        }
    }

    [Theory]
    [InlineData("bcdf", "BCDF")]
    [InlineData(" bc-df ", "BCDF")]
    [InlineData(null, "")]
    public void Normalize_CleansInput(string? input, string expected) =>
        Assert.Equal(expected, JoinCodes.Normalize(input));
}
