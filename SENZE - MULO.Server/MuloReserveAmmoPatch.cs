using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Loot;
using SPTarkov.Server.Core.Helpers.Bot;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace Senze.Mulo.Server;

public sealed class MuloReserveAmmoPatch : AbstractPatch
{
    private static BotGeneratorHelper? _inventory;
    public static int MasterkeyDropChancePercent { get; set; } = 1;

    public static MuloReserveAmmoPatch Install(BotGeneratorHelper inventory)
    {
        _inventory = inventory;
        var patch = new MuloReserveAmmoPatch();
        patch.Enable();
        return patch;
    }

    protected override MethodBase? GetTargetMethod()
    {
        return typeof(BotLootGenerator).GetMethod(nameof(BotLootGenerator.GenerateLoot));
    }

    [PatchPostfix]
    private static void CompleteLoadout(MongoId botId, BotGenerationDetails botGenerationDetails, BotBaseInventory botInventory)
    {
        LimitReserve(botGenerationDetails, botInventory);
        if (!string.Equals(botGenerationDetails.Role, MuloIdentity.BotType, StringComparison.OrdinalIgnoreCase)
            || botInventory.Items == null) return;
        const string medkitTemplate = "590c657e86f77412b013051d";
        if (!botInventory.Items.Any(item => item.Template.ToString() == medkitTemplate))
        {
            var medkit = new Item { Id = new MongoId(), Template = medkitTemplate,
                Upd = new Upd { MedKit = new UpdMedKit { HpResource = 1800 } } };
            _inventory!.AddItemWithChildrenToEquipmentSlot(botId,
                new HashSet<EquipmentSlots> { EquipmentSlots.SecuredContainer },
                medkit.Id, medkit.Template, new[] { medkit }, botInventory);
        }
        const string grenadeTemplate = "67b49e7335dec48e3e05e057";
        if (MuloMasterkey.ShouldDrop(Random.Shared.NextDouble() * 100d, MuloMasterkey.DropChancePercent)
            && !botInventory.Items.Any(item => item.Template.ToString() == MuloMasterkey.TemplateId))
        {
            var card = new Item { Id = new MongoId(), Template = MuloMasterkey.TemplateId,
                Upd = new Upd { Key = new UpdKey { NumberOfUsages = 0 }, SpawnedInSession = true } };
            _inventory!.AddItemWithChildrenToEquipmentSlot(botId,
                new HashSet<EquipmentSlots> { EquipmentSlots.Pockets, EquipmentSlots.TacticalVest, EquipmentSlots.Backpack },
                card.Id, card.Template, new[] { card }, botInventory);
        }
        var existing = botInventory.Items.Count(item => item.Template.ToString() == grenadeTemplate);
        for (var index = existing; index < 10; index++)
        {
            var grenade = new Item { Id = new MongoId(), Template = grenadeTemplate };
            var result = _inventory!.AddItemWithChildrenToEquipmentSlot(botId,
                new HashSet<EquipmentSlots> { EquipmentSlots.SecuredContainer },
                grenade.Id, grenade.Template, new[] { grenade }, botInventory);
            if (result != ItemAddedResult.SUCCESS) break;
        }
    }

    public static void LimitReserve(BotGenerationDetails botGenerationDetails, BotBaseInventory __result)
    {
        if (!string.Equals(botGenerationDetails.Role, MuloIdentity.BotType, StringComparison.OrdinalIgnoreCase))
            return;

        var items = __result.Items;
        var container = items?.FirstOrDefault(item => item.SlotId == "SecuredContainer");
        if (items == null || container == null)
            return;

        var remaining = 120d;
        var stacks = items.Where(item => item.ParentId == container.Id.ToString()
            && item.Template.ToString() == "6b1027ed3d1de657ba3f6718").ToList();
        foreach (var stack in stacks)
        {
            if (remaining <= 0d)
            {
                items.Remove(stack);
                continue;
            }
            var count = Math.Min(stack.Upd?.StackObjectsCount ?? 1d, remaining);
            stack.Upd ??= new Upd();
            stack.Upd.StackObjectsCount = count;
            remaining -= count;
        }
    }
}

