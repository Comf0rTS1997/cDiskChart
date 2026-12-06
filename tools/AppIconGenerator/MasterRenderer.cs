using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace AppIconGenerator;

/// <summary>Rasterizes SVG masters with headless Microsoft Edge, the renderer the approved icon exports came from.</summary>
internal static class MasterRenderer
{
    private const string EdgePath = @"Microsoft\Edge\Application\msedge.exe";
    private const string SheetPageName = "sheet.html";
    private const string SheetImageName = "sheet.png";
    private const string ProfileFolderName = "profile";
    private const int TimeoutMilliseconds = 30_000;

    /// <summary>Returns one exact-size, transparent bitmap per request, in request order.</summary>
    public static IReadOnlyList<BitmapSource> Render(IReadOnlyList<RenderRequest> requests)
    {
        var workDirectory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"AppIconGenerator-{Guid.NewGuid():N}")).FullName;
        try
        {
            // Cells as wide as the largest size, since a master straddling a 256 px boundary renders a few pixels off the approved exports.
            var cell = requests.Max(request => request.Size);
            var offsets = requests.Select((_, i) => i * cell).ToList();
            var pagePath = Path.Combine(workDirectory, SheetPageName);
            File.WriteAllText(pagePath, SheetPage(requests, offsets), Encoding.UTF8);
            var sheetPath = Path.Combine(workDirectory, SheetImageName);
            RunEdge(workDirectory, pagePath, sheetPath, cell * requests.Count, cell);
            var sheet = LoadSheet(sheetPath);
            return requests.Select((request, i) => Crop(sheet, offsets[i], request.Size)).ToList();
        }
        finally
        {
            DeleteWorkDirectory(workDirectory);
        }
    }

    // Each master sits in its own unscaled img, so the masters' identical ids cannot clash.
    private static string SheetPage(IReadOnlyList<RenderRequest> requests, IReadOnlyList<int> offsets)
    {
        var page = new StringBuilder();
        page.AppendLine("<!DOCTYPE html>");
        page.AppendLine("<html><head><style>html,body{margin:0;padding:0;background:transparent;overflow:hidden}img{position:absolute;top:0;display:block}</style></head><body>");
        for (var i = 0; i < requests.Count; i++)
        {
            var source = WebUtility.HtmlEncode(new Uri(requests[i].Master).AbsoluteUri);
            var size = requests[i].Size;
            page.AppendLine($"""<img src="{source}" style="left:{offsets[i]}px;width:{size}px;height:{size}px">""");
        }

        page.AppendLine("</body></html>");
        return page.ToString();
    }

    private static void RunEdge(string workDirectory, string pagePath, string sheetPath, int width, int height)
    {
        var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), EdgePath);
        if (!File.Exists(edge))
        {
            throw new FileNotFoundException("Microsoft Edge renders the SVG masters, but it is not installed.", edge);
        }

        // Edge gets its own pipes and folder, so a straggling Edge process never pins the caller's console or directory.
        var start = new ProcessStartInfo(edge)
        {
            WorkingDirectory = workDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        string[] arguments =
        [
            "--headless",
            "--disable-gpu",
            "--hide-scrollbars",
            "--force-device-scale-factor=1",
            "--default-background-color=00000000",
            $"--user-data-dir={Path.Combine(workDirectory, ProfileFolderName)}",
            $"--window-size={width},{height}",
            $"--screenshot={sheetPath}",
            new Uri(pagePath).AbsoluteUri,
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {edge}.");
        process.OutputDataReceived += ForwardOutput;
        process.ErrorDataReceived += ForwardError;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        WaitForSheet(process, sheetPath);
    }

    // Edge sometimes lingers after writing the screenshot; the sheet is complete by then, so that is only worth a warning.
    private static void WaitForSheet(Process process, string sheetPath)
    {
        var exited = process.WaitForExit(TimeoutMilliseconds);
        if (exited && process.ExitCode != 0)
        {
            throw new InvalidOperationException($"Edge exited with code {process.ExitCode} while rendering {sheetPath}.");
        }

        if (!File.Exists(sheetPath))
        {
            throw new InvalidOperationException($"Edge did not write {sheetPath}.");
        }

        if (!exited)
        {
            Console.Error.WriteLine($"warning: Edge (process {process.Id}) wrote the sheet but is still running.");
        }
    }

    private static void ForwardOutput(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is not null)
        {
            Console.WriteLine(e.Data);
        }
    }

    private static void ForwardError(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is not null)
        {
            Console.Error.WriteLine(e.Data);
        }
    }

    private static BitmapSource LoadSheet(string sheetPath)
    {
        using var stream = File.OpenRead(sheetPath);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        var sheet = decoder.Frames[0];
        sheet.Freeze();
        return sheet;
    }

    private static BitmapSource Crop(BitmapSource sheet, int left, int size)
    {
        var tile = new CroppedBitmap(sheet, new Int32Rect(left, 0, size, size));
        tile.Freeze();
        return tile;
    }

    // A leftover temp folder is harmless, so failing to remove one is reported rather than thrown.
    private static void DeleteWorkDirectory(string workDirectory)
    {
        try
        {
            Directory.Delete(workDirectory, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"warning: could not delete {workDirectory}: {exception.Message}");
        }
    }
}

internal sealed record RenderRequest(string Master, int Size);
