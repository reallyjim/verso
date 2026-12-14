using Verso.Application.Summary;

namespace Verso.Application.Tests;

/// <summary>How the Summary page's era chart is built from per-decade counts (docs/SPEC.md 12.6).</summary>
public class SummaryTests
{
    [Fact]
    public void No_years_means_no_eras() => Assert.Empty(GetSummary.BuildEras(new Dictionary<int, int>()));

    [Fact]
    public void Everything_before_1900_is_one_flagged_bucket()
    {
        var eras = GetSummary.BuildEras(new Dictionary<int, int> { [1800] = 1, [1850] = 2, [1890] = 3 });

        var only = Assert.Single(eras);
        Assert.True(only.IsBefore1900);
        Assert.Equal(6, only.Copies);
    }

    [Fact]
    public void Decades_run_from_the_first_to_the_last_with_gaps_as_zero()
    {
        var eras = GetSummary.BuildEras(new Dictionary<int, int> { [1930] = 4, [1960] = 1 });

        Assert.Equal([1930, 1940, 1950, 1960], eras.Select(e => e.DecadeStart));
        Assert.Equal([4, 0, 0, 1], eras.Select(e => e.Copies));
        Assert.All(eras, e => Assert.False(e.IsBefore1900));
    }

    [Fact]
    public void The_early_bucket_comes_first_and_does_not_fill_the_gap_to_1900()
    {
        var eras = GetSummary.BuildEras(new Dictionary<int, int> { [1850] = 1, [1990] = 2 });

        Assert.Equal(2, eras.Count);
        Assert.True(eras[0].IsBefore1900);
        Assert.Equal(1990, eras[1].DecadeStart);
    }
}
