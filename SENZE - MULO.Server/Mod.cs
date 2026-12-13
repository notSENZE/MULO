using System.Reflection;
using MoreBotsServer.Services;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Senze.Mulo.Server;

public sealed class ModMetadata : IModMetadata
{
    public string ModGuid { get; init; } = MuloIdentity.ClientGuid;
    public string Name { get; init; } = "Senze - Mulo";
    public string Author { get; init; } = "Senze";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new(MuloIdentity.Version);
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.6");
    public bool HasPrepatcher { get; init; } = false;
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; } = new()
    {
        { "com.morebotsapi.tacticaltoaster", new(">=2.1.2 <3.0.0") },
        { "com.wtt.commonlib", new(">=3.0.8 <4.0.0") }
    };
    public string? Url { get; init; }
    public string License { get; init; } = "All Rights Reserved";
}

[Injectable(InjectionType.Singleton, TypePriority = MoreBotsServer.MoreBotsLoadOrder.LoadBots + 1)]
public sealed class MuloRegistration(
    MoreBotsServer.MoreBotsAPI moreBots,
    MoreBotsCustomBotTypeService customTypes,
    BotTable botTable,
    WTTServerCommonLib.WTTServerCommonLib commonLib,
    SPTarkov.Server.Core.Helpers.Bot.BotGeneratorHelper inventory,
    SPTarkov.Server.Core.Helpers.Server.ModHelper modHelper,
    SPTarkov.Server.Core.Utils.Cloners.ICloner cloner,
    GlobalTable globals) : IOnLoad
{
    public async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (customTypes.CustomWildSpawnTypes.ContainsKey(MuloIdentity.SpawnType))
            throw new InvalidOperationException($"WildSpawnType {MuloIdentity.SpawnType} is already registered.");

        var assembly = Assembly.GetExecutingAssembly();
        await commonLib.CustomItemServiceExtended.CreateCustomItems(assembly);
        await commonLib.CustomHeadService.CreateCustomHeads(assembly);
        await moreBots.LoadBots(assembly);
        await commonLib.CustomVoiceService.CreateCustomVoices(assembly);
        if (!botTable.Types.ContainsKey(MuloIdentity.BotType))
            throw new InvalidOperationException("Mulo's bot definition could not be loaded.");

        customTypes.AddCustomWildSpawnTypeNames(new Dictionary<int, string>
        {
            { MuloIdentity.SpawnType, MuloIdentity.BotType }
        });
        await commonLib.CustomBotLoadoutService.CreateCustomBotLoadouts(assembly);
        await commonLib.CustomLocaleService.CreateCustomLocales(assembly);
        MuloReserveAmmoPatch.Install(inventory);
        var itemFolder = Path.Join(modHelper.GetAbsolutePathToModFolder(assembly), "db", "CustomItems");
        var exclusiveItems = new List<SPTarkov.Server.Core.Models.Common.MongoId>();
        foreach (var file in Directory.EnumerateFiles(itemFolder).Where(file => Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)
            || Path.GetExtension(file).Equals(".jsonc", StringComparison.OrdinalIgnoreCase)))
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file), new System.Text.Json.JsonDocumentOptions
            {
                CommentHandling = System.Text.Json.JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            exclusiveItems.AddRange(json.RootElement.EnumerateObject()
                .Select(item => new SPTarkov.Server.Core.Models.Common.MongoId(item.Name)));
        }
        MuloExclusiveItems.Install(exclusiveItems, cloner, globals, inventory);
    }
}

