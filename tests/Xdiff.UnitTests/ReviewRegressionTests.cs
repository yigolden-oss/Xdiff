using System.Buffers;
using System.Text;

namespace Xdiff.UnitTests;

public class ReviewRegressionTests
{
    [Theory]
    [InlineData(WhitespaceMode.IgnoreAll)]
    [InlineData(WhitespaceMode.IgnoreChanges)]
    [InlineData(WhitespaceMode.IgnoreAtEol)]
    [InlineData(WhitespaceMode.IgnoreCrAtEol)]
    public void AppendPreservesRecordBoundary(WhitespaceMode whitespace)
    {
        foreach (DiffAlgorithm algorithm in Enum.GetValues<DiffAlgorithm>())
        {
            var options = new MergeOptions { Algorithm = algorithm, Whitespace = whitespace };
            foreach (string ending in new[] { "\n", "\r\n" })
            {
                string ancestor = $"a{ending}b{ending}";
                string ours = $"A{ending}b";
                foreach (string final in new[] { "", ending })
                {
                    string theirs = ancestor + "c" + final;
                    string expected = ours + ending + "c" + final;
                    Assert.Equal(expected, Merger.Merge(ancestor, ours, theirs, options));
                    Assert.Equal(expected, Merger.Merge(ancestor, theirs, ours, options));
                    MergeResult result = Merger.Merge(Bytes(ancestor), Bytes(ours), Bytes(theirs), options);
                    Assert.False(result.HasConflicts);
                    Assert.Equal(Bytes(expected), result.Content);
                }

                Assert.Equal(ours, Merger.Merge(ancestor, ours, ancestor, options));
            }
        }
    }

    [Theory]
    [InlineData("x\r", "x\r\n")]
    [InlineData("x\r\r\n", "x\r\n")]
    public void SignificantCrCausesConflict(string first, string second)
    {
        var options = new MergeOptions { Whitespace = WhitespaceMode.IgnoreCrAtEol };
        Assert.True(Merger.Merge(Bytes("base\n"), Bytes(first), Bytes(second), options).HasConflicts);
        Assert.True(Merger.Merge(Bytes("base\n"), Bytes(second), Bytes(first), options).HasConflicts);
        Assert.False(Merger.Merge(Bytes("base\n"), Bytes("x\n"), Bytes("x\r\n"), options).HasConflicts);
    }

    [Fact]
    public void SingleByteAtEofIsContent()
    {
        var options = new DiffOptions { IgnoreBlankLines = true };
        foreach (byte value in new byte[] { 0, 0xff, (byte)'x', (byte)' ' })
        {
            byte[] line = [value];
            Assert.False(Diff.Compute(line, Array.Empty<byte>(), options).IsEmpty);
            Assert.False(Diff.Compute(Array.Empty<byte>(), line, options).IsEmpty);
            Assert.False(Diff.Compute(line, Bytes("y"), options).IsEmpty);
        }

        Assert.Empty(Diff.UnifiedDiff("\n", "", options));
    }

    [Fact]
    public void BackwardExpansionIncludesEarlierIgnoredChanges()
    {
        var options = new DiffOptions { FunctionContext = true, IgnoreBlankLines = true, ContextLines = 0 };
        AssertReplay("\n b\n b\nH\n", " b\n\n b\n\nX\n", options);
    }

    [Fact]
    public void RestoredContextIncludesLeadingBlankDeletion()
    {
        var options = new DiffOptions { FunctionContext = true, ContextLines = 2, IgnoreBlankLines = true };
        AssertReplay("\nH\n\n b\n\n a\n b\n", "H\n b\n\n a\nX\n", options);
    }

    [Fact]
    public void ExpandedHunksDoNotOverlap()
    {
        var options = new DiffOptions { FunctionContext = true, ContextLines = 2 };
        AssertReplay("A\nB\n a\n b\nC\n q\n d\n", "X\nB\n a\n b\nC\n q\n e\n", options);
    }

    [Fact]
    public void MinimalKeepsFrequentMatches()
    {
        var options = new DiffOptions { Algorithm = DiffAlgorithm.Minimal };
        DiffResult result = Diff.Compute(Bytes("a\na\na\nx\na\na\na\na\n"), Bytes("x\nx\nx\nx\n"), options);
        Assert.Equal(10, result.Hunks.Sum(h => h.Lines.Count(l => l.Kind != DiffLineKind.Context)));
    }

    [Fact]
    public void HistogramHandlesSparseClassIds()
    {
        string tail = string.Concat(Enumerable.Range(1, 65).Select(i => $"{127 * i + 128}\n"));
        string prefix = string.Concat(Enumerable.Range(0, 8384).Select(i => $"{i}\n"));
        AssertReplay(prefix + "anchor\nanchor2\n" + tail, "anchor\nanchor2\nother\n",
            new DiffOptions { Algorithm = DiffAlgorithm.Histogram, ContextLines = int.MaxValue });
    }

