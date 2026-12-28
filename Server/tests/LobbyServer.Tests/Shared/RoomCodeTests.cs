using Game.Shared.Rooms;

namespace LobbyServer.Tests.Shared;

public sealed class RoomCodeTests
{
    [Fact]
    public void Alphabet_ExcludesConfusingCharacters()
    {
        foreach (var c in "01ILO")
        {
            Assert.DoesNotContain(c, RoomCode.Alphabet);
        }

        Assert.Equal(RoomCode.Alphabet.Length, RoomCode.Alphabet.Distinct().Count());
    }

    [Theory]
    [InlineData("ABCDE", "ABCDE")]
    [InlineData("  abcde ", "ABCDE")]
    [InlineData("x7k9m", "X7K9M")]
    public void TryNormalize_AcceptsValidInput(string input, string expected)
    {
        Assert.True(RoomCode.TryNormalize(input, out var normalized));
        Assert.Equal(expected, normalized);
        Assert.True(RoomCode.IsValid(normalized));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ABCD")]
    [InlineData("ABCDEF")]
    [InlineData("ABC0E")]
    [InlineData("ABCIE")]
    [InlineData("AB DE")]
    [InlineData("ABCDÉ")]
    public void TryNormalize_RejectsInvalidInput(string? input)
    {
        Assert.False(RoomCode.TryNormalize(input!, out var normalized));
        Assert.Null(normalized);
    }

    [Theory]
    [InlineData("abcde")]
    [InlineData(" ABCDE")]
    [InlineData(null)]
    public void IsValid_RejectsUnnormalizedCode(string? code)
    {
        Assert.False(RoomCode.IsValid(code!));
    }
}
