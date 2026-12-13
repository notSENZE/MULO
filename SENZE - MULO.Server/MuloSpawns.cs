using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Senze.Mulo.Server;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 100000)]
public sealed class MuloSpawns(ModHelper modHelper, LocationTable locations) : IOnLoad
{
    private readonly Dictionary<string, BossLocationSpawn> _spawnEntries = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public MuloConfig Config { get; private set; } = new();

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        Config = JsonSerializer.Deserialize<MuloConfig>(File.ReadAllText(Path.Join(root, "config", "mulo.jsonc")), _jsonOptions)
            ?? throw new InvalidDataException("Mulo's configuration is empty.");
        Config.Validate();
        var labs = locations.Laboratory.Base;
        labs.AccessKeys = (labs.AccessKeys ?? []).Append(MuloMasterkey.TemplateId).Distinct().ToArray();
        labs.AccessKeysPvE = (labs.AccessKeysPvE ?? []).Append(MuloMasterkey.TemplateId).Distinct().ToArray();
        Apply();
        return Task.CompletedTask;
    }

    public string GetClientConfig() => JsonSerializer.Serialize(Config, _jsonOptions);

    public string UpdateRaidResponse(string locationKey, string output)
    {
        var response = JsonNode.Parse(output) ?? throw new InvalidDataException("The raid response is empty.");
        var location = response["data"]?["locationLoot"];
        if (location == null)
            return output;

        var spawns = location["BossLocationSpawn"] as JsonArray;
        if (spawns == null)
        {
            spawns = new JsonArray();
            location["BossLocationSpawn"] = spawns;
        }
        for (var index = spawns.Count - 1; index >= 0; index--)
        {
            if (spawns[index]?["BossName"]?.GetValue<string>() == MuloIdentity.BotType)
                spawns.RemoveAt(index);
        }

        if (_spawnEntries.TryGetValue(locationKey, out var mulo))
            spawns.Add(JsonSerializer.SerializeToNode(mulo, _jsonOptions));
        return response.ToJsonString();
    }

    public void Apply()
    {
        var maps = locations.GetDictionary();
        _spawnEntries.Clear();
        foreach (var location in maps.Values)
            location.Base?.BossLocationSpawn?.RemoveAll(spawn => spawn.BossName == MuloIdentity.BotType);

        foreach (var entry in Config.Maps)
        {
            if (!maps.TryGetValue(entry.Key.ToLowerInvariant(), out var location) || location.Base == null)
                throw new InvalidDataException($"Unknown Mulo map: {entry.Key}");

            var map = entry.Value;
            if (!map.Enabled || map.Chance == 0)
                continue;

            var zones = (location.Base.BossLocationSpawn ?? [])
                    .SelectMany(spawn => (spawn.BossZone ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    .Distinct().ToList();
            if (zones.Count == 0)
                throw new InvalidDataException($"No spawn zones available for Mulo on {entry.Key}.");

            location.Base.BossLocationSpawn ??= [];
            var spawn = new BossLocationSpawn
            {
                BossName = MuloIdentity.BotType,
                BossChance = map.Chance,
                BossDifficulty = "normal",
                BossZone = string.Join(",", zones),
                BossEscortType = "followerBully",
                BossEscortAmount = "0",
                BossEscortDifficulty = "normal",
                IsBossPlayer = false,
                Delay = 0,
                Time = MuloEncounterSettings.SpawnDelayMinSeconds,
                ForceSpawn = false,
                IgnoreMaxBots = true,
                IsRandomTimeSpawn = false,
                DependKarma = false,
                DependKarmaPVE = false,
                Supports = [],
                SpawnMode = ["regular"],
                TriggerId = "",
                TriggerName = ""
            };
            _spawnEntries[entry.Key] = spawn;
            location.Base.BossLocationSpawn.Add(spawn);
        }
    }
}
