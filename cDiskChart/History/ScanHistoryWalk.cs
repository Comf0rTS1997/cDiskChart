using System.IO;
using cDiskChart.Models;

namespace cDiskChart.History;

/// <summary>Walks the new tree once, writing its snapshot while merging it against the old snapshot stream.</summary>
internal sealed class ScanHistoryWalk
{
    private const int NoOldChildren = 0;
    private const long NoPreviousSize = 0;

    private readonly ScanHistoryWriter writer;
    private readonly ScanHistoryReader? baseline;
    private readonly CancellationToken cancellationToken;

    // An explicit stack of reusable frames keeps very deep trees from overflowing the call stack.
    private readonly List<ScanHistoryFrame> frames = new();
    private int depth = -1;

    /// <summary>Without a baseline the walk only writes, so no growth tree is built.</summary>
    public ScanHistoryWalk(ScanHistoryWriter writer, ScanHistoryReader? baseline, CancellationToken cancellationToken)
    {
        this.writer = writer;
        this.baseline = baseline;
        this.cancellationToken = cancellationToken;
    }

    /// <summary>Returns the aggregated growth tree, or null when there is no baseline.</summary>
    public FileNode? Run(FileNode root)
    {
        var growthRoot = baseline == null ? null : FileNode.CreateRoot(root.FullPath, root.LastModified);
        Push(root, ReadOldRootChildCount(), growthRoot);
        while (depth >= 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frame = frames[depth];
            if (frame.HasNextChild)
            {
                Visit(frame, frame.NextChild());
                continue;
            }

            Pop(frame);
        }

        baseline?.VerifyEnd();
        growthRoot?.AggregateSubtree();
        return growthRoot;
    }

    private int ReadOldRootChildCount()
    {
        if (baseline == null)
        {
            return NoOldChildren;
        }

        baseline.ReadRecord();
        if (!baseline.IsDirectory)
        {
            throw new InvalidDataException("Snapshot root is not a folder.");
        }

        return baseline.ChildCount;
    }

    private void Push(FileNode directory, int oldChildCount, FileNode? growth)
    {
        depth++;
        if (depth == frames.Count)
        {
            frames.Add(new ScanHistoryFrame());
        }

        var frame = frames[depth];
        frame.Open(directory, oldChildCount, growth);
        writer.WriteDirectory(directory.Name, frame.ChildCount);
    }

    private void Pop(ScanHistoryFrame frame)
    {
        // Old children past the last new name were deleted; skipping them realigns the stream with the parent.
        if (baseline != null)
        {
            var held = frame.HoldsOldRecord ? baseline.ChildCount : NoOldChildren;
            baseline.Skip(held + (long)frame.OldChildrenLeft, cancellationToken);
        }

        var growth = frame.Close();
        depth--;
        if (depth >= 0 && growth != null)
        {
            frames[depth].AddGrowth(growth);
        }
    }

    private void Visit(ScanHistoryFrame frame, FileNode child)
    {
        var matched = baseline != null && MatchOld(frame, child);
        if (child.IsDirectory)
        {
            // A file replaced by a folder has no old children, so the whole folder counts as new.
            var oldChildCount = matched && baseline!.IsDirectory ? baseline.ChildCount : NoOldChildren;
            Push(child, oldChildCount, null);
            return;
        }

        writer.WriteFile(child.Name, child.Size);
        if (baseline == null)
        {
            return;
        }

        var previousSize = matched && !baseline.IsDirectory ? baseline.Size : NoPreviousSize;
        if (matched && baseline.IsDirectory)
        {
            baseline.SkipChildren(cancellationToken);
        }

        // Only added space counts, so a shrunk file contributes nothing.
        var growth = child.Size - previousSize;
        if (growth > 0)
        {
            frame.AddGrowth(FileNode.CreateFile(child.Name, growth, child.LastModified));
        }
    }

    /// <summary>On a match the reader's current record is the old twin of child; old names before it were deleted.</summary>
    private bool MatchOld(ScanHistoryFrame frame, FileNode child)
    {
        while (frame.HoldsOldRecord || frame.OldChildrenLeft > 0)
        {
            if (!frame.HoldsOldRecord)
            {
                baseline!.ReadRecord();
                frame.OldChildrenLeft--;
                frame.HoldsOldRecord = true;
            }

            var order = ScanHistoryNameOrder.CompareIgnoringCase(baseline!.Name, child.Name);
            if (order > 0)
            {
                return false;
            }

            frame.HoldsOldRecord = false;
            if (order == 0)
            {
                return true;
            }

            baseline.SkipChildren(cancellationToken);
        }

        return false;
    }
}
