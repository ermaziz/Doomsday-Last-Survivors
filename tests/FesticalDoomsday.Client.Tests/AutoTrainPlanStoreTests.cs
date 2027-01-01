using System.IO;
using FesticalDoomsday.Client.Backend;
using FesticalDoomsday.Client.Models;
using FesticalDoomsday.Client.Services;

namespace FesticalDoomsday.Client.Tests;

public sealed class AutoTrainPlanStoreTests
{
    [Fact]
    public void SaveAndLoad_RestoresIndependentBarracksPreferences()
    {
        var directory = Path.Combine(Path.GetTempPath(), "festical-autotrain-tests-" + Guid.NewGuid().ToString("N"));
        var store = new AutoTrainPlanStore(Path.Combine(directory, "autotrain.json"));
        try
        {
            var original = new AutoTrainSettings { Enabled = true };
            original.Barracks[0].Enabled = false;
            original.Barracks[0].TroopId = 101;
            original.Barracks[0].BatchCount = 1200;
            original.Barracks[1].TroopId = 112;
            original.Barracks[1].BatchCount = 0;
            store.Save(@"C:\accounts\one.json", original);

            var restored = new AutoTrainSettings();
            Assert.True(store.LoadInto(@"C:\accounts\one.json", restored));
            Assert.True(restored.Enabled);
            Assert.False(restored.Barracks[0].Enabled);
            Assert.Equal(101u, restored.Barracks[0].TroopId);
            Assert.Equal(1200u, restored.Barracks[0].BatchCount);
            Assert.True(restored.Barracks[1].Enabled);
            Assert.Equal(112u, restored.Barracks[1].TroopId);
            Assert.Equal(0u, restored.Barracks[1].BatchCount);
            Assert.True(restored.Barracks[2].Enabled);
            Assert.Equal(0u, restored.Barracks[2].TroopId);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void BackendCommand_ParsesPerBarracksTrainingPlan()
    {
        const string json = """{"action":"training_start","count":0,"plan":{"barracks":[{"troop_type":1,"enabled":false,"troop_id":101,"batch_count":500}]}}""";
        var command = BackendCommand.Parse(json);

        Assert.NotNull(command);
        Assert.Equal("training_start", command!.Action);
        Assert.NotNull(command.TrainingPlan);
        var barracks = command.TrainingPlan!.Value.GetProperty("barracks").EnumerateArray().ToArray();
        var barrack = Assert.Single(barracks);
        Assert.Equal(1u, barrack.GetProperty("troop_type").GetUInt32());
        Assert.False(barrack.GetProperty("enabled").GetBoolean());
        Assert.Equal(101u, barrack.GetProperty("troop_id").GetUInt32());
        Assert.Equal(500u, barrack.GetProperty("batch_count").GetUInt32());
    }

    [Fact]
    public void Clone_CopiesEveryBarracksWithoutSharingMutableRows()
    {
        var source = new AutoTrainSettings();
        source.Barracks[2].Enabled = false;
        source.Barracks[2].TroopId = 122;
        source.Barracks[2].BatchCount = 450;

        var clone = source.Clone();
        clone.Barracks[2].Enabled = true;
        clone.Barracks[2].BatchCount = 900;

        Assert.False(source.Barracks[2].Enabled);
        Assert.Equal(450u, source.Barracks[2].BatchCount);
        Assert.Equal(122u, clone.Barracks[2].TroopId);
    }
}