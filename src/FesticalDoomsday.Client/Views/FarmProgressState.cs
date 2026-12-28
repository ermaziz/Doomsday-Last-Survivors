namespace FesticalDoomsday.Client.Views;

internal enum FarmProgressMode
{
    Progress,
    Timeout
}

internal sealed class FarmProgressState
{
    public FarmProgressMode Mode { get; }
    public bool IsTimeout => Mode == FarmProgressMode.Timeout;
    public string ForegroundBrushKey => IsTimeout ? "WarnBackgroundBrush" : "AccentBrush";

    public FarmProgressState(FarmProgressMode mode)
    {
        Mode = mode;
    }
}