    [Theory]
    [InlineData("Algorithm")]
    [InlineData("Whitespace")]
    [InlineData("Style")]
    [InlineData("Level")]
    [InlineData("Favor")]
    public void UndefinedOptionsRejectedBeforeOutput(string property)
    {
        var writer = new ArrayBufferWriter<byte>();
        byte[] empty = [];
        MergeOptions options = property switch
        {
            "Algorithm" => new MergeOptions { Algorithm = (DiffAlgorithm)99 },
            "Whitespace" => new MergeOptions { Whitespace = (WhitespaceMode)16 },
            "Style" => new MergeOptions { Style = (MergeStyle)3 },
            "Level" => new MergeOptions { Level = (MergeLevel)(-1) },
            _ => new MergeOptions { Favor = (MergeFavor)4 },
        };

        if (property is "Algorithm" or "Whitespace")
        {
            var diff = new DiffOptions { Algorithm = options.Algorithm, Whitespace = options.Whitespace };
            Assert.Throws<ArgumentOutOfRangeException>(property, () => Diff.Compute(empty, empty, diff));
            Assert.Throws<ArgumentOutOfRangeException>(property, () => Diff.UnifiedDiff(writer, empty, empty, diff));
            Assert.Throws<ArgumentOutOfRangeException>(property, () => Diff.UnifiedDiff("a", "b", diff));
        }

        Assert.Throws<ArgumentOutOfRangeException>(property, () => Merger.Merge(writer, empty, empty, empty, options));
        Assert.Throws<ArgumentOutOfRangeException>(property, () => Merger.Merge(empty, empty, empty, options));
        Assert.Throws<ArgumentOutOfRangeException>(property, () => Merger.Merge("a", "b", "c", options));
        Assert.Equal(0, writer.WrittenCount);
    }

    [Fact]
    public void ShortPrefixDoesNotReservePerByte()
    {
        byte[] input = Bytes(new string('\n', 256) + new string('a', 1 << 18));
        long start = GC.GetAllocatedBytesForCurrentThread();
        DiffResult result = Diff.Compute(input, Array.Empty<byte>());
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.Equal(257, Assert.Single(result.Hunks).OldCount);
        Assert.InRange(allocated, 0, 4_000_000);
    }

    [Fact]
    public void NestedPatienceBoundsMapAllocation()
    {
        const int n = 500;
        string left = string.Concat(Enumerable.Range(0, n).Select(i => $"{i + 1}\n{i}\n")) + $"{n}\nX\n";
        string right = string.Concat(Enumerable.Range(0, n + 1).Select(i => $"{i}\n")) + "Y\n";
        var options = new DiffOptions { Algorithm = DiffAlgorithm.Patience, ContextLines = int.MaxValue };
        byte[] a = Bytes(left);
        byte[] b = Bytes(right);
        long start = GC.GetAllocatedBytesForCurrentThread();
        DiffResult result = Diff.Compute(a, b, options);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
        Assert.InRange(allocated, 0, 10_000_000);
        CheckReplay(a, b, result);
    }

    [Fact]
    public void FunctionScanDoesNotRevisitSuffix()
    {
        const int n = 200;
        int calls = 0;
        var options = new DiffOptions
        {
            FunctionContext = true,
            ContextLines = 0,
            FunctionMatcher = _ =>
            {
                calls++;
                return false;
            },
        };
        AssertReplay(string.Concat(Enumerable.Repeat(" a\n z\n", n)), string.Concat(Enumerable.Repeat(" b\n z\n", n)), options);
        Assert.InRange(calls, 1, 5 * n);
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void WholeRecordExtractorKeepsHeaderOnOneLine(string ending)
    {
        var options = new DiffOptions { ContextLines = 0, IncludeFunctionNames = true, FunctionNameExtractor = _ => (true, ..) };
        string before = "H" + ending + "a\n";
        string after = "H" + ending + "b\n";
        const string Expected = "@@ -2 +2 @@ H\n-a\n+b\n";
        Assert.Equal(Expected, Diff.UnifiedDiff(before, after, options));
        var writer = new ArrayBufferWriter<byte>();
        Diff.UnifiedDiff(writer, Bytes(before), Bytes(after), options);
        Assert.Equal(Bytes(Expected), writer.WrittenSpan.ToArray());
        Assert.Equal(Bytes("H" + ending), Assert.Single(Diff.Compute(Bytes(before), Bytes(after), options).Hunks).FunctionName.ToArray());
    }

    [Fact]
    public void OversizedConflictFailsBeforeRequestingSpan()
    {
        var options = new MergeOptions { Style = MergeStyle.Diff3, MarkerSize = 1 << 30 };
        Assert.Throws<OverflowException>(() => Merger.Merge(new RejectingWriter(), Bytes("a\n"), Bytes("b\n"), Bytes("c\n"), options));
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static void AssertReplay(string before, string after, DiffOptions options)
    {
        byte[] a = Bytes(before);
        byte[] b = Bytes(after);
        CheckReplay(a, b, Diff.Compute(a, b, options));
    }

    private static void CheckReplay(byte[] a, byte[] b, DiffResult result)
    {
        DiffHunk hunk = Assert.Single(result.Hunks);
        Assert.Equal(hunk.OldCount, hunk.Lines.Count(l => l.Kind != DiffLineKind.Addition));
        Assert.Equal(hunk.NewCount, hunk.Lines.Count(l => l.Kind != DiffLineKind.Deletion));
        Assert.Equal(a, hunk.Lines.Where(l => l.Kind != DiffLineKind.Addition).SelectMany(l => l.Content.ToArray()));
        Assert.Equal(b, hunk.Lines.Where(l => l.Kind != DiffLineKind.Deletion).SelectMany(l => l.Content.ToArray()));
    }

    private sealed class RejectingWriter : IBufferWriter<byte>
    {
        public void Advance(int count) => throw new InvalidOperationException();

        public Memory<byte> GetMemory(int sizeHint = 0) => throw new InvalidOperationException();

        public Span<byte> GetSpan(int sizeHint = 0) => throw new InvalidOperationException();
    }
}
