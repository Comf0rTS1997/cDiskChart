# cDiskChart: full documentation

The short overview is in the [README](../README.md).

A Windows desktop app (WPF, .NET 10, Windows 11 Fluent theme) that maps what is using your disk, in the style of DaisyDisk: pick a drive or folder, scan it, explore an interactive sunburst together with a size-sorted list, and clean up through a Collector that deletes items permanently.



## Build and run

```
dotnet build cDiskChart.sln
dotnet run --project cDiskChart\cDiskChart.csproj
dotnet test cDiskChart.sln
```

Requires the .NET 10 SDK on Windows 10/11. No third-party UI packages; the look comes from WPF's built-in Fluent theme, with the Mica backdrop on Windows 11. The window opens at the size of a default Windows Terminal window.

## Using it

A command row under the title bar holds **Settings** (System, Light or Dark theme; clear scan history) and **About** (version, license and third-party notices) on every screen.

1. **Home** - one row per ready fixed or removable drive: name, size and kind, a usage bar with the free space under it (in the caution colour once the drive is 80 % full), and a **Scan** icon button. Drives scanned in this session show **Open** (reopens the kept result instantly, exactly as you left it: folder, history, Collector and filters) and **Rescan**, with when they were scanned; that note keeps ageing while Home is open. The four most recently opened results are kept; an older one is released and its drive row goes back to **Scan**. Folder results are neither kept nor saved, so folders get no rows of their own. **Scan Folder...** picks any folder.
2. **Scanning** - a parallel scan runs on Home, wherever it was started from: the row's usage bar turns into the scan's progress bar with the percentage and time left under it, and its buttons morph into **Pause**/**Resume**, **Cancel** and **Open**. A folder without a row gets a temporary one while it scans. **Open** drills into the results view while it is still being built: a frosted, live preview of the top-level folders (and, on drive scans, free space and the used space not scanned yet) with a floating card showing the progress bar, percentage, estimated time left, rate, files, bytes, elapsed time, the folder being read, **Pause** and **Cancel**. **Back** in the command row (or Alt+Left) returns to Home while the scan keeps running; when the scan finishes, the frost clears into the real results. Paused time does not count towards elapsed time or the estimate. Drive scans measure progress against the drive's used space, rescans against the previous result, and folder scans give a rough estimate from the folders found so far. The percentage never goes back and never reads 100 % early; past the estimate it says *Finishing up...*. A rescan replaces the kept result only when it finishes; cancelling or a failure returns to Home with the old result intact. Junctions, symbolic links and mount points are skipped so nothing is counted twice; folders that cannot be read are kept and flagged as skipped.
3. **Results**
   - **Sunburst**: rings are folder depth, angles are size; colors follow top-level folders by default, and the **Colors** button above the chart switches to file-type colors that match the legend. Hover or select for details in the status bar, click a ring to open it, click the center (or a breadcrumb) to go up. Drive scans add *Free space* and *Hidden space* (used space the scan could not see, e.g. protected system files), so the top level shows the whole drive; free space is the empty part of the wheel.
   - **List**: children of the current folder sorted by size, with share-of-folder bars, file counts and category icons (a lock for folders that could not be read, a cloud for online-only files that take no local space, a link for extra hard links whose size is counted at another link). Double-click (or Enter) opens a folder. Hovering a row highlights the matching slice and vice versa.
   - **Search and legend**: type to find items anywhere below the current folder (the list shows the largest 500 matches; the search runs in the background and restarts on every keystroke); open **File types** at the top of the side panel and click a chip to show only that type; the section title names the active filter. Esc clears both.
   - **Context menu** (list rows and chart slices): Reveal in Explorer, Open, Copy path, Properties, Add to Collector, Delete, Scan this folder.
   - **Collector** (bottom shelf): add items with the **Collect** button above the list, the context menu, the Delete key, or by dragging rows or slices onto it. It shows the total reclaimable size; **Delete...** asks for confirmation in the app, then deletes everything on the spot, skipping the Recycle Bin, with progress and the time left; Cancel stops after the current file. Junctions and symbolic links are removed as links, never followed. Sizes, list and chart update immediately, without a rescan.
   - **Toolbar** (in the command row): Home (a drive's result stays open for later), Rescan and export. The export button says what it writes: **Export folder** saves the current folder with everything inside it; while a search or file-type filter is active it becomes **Export matches** and saves every matching item (not only the 500 shown).

### Keyboard shortcuts

| Key | Action |
| --- | --- |
| Backspace | Up one level |
| Alt+Left / Alt+Right | Back / forward |
| Enter | Open the selected folder |
| Delete | Add the selection to the Collector |
| Shift+Delete | Delete the selection permanently (asks first) |
| F5 | Rescan |
| Ctrl+F | Focus search |
| Ctrl+E | Export CSV |
| Esc | Cancel a running scan, otherwise clear search and filter |

### Administrator rights

Without elevation, protected folders cannot be read and show up as skipped (lock icon); on drive scans their size is part of *Hidden space*. A short notice at the right end of Home's bottom row says so; hovering it opens a flyout with the details, **Restart as administrator** and a way to dismiss it. Declining the UAC prompt simply keeps the current instance.

## Project layout

| Folder | Contents |
| --- | --- |
| `cDiskChart/Models` | `FileNode` tree, `FileCategory` and its palette |
| `cDiskChart/Scanning` | Parallel `DiskScanner`, drive free/hidden space synthetics |
| `cDiskChart/Services` | Drives, file actions (permanent delete, Explorer, properties), CSV export, size formatting |
| `cDiskChart/Controls` | `SunburstControl`, a `FrameworkElement` drawn with `DrawingContext` |
| `cDiskChart/ViewModels` | Screen view models (`Main`, `Start*`, `Scanning*`, `Results*`, `Collector*`, `Node*`) |
| `cDiskChart/Views` | XAML views; code-behind only wires events (drag and drop, chart context menu, focus) |
| `cDiskChart/Shell` | Dialog, theme and elevation services behind interfaces |
| `cDiskChart/Mvvm` | `MvvmObservableObject`, `MvvmRelayCommand`, `MvvmAsyncCommand` |
| `cDiskChart/Themes` | `AppResources.xaml` (entry point), `Metrics.xaml` (4 px spacing grid, window size), `Glyphs.xaml` (Segoe Fluent Icons), `Controls.xaml` (app-specific styles built from Fluent theme keys) |
| `cDiskChart.Tests` | xUnit tests for the scanner, the tree model, the sunburst layout and the view models |

`App.xaml.cs` is the composition root: it creates the services, including the session's kept results (`ResultsStore`), and hands them to `MainViewModel` through its constructor. `App.xaml` sets the Fluent `ThemeMode`; standard controls keep their Fluent templates and every app brush is a `DynamicResource` on a Fluent key, so switching between System, Light and Dark restyles everything at runtime. `ThemeMode` is still marked experimental in .NET 10, so the project suppresses `WPF0001`.

## License

cDiskChart is released under the MIT License; see [LICENSE](../LICENSE). Notices for the third-party software it ships with (the .NET app host and runtime, WPF and its Fluent theme) are in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md). Both files are embedded in the app and can be read offline from **About**.
