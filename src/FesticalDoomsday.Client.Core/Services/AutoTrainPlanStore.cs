using System.Text.Json;
using System.Text.Json.Nodes;
using FesticalDoomsday.Client.Models;

namespace FesticalDoomsday.Client.Services;

/// <summary>
/// Stores non-secret automatic troop training preferences per account.
/// Uses an atomic read-modify-write file beside the account registry.
/// </summary>
public sealed class AutoTrainPlanStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };
    private readonly object _lock = new();
    private readonly string _path;

    public AutoTrainPlanStore(string path) => _path = path;

    public static string PathFor(string accountsRegistryPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(accountsRegistryPath)) ?? ".";
        return Path.Combine(directory, "autotrain.json");
    }

    public static string KeyFor(string capturePath) => Path.GetFullPath(capturePath);

    public void Save(string accountKey, AutoTrainSettings settings)
    {
        if (string.IsNullOrWhiteSpace(accountKey))
            throw new ArgumentException("The account key is missing.", nameof(accountKey));
        lock (_lock)
        {
            JsonObject root;
            try
            {
                root = File.Exists(_path) && JsonNode.Parse(File.ReadAllText(_path)) is JsonObject parsed
                    ? parsed
                    : new JsonObject();
            }
            catch (JsonException)
            {
                throw new IOException("The automatic training settings file contains invalid JSON; it was not overwritten.");
            }
            var plans = root["plans"] as JsonObject ?? new JsonObject();
            root["plans"] = plans;
            plans[accountKey] = JsonSerializer.SerializeToNode(settings, Options);
            var directory = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            var temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, root.ToJsonString(Options), new System.Text.UTF8Encoding(false));
                File.Move(temp, _path, true);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }
    }

    public bool LoadInto(string accountKey, AutoTrainSettings settings)
    {
        try
        {
            lock (_lock)
            {
                if (!File.Exists(_path) ||
                    JsonNode.Parse(File.ReadAllText(_path))?["plans"] is not JsonObject plans ||
                    plans[accountKey] is not JsonObject node)
                    return false;
                var loaded = node.Deserialize<AutoTrainSettings>(Options);
                if (loaded is null || loaded.Barracks is null || loaded.Barracks.Count != AutoTrainSettings.BarrackTypeCount)
                    return false;
                settings.Enabled = loaded.Enabled;
                for (var i = 0; i < AutoTrainSettings.BarrackTypeCount; i++)
                {
                    settings.Barracks[i].Enabled = loaded.Barracks[i].Enabled;
                    settings.Barracks[i].TroopId = loaded.Barracks[i].TroopId;
                    settings.Barracks[i].BatchCount = Math.Min(loaded.Barracks[i].BatchCount, 100000);
                }
                return true;
            }
        }
        catch
        {
            return false;
        }
    }
}