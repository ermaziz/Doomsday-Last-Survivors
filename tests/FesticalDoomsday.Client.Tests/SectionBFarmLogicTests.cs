using System.IO;
using FesticalDoomsday.Client.Backend;
using FesticalDoomsday.Client.Models;

namespace FesticalDoomsday.Client.Tests;

public class SectionBFarmLogicTests
{
    private static readonly DateTime T0 = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NoteServerError_LadderIsPerErrorClassNotPerSlotTotal()
    {
        var ledger = new FarmSlotLedger();

        // One class escalates on its own ladder: 30, 60, 120, 240, capped 300.
        var delays = Enumerable.Range(0, 5)
            .Select(_ => ledger.NoteServerError(0, "error_5005", T0))
            .Select(delay => delay.TotalSeconds)
            .ToArray();
        Assert.Equal([30d, 60d, 120d, 240d, 300d], delays);

        // A different error class starts its own ladder at the bottom
        // (docs/auto-farm-lifecycle.md: "distinct counters per class"),
        // even though the slot total is already five deep.
        var otherClass = ledger.NoteServerError(0, "error_5016", T0);
        Assert.Equal(30d, otherClass.TotalSeconds);
        Assert.Equal(6, ledger.ServerErrorTotal(0));
    }

    [Fact]
    public void ClearTargets_AlsoClearsServerErrorLadders()
    {
        var ledger = new FarmSlotLedger();
        ledger.NoteServerError(2, "error_5005", T0);
        ledger.NoteServerError(2, "error_5005", T0);
        ledger.NoteServerError(2, "error_5005", T0);

        // Reconnect/session reset goes through ClearTargets: a fresh
        // session must not inherit the previous session's backoff.
        ledger.ClearTargets();

        Assert.Equal(0, ledger.ServerErrorTotal(2));
        Assert.Empty(ledger.ServerErrorClasses(2));
        Assert.Equal(30d, ledger.NoteServerError(2, "error_5005", T0).TotalSeconds);
    }

    [Fact]
    public void FarmSlotLedger_OneEntryCarriesConfigurationMarchPauseAndQuarantine()
    {
        var ledger = new FarmSlotLedger();
        var slot = new AutoFarmSlotPayload
        {
            Index = 2, Enabled = true, Resource = 1, Hero1 = 42,
            TroopId = 7, TroopCount = 10, TargetPercent = 100
        };
        var node = new WorldEntity
        {
            EntityId = 42, Kind = 103, HasPosition = true, X = 10, Y = 20
        };
        var machine = ledger.Begin(2, 42, slot, node, T0);
        var busy = new FarmSlotBusy
        {
            MarchEntityId = 77, NodeEntityId = 42, X = 10, Y = 20,
            SentAtUtc = T0, BusyUntilUtc = T0.AddMinutes(5),
            GatherSeconds = 60, MarchIndex = 9
        };
        ledger.SetBusy(2, busy);
        ledger.MapMarchIndex(2, 9);
        ledger.TrackMarchEntity(2, 77, T0);
        ledger.SetPaused(2, true);
        ledger.MarkOutcomeUnknown(2, T0);

        Assert.True(ledger.TryGetSlot(2, out var entry));
        Assert.Same(slot, entry!.Configuration);
        Assert.Same(machine, entry.Target);
        Assert.Same(busy, entry.Busy);
        Assert.Equal(9UL, entry.MappedMarchIndex);
        Assert.Equal(77UL, entry.TrackedMarchEntityId);
        Assert.True(entry.Paused);
        Assert.Equal(T0, entry.OutcomeUnknownSinceUtc);
        Assert.True(ledger.TryGetSlotForMarchIndex(9, out var mapped));
        Assert.Equal(2, mapped);
        Assert.Equal(2, ledger.TrackedSlotForMarchEntity(77));
    }

    [Fact]
    public void ClassifyStop_EquidistantStopWithinRadiusOfBothIsAtNodeNotHome()
    {
        // docs: a stop on the node is the arrival even when the node sits
        // right next to the castle, and only a stop *nearer* the castle
        // than to its node is the return home. Equidistant is not nearer.
        var stop = FarmMarchGeometry.ClassifyStop(
            x: 1030, y: 1000,
            hasCastle: true, castleX: 1000, castleY: 1000,
            hasNode: true, nodeX: 1060, nodeY: 1000);

        Assert.Equal(FarmMarchStop.AtNode, stop);
    }

    [Fact]
    public void BuffCatalog_RejectsNullEntriesWithInvalidDataNotNullReference()
    {
        // A short/corrupt on-disk catalog must surface as InvalidDataException,
        // which LoadDefault catches and degrades to Empty. A raw
        // NullReferenceException escapes that catch (and, via GrowUP's
        // EmitGrowUpState, can abort a disconnect mid-teardown).
        Assert.Throws<InvalidDataException>(() => new BuffCatalog(1, [null!], []));
        Assert.Throws<InvalidDataException>(() => new BuffCatalog(1, [], [null!]));
    }

    [Fact]
    public void CityGrowthCatalog_RejectsNullEntriesWithInvalidDataNotNullReference()
    {
        // GrowUP only catches InvalidDataException for a broken city catalog
        // and stops with an actionable message; a NullReferenceException
        // would retry forever in the planning loop instead.
        var noResources = new CityBuildingLevelRule(1, 1, 0, null!, [], 0, "k");
        Assert.Throws<InvalidDataException>(() =>
            new CityGrowthCatalog(1, [noResources], new Dictionary<uint, string>()));

        var noBuildings = new CityBuildingLevelRule(1, 1, 0, [], null!, 0, "k");
        Assert.Throws<InvalidDataException>(() =>
            new CityGrowthCatalog(1, [noBuildings], new Dictionary<uint, string>()));

        Assert.Throws<InvalidDataException>(() =>
            new CityGrowthCatalog(1, [null!], new Dictionary<uint, string>()));

        var nullRequirement = new CityBuildingLevelRule(1, 1, 0, [null!], [], 0, "k");
        Assert.Throws<InvalidDataException>(() =>
            new CityGrowthCatalog(1, [nullRequirement], new Dictionary<uint, string>()));
    }

    [Fact]
    public void TradingPostLevels_AllIsNotTheSharedMutableArray()
    {
        // All hands the static table to every caller; exposing the backing
        // array itself lets any caller rewrite the shared rows for every
        // account (a cast to TradingPostLevel[] must not be possible).
        Assert.Null(TradingPostLevels.All as TradingPostLevel[]);
        Assert.NotNull(TradingPostLevels.Find(25));
    }

    [Fact]
    public void IsVehicleEquipRejection_RequiresBothCodeAndConfiguredVehicle()
    {
        // Pattern precedence (`or` looser than `&&`) used to make error 16605
        // alone count as a vehicle refusal even with no vehicle configured,
        // which misclassified the rejection (flat 2 s retry, vehicle disabled,
        // no node exclusion) instead of the normal error ladder.
        Assert.True(BackendService.IsVehicleEquipRejection(16605, 7));
        Assert.True(BackendService.IsVehicleEquipRejection(16620, 7));
        Assert.False(BackendService.IsVehicleEquipRejection(16605, 0));
        Assert.False(BackendService.IsVehicleEquipRejection(16620, 0));
        Assert.False(BackendService.IsVehicleEquipRejection(5017, 7));
    }
}
