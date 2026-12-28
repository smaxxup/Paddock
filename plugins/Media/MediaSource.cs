using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using SessionManager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;

namespace Paddock.Widgets;

internal enum MediaCommand { Previous, Toggle, Next }

/// <param name="Apps">All players Windows knows, for switching between them.</param>
/// <param name="Current">The shown one, or null if nothing plays.</param>
/// <param name="Cover">Encoded picture, or null.</param>
internal sealed record MediaSnapshot(IReadOnlyList<string> Apps, MediaState? Current, byte[]? Cover);

/// <summary>
/// The players that report to Windows (the same list as in the volume flyout). Every call goes to another process, so
/// all methods run on the thread pool; <see cref="Changed"/> is raised there as well.
/// </summary>
internal sealed class MediaSource : IDisposable
{
    private const uint MaxCover = 8 * 1024 * 1024;

    private readonly SemaphoreSlim _gate = new(1);
    private SessionManager? _manager;
    private Session? _session;
    private volatile bool _disposed;

    public event Action? Changed;

    /// <param name="wanted">App id chosen by the user; null follows the player Windows considers current.</param>
    public Task<MediaSnapshot> ReadAsync(string? wanted) => Task.Run(async () =>
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_manager is null)
            {
                _manager = await SessionManager.RequestAsync();
                _manager.SessionsChanged += OnSessionsChanged;
                _manager.CurrentSessionChanged += OnCurrentChanged;
            }
            var sessions = _manager.GetSessions().ToList();
            var session = sessions.FirstOrDefault(s => s.SourceAppUserModelId == wanted) ?? _manager.GetCurrentSession() ?? sessions.FirstOrDefault();
            Follow(session);
            if (_disposed) Release(); // disposed while this was running
            var apps = sessions.Select(s => s.SourceAppUserModelId).Distinct().ToList();
            if (session is null) return new MediaSnapshot(apps, null, null);

            var info = session.GetPlaybackInfo();
            var can = info.Controls;
            var time = session.GetTimelineProperties();
            var media = await session.TryGetMediaPropertiesAsync();
            var state = new MediaState(session.SourceAppUserModelId, media?.Title ?? "", media?.Artist ?? "",
                info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                can.IsPreviousEnabled, can.IsPlayPauseToggleEnabled || can.IsPauseEnabled || can.IsPlayEnabled, can.IsNextEnabled,
                time.Position - time.StartTime, time.EndTime - time.StartTime, time.LastUpdatedTime, info.PlaybackRate ?? 1);
            return new MediaSnapshot(apps, state, await CoverAsync(media?.Thumbnail).ConfigureAwait(false));
        }
        finally { _gate.Release(); }
    });

    public Task SendAsync(MediaCommand command) => Task.Run(async () =>
    {
        if (_session is not { } session) return;
        _ = command switch
        {
            MediaCommand.Previous => await session.TrySkipPreviousAsync(),
            MediaCommand.Next => await session.TrySkipNextAsync(),
            _ => await session.TryTogglePlayPauseAsync(),
        };
    });

    private static async Task<byte[]?> CoverAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var stream = await thumbnail.OpenReadAsync();
            if (stream.Size is 0 or > MaxCover) return null;
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var bytes = new byte[await reader.LoadAsync((uint)stream.Size)];
            reader.ReadBytes(bytes);
            return bytes;
        }
        catch (Exception) { return null; } // the player replaced the picture meanwhile; its next change event brings the new one
    }

    /// <summary>Listens to the shown player only.</summary>
    private void Follow(Session? session)
    {
        if (_session is { } old)
        {
            old.MediaPropertiesChanged -= OnMedia;
            old.PlaybackInfoChanged -= OnPlayback;
            old.TimelinePropertiesChanged -= OnTimeline;
        }
        _session = session;
        if (session is null) return;
        session.MediaPropertiesChanged += OnMedia;
        session.PlaybackInfoChanged += OnPlayback;
        session.TimelinePropertiesChanged += OnTimeline;
    }

    private void OnSessionsChanged(SessionManager sender, SessionsChangedEventArgs args) => Changed?.Invoke();
    private void OnCurrentChanged(SessionManager sender, CurrentSessionChangedEventArgs args) => Changed?.Invoke();
    private void OnMedia(Session sender, MediaPropertiesChangedEventArgs args) => Changed?.Invoke();
    private void OnPlayback(Session sender, PlaybackInfoChangedEventArgs args) => Changed?.Invoke();
    private void OnTimeline(Session sender, TimelinePropertiesChangedEventArgs args) => Changed?.Invoke();

    private void Release()
    {
        Follow(null);
        if (_manager is not { } manager) return;
        manager.SessionsChanged -= OnSessionsChanged;
        manager.CurrentSessionChanged -= OnCurrentChanged;
        _manager = null;
    }

    public void Dispose()
    {
        _disposed = true;
        Changed = null;
        Task.Run(async () =>
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try { Release(); }
            catch (Exception) { } // the player or the Windows service is gone, and with it the subscription
            finally { _gate.Release(); }
        });
    }
}
