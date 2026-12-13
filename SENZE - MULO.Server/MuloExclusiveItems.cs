using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;
using SPTarkov.Server.Core.Services.Bot;
using SPTarkov.Server.Core.Utils.Cloners;
using ModPools = System.Collections.Generic.Dictionary<SPTarkov.Server.Core.Models.Common.MongoId, System.Collections.Generic.Dictionary<string, System.Collections.Generic.HashSet<SPTarkov.Server.Core.Models.Common.MongoId>>>;

namespace Senze.Mulo.Server;

public static class MuloExclusiveItems
{
    private static HashSet<MongoId> _templates = new();
    private static ICloner _cloner = null!;
    [ThreadStatic] private static string? _generationRole;
    private static SPTarkov.Server.Core.Models.Spt.Tables.GlobalTable _globals = null!;
    private static BotGeneratorHelper _inventory = null!;

    public static void Install(IEnumerable<MongoId> templates, ICloner cloner, SPTarkov.Server.Core.Models.Spt.Tables.GlobalTable globals, BotGeneratorHelper inventory)
    {
        _templates = templates.ToHashSet();
        _cloner = cloner;
        _globals = globals;
        _inventory = inventory;
        new MuloInventoryPoolPatch().Enable();
        new MuloEquipmentPoolPatch().Enable();
        new MuloWeaponModPoolPatch().Enable();
        new MuloLootPoolPatch().Enable();
        new MuloRequiredModPoolPatch().Enable();
        new MuloPresetPoolPatch().Enable();
    }

    public static string? EnterGeneration(string? role)
    {
        var previous = _generationRole;
        _generationRole = role;
        return previous;
    }

    public static void LeaveGeneration(string? previous) => _generationRole = previous;

    public static Slot FilterRequiredSlot(Slot slot)
    {
        if (_generationRole == null || IsMulo(_generationRole)
            || slot.Properties?.Filters == null
            || !slot.Properties.Filters.Any(filter => filter.Filter?.Any(_templates.Contains) == true)) return slot;
        var copy = _cloner.Clone(slot)!;
        foreach (var filter in copy.Properties!.Filters!) filter.Filter?.RemoveWhere(_templates.Contains);
        return copy;
    }

    public static List<Item>? CleanPreset(MongoId weaponTemplate, string slot, string parent, TemplateItem item, string role)
    {
        if (IsMulo(role)) return null;
        var candidates = _globals.ItemPresets.Values.Where(preset => preset.Items.Count > 0 && preset.Items[0].Template == weaponTemplate).ToList();
        if (candidates.Count == 0 || !candidates[0].Items.Any(item => _templates.Contains(item.Template))) return null;
        var clean = candidates.FirstOrDefault(preset => !preset.Items.Any(item => _templates.Contains(item.Template)));
        if (clean == null) return new List<Item>();
        var copy = _cloner.Clone(clean)!;
        copy.Items[0].ParentId = parent;
        copy.Items[0].SlotId = slot;
        copy.Items[0].Upd = _inventory.GenerateExtraPropertiesForItem(item, role);
        return copy.Items.ToList();
    }

    public static bool IsMulo(string? role) => string.Equals(role, MuloIdentity.BotType, StringComparison.OrdinalIgnoreCase);

    public static HashSet<MongoId>? FilterMods(string? role, HashSet<MongoId>? pool)
    {
        if (IsMulo(role) || pool == null || !pool.Overlaps(_templates)) return pool;
        return pool.Where(id => !_templates.Contains(id)).ToHashSet();
    }

    public static Dictionary<MongoId, double> FilterLoot(string? role, Dictionary<MongoId, double> pool)
    {
        if (IsMulo(role) || !pool.Keys.Any(_templates.Contains)) return pool;
        return pool.Where(item => !_templates.Contains(item.Key)).ToDictionary();
    }

    private static bool HasExclusiveMods(ModPools? pools) => pools != null
        && pools.Any(parent => _templates.Contains(parent.Key) || parent.Value.Values.Any(pool => pool.Overlaps(_templates)));

    private static void RemoveExclusiveMods(ModPools pools)
    {
        foreach (var parent in pools.Keys.ToArray())
        {
            if (_templates.Contains(parent)) { pools.Remove(parent); continue; }
            foreach (var pool in pools[parent].Values) pool.ExceptWith(_templates);
        }
    }

