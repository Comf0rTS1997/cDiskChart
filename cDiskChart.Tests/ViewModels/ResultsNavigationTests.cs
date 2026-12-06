using cDiskChart.Models;
using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class ResultsNavigationTests
{
    private static readonly DateTime modified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Local);

    [Fact]
    public void Prune_KeepsSurvivorsInTheirOriginalOrder()
    {
        var (first, second, third, current) = (Folder("first"), Folder("second"), Folder("third"), Folder("current"));
        var navigation = new ResultsNavigation();
        navigation.Record(first);
        navigation.Record(second);
        navigation.Record(third);

        navigation.Prune(node => node != second, current);

        Assert.Same(third, navigation.GoBack(current));
        Assert.Same(first, navigation.GoBack(third));
        Assert.False(navigation.CanGoBack);
    }

    [Fact]
    public void Prune_KeepsForwardHistoryOrder()
    {
        var (first, second, third, fourth) = (Folder("first"), Folder("second"), Folder("third"), Folder("fourth"));
        var navigation = new ResultsNavigation();
        navigation.Record(first);
        navigation.Record(second);
        navigation.Record(third);
        var current = navigation.GoBack(fourth);
        current = navigation.GoBack(current);
        current = navigation.GoBack(current);

        navigation.Prune(node => node != third, current);

        Assert.Same(second, navigation.GoForward(current));
        Assert.Same(fourth, navigation.GoForward(second));
        Assert.False(navigation.CanGoForward);
    }

    [Fact]
    public void Prune_CollapsesRepeatsLeftByRemovedEntries()
    {
        var (home, removed, current) = (Folder("home"), Folder("removed"), Folder("current"));
        var navigation = new ResultsNavigation();
        navigation.Record(home);
        navigation.Record(removed);
        navigation.Record(home);

        navigation.Prune(node => node != removed, current);

        Assert.Same(home, navigation.GoBack(current));
        Assert.False(navigation.CanGoBack);
    }

    [Fact]
    public void Prune_DropsTopEntriesEqualToTheCurrentFolder()
    {
        var (root, parent, deleted) = (Folder("root"), Folder("parent"), Folder("deleted"));
        var navigation = new ResultsNavigation();
        navigation.Record(root);
        navigation.Record(parent);
        navigation.Record(deleted);

        navigation.Prune(node => node != deleted, parent);

        Assert.Same(root, navigation.GoBack(parent));
        Assert.False(navigation.CanGoBack);
    }

    private static FileNode Folder(string name)
    {
        return FileNode.CreateDirectory(name, modified);
    }
}
