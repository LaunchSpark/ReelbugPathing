using ReelbugFishing.Core;
using Xunit;

namespace ReelbugFishing.Core.Tests;

public class MonoIntroSortTests
{
    [Fact]
    public void LastSortedIndexMatchesPythonOnAllCases()
    {
        var cases = TestData.Golden["sortCases"]!;
        Assert.Equal(2000, cases.Count());
        foreach (var c in cases)
        {
            var w = c["weights"]!.ToObject<float[]>()!;
            Assert.Equal((int)c["lastIndex"]!, MonoIntroSort.LastSortedIndex(w));
        }
    }

    [Fact]
    public void SortIsAscendingPermutation()
    {
        var rng = new Rng(7);
        for (int t = 0; t < 1000; t++)
        {
            int n = 1 + (int)(rng.NextDouble() * 60);
            var keys = new (float Weight, int Index)[n];
            for (int i = 0; i < n; i++) keys[i] = ((float)Math.Floor(rng.NextDouble() * 6), i);
            MonoIntroSort.Sort(keys);
            for (int i = 1; i < n; i++) Assert.True(keys[i - 1].Weight <= keys[i].Weight);
            Assert.Equal(Enumerable.Range(0, n), keys.Select(k => k.Index).OrderBy(i => i));
        }
    }

    [Fact]
    public void RngIsDeterministicAndInRange()
    {
        var a = new Rng(1);
        var b = new Rng(1);
        for (int i = 0; i < 1000; i++)
        {
            double x = a.NextDouble();
            Assert.Equal(x, b.NextDouble());
            Assert.InRange(x, 0.0, 1.0 - double.Epsilon);
        }
        Assert.NotEqual(new Rng(1).NextDouble(), new Rng(2).NextDouble());
    }
}
