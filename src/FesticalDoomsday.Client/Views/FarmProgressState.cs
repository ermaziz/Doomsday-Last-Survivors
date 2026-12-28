using Avalonia.Animation;
using Avalonia.Controls.Primitives;

namespace FesticalDoomsday.Client.Views;

internal enum FarmProgressMode
{
    Progress,
    Timeout
}

internal sealed class FarmProgressState
{
    private static readonly TimeSpan TransitionDuration = TimeSpan.FromMilliseconds(250);

    public FarmProgressMode Mode { get; }
    public bool IsTimeout => Mode == FarmProgressMode.Timeout;
    public string ForegroundBrushKey => IsTimeout ? "WarnBackgroundBrush" : "AccentBrush";

    public FarmProgressState(FarmProgressMode mode)
    {
        Mode = mode;
    }

    public static Transitions CreateTransitions() => new()
    {
        new DoubleTransition
        {
            Property = RangeBase.ValueProperty,
            Duration = TransitionDuration
        }
    };
}
