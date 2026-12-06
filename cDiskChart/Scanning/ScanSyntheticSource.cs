using System.Globalization;
using System.IO;

namespace cDiskChart.Scanning;

/// <summary>One name string per entry, like the real reader, but generated in memory without disk access.</summary>
internal sealed class ScanSyntheticSource : IScanDirectorySource
{
    public static readonly DateTime BaseTime = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

    private const string FilePrefix = "file";
    private const string DirectoryPrefix = "folder";
    private const long MaxFileLength = 1024 * 1024;
    private const uint MinutesPerYear = 365 * 24 * 60;
    private const uint FnvOffset = 2166136261;
    private const uint FnvPrime = 16777619;
    private const uint MixMultiplier = 0x9E3779B1;
    private const int MixShift = 15;

    private static readonly string[] extensions = { ".txt", ".jpg", ".mp4", ".cs", ".zip", ".dll", ".mp3", ".pdf", ".log", ".bin" };

    private readonly ScanSyntheticShape shape;
    private readonly ScanSyntheticBudget budget;
    private readonly List<ScanEntry> entries = new();

    public ScanSyntheticSource(ScanSyntheticShape shape, ScanSyntheticBudget budget)
    {
        this.shape = shape;
        this.budget = budget;
    }

    public IReadOnlyList<ScanEntry> Entries => entries;

    public void Read(string directoryPath, CancellationToken token)
    {
        entries.Clear();
        if (shape.DelayPerDirectory > TimeSpan.Zero)
        {
            // Waiting on the token keeps a slowed scan exactly as cancellable as real directory I/O.
            token.WaitHandle.WaitOne(shape.DelayPerDirectory);
            token.ThrowIfCancellationRequested();
        }

        var seed = StableHash(directoryPath);
        var subdirectories = budget.Claim(shape.SubdirectoriesPerDirectory);
        for (var i = 0; i < subdirectories; i++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"{DirectoryPrefix}{i:D3}");
            entries.Add(new ScanEntry(name, true, 0, BaseTime, FileAttributes.Directory, ScanEntry.UnknownReparseTag, UInt128.Zero));
        }

        for (var i = 0; i < shape.FilesPerDirectory; i++)
        {
            var mix = Mix(seed, (uint)i);
            var name = string.Create(CultureInfo.InvariantCulture, $"{FilePrefix}{i:D4}{extensions[mix % extensions.Length]}");
            var modified = BaseTime.AddMinutes(-(mix % MinutesPerYear));
            entries.Add(new ScanEntry(name, false, mix % MaxFileLength, modified, FileAttributes.Normal, ScanEntry.UnknownReparseTag, UInt128.Zero));
        }
    }

    // FNV-1a, because string.GetHashCode is randomized per process and sizes should repeat across runs.
    private static uint StableHash(string text)
    {
        var hash = FnvOffset;
        foreach (var character in text)
        {
            hash = (hash ^ character) * FnvPrime;
        }

        return hash;
    }

    private static uint Mix(uint seed, uint index)
    {
        var value = (seed ^ index) * MixMultiplier;
        return value ^ (value >> MixShift);
    }
}
