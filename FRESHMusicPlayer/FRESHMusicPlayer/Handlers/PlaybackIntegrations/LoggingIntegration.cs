using FRESHMusicPlayer.Backends;
using System;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Handlers.PlaybackIntegrations;

public abstract class LoggingIntegration : IPlaybackIntegration
{
    private IMetadataProvider? currentTrack;
    private DateTime? timeStarted;
    private TimeSpan timeElapsed;

    protected abstract bool CanLog { get; }
    protected abstract Task OnPlayingAsync(IMetadataProvider track);
    protected abstract Task OnFinishedAsync(IMetadataProvider? eligibleTrack);

    public Task UpdateAsync(IMetadataProvider track, PlaybackStatus status)
    {
        switch (status)
        {
            case PlaybackStatus.Playing:
                if (!CanLog || string.Join(", ", track.Artists) == string.Empty || track.Album == string.Empty)
                    break;

                currentTrack = track;
                timeStarted ??= DateTime.UtcNow;
                return OnPlayingAsync(track);
            case PlaybackStatus.Paused:
                Pause();
                break;
            case PlaybackStatus.Changing:
            case PlaybackStatus.Stopped:
                return OnFinishedAsync(Finish());
        }
        return Task.CompletedTask;
    }

    public virtual void Close() => OnFinishedAsync(Finish()).Wait(10000);

    private void Pause()
    {
        if (timeStarted is DateTime started) timeElapsed += DateTime.UtcNow - started;
        timeStarted = null;
    }

    private IMetadataProvider? Finish()
    {
        Pause();
        var track = currentTrack;
        var elapsed = timeElapsed;
        currentTrack = null;
        timeElapsed = TimeSpan.Zero;

        if (track is null) return null;
        if (elapsed.TotalSeconds >= 30) return track;
        if (track.Length > 0 && elapsed.TotalSeconds >= track.Length / 2.0) return track;
        return null;
    }
}