    public static BotType FilterInventory(string? role, BotType template)
    {
        if (IsMulo(role)) return template;
        var inventory = template.BotInventory;
        var loot = inventory.Items;
        var pools = inventory.Equipment.Values.Concat(inventory.Ammo.Values)
            .Concat(new[] { loot.Backpack, loot.Pockets, loot.TacticalVest, loot.SecuredContainer, loot.SpecialLoot });
        if (!pools.Any(pool => pool.Keys.Any(_templates.Contains)) && !HasExclusiveMods(inventory.Mods)) return template;
        var copy = _cloner.Clone(template)!;
        inventory = copy.BotInventory;
        loot = inventory.Items;
        foreach (var pool in inventory.Equipment.Values.Concat(inventory.Ammo.Values)
            .Concat(new[] { loot.Backpack, loot.Pockets, loot.TacticalVest, loot.SecuredContainer, loot.SpecialLoot }))
            foreach (var id in _templates) pool.Remove(id);
        RemoveExclusiveMods(inventory.Mods);
        return copy;
    }

    public static GenerateEquipmentProperties FilterEquipment(GenerateEquipmentProperties settings)
    {
        if (IsMulo(settings.BotData?.Role) || !HasExclusiveMods(settings.ModPool)) return settings;
        var copy = settings with { ModPool = _cloner.Clone(settings.ModPool) };
        RemoveExclusiveMods(copy.ModPool!);
        return copy;
    }
}

public sealed class MuloInventoryPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotInventoryGenerator).GetMethod(nameof(BotInventoryGenerator.GenerateInventory));
    [PatchPrefix]
    private static void Prefix(ref BotType botJsonTemplate, BotGenerationDetails botGenerationDetails, out string? __state)
    {
        __state = MuloExclusiveItems.EnterGeneration(botGenerationDetails.Role);
        botJsonTemplate = MuloExclusiveItems.FilterInventory(botGenerationDetails.Role, botJsonTemplate);
    }
    [PatchFinalizer]
    private static void Finalizer(string? __state) => MuloExclusiveItems.LeaveGeneration(__state);
}

public sealed class MuloEquipmentPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotEquipmentModGenerator).GetMethod(nameof(BotEquipmentModGenerator.GenerateModsForEquipment));
    [PatchPrefix]
    private static void Prefix(ref GenerateEquipmentProperties settings) => settings = MuloExclusiveItems.FilterEquipment(settings);
}

public sealed class MuloWeaponModPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotEquipmentModGenerator).GetMethod(nameof(BotEquipmentModGenerator.GetModPoolForSlot));
    [PatchPostfix]
    private static void Postfix(ModToSpawnRequest request, ref HashSet<MongoId>? __result) =>
        __result = MuloExclusiveItems.FilterMods(request.BotData?.Role, __result);
}

public sealed class MuloLootPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotLootCacheService).GetMethod(nameof(BotLootCacheService.GetLootFromCache));
    [PatchPostfix]
    private static void Postfix(string botRole, ref Dictionary<MongoId, double> __result) =>
        __result = MuloExclusiveItems.FilterLoot(botRole, __result);
}

public sealed class MuloRequiredModPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotEquipmentModGenerator).GetMethod(nameof(BotEquipmentModGenerator.GetRandomModTplFromItemDb));
    [PatchPrefix]
    private static void Prefix(ref Slot parentSlot) => parentSlot = MuloExclusiveItems.FilterRequiredSlot(parentSlot);
}

public sealed class MuloPresetPoolPatch : AbstractPatch
{
    protected override MethodBase? GetTargetMethod() => typeof(BotWeaponGenerator).GetMethod("GetPresetWeaponMods", BindingFlags.Instance | BindingFlags.NonPublic);
    [PatchPrefix]
    private static bool Prefix(MongoId weaponTemplate, string equipmentSlot, string weaponParentId, TemplateItem itemTemplate, string botRole, ref List<Item> __result)
    {
        var clean = MuloExclusiveItems.CleanPreset(weaponTemplate, equipmentSlot, weaponParentId, itemTemplate, botRole);
        if (clean == null) return true;
        __result = clean;
        return false;
    }
}

