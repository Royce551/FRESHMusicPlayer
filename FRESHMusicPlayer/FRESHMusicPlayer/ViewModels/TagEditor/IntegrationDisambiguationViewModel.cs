using CommunityToolkit.Mvvm.ComponentModel;
using FRESHMusicPlayer.ViewModels.TagEditor.Integrations;
using System.Collections.Generic;
using System.Linq;

namespace FRESHMusicPlayer.ViewModels.TagEditor;

public partial class IntegrationDisambiguationViewModel(List<ReleaseResult> releases) : ViewModelBase
{
    public string[] Releases { get; } = releases.Select(release => $"{release.DisplayName ?? release.Name} - {release.Id}").ToArray();

    [ObservableProperty]
    public partial int SelectedIndex { get; set; } = -1;

    public ReleaseResult? SelectedRelease => SelectedIndex == -1 ? null : releases[SelectedIndex];
}
