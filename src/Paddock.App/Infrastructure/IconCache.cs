using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Paddock.App.Interop;

namespace Paddock.App.Infrastructure;

/// <summary>
/// Loads shell icons on dedicated STA worker threads (shell image factories require STA) so that
/// hundreds of icons never block the UI. Results are frozen bitmaps delivered back on the UI dispatcher.
/// Keyed by path + size + last write time so changed icons are picked up.
/// </summary>
/// <remarks>
/// Several workers, because a single slow file (shortcut to an offline share, a drive spinning up on a cold
/// start) would otherwise hold up every icon queued behind it. Paddock items go first; widget images
/// (game icons, ...) only once no item icon is waiting.
/// <para>
/// Loaded icons are also kept as PNG files on disk: asking the shell for a few hundred shortcut icons takes
/// seconds on every start, reading the PNGs takes milliseconds. A disk hit is re-checked against the shell in
/// the background (a shortcut keeps its timestamp when the app it points to is updated) and replaced if it changed.
/// </para>
/// </remarks>
internal static class IconCache
{
    private const int MaxEntries = 4000;
    private const int WorkerCount = 3;
    private static readonly TimeSpan SlowLoad = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DiskMaxAge = TimeSpan.FromDays(60);

    private static readonly ConcurrentDictionary<string, BitmapSource?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<Job> Items = new(), Widgets = new(), Recheck = new();
    private static readonly BlockingCollection<Job>[] Queues = [Items, Widgets, Recheck]; // TakeFromAny prefers the first
    private static readonly Lazy<bool> Workers = new(StartWorkers);
    private static string? _diskDir;
    // Disk entries read in parallel right at startup, so the first frame already has its icons. Keyed by file name.
    private static readonly ConcurrentDictionary<string, (BitmapSource Image, byte[] Png)> Preloaded = new(StringComparer.OrdinalIgnoreCase);
    private const int MaxPreload = 3000;
    private static readonly TimeSpan PreloadLifetime = TimeSpan.FromMinutes(1);

    private sealed record Job(string Key, string Path, int Size, Action<BitmapSource?> Deliver, Dispatcher Ui, byte[]? DiskPng = null);

    /// <summary>Enables the disk cache in <paramref name="directory"/> and removes entries unused for a long time.</summary>
    public static void Configure(string directory)
    {
        try { Directory.CreateDirectory(directory); }
        catch (Exception ex) { Log.Warn(L.T($"Icon-Cache {directory} nicht nutzbar: {ex.Message}", $"Icon cache {directory} cannot be used: {ex.Message}")); return; }
        _diskDir = directory;
        Task.Run(() =>
        {
            Prune(directory);
            Preload(directory);
            // Whatever was not asked for by then belongs to items no longer shown, or other icon sizes.
            Task.Delay(PreloadLifetime).ContinueWith(_ => Preloaded.Clear());
        });
    }

    /// <param name="lowPriority">True for widget images, which wait until all paddock item icons are loaded.</param>
    public static void Request(string path, int sizePx, DateTime modifiedUtc, Action<BitmapSource?> deliver, bool lowPriority = false)
    {
        var key = $"{path}|{sizePx}|{modifiedUtc.Ticks}";
        if (Cache.TryGetValue(key, out var cached))
        {
            deliver(cached);
            return;
        }
        _ = Workers.Value;
        if (DiskPath(key) is { } file && Preloaded.TryRemove(Path.GetFileName(file), out var disk))
        {
            Cache[key] = disk.Image;
            Recheck.Add(new Job(key, path, sizePx, deliver, Dispatcher.CurrentDispatcher, disk.Png));
            deliver(disk.Image);
            return;
        }
        (lowPriority ? Widgets : Items).Add(new Job(key, path, sizePx, deliver, Dispatcher.CurrentDispatcher));
    }

