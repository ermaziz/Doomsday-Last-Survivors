namespace FesticalDoomsday.Client.Models;

/// <summary>Configuration for one of the four barracks families (troop types 1-4).</summary>
public sealed class AutoTrainBarrackSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>0 = automatic tier selection; otherwise an exact troop table id.</summary>
    public uint TroopId { get; set; }

    /// <summary>0 = calculate from current resources; otherwise a fixed batch count.</summary>
    public uint BatchCount { get; set; }
}

/// <summary>
/// Per-account troop training plan. Each barracks family can be enabled
/// independently and can select an exact troop tier and batch size.
/// </summary>
public sealed class AutoTrainSettings
{
    public const int BarrackTypeCount = 4;

    /// <summary>Resume training automatically when this account reconnects.</summary>
    public bool Enabled { get; set; }

    public List<AutoTrainBarrackSettings> Barracks { get; set; } =
    [
        new AutoTrainBarrackSettings(),
        new AutoTrainBarrackSettings(),
        new AutoTrainBarrackSettings(),
        new AutoTrainBarrackSettings()
    ];

    public AutoTrainSettings Clone()
    {
        var copy = new AutoTrainSettings { Enabled = Enabled };
        for (var i = 0; i < BarrackTypeCount; i++)
        {
            copy.Barracks[i].Enabled = Barracks[i].Enabled;
            copy.Barracks[i].TroopId = Barracks[i].TroopId;
            copy.Barracks[i].BatchCount = Barracks[i].BatchCount;
        }
        return copy;
    }
}