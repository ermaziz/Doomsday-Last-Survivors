using System.IO;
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
            var original = new AutoTrainSettings();
            original.Barracks[0].Enabled = false;
            original.Barracks[0].TroopId = 101;
            original.Barracks[0].BatchCount = 1200;
            original.Barracks[1].TroopId = 112;
            original.Barracks[1].BatchCount = 0;
            store.Save(@"C:\accounts\one.json", original);

            var restored = new AutoTrainSettings();
            Assert.True(store.LoadInto(@"C:\accounts\one.json", restored));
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