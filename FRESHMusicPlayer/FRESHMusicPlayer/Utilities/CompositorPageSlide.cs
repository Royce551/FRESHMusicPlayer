using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls.Presenters;
using Avalonia.Rendering.Composition;
using Avalonia.VisualTree;
using FRESHMusicPlayer.Views;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace FRESHMusicPlayer.Utilities;

public sealed class CompositorPageSlide : IPageTransition
{
    public TimeSpan Duration { get; set; } = TimeSpan.FromMilliseconds(250);

    public PageSlide.SlideAxis Orientation { get; set; } = PageSlide.SlideAxis.Vertical;
    public Easing SlideInEasing { get; set; } = new ExponentialEaseOut();
    public Easing SlideOutEasing { get; set; } = new ExponentialEaseOut();

    public async Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested || to is null) return;

        var previousTab = GetTabIndex(from);
        var nextTab = GetTabIndex(to);
        var orientation = Orientation;
        if (previousTab >= 0 && nextTab >= 0 && previousTab != nextTab)
        {
            orientation = PageSlide.SlideAxis.Horizontal;
            forward = nextTab > previousTab;
        }

        var incoming = ElementComposition.GetElementVisual(to);
        var outgoing = from is null ? null : ElementComposition.GetElementVisual(from);
        var parent = to.GetVisualParent();
        if (incoming is null || parent is null || Duration <= TimeSpan.Zero)
        {
            var slide = new PageSlide(Duration, orientation)
            {
                SlideInEasing = SlideInEasing,
                SlideOutEasing = SlideOutEasing
            };
            await slide.Start(from, to, forward, cancellationToken);
            return;
        }

        to.IsVisible = true;

        var direction = forward ? 1 : -1;
        var distance = new Vector3D(0, parent.Bounds.Height * direction, 0);
        if (orientation == PageSlide.SlideAxis.Horizontal) distance = new Vector3D(parent.Bounds.Width * direction, 0, 0);

        var compositor = incoming.Compositor;
        // Wait until Avalonia has synchronized the presenters' layout before starting the slide.
        compositor.RequestCompositionUpdate(() =>
        {
            if (cancellationToken.IsCancellationRequested) return;

            if (outgoing is not null) AnimateTranslation(outgoing, default, distance * -1, SlideOutEasing);
            AnimateTranslation(incoming, distance, default, SlideInEasing);
        });

        try
        {
            await compositor.RequestCommitAsync().WaitAsync(cancellationToken);
            await Task.Delay(Duration, cancellationToken);

            if (!cancellationToken.IsCancellationRequested && from is not null && from != to) from.IsVisible = false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    private void AnimateTranslation(CompositionVisual visual, Vector3D start, Vector3D end, Easing easing)
    {
        var animation = visual.Compositor.CreateVector3DKeyFrameAnimation();
        animation.Duration = Duration;
        animation.InsertKeyFrame(0, start);
        animation.InsertKeyFrame(1, end, easing);
        visual.Translation = default;
        visual.StartAnimation(nameof(CompositionVisual.Translation), animation);
    }

    private static int GetTabIndex(Visual? presenter)
    {
        return (presenter as ContentPresenter)?.Content switch
        {
            ImportView => 0,
            TracksView => 1,
            ArtistsView => 2,
            AlbumsView => 3,
            PlaylistsView => 4,
            FirstTimeSetupView => 5,
            _ => -1
        };
    }
}