    private static bool StartWorkers()
    {
        for (var i = 0; i < WorkerCount; i++)
        {
            var thread = new Thread(Work)
            {
                IsBackground = true,
                Name = $"Paddock icon loader {i + 1}",
                Priority = ThreadPriority.BelowNormal,
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        return true;
    }

    private static void Work()
    {
        while (true)
        {
            BlockingCollection<Job>.TakeFromAny(Queues, out var taken);
            var job = taken!; // blocks until an item exists; never null
            if (job.DiskPng is not null)
            {
                Revalidate(job);
                continue;
            }
            if (!Cache.TryGetValue(job.Key, out var image))
            {
                if (ReadDisk(job.Key) is { } disk)
                {
                    image = disk.Image;
                    Recheck.Add(job with { DiskPng = disk.Png });
                }
                else
                {
                    image = LoadFromShell(job);
                    if (image is not null) WriteDisk(job.Key, Encode(image));
                }
                if (Cache.Count > MaxEntries) Cache.Clear();
                Cache[job.Key] = image;
            }
            Deliver(job, image);
        }
    }

    private static void Deliver(Job job, BitmapSource? image) =>
        // Normal, not Background: busy widgets (frequent MQTT/HTTP updates) must not keep icons waiting.
        job.Ui.BeginInvoke(DispatcherPriority.Normal, () => job.Deliver(image));

    private static BitmapSource? LoadFromShell(Job job)
    {
        var watch = Stopwatch.StartNew();
        BitmapSource? image = null;
        try { image = Shell.Image(job.Path, job.Size); }
        catch (Exception ex) { Log.Warn(L.T($"Icon für {job.Path} nicht ladbar: {ex.Message}", $"Cannot load the icon for {job.Path}: {ex.Message}")); }
        if (watch.Elapsed > SlowLoad) Log.Warn(L.T($"Icon für {job.Path} brauchte {watch.Elapsed.TotalSeconds:0.0} s.",
            $"The icon for {job.Path} took {watch.Elapsed.TotalSeconds:0.0} s."));
        return image;
    }

    /// <summary>Asks the shell again for an icon served from disk; replaces file and display if it changed.</summary>
    private static void Revalidate(Job job)
    {
        if (DiskPath(job.Key) is { } file)
            try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } // marks it as in use for Prune
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var fresh = LoadFromShell(job);
        if (fresh is null) return; // file gone or unreadable right now: keep what is shown
        var png = Encode(fresh);
        if (png is null || png.AsSpan().SequenceEqual(job.DiskPng)) return;
        WriteDisk(job.Key, png);
        Cache[job.Key] = fresh;
        Deliver(job, fresh);
    }

    // --- disk ------------------------------------------------------------------------------------------

    private static string? DiskPath(string key) =>
        _diskDir is null ? null : Path.Combine(_diskDir, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key.ToUpperInvariant()))) + ".png");

    private static (BitmapSource Image, byte[] Png)? ReadDisk(string key) =>
        DiskPath(key) is { } file && File.Exists(file) ? ReadFile(file) : null;

    private static (BitmapSource Image, byte[] Png)? ReadFile(string file)
    {
        try
        {
            var png = File.ReadAllBytes(file);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return (image, png);
        }
        catch (Exception ex)
        {
            Log.Warn(L.T($"Icon-Cache-Datei {file} unlesbar, lade neu: {ex.Message}", $"Icon cache file {file} is unreadable, loading again: {ex.Message}"));
            try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return null;
        }
    }

    private static byte[]? Encode(BitmapSource image)
    {
        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            return stream.ToArray();
        }
        catch (Exception ex)
        {
            Log.Warn(L.T($"Icon nicht als PNG speicherbar: {ex.Message}", $"Cannot save the icon as PNG: {ex.Message}"));
            return null;
        }
    }

    private static void WriteDisk(string key, byte[]? png)
    {
        if (png is null || DiskPath(key) is not { } file) return;
        var temp = $"{file}.{Environment.CurrentManagedThreadId}.tmp";
        try
        {
            File.WriteAllBytes(temp, png);
            File.Move(temp, file, overwrite: true); // atomic: a crash never leaves a half-written icon
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void Preload(string directory)
    {
        try
        {
            var files = new DirectoryInfo(directory).EnumerateFiles("*.png")
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(MaxPreload).ToList();
            Parallel.ForEach(files, file =>
            {
                if (ReadFile(file.FullName) is { } entry) Preloaded.TryAdd(file.Name, entry);
            });
        }
        catch (Exception ex) { Log.Warn(L.T($"Icon-Cache vorladen fehlgeschlagen: {ex.Message}", $"Preloading the icon cache failed: {ex.Message}")); }
    }

    private static void Prune(string directory)
    {
        try
        {
            var cutoff = DateTime.UtcNow - DiskMaxAge;
            var removed = 0;
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles())
            {
                // Leftover temp files from a crash go after an hour; a fresh one may still be written right now.
                if (file.LastWriteTimeUtc >= (file.Extension == ".png" ? cutoff : DateTime.UtcNow.AddHours(-1))) continue;
                try { file.Delete(); removed++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            if (removed > 0) Log.Info(L.T($"Icon-Cache: {removed} alte Einträge entfernt.", $"Icon cache: {removed} old entries removed."));
        }
        catch (Exception ex) { Log.Warn(L.T($"Icon-Cache aufräumen fehlgeschlagen: {ex.Message}", $"Cleaning up the icon cache failed: {ex.Message}")); }
    }
}
