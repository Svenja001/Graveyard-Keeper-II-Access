namespace GraveyardKeeper2Accessibility;

/// <summary>
/// What state an object is in right now, said after its name in the object list: how far a
/// station has got with what it is making, and why a rock or tree cannot be worked yet.
///
/// <para>
/// <b>On screen both are drawn, not written.</b> A furnace shows a filling bar over its icon, and
/// a stone the player is not skilled enough for shows a greyed tool with a small number beside it
/// - only when the player is already standing at it. The list is how a blind player surveys the
/// base and the woods, so it has to carry what a sighted player takes in at a glance across the
/// screen: "furnace, making bronze ingots, 40 percent" and "stones, needs pickaxe mastery 4, you
/// have 2", before walking over.
/// </para>
///
/// <para>
/// The tests are the game's own. The lock mirrors
/// <c>WGOInteractionHandlerBase.GetInteractionInfoByUsingTool</c> (tool on the belt, talent level
/// against <c>WGODef.MasteryLock</c>, a planted seed's own lock overriding it); the craft state is
/// the station's <c>CraftComponent</c>, which runs whether or not anyone is looking.
/// </para>
/// </summary>
internal static class ObjectStatus
{
    private static ManualLogSource _log;

    internal static void Init(ManualLogSource log) => _log = log;

