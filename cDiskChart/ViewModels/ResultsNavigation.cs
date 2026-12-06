using cDiskChart.Models;

namespace cDiskChart.ViewModels;

/// <summary>Browser-style, because users expect Back to undo a drill-in.</summary>
public sealed class ResultsNavigation
{
    private readonly Stack<FileNode> back = new();
    private readonly Stack<FileNode> forward = new();

    public bool CanGoBack => back.Count > 0;

    public bool CanGoForward => forward.Count > 0;

    public void Record(FileNode leaving)
    {
        back.Push(leaving);
        forward.Clear();
    }

    public FileNode GoBack(FileNode leaving)
    {
        forward.Push(leaving);
        return back.Pop();
    }

    public FileNode GoForward(FileNode leaving)
    {
        back.Push(leaving);
        return forward.Pop();
    }

    /// <summary>Forgets deleted directories and repeats so every Back/Forward step lands somewhere new.</summary>
    public void Prune(Func<FileNode, bool> isAlive, FileNode current)
    {
        Prune(back, isAlive, current);
        Prune(forward, isAlive, current);
    }

    private static void Prune(Stack<FileNode> stack, Func<FileNode, bool> isAlive, FileNode current)
    {
        // Stack enumerates top-first, so reverse to rebuild it bottom-up in the original order.
        var survivors = stack.Where(isAlive).Reverse().ToList();
        stack.Clear();
        foreach (var node in survivors)
        {
            if (stack.Count > 0 && stack.Peek() == node)
            {
                continue;
            }

            stack.Push(node);
        }

        while (stack.Count > 0 && stack.Peek() == current)
        {
            stack.Pop();
        }
    }
}
