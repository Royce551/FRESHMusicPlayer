using FRESHMusicPlayer.Backends;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Handlers.PlaybackIntegrations;

public class PlaytimeLoggingIntegration : LoggingIntegration
{
    private readonly Player player;
    private readonly string filePath;
    private readonly List<LoggingEntry> pending = [];
    private LoggingEntry? currentEntry;

    public PlaytimeLoggingIntegration(Player player, string dataFolder)
    {
        this.player = player;
        filePath = Path.Combine(dataFolder, "Tracking", "tracking.json");
    }

    protected override bool CanLog => player.FileLoaded;

    protected override Task OnPlayingAsync(IMetadataProvider metadata)
    {
        if (currentEntry != null) return Task.CompletedTask;

        var track = new DatabaseTrack
        {
            Path = player.FilePath,
            Artists = [.. metadata.Artists],
            Title = metadata.Title,
            Album = metadata.Album,
            TrackNumber = metadata.TrackNumber,
            Length = (int)player.TotalTime.TotalSeconds
        };
        currentEntry = new LoggingEntry(track, DateTime.Now);
        return Task.CompletedTask;
    }

    protected override Task OnFinishedAsync(IMetadataProvider? eligibleTrack)
    {
        if (eligibleTrack != null && currentEntry != null)
            pending.Add(currentEntry);

        currentEntry = null;
        return Task.CompletedTask;
    }

    public override void Close()
    {
        base.Close();

        if (pending.Count == 0) return;

        var history = Read();
        history.Entries.AddRange(pending);
        Write(history);
        pending.Clear();
    }

    private LoggingFile Read()
    {
        if (!File.Exists(filePath)) return new LoggingFile();

        using var stream = File.OpenRead(filePath);
        var history = JsonSerializer.Deserialize(stream, LoggingJsonContext.Default.LoggingFile);
        if (history is not { Version: 1, Entries: not null }) throw new Exception();

        return history;
    }

    private void Write(LoggingFile history)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        using (var stream = File.Create(filePath + ".tmp")) JsonSerializer.Serialize(stream, history, LoggingJsonContext.Default.LoggingFile);

        File.Move(filePath + ".tmp", filePath, overwrite: true);
    }
}

internal sealed class LoggingFile
{
    public int Version { get; init; } = 1;
    public List<LoggingEntry> Entries { get; init; } = [];
}

internal record LoggingEntry(DatabaseTrack Track, DateTime DatePlayed);

[JsonSerializable(typeof(LoggingFile))]
internal partial class LoggingJsonContext : JsonSerializerContext { }
