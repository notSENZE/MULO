using System.Reflection;
using Path = System.IO.Path;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Senze.Mulo.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;

AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    var file = System.IO.Path.Combine(@"S:\SPT\SPT_Runtime", name.Name + ".dll");
    return File.Exists(file) ? context.LoadFromAssemblyPath(file) : null;
};
Checks.Run(args);

static class Checks
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Run(string[] args)
    {
        const string reserveAmmo = "6b1027ed3d1de657ba3f6718";
        var checks = 0;
        void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
        var secure = new Item { Id = new MongoId(), Template = "5c0a794586f77461c458f892", SlotId = "SecuredContainer" };
        Item Ammo(string parent, double count, string template = reserveAmmo) => new Item
        { Id = new MongoId(), Template = template, ParentId = parent, SlotId = "main", Upd = new Upd { StackObjectsCount = count } };
        var magAmmo = Ammo(new MongoId().ToString(), 60);
        var otherAmmo = Ammo(secure.Id.ToString(), 30, "56dff061d2720bb5668b4567");
        var inventory = new BotBaseInventory { Items = new List<Item> { secure, magAmmo, otherAmmo } };
        for (var i = 0; i < 20; i++) inventory.Items.Add(Ammo(secure.Id.ToString(), 300));
        MuloReserveAmmoPatch.LimitReserve(new BotGenerationDetails { Role = "assault" }, inventory);
        Check(inventory.Items.Count == 23, "Other bot inventory changed.");
        MuloReserveAmmoPatch.LimitReserve(new BotGenerationDetails { Role = "mulo" }, inventory);
        Check(inventory.Items.Count == 4, "Excess secure stacks retained.");
        Check(inventory.Items.Where(x => x.ParentId == secure.Id.ToString() && x.Template.ToString() == reserveAmmo).Sum(x => x.Upd!.StackObjectsCount) == 120, "Reserve not 120.");
        Check(magAmmo.Upd!.StackObjectsCount == 60 && inventory.Items.Contains(otherAmmo), "Magazine or other ammunition altered.");
        MuloReserveAmmoPatch.LimitReserve(new BotGenerationDetails { Role = "mulo" }, inventory);
        Check(inventory.Items.Count == 4, "Repeated normalization changed loadout.");
        inventory.Items = new List<Item> { secure, Ammo(secure.Id.ToString(), 50), Ammo(secure.Id.ToString(), 50), Ammo(secure.Id.ToString(), 50) };
        MuloReserveAmmoPatch.LimitReserve(new BotGenerationDetails { Role = "mulo" }, inventory);
        Check(inventory.Items.Last().Upd!.StackObjectsCount == 20, "Partial final stack incorrect.");
        var patch = MuloReserveAmmoPatch.Install((SPTarkov.Server.Core.Helpers.Bot.BotGeneratorHelper)RuntimeHelpers.GetUninitializedObject(typeof(SPTarkov.Server.Core.Helpers.Bot.BotGeneratorHelper)));

        Check(patch.IsActive && patch.TargetMethod?.Name == "GenerateLoot", "Loadout patch must run before inventory container cache cleanup.");
        var containerService = new SPTarkov.Server.Core.Services.Bot.BotInventoryContainerService(null!);
        var medkit = new Item { Id = new MongoId(), Template = "590c657e86f77412b013051d" };
        var missingCacheResult = containerService.TryAddItemToBotContainer(new MongoId(),
            SPTarkov.Server.Core.Models.Enums.EquipmentSlots.SecuredContainer,
            new List<Item> { medkit }, inventory, 2, 2);
        Check(missingCacheResult == SPTarkov.Server.Core.Models.Enums.ItemAddedResult.NO_CONTAINERS,
            "Native missing-cache placement failure was not reproduced.");

        if (args.Length > 0)
        {
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[0]));
            var chances = json.RootElement.GetProperty("chances").GetProperty("equipmentMods")
                .EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetDouble());
            var native = typeof(SPTarkov.Server.Core.Generators.Bot.BotEquipmentModGenerator);
            var constructor = native.GetConstructors().Single();
            var parameters = new object?[constructor.GetParameters().Length];
            parameters[1] = Activator.CreateInstance(typeof(SPTarkov.Server.Core.Utils.RandomUtil), new object?[] { null, null });
            var generator = constructor.Invoke(parameters);
            var method = native.GetMethod("ShouldModBeSpawned")!;
            var config = Activator.CreateInstance(method.GetParameters()[3].ParameterType);
            foreach (var slot in new[] { "Front_plate", "Back_plate", "Left_side_plate", "Right_side_plate" })
            {
                var templateSlot = new Slot { Name = slot, Required = false };
                var broken = new Dictionary<string, double> { [slot] = 100 };
                Check(method.Invoke(generator, new object?[] { templateSlot, slot, broken, config })!.ToString() == "SKIP", "Old optional plate failure not reproduced.");
                Check(method.Invoke(generator, new object?[] { templateSlot, slot, chances, config })!.ToString() == "SPAWN", "Fixed plate did not spawn through native chance logic.");
            }
            var equipment = json.RootElement.GetProperty("inventory").GetProperty("equipment");
            var masks = equipment.GetProperty("FaceCover").EnumerateObject().ToArray();
            Check(masks.Length == 2 && masks[0].Value.GetDouble() == masks[1].Value.GetDouble(), "Mask pool is not 50/50.");
            var helmetPool = equipment.GetProperty("Headwear").EnumerateObject().ToArray();
            Check(helmetPool.Length == 1 && helmetPool[0].Name == "5b40e1525acfc4771e1c6611", "Wrong conditional helmet pool.");
            var maskFolder = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[0])!, "..", "..", "CustomItems"));
            var helper = RuntimeHelpers.GetUninitializedObject(typeof(SPTarkov.Server.Core.Helpers.Bot.BotGeneratorHelper));
            var blockingMethod = helper.GetType().GetMethod("HasBlockingProperty", BindingFlags.NonPublic | BindingFlags.Instance)!;
            foreach (var (file, expected) in new[] { ("facemask_mulo.json", false), ("facemask_mulo2.json", true) })
            {
                using var maskJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(maskFolder, file)));
                var blocks = maskJson.RootElement.EnumerateObject().Single().Value.GetProperty("overrideProperties").GetProperty("BlocksHeadwear").GetBoolean();
                var maskTemplate = new TemplateItem { Properties = new TemplateItemProperties { BlocksHeadwear = blocks } };
                Check((bool)blockingMethod.Invoke(helper, new object[] { maskTemplate, "Headwear" })! == expected,
                    "Native helmet blocking differs for " + file);
            }
            var voiceFolder = Path.GetFullPath(Path.Combine(maskFolder, "..", "CustomVoices"));
            using var voiceJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(voiceFolder, "mulo.json")));
            var voiceEntry = voiceJson.RootElement.EnumerateObject().Single();
            Check(voiceEntry.Value.GetProperty("name").GetString() == "MULO"
                && !voiceEntry.Value.GetProperty("addVoiceToPlayer").GetBoolean(), "Mulo voice is not bot-only.");
            var voiceBots = voiceEntry.Value.GetProperty("addToBotTypes").EnumerateObject().ToArray();
            Check(voiceBots.Length == 1 && voiceBots[0].Name == "mulo", "Voice registration affects other bots.");
            var botVoices = json.RootElement.GetProperty("appearance").GetProperty("voice").EnumerateObject().ToArray();
            Check(botVoices.Length == 1 && botVoices[0].Name == voiceEntry.Name, "Mulo can still roll another voice.");
            var wttAssembly = Assembly.LoadFrom(@"S:\SPT\SPT_Runtime\user\mods\WTT-ServerCommonLib\WTT-ServerCommonLib.dll");
            Check(wttAssembly.GetType("WTTServerCommonLib.Services.WTTCustomVoiceService")!.GetMethod("CreateCustomVoices")!
                .GetParameters().Length == 2, "Installed WTT voice registration API changed.");
        }
        if (args.Length > 0)
        {
            var headFolder = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(args[0])!, "..", "..", "CustomHeads"));
            using var headJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(headFolder, "mulo.json")));
            var headEntry = headJson.RootElement.EnumerateObject().Single();
            using var botJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(args[0]));
            var headPool = botJson.RootElement.GetProperty("appearance").GetProperty("head").EnumerateObject().ToArray();
            Check(headPool.Length == 1 && headPool[0].Name == headEntry.Name, "Mulo does not exclusively use his custom head.");
            var wtt = Assembly.LoadFrom(@"S:\SPT\SPT_Runtime\user\mods\WTT-ServerCommonLib\WTT-ServerCommonLib.dll");
            var configType = wtt.GetType("WTTServerCommonLib.Models.CustomHeadConfig")!;
            var config = System.Text.Json.JsonSerializer.Deserialize(headEntry.Value.GetRawText(), configType)!;
            var serviceType = wtt.GetType("WTTServerCommonLib.Services.WTTCustomHeadService")!;
            Check(serviceType.GetMethod("CreateCustomHeads")!.GetParameters()[0].ParameterType == typeof(Assembly), "Installed WTT head registration API changed.");
            var service = RuntimeHelpers.GetUninitializedObject(serviceType);
            var generated = (SPTarkov.Server.Core.Models.Eft.Common.Tables.CustomizationItem)serviceType.GetMethod("GenerateHeadCustomizationItem", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(service, new[] { (object)headEntry.Name, config })!;
            Check(generated.Properties!.BodyPart == "Head" && ((SPTarkov.Server.Core.Models.Eft.Common.Tables.Prefab)generated.Properties.Prefab!).Path == "mulo_head.bundle", "WTT generated an invalid head prefab binding.");
            Check(!(bool)configType.GetProperty("AddHeadToPlayer")!.GetValue(config)! && generated.Properties.AvailableAsDefault == false, "Custom head is available as a player default.");
            var serializedConfig = System.Text.Json.JsonSerializer.Serialize(new Senze.Mulo.MuloConfig());
            Check(!serializedConfig.Contains("Encounter") && !serializedConfig.Contains("Masterkey"), "Internal timing/reward settings leak into server configuration.");
        }
        if (args.Length > 0) ExclusiveChecks.Run(args[0], Check);
        Console.WriteLine($"Passed {checks} server loadout checks; native SPT 4.1.6 patch binding verified. No live bot generated.");
    }
}



