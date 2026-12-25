using System.Windows.Threading;
using Paddock.App.Interop;
using Paddock.Core.Model;

namespace Paddock.App.Desktop;

/// <summary>
/// Lists the entries of one or more folders (e.g. user + public desktop) and reports changes,
/// debounced so that unzipping 500 files causes one refresh instead of 500.
/// </summary>
internal sealed class FolderSource : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DispatcherTimer _debounce;
    private readonly List<string> _wanted, _folders;
    private bool _disposed, _waiting;

    // Paddock starts right at logon; cloud and network drives may be connected a little later.
    private static readonly TimeSpan MissingRetryInterval = TimeSpan.FromSeconds(5), MissingRetryDuration = TimeSpan.FromMinutes(5);

    public IReadOnlyList<string> Folders => _folders;
    public IReadOnlyList<DesktopItem> Items { get; private set; } = [];
    /// <summary>Folders the last <see cref="Reload"/> could read completely; only there a missing file is really gone.</summary>
    public IReadOnlyList<string> ReadFolders { get; private set; } = [];
    public event Action? Changed;

    public FolderSource(IEnumerable<string> folders)
    {
        _wanted = folders.Select(Core.PathExpander.Expand).Distinct(DesktopItem.PathComparer).ToList();
        _folders = _wanted.Where(Directory.Exists).ToList();
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            Reload();
            Changed?.Invoke();
        };

        foreach (var folder in _folders) Watch(folder);
        Reload();
        var missing = _wanted.Except(_folders, DesktopItem.PathComparer).ToList();
        if (missing.Count > 0) _ = AddWhenAvailableAsync(missing);
    }

    private void Watch(string folder)
    {
        var w = new FileSystemWatcher(folder)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes,
            IncludeSubdirectories = false,
            InternalBufferSize = 64 * 1024,
        };
        w.Created += OnFsEvent;
        w.Deleted += OnFsEvent;
        w.Renamed += OnFsEvent;
        w.Changed += OnFsEvent;
        w.Error += OnFsEvent; // buffer overflow: just rescan
        w.EnableRaisingEvents = true;
        _watchers.Add(w);
    }

    /// <summary>Adds folders that did not exist yet as soon as they appear. Runs on the UI thread between the checks.</summary>
    private async Task AddWhenAvailableAsync(List<string> missing)
    {
        _waiting = true;
        for (var waited = TimeSpan.Zero; missing.Count > 0 && waited < MissingRetryDuration; waited += MissingRetryInterval)
        {
            await Task.Delay(MissingRetryInterval);
            if (_disposed) return;
            var found = await Task.Run(() => missing.Where(Directory.Exists).ToList()); // may block for seconds on a dead share
            if (_disposed) return;
            foreach (var folder in found)
            {
                try { Watch(folder); }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { continue; } // gone again
                missing.Remove(folder);
                _folders.Add(folder);
                OnFsEvent(this, EventArgs.Empty);
            }
        }
        _waiting = false;
    }

    /// <summary>Shows exactly this folder, or still waits for it to appear.</summary>
    public bool IsFor(string folder) =>
        _wanted.Count == 1 && DesktopItem.PathComparer.Equals(_wanted[0], folder) && (_folders.Count == 1 || _waiting);

    public static IEnumerable<string> DesktopFolders() =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
    ];

    private void OnFsEvent(object sender, EventArgs e) =>
        _debounce.Dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });

    public void Reload()
    {
        var items = new List<DesktopItem>();
        ReadFolders = Folders.Where(f => TryRead(f, items)).ToList();
        Items = items;
    }

    public static IReadOnlyList<DesktopItem> Enumerate(string folder)
    {
        var items = new List<DesktopItem>();
        TryRead(folder, items);
        return items;
    }

    /// <returns>False if the folder could not be read (completely), e.g. because its drive is not connected.</returns>
    private static bool TryRead(string folder, List<DesktopItem> items)
    {
        try
        {
            foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                if (ToItem(entry) is { } item) items.Add(item);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private static DesktopItem? ToItem(FileSystemInfo e)
    {
        try
        {
            if ((e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) return null;
            if (e.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) return null;
            var isDir = (e.Attributes & FileAttributes.Directory) != 0;
            return new DesktopItem(
                e.FullName,
                Shell.DisplayName(e.FullName),
                DesktopItem.KindOf(e.FullName, isDir),
                e is FileInfo fi ? fi.Length : 0,
                e.LastWriteTimeUtc,
                e.CreationTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } // vanished meanwhile
    }

    public void Dispose()
    {
        _disposed = true;
        _debounce.Stop();
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
