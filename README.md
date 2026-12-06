<h1 align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
    <img alt="cDiskChart — See exactly what is filling your disk." src="docs/images/banner-light.png" width="100%">
  </picture>
</h1>

A Windows desktop app that maps what is using your disk, in the style of DaisyDisk. Pick a drive or folder, scan it, and explore an interactive sunburst chart next to a size-sorted list.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/screenshot-dark.png">
    <img alt="cDiskChart main window: a sunburst chart of a scanned folder next to a size-sorted list." src="docs/images/screenshot-light.png" width="100%">
  </picture>
</p>

## Features

- Parallel scan of a drive or any folder, with pause, resume and live progress.
- Interactive sunburst: click a ring to drill in, color by folder or by file type.
- Size-sorted list with search and file-type filters.
- Collector for cleanup: gather items and delete them permanently, skipping the Recycle Bin.
- CSV export, and a Windows 11 Fluent look with a light, dark or system theme.

## Build

```
dotnet build cDiskChart.sln
dotnet run --project cDiskChart\cDiskChart.csproj
dotnet test cDiskChart.sln
```

Requires the .NET 10 SDK on Windows 10 or 11.

Usage, keyboard shortcuts and project layout: [docs/details.md](docs/details.md).

## License

MIT, see [LICENSE](LICENSE). Third-party notices: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
