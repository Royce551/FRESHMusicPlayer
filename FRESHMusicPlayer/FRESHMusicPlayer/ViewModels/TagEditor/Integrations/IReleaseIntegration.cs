using System.Collections.Generic;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.ViewModels.TagEditor.Integrations;

public interface IReleaseIntegration
{
    Task<List<ReleaseResult>> SearchAsync(string query);
    Task<TagEditorRelease> FetchAsync(string id);
}

public record ReleaseResult(string Name, string Id, string? DisplayName = null);

public class TagEditorRelease
{
    public string? Artist { get; init; }
    public required string Name { get; init; }
    public int Year { get; init; }
    public string? Genre { get; init; }
    public int DiscTotal { get; init; }
    public required string URL { get; init; }
    public List<TagEditorTrack> Tracks { get; } = new();
}

public record TagEditorTrack(int TrackNumber, string Title, MusicBrainzIds? Ids = null)
{
    public string? Artist { get; init; }
    public string? Composer { get; init; }
    public string? Genre { get; init; }
    public int DiscNumber { get; init; }
    public int TrackTotal { get; init; }
}
