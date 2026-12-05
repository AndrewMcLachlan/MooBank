namespace Asm.MooBank.Domain.Tests;

/// <summary>
/// Unit tests for the <see cref="LikePattern"/> class.
/// </summary>
public class LikePatternTests
{
    /// <summary>
    /// Given a term with no metacharacters
    /// When Contains is called
    /// Then the term is wrapped in wildcards
    /// </summary>
    [Fact]
    [Trait("Category", "Unit")]
    public void Contains_PlainTerm_WrapsInWildcards()
    {
        Assert.Equal("%plumb%", LikePattern.Contains("plumb"));
    }

    /// <summary>
    /// Given a term containing LIKE metacharacters
    /// When Contains is called
    /// Then the metacharacters are escaped
    /// </summary>
    [Theory]
    [InlineData("50%", @"%50\%%")]
    [InlineData("a_b", @"%a\_b%")]
    [InlineData("[x]", @"%\[x]%")]
    [InlineData(@"a\b", @"%a\\b%")]
    [Trait("Category", "Unit")]
    public void Contains_Metacharacters_AreEscaped(string term, string expected)
    {
        Assert.Equal(expected, LikePattern.Contains(term));
    }
}
