#nullable enable
using Asm.MooBank.Domain.Entities.ReferenceData;
using Asm.MooBank.Modules.Reports.Services;

namespace Asm.MooBank.Modules.Reports.Tests.Services;

/// <summary>
/// Unit tests for <see cref="InflationIndex"/>. Unless a test says otherwise, the index holds one row, 2025-Q1 = 3%.
/// </summary>
[Trait("Category", "Unit")]
public class InflationIndexTests
{
    private static readonly DateOnly _dayBeforeQ1 = new(2024, 12, 31);

    /// <summary>
    /// Given a 3% quarter
    /// When the factor is taken across the whole quarter
    /// Then it is 1.03.
    /// </summary>
    [Fact]
    public void Factor_WholeQuarter_IsTheQuartersChange()
    {
        Assert.Equal(1.03, Index((2025, 1, 3m)).Factor(_dayBeforeQ1, new DateOnly(2025, 3, 31)), 12);
    }

    /// <summary>
    /// Given a 3% quarter
    /// When the factor is taken across each of its months
    /// Then every month carries an equal, geometric third of the change.
    /// </summary>
    [Theory]
    [InlineData(2024, 12, 31, 2025, 1, 31)]
    [InlineData(2025, 1, 31, 2025, 2, 28)]
    [InlineData(2025, 2, 28, 2025, 3, 31)]
    public void Factor_EachMonthOfQuarter_IsCubeRoot(int fy, int fm, int fd, int ty, int tm, int td)
    {
        Assert.Equal(Math.Pow(1.03, 1d / 3), Index((2025, 1, 3m)).Factor(new DateOnly(fy, fm, fd), new DateOnly(ty, tm, td)), 12);
    }

    /// <summary>
    /// Given a 30 day month
    /// When the factor is taken to its 15th
    /// Then half the month's change applies, geometrically.
    /// </summary>
    [Fact]
    public void Factor_PartOfMonth_InterpolatesByDay()
    {
        Assert.Equal(Math.Pow(1.03, 0.5 / 3), Index((2025, 1, 3m)).Factor(new DateOnly(2025, 3, 31), new DateOnly(2025, 4, 15)), 12);
    }

    /// <summary>
    /// Given dates after the latest CPI quarter
    /// When the factor is requested
    /// Then the latest quarter's rate carries forward.
    /// </summary>
    [Theory]
    [InlineData(2025, 6, 30, 1)]
    [InlineData(2026, 3, 31, 4)]
    public void Factor_AfterLatestQuarter_CarriesLatestRateForward(int y, int m, int d, int quarters)
    {
        Assert.Equal(Math.Pow(1.03, quarters), Index((2025, 1, 3m)).Factor(new DateOnly(2025, 3, 31), new DateOnly(y, m, d)), 12);
    }

    /// <summary>
    /// Given a quarter missing from the middle of the table, supplied out of order
    /// When the factor is taken across it
    /// Then the previous quarter's rate is used, and the following quarter keeps its own.
    /// </summary>
    [Fact]
    public void Factor_MissingMiddleQuarter_UsesPreviousRate()
    {
        var index = Index((2025, 2, 1m), (2024, 4, 3m));

        Assert.Equal(1.03, index.Factor(_dayBeforeQ1, new DateOnly(2025, 3, 31)), 12);
        Assert.Equal(1.01, index.Factor(new DateOnly(2025, 3, 31), new DateOnly(2025, 6, 30)), 12);
    }

    /// <summary>
    /// Given two dates
    /// When the factor is taken in both directions
    /// Then the two are reciprocals.
    /// </summary>
    [Fact]
    public void Factor_Reversed_IsReciprocal()
    {
        var index = Index((2025, 1, 3m));
        var a = new DateOnly(2025, 1, 17);
        var b = new DateOnly(2025, 8, 9);

        Assert.Equal(1d, index.Factor(a, b) * index.Factor(b, a), 12);
    }

    /// <summary>
    /// Given an index starting in 2025-Q1
    /// When coverage is checked
    /// Then it begins on the day before the quarter starts.
    /// </summary>
    [Theory]
    [InlineData(2024, 12, 30, false)]
    [InlineData(2024, 12, 31, true)]
    [InlineData(2030, 1, 1, true)]
    public void Covers_StartsTheDayBeforeTheFirstQuarter(int y, int m, int d, bool expected)
    {
        Assert.Equal(expected, Index((2025, 1, 3m)).Covers(new DateOnly(y, m, d)));
    }

    /// <summary>
    /// Given a date the index doesn't cover
    /// When a factor is requested
    /// Then it throws, because there is no honest answer.
    /// </summary>
    [Fact]
    public void Factor_UncoveredDate_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Index((2025, 1, 3m)).Factor(new DateOnly(2024, 12, 30), new DateOnly(2025, 3, 31)));
    }

    /// <summary>
    /// Given an empty CPI table
    /// When coverage is checked
    /// Then nothing is covered and there is no latest quarter.
    /// </summary>
    [Fact]
    public void From_EmptyTable_CoversNothing()
    {
        var index = InflationIndex.From([]);

        Assert.False(index.Covers(new DateOnly(2025, 3, 31)));
        Assert.False(index.Covers(DateOnly.MaxValue));
        Assert.Null(index.LatestQuarter);
    }

    /// <summary>
    /// Given several quarters out of order
    /// When the latest quarter is read
    /// Then it is the most recent one.
    /// </summary>
    [Fact]
    public void LatestQuarter_IsTheMostRecent()
    {
        Assert.Equal(new Quarter(2025, 2), Index((2025, 2, 1m), (2024, 4, 3m)).LatestQuarter);
    }

    /// <summary>
    /// Given the nominal index
    /// When it is used
    /// Then it covers everything and never changes a value.
    /// </summary>
    [Fact]
    public void None_CoversEverythingWithFactorOne()
    {
        Assert.True(InflationIndex.None.Covers(DateOnly.MinValue));
        Assert.Equal(1d, InflationIndex.None.Factor(DateOnly.MinValue, DateOnly.MaxValue));
        Assert.Null(InflationIndex.None.LatestQuarter);
    }

    private static InflationIndex Index(params (int Year, int Quarter, decimal Percent)[] rows) =>
        InflationIndex.From(rows.Select(r => new CpiChange { Quarter = new(r.Year, r.Quarter), ChangePercent = r.Percent }));
}