    /// <summary>"making bronze ingot, 40 percent, 15 more queued", or null when there is nothing to say.</summary>
    internal static string Of(WgoData data)
    {
        if (data == null || data.Definition == null) return null;

        var parts = new List<string>(3);
        try
        {
            var military = MilitaryReader.Status(data);
            if (military != null) parts.Add(military);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the fight state of '{data.id}': {ex.Message}");
        }

        try
        {
            var choir = Choir(data);
            if (choir != null) parts.Add(choir);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the choir of '{data.id}': {ex.Message}");
        }

        try
        {
            var table = Table(data) ?? Pallet(data) ?? TownPlace(data);
            if (table != null) parts.Add(table);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the body on '{data.id}': {ex.Message}");
        }

        try
        {
            var extension = Extension(data);
            if (extension != null) parts.Add(extension);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the workbench link of '{data.id}': {ex.Message}");
        }

        try
        {
            var craft = Craft(data);
            if (craft != null) parts.Add(craft);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the craft state of '{data.id}': {ex.Message}");
        }

        try
        {
            // A fertilized bed looks different on screen; in the list it says so.
            if (data.Definition.interactionType == WGODef.InteractionType.Garden)
            {
                var fertilizers = CraftReader.FertilizerNames(data);
                if (fertilizers.Count > 0) parts.Add(Loc.Fmt("status.fertilized", string.Join(", ", fertilizers)));
            }
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the fertilizer of '{data.id}': {ex.Message}");
        }

        try
        {
            var contents = FactoryChest(data);
            if (contents != null) parts.Add(contents);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the contents of '{data.id}': {ex.Message}");
        }

        try
        {
            // The pin bubble over a chest that holds what a pinned recipe still needs.
            var pinned = PinsReader.ChestNote(data);
            if (pinned != null) parts.Add(pinned);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the pinned items in '{data.id}': {ex.Message}");
        }

        try
        {
            var fisher = Fisher(data);
            if (fisher != null) parts.Add(fisher);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the fisher of '{data.id}': {ex.Message}");
        }

        try
        {
            var stock = Stock(data);
            if (stock != null) parts.Add(stock);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the stock of '{data.id}': {ex.Message}");
        }

        try
        {
            var locked = WorkLock(data);
            if (locked != null) parts.Add(locked);
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the work lock of '{data.id}': {ex.Message}");
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// Zombie fishers (2026-12-03 update). A fishing station takes a zombie carried overhead (E); with
    /// a fishing rod in its hand it fishes on its own, takes bait from the nearest "chest_fishing"
    /// and carries the catch there. The station says who fishes there and what they are doing, the
    /// zombie says what it is doing - above all when it is stuck: no rod, a full chest, no way.
    /// Null for anything else.
    /// </summary>
    internal static string Fisher(WgoData data)
    {
        if (data is ZombieWgoData self)
            return self.ZombieType == ZombieType.Fisher && self.AttachedWgoData != null ? FisherState(self) : null;

        if (data.Definition.interactionType != WGODef.InteractionType.FishingStation) return null;
        if (data.Worker is not ZombieWgoData zombie) return Loc.Get("status.fisher_none");
        var name = ZombieName(zombie) ?? ItemText.Name(zombie.ZombieItem?.id);
        return Loc.Fmt("status.fisher", name, FisherState(zombie));
    }

    private static string FisherState(ZombieWgoData zombie) => zombie.FisherState switch
    {
        ZombieWgoData.ZombieFisherState.Fishing => Loc.Get("status.fisher_fishing"),
        ZombieWgoData.ZombieFisherState.WaitingForRod => Loc.Get(zombie.ShouldShowNoFishingRodIcon ? "status.fisher_no_rod" : "status.fisher_waiting"),
        ZombieWgoData.ZombieFisherState.WaitingForStorage => Loc.Get("status.fisher_no_storage"),
        ZombieWgoData.ZombieFisherState.FailedToFindPath => Loc.Get("status.fisher_no_path"),
        ZombieWgoData.ZombieFisherState.GoToChest => Loc.Get("status.fisher_to_chest"),
        ZombieWgoData.ZombieFisherState.ReturnToStation => Loc.Get("status.fisher_returning"),
        _ => zombie.FisherState.ToString(),
    };

    /// <summary>"Urnen-Uli" - a zombie's own name, said in the list instead of "zombie". Null for anything else.</summary>
    internal static string ZombieName(WgoData data)
    {
        try
        {
            if (!(data is ZombieWgoData zombie) || string.IsNullOrEmpty(zombie.Name)) return null;
            var name = TmpText.Clean(LLBase.L(zombie.Name));
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the name of zombie '{data?.id}': {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// "tool: iron pickaxe, Building +2, weapon: empty, armour: iron armour, collar: bronze collar" -
    /// what a zombie has equipped, so cycling through the zombies in the list shows which ones are
    /// worth new gear without opening each window. All four slots always, empty ones too: an empty
    /// weapon slot is exactly what that comparison looks for. Said after the distance (user,
    /// 2026-10-19: name, distance, then the gear).
    /// </summary>
    internal static string ZombieGear(WgoData data)
    {
        try
        {
            if (!(data is ZombieWgoData zombie) || zombie.ZombieItem == null) return null;
            return string.Join(", ", new[]
            {
                Slot("zombieslot.tool", SafeItem(() => zombie.Hand), withBonus: true),
                Slot("zombieslot.weapon", SafeItem(() => zombie.Weapon), withBonus: false),
                Slot("zombieslot.armor", SafeItem(() => zombie.Armor), withBonus: false),
                Slot("zombieslot.collar", SafeItem(() => zombie.Collar), withBonus: false),
            });
        }
        catch (Exception ex)
        {
            _log?.LogWarning($"[Status] Could not read the equipment of zombie '{data?.id}': {ex.Message}");
            return null;
        }
    }

    private static string Slot(string key, Item item, bool withBonus)
    {
        var slot = Loc.Get(key);
        if (item == null || item.IsEmpty || string.IsNullOrEmpty(item.id) || item.id == "empty")
            return Loc.Fmt("status.zombie_slot_empty", slot);
        var bonus = withBonus && item.Definition != null ? ToolSlotReader.Bonus(item.Definition) : null;
        return bonus == null
            ? Loc.Fmt("status.zombie_slot", slot, ItemText.Name(item.id))
            : Loc.Fmt("status.zombie_slot_bonus", slot, ItemText.Name(item.id), bonus);
    }

    /// <summary>The equipment getters look the item up by a GUID that can be empty or stale; treat any failure as an empty slot.</summary>
    private static Item SafeItem(Func<Item> get)
    {
        try
        {
            return get();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// "2 zombies singing, 3 places free" for the church's zombie choir. The zombies are items in
    /// its inventory, not objects in the world, so nothing else says they are there - or that F
    /// takes one back out.
    /// </summary>
    internal static string Choir(WgoData data)
    {
        if (data?.Definition == null || data.Definition.interactionType != WGODef.InteractionType.ChoirPlace) return null;
        var inventory = data.Inventory;
        if (inventory?.Data == null) return null;
        var zombies = inventory.GetItemsByGroupId("zombie").Count;
        var free = Math.Max(0, inventory.Data.InventorySize - inventory.Data.InventoryFillSize);
        return Loc.Fmt("status.choir", zombies, free);
    }

    /// <summary>
    /// "empty", "Body: 3 white skulls, 1 red skulls" or "zombie Urnen-Uli, Body: ..." for the
    /// autopsy, embalming and resurrection tables (user, 2026-10-21: cycling the morgue's tables
    /// should say which hold a corpse or a zombie before walking to each one). The body is an item
    /// in the table's inventory, found the way <c>UIAutopsyWindowData</c> finds it; skulls summed
    /// the way <c>UICorpseWidgetData</c> does.
    /// </summary>
    internal static string Table(WgoData data)
    {
        var type = data?.Definition?.interactionType;
        if (type != WGODef.InteractionType.Autopsy && type != WGODef.InteractionType.Embalm
            && type != WGODef.InteractionType.ResurrectionTable) return null;

        var inventory = data.Inventory?.Data?.Inventory;
        if (inventory == null) return null;
        foreach (var body in inventory)
            if (body?.Definition != null && body.Definition.itemGroupIds.Contains("body")) return BodyLine(body);
        return Loc.Get("status.table_empty");
    }

    /// <summary>"Body: 3 white skulls, 1 red skulls", with "zombie Urnen-Uli, " in front for a zombie.</summary>
    private static string BodyLine(Item body)
    {
        int red = 0, white = 0;
        if (body.Inventory != null)
            foreach (var item in body.Inventory)
            {
                if (item?.Definition == null) continue;
                red += item.Definition.redSkulls * item.Count;
                white += item.Definition.whiteSkulls * item.Count;
            }
        var skulls = Loc.Fmt("body.skulls", Mathf.Clamp(white, 0, 999), Loc.Fmt("body.red_skulls", Mathf.Clamp(red, 0, 999)));

        if (!body.Definition.itemGroupIds.Contains("zombie")) return skulls;
        var name = ZombieName(MainGame.ZombieSystemData?.GetZombie(body.UniqueId));
        return $"{(name == null ? Loc.Get("status.table_zombie_unnamed") : Loc.Fmt("status.table_zombie", name))}, {skulls}";
    }

    /// <summary>
    /// "holds Iron Kit II, 12; brick, 3" for a factory chest (user, 2026-10-23: going through the
    /// chests in the factory said nothing of what was in them, so collecting the outputs meant
    /// walking to every one). Only the conveyor's own chests, whose few slots fill with one
    /// product each; a home chest with thirty kinds would bury its name.
    /// </summary>
    internal static string FactoryChest(WgoData data)
    {
        var type = data?.Definition?.conveyorType ?? ConveyorElementType.None;
        if (type != ConveyorElementType.Chest && type != ConveyorElementType.ChestOut) return null;
        var inventory = data.Inventory?.Data?.Inventory;
        if (inventory == null) return null;

        var counts = new Dictionary<string, int>();
        foreach (var item in inventory)
        {
            if (item == null || item.IsEmpty || string.IsNullOrEmpty(item.id)) continue;
            counts[item.id] = (counts.TryGetValue(item.id, out var n) ? n : 0) + Math.Max(1, item.Count);
        }
        if (counts.Count == 0) return Loc.Get("status.table_empty");

        var parts = counts.OrderByDescending(p => p.Value)
            .Select(p => p.Value > 1 ? Loc.Fmt("inventory.item_many", ItemText.Name(p.Key), p.Value) : ItemText.Name(p.Key));
        return Loc.Fmt("status.chest_holds", string.Join("; ", parts));
    }

    /// <summary>
    /// What lies on a pallet: the morgue's corpse pallets (user, 2026-10-22: "Leichenpalette II"
    /// gave no hint whether a corpse was on it) and the warehouse's crate pallets share
    /// <c>InteractionType.TownPalette</c>. Bodies are read like a table's; anything else by name.
    /// </summary>
    internal static string Pallet(WgoData data)
    {
        // The morgue's pallets are CustomInteraction, not TownPalette (log, 2026-10-22), so they go
        // by id - the ids the game's own body count (SaveCodeFixes_Helper) uses.
        var corpsePallet = data?.id != null && data.id.StartsWith("pallet_corpse", StringComparison.Ordinal);
        if (data?.Definition == null || (!corpsePallet && data.Definition.interactionType != WGODef.InteractionType.TownPalette)) return null;
        var inventory = data.Inventory?.Data?.Inventory;
        if (inventory == null) return null;

        var parts = new List<string>();
        var others = new Dictionary<string, int>();
        foreach (var item in inventory)
        {
            if (item == null || item.IsEmpty || item.Definition == null || string.IsNullOrEmpty(item.id)) continue;
            if (item.Definition.itemGroupIds.Contains("body")) parts.Add(BodyLine(item));
            else others[item.id] = (others.TryGetValue(item.id, out var n) ? n : 0) + Math.Max(1, item.Count);
        }
        foreach (var pair in others)
            parts.Add(pair.Value > 1 ? Loc.Fmt("inventory.item_many", ItemText.Name(pair.Key), pair.Value) : ItemText.Name(pair.Key));
        return parts.Count == 0 ? Loc.Get("status.table_empty") : string.Join("; ", parts);
    }

    /// <summary>
    /// "small house: can build; large house: missing 4 of 10 planks" for a town building place
    /// (user, 2026-10-22: the list only said "Wohnhaus", and whether it could be built was only
    /// learned by walking there). The buildings and the test are the desk's own:
    /// <c>TownBuildingWgoComponent.GetAvailableBuildings</c>, and the player's
    /// <c>MultiInventory</c> holding every cost.
    /// </summary>
    internal static string TownPlace(WgoData data)
    {
        if (data?.Definition == null || data.Definition.interactionType != WGODef.InteractionType.TownBuildingPlace) return null;
        if (data.CraftComponent != null && data.CraftComponent.IsStarted) return null;
        var player = MainGame.PlayerController?.PlayerData;
        var buildings = data.TownBuildingWgoComponent?.GetAvailableBuildings(data);
        if (player == null || buildings == null) return null;
        if (buildings.Count == 0) return TmpText.Clean(LLBase.L("ui_builddesk_town_is_empty"));

        var inventory = new MultiInventory(player);
        var parts = new List<string>();
        foreach (var building in buildings)
        {
            if (building == null) continue;
            var missing = new List<string>();
            foreach (var need in building.needItems ?? new List<NeedItemData>())
            {
                if (need == null) continue;
                var count = need.GetCount(data);
                var have = inventory.GetTotalCount(need.Id);
                if (have < count) missing.Add(Loc.Fmt("tooltip.need_have", have, count, ItemText.Name(need.Id)));
            }
            var name = TmpText.Clean(LLBase.L(building.id));
            parts.Add(missing.Count == 0
                ? Loc.Fmt("status.town_can_build", name)
                : Loc.Fmt("status.town_missing", name, string.Join(", ", missing)));
        }
        return parts.Count == 0 ? null : string.Join("; ", parts);
    }

    /// <summary>
    /// What a station or bed is making and how far along it is. A station with an empty queue
    /// says nothing - most crafting objects are idle most of the time, and "idle" on every
    /// workbench would bury the ones that are busy.
    /// </summary>
    private static string Craft(WgoData data)
    {
        var craft = data.CraftComponent;
        if (craft == null) return null;

        // An automatic station (furnace, kiln) holds its output until it is taken: on screen, the
        // "take all" hint. Nothing else will happen there until the player comes.
        if (craft.Status == CraftComponentStatus.ReadyToFinishAutoCraft) return Loc.Get("status.ready_to_take");

        var element = craft.CurrentCraftElement;
        if (element == null || element.Def == null) return null;

        // Marked in remove mode: the building now waits to be knocked down with the work key.
        if (craft.IsDestroyingCraftActive)
        {
            var done = element.IsStarted ? Mathf.RoundToInt(Mathf.Clamp01(element.ProgressTimeNormalized) * 100f) : 0;
            return Loc.Fmt("status.demolish", done);
        }

        var name = CraftReader.RecipeName(element.Def, data);
        var type = data.Definition.interactionType;
        var growing = type == WGODef.InteractionType.Garden;

        // The research table's order is named after the research, not after what is studied.
        var researching = type == WGODef.InteractionType.Survey;
        if (researching) name = InputNames(element) ?? name;

        string line;
        if (element.IsStarted)
        {
            var percent = Mathf.RoundToInt(Mathf.Clamp01(element.ProgressTimeNormalized) * 100f);
            line = Loc.Fmt(growing ? "status.growing" : researching ? "status.researching" : "status.making", name, percent);
        }
        else
        {
            // Queued but not running: say why, since that is what the player walks over to fix.
            var status = element.CraftStatus;
            line = status == CraftStatus.OK || status == CraftStatus.Other
                ? Loc.Fmt("status.queued", name)
                : Loc.Fmt("status.queued_blocked", name, CraftReader.StatusText(element, data));
        }

        var more = QueuedAfter(craft, element);
        if (more != null) line = $"{line}, {more}";
        var output = CraftReader.QueueOutput(craft.CraftElementsQueue, element, data);
        return output == null ? line : $"{line}, {output}";
    }

    /// <summary>"3 water" - what went into an order, or null when nothing is recorded.</summary>
    private static string InputNames(CraftElementBase element)
    {
        var input = element.CraftInput;
        if (input == null) return null;
        var names = input.Where(i => i != null && !i.IsEmpty)
            .GroupBy(i => i.id)
            .Select(g => { var n = g.Sum(i => Math.Max(1, i.Count)); return n > 1 ? $"{n} {ItemText.Name(g.Key)}" : ItemText.Name(g.Key); })
            .ToList();
        return names.Count == 0 ? null : string.Join(", ", names);
    }

    /// <summary>
    /// What a station holds for its work (user, 2026-09-26: "the flask shelf should say what is in
    /// it"). A storage station - the flask shelf, the woodshed - is filled by its own "fuel"
    /// recipe and says "12 of 40 flasks"; a station that burns fuel - the furnace - says how much
    /// of it is at hand. Both read exactly what <c>UIInfoWidget</c> shows in the station's panel.
    /// </summary>
    internal static string Stock(WgoData data)
    {
        if (data?.Definition == null) return null;
        var craft = data.CraftComponent;

        var crafts = craft?.AvailableCrafts;
        if (crafts != null && crafts.Count > 0 && crafts[0] != null && crafts[0].isFuelCraft)
        {
            var item = crafts[0].FuelItemDef;
            var inventory = data.Inventory?.Data;
            if (item == null || inventory == null) return null;
            var have = inventory.GetTotalCountInInventory(item.id);
            var room = data.Definition.emptyCellStackCount * inventory.InventorySize;
            return Loc.Fmt("status.stock", have, room, ItemText.Name(item.id));
        }

        if (!string.IsNullOrEmpty(data.Definition.fuelItemId) && data.Definition.FuelItemDef != null)
        {
            var multi = data.GetCraftableMultiInventory(true);
            if (multi == null) return null;
            var parts = new List<string> { Loc.Fmt("status.fuel", ItemText.Name(data.Definition.fuelItemId), multi.GetTotalCount(data.Definition.fuelItemId)) };
            if (!string.IsNullOrEmpty(data.Definition.fuelItemId2) && data.Definition.FuelItemDef2 != null)
                parts.Add(Loc.Fmt("status.fuel", ItemText.Name(data.Definition.fuelItemId2), multi.GetTotalCount(data.Definition.fuelItemId2)));
            return string.Join(", ", parts);
        }

        return null;
    }

    /// <summary>"15 more queued", "more queued without end", or null when the queue ends here.</summary>
    private static string QueuedAfter(CraftComponent craft, CraftElementBase current)
    {
        var queue = craft.CraftElementsQueue;
        if (queue == null) return null;

        var count = 0;
        foreach (var element in queue)
        {
            if (element == null || ReferenceEquals(element, current)) continue;
            if (element.IsInfinite) return Loc.Get("status.more_endless");
            count += Math.Max(1, element.Count);
        }

        // The running order's own remainder counts too: "16 x bronze" is one element running with
        // 15 still to go.
        if (!current.IsInfinite && current.Count > 1) count += current.Count - 1;
        else if (current.IsInfinite) return Loc.Get("status.more_endless");

        return count > 0 ? Loc.Fmt("status.more", count) : null;
    }

    /// <summary>
    /// Why the player cannot work this yet: the tool is not on the belt, or the mastery is too low.
    /// Null when nothing stands in the way, so a rock that can be broken just says its name.
    /// </summary>
    private static string WorkLock(WgoData data)
    {
        var def = data.Definition;
        if (def.interactionType != WGODef.InteractionType.Work) return null;

        var player = MainGame.PlayerController;
        if (player == null) return null;

        var parts = new List<string>(2);

        var tool = def.toolAction == null ? ItemType.None : def.toolAction.actionableTool;
        if (tool != ItemType.None && tool != ItemType.Hand)
        {
            var belt = player.PlayerData?.toolBeltInventory;
            var item = belt?.GetItemByType(tool);
            if (item == null || item.IsEmpty) parts.Add(Loc.Fmt("status.needs_tool", ToolName(tool)));
        }

        var talent = string.IsNullOrEmpty(def.talent) ? null : GameBalance.Me.GetDataOrNull<TalentDef>(def.talent);

        // A planted seed carries its own lock, and while it does the game never refuses the work
        // (the hit just does less) - so there is nothing to warn about.
        if (talent != null && !def.noMasteryLock && data.GetGameResInt("seed_mastery_lock") <= 0)
        {
            var needed = def.MasteryLock;
            var level = player.GetMasteryLevelForTalentBranch(talent.id);
            if (level < needed)
                parts.Add(Loc.Fmt("status.needs_mastery", needed, CraftReader.TalentName(talent.id), level));
        }

        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// For a workbench add-on (the hardening bucket, the bellows): which workbench it belongs to
    /// and whether it is connected to one. Null for anything else.
    ///
    /// <para>
    /// <b>Reported (2026-09-26):</b> a hardening bucket was built, then could not be found in the
    /// list, and standing at it offered nothing to do. That is how add-ons work: they have no
    /// action of their own, and add their recipes to the workbench they stand against - the anvil's
    /// craft window shows a "hardening bucket" group. Placed anywhere else they do nothing, and
    /// the game says so only by drawing a connection line. The link is the game's own
    /// (<c>WgoData.WorkbenchParents</c>, set by <c>TryRegisterWorkbenchExtensionDelayed</c>).
    /// </para>
    /// </summary>
    internal static string Extension(WgoData data)
    {
        if (data == null || string.IsNullOrEmpty(data.id) || !GameBalance.Me.IsWorkbenchExtensionId(data.id)) return null;

        var parents = data.WorkbenchParents;
        if (parents != null && parents.Count > 0)
        {
            var world = MainGame.Instance?.GameSave?.WorldData;
            var names = parents.Select(p => world?.GetWgoData(p)?.id).Where(id => id != null)
                .Select(ObjectNames.Of).Distinct().ToList();
            if (names.Count > 0) return Loc.Fmt("status.extension_linked", string.Join(", ", names));
        }

        return Loc.Fmt("status.extension_unlinked", ParentNames(data.id));
    }

    /// <summary>"wooden anvil or iron anvil" - the workbenches an add-on can belong to.</summary>
    internal static string ParentNames(string extensionId)
    {
        if (!GameBalance.Me.TryGetParentWorkbenchDefsForExtension(extensionId, out var defs) || defs == null) return "?";
        var names = defs.Where(d => d != null).Select(d => ObjectNames.Of(d.id)).Distinct().ToList();
        return names.Count == 0 ? "?" : string.Join(Loc.Get("status.or"), names);
    }

    internal static string ToolName(ItemType tool) =>
        Loc.Find("itemtype." + tool) ?? Navigator.Humanise(tool.ToString());
}
