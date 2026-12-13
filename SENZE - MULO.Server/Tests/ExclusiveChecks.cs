using Path = System.IO.Path;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Senze.Mulo.Server;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Utils.Cloners;

internal static class ExclusiveChecks
{
    public static void Run(string botFile, Action<bool, string> check)
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(botFile)!, "..", "..", "CustomItems"));
        var ids = Directory.GetFiles(root,"*.json").SelectMany(file =>
        {
            using var json=JsonDocument.Parse(File.ReadAllText(file));
            return json.RootElement.EnumerateObject().Select(item => new MongoId(item.Name)).ToArray();
        }).ToArray();
        check(ids.Length==9,"Expected nine exclusive custom items.");
        var cloner = new SPTarkov.Server.Core.Utils.Cloners.FastCloner();
        var globals=(GlobalTable)RuntimeHelpers.GetUninitializedObject(typeof(GlobalTable));
        typeof(GlobalTable).GetProperty("ItemPresets")!.SetValue(globals,new Dictionary<MongoId,Preset>());
        var helper=(BotGeneratorHelper)RuntimeHelpers.GetUninitializedObject(typeof(BotGeneratorHelper));
        MuloExclusiveItems.Install(ids,cloner,globals,helper);
        MongoId ordinary="6130ca3fd92c473c77020dbd";
        MongoId parent="5447a9cd4bdc2dbd208b4567";
        var weights=ids.ToDictionary(id=>id,id=>2d);weights[ordinary]=7d;
        var mods=new Dictionary<MongoId,Dictionary<string,HashSet<MongoId>>>{[parent]=new(){["mod_charge"]=weights.Keys.ToHashSet()}};
        var template=new BotType{BotInventory=new BotTypeInventory{
            Equipment=new(){[EquipmentSlots.FirstPrimaryWeapon]=weights},Ammo=new(){["Caliber545x39"]=weights},
            Mods=mods,Items=new ItemPools{Pockets=weights,Backpack=weights,TacticalVest=weights,SecuredContainer=weights,SpecialLoot=weights}}};
        var generator=(BotEquipmentModGenerator)RuntimeHelpers.GetUninitializedObject(typeof(BotEquipmentModGenerator));
        foreach(var role in new[]{"assault","pmcusec","pmcbear","bossknight","bosspartisan","bosssanitar","anotherCustomBoss"})
        {
            var filtered=MuloExclusiveItems.FilterInventory(role,template).BotInventory;
            check(filtered.Equipment[EquipmentSlots.FirstPrimaryWeapon].Count==1&&filtered.Ammo["Caliber545x39"].Count==1,"Root/ammo pool leaked for "+role);
            check(filtered.Items.Pockets.Count==1&&filtered.Items.Backpack.Count==1&&filtered.Items.SecuredContainer.Count==1,"Inventory loot leaked for "+role);
            check(filtered.Mods[parent]["mod_charge"].SetEquals(new[]{ordinary}),"Static mod pool leaked for "+role);
            var request=new ModToSpawnRequest{ModSlot="mod_charge",ItemModPool=mods[parent],BotData=new BotData{Role=role},IsRandomisableSlot=false};
            var nativeResult=generator.GetModPoolForSlot(request,new TemplateItem());
            check(nativeResult!.SetEquals(new[]{ordinary}),"Native mod-selection patch failed for "+role);
        }
        check(weights.Count==ids.Length+1 && mods[parent]["mod_charge"].Count==ids.Length+1,"Shared compatibility or inventory pool changed.");
        check(ReferenceEquals(MuloExclusiveItems.FilterInventory("MULO",template),template),"Mulo loadout was filtered.");
        var muloRequest=new ModToSpawnRequest{ModSlot="mod_charge",ItemModPool=mods[parent],BotData=new BotData{Role="mulo"},IsRandomisableSlot=false};
        check(generator.GetModPoolForSlot(muloRequest,new TemplateItem())!.Count==ids.Length+1,"Mulo mod generation changed.");
        var settings=new GenerateEquipmentProperties{BotData=new BotData{Role="assault"},ModPool=mods};
        check(MuloExclusiveItems.FilterEquipment(settings).ModPool![parent]["mod_charge"].SetEquals(new[]{ordinary}),"Equipment mod filtering failed.");
        check(mods[parent]["mod_charge"].Count==ids.Length+1,"Equipment filtering modified shared slot filters.");
        var cacheService=new BotLootCacheService(null!,null!,null!,null!,cloner);
        var cache=(ConcurrentDictionary<string,BotLootCache>)typeof(BotLootCacheService).GetField("_lootCache",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(cacheService)!;
        cache["assault"]=new BotLootCache{PocketLoot=weights};cache["mulo"]=new BotLootCache{PocketLoot=weights};
        check(cacheService.GetLootFromCache("assault",false,LootCacheType.Pocket,template).Keys.SequenceEqual(new[]{ordinary}),"Native loot-cache selection leaked custom items.");
        check(cacheService.GetLootFromCache("mulo",false,LootCacheType.Pocket,template).Count==ids.Length+1,"Native Mulo loot-cache selection changed.");
        check(cache["assault"].PocketLoot.Count==ids.Length+1,"Native loot cache was mutated.");
        var slot=new Slot{Properties=new SlotProperties{Filters=new[]{new SlotFilter{Filter=weights.Keys.ToHashSet()}}}};
        check(ReferenceEquals(MuloExclusiveItems.FilterRequiredSlot(slot),slot),"Player/outside-generation compatibility changed.");
        var previous=MuloExclusiveItems.EnterGeneration("assault");
        check(MuloExclusiveItems.FilterRequiredSlot(slot).Properties!.Filters!.First().Filter!.SetEquals(new[]{ordinary}),"Required-slot fallback leaked custom mods.");
        var nested=MuloExclusiveItems.EnterGeneration("mulo");
        check(ReferenceEquals(MuloExclusiveItems.FilterRequiredSlot(slot),slot),"Mulo required slots changed.");
        MuloExclusiveItems.LeaveGeneration(nested);
        check(MuloExclusiveItems.FilterRequiredSlot(slot).Properties!.Filters!.First().Filter!.Count==1,"Nested role was not restored.");
        MuloExclusiveItems.LeaveGeneration(previous);
        check(slot.Properties.Filters!.First().Filter!.Count==ids.Length+1,"Player-facing slot compatibility was mutated.");
        var jsonOptions=new JsonSerializerOptions();
        jsonOptions.Converters.Add(new SPTarkov.Server.Core.Utils.Json.Converters.StringToMongoIdConverter());
        var itemConfig=JsonSerializer.Deserialize<SPTarkov.Server.Core.Models.Spt.Config.ItemConfig>(File.ReadAllText(@"S:\SPT\SPT_Runtime\SPT_Data\configs\item.json"),jsonOptions)!;
        var itemFilter=new SPTarkov.Server.Core.Services.Items.ItemFilterService(itemConfig);
        var modService=new BotEquipmentModPoolService(null!,null!,null!,null!);
        var weaponCache=new ConcurrentDictionary<MongoId,ConcurrentDictionary<string,HashSet<MongoId>>>();
        weaponCache[parent]=new ConcurrentDictionary<string,HashSet<MongoId>>(mods[parent]);
        typeof(BotEquipmentModPoolService).GetField("_weaponModPool",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(modService,weaponCache);
        var constructor=typeof(BotEquipmentModGenerator).GetConstructors().Single();
        var parameters=constructor.GetParameters().Select(parameter=>parameter.Name switch
        {
            "cloner" => (object)cloner,
            "itemFilterService" => itemFilter,
            "botEquipmentModPoolService" => modService,
            "randomUtil" => new SPTarkov.Server.Core.Utils.RandomUtil(null!,null!),
            "botGeneratorHelper" => helper,
            _ => null
        }).ToArray();
        var dynamicGenerator=(BotEquipmentModGenerator)constructor.Invoke(parameters);
        var dynamicRequest=new ModToSpawnRequest{ModSlot="mod_charge",ParentTemplate=new TemplateItem{Id=parent},BotData=new BotData{Role="assault"},IsRandomisableSlot=true};
        check(dynamicGenerator.GetModPoolForSlot(dynamicRequest,new TemplateItem())!.SetEquals(new[]{ordinary}),"Native dynamic weapon pool leaked custom mods.");
        dynamicRequest.BotData.Role="mulo";
        check(dynamicGenerator.GetModPoolForSlot(dynamicRequest,new TemplateItem())!.Count==ids.Length+1,"Native dynamic Mulo pool changed.");
        check(weaponCache[parent]["mod_charge"].Count==ids.Length+1,"Shared dynamic compatibility cache changed.");
        previous=MuloExclusiveItems.EnterGeneration("assault");
        check(dynamicGenerator.GetRandomModTplFromItemDb(MongoId.Empty(),slot,"Backpack",Array.Empty<Item>())==ordinary,"Native required-slot fallback ignored exclusion.");
        var onlyExclusiveSlot=cloner.Clone(slot)!;
        onlyExclusiveSlot.Properties!.Filters!.First().Filter=ids.ToHashSet();
        check(dynamicGenerator.GetRandomModTplFromItemDb(MongoId.Empty(),onlyExclusiveSlot,"Backpack",Array.Empty<Item>())!.Value.IsEmpty,"Empty required-slot fallback reintroduced custom item.");
        MuloExclusiveItems.LeaveGeneration(previous);
        var presetId=new MongoId();
        var dirtyPreset=new Preset{Items=new List<Item>{new Item{Id=new MongoId(),Template=parent},new Item{Id=new MongoId(),Template=ids[0]}}};
        globals.ItemPresets[presetId]=dirtyPreset;
        var weaponGenerator=(BotWeaponGenerator)RuntimeHelpers.GetUninitializedObject(typeof(BotWeaponGenerator));
        var fallback=typeof(BotWeaponGenerator).GetMethod("GetPresetWeaponMods",BindingFlags.NonPublic|BindingFlags.Instance)!;
        var presetResult=(List<Item>)fallback.Invoke(weaponGenerator,new object[]{parent,"FirstPrimaryWeapon","root",new TemplateItem(),"assault"})!;
        check(presetResult.Count==0,"Native preset fallback spawned an exclusive attachment.");
        check(dirtyPreset.Items.Count==2&&dirtyPreset.Items[1].Template==ids[0],"Shared/user preset was modified.");
        var inventoryGenerator=(BotInventoryGenerator)RuntimeHelpers.GetUninitializedObject(typeof(BotInventoryGenerator));
        try{inventoryGenerator.GenerateInventory(new MongoId(),new MongoId(),template,new BotGenerationDetails{Role="assault"});}
        catch(NullReferenceException){ }
        check(ReferenceEquals(MuloExclusiveItems.FilterRequiredSlot(slot),slot),"Generation role leaked after native generator exception.");
    }
}


