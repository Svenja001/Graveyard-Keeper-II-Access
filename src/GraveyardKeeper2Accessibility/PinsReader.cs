namespace GraveyardKeeper2Accessibility;

/// <summary>
/// Pinned recipes, new in the 2026-12-03 update.
///
/// <para>
/// A recipe, a building, a town building or an alchemy mix can be pinned, with a count ("make 3").
/// The game then keeps a shopping list: the character page lists every pin with its ingredients as
/// "have / need", chests mark the items the pins still need, show that list beside the bag and offer
/// a "take what the pins need" button, chests in the world that hold such items get a pin bubble,
/// and a pin counts down by itself as its craft is finished, its building placed or its mix started.
/// </para>
///
/// <para>
/// Every way in is a mouse button or a controller button (<c>GameKey.PinRecipe</c>,
/// <c>TakePinnedItems</c>, <c>PinCountLess</c>/<c>More</c>); none has a keyboard binding in the
/// 2026-12-03 dump. So the mod owns them:
/// </para>
/// <list type="bullet">
///   <item>X pins in the recipe setup window, the alchemy table and both building windows (it calls
///   the window's own pin method, so the pin is exactly the game's), and is a stop beside the recipe
///   setup and alchemy controls. Outside those windows X reads the pin list.</item>
///   <item>In a chest, X takes what the pins still need; it is also the second stop above the
///   chest's top row.</item>
///   <item>On a pin on the character page, + and - change its count and Delete removes it.</item>
/// </list>
/// <para>
/// Spoken: every pin made (and what it now asks for), every count change, a pin counting down or
/// finishing, an item in a bag or chest that a pin needs, and in the object list a chest holding
/// such items.
/// </para>
/// </summary>
internal static class PinsReader
{
    private static ConfigEntry<KeyboardShortcut> _pinKey;

    internal static bool Ready { get; private set; }

    private static class G
    {
        internal static readonly MethodInfo AlchemyPinKey = AccessTools.Method(typeof(UIAlchemyWindow), "OnPinKeyPressed");
        internal static readonly AccessTools.FieldRef<UIAlchemyWindow, UIPinToggleButton> AlchemyPinButton =
            AccessTools.FieldRefAccess<UIAlchemyWindow, UIPinToggleButton>("pinButton");

        internal static readonly MethodInfo SelectionPinKey = AccessTools.Method(typeof(UIBaseCraftSelectionWindow), "OnPinKeyPressed");
        internal static readonly MethodInfo SelectionCanPin = AccessTools.Method(typeof(UIBaseCraftSelectionWindow), "CanPinCraft");

        internal static readonly MethodInfo BuildingPin = AccessTools.Method(typeof(UIBuildingWindow), "OnPinPressed");
        internal static readonly MethodInfo TownBuildingPin = AccessTools.Method(typeof(UITownBuildingWindow), "OnPinPressed");

        internal static readonly MethodInfo ChestCanTake = AccessTools.Method(typeof(UIBaseChestWindow), "CanTakePinnedItems");
        internal static readonly MethodInfo ChestTake = AccessTools.Method(typeof(UIBaseChestWindow), "OnTakePinnedItemsPressed");
    }

    internal static void Init(ConfigFile config)
    {
        _pinKey = ModKeys.Bind(config,
            "Keys", "PinRecipe", new KeyboardShortcut(KeyCode.X),
            "Pinned recipes (game update of 2026-12-03). In a recipe's setup window, at the alchemy " +
            "table and in the building windows: pins the recipe or building. In a chest: takes what " +
            "your pins still need. Anywhere else: reads your pins.");
        try
        {
            foreach (var m in new[] { G.AlchemyPinKey, G.SelectionPinKey, G.SelectionCanPin, G.BuildingPin, G.TownBuildingPin, G.ChestCanTake, G.ChestTake })
                if (m == null) throw new MissingMethodException("a pin method of the game");
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(G).TypeHandle);
            Ready = true;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Pins] Pinned recipes are not supported by this game version: " +
                                 $"{(ex.InnerException ?? ex).GetType().Name}: {(ex.InnerException ?? ex).Message}");
            return;
        }

        ButtonStops.Register(window => window switch
        {
            UIBaseCraftSelectionWindow selection when CanPin(selection) =>
                new ButtonStops.StopSet { Edge = GUIDirection.Right, Stops = new List<ButtonStop> { PinStop(window) } },
            _ => null,
        });
    }

    internal static string KeyName => _pinKey?.Value.ToString() ?? "X";

    // ---- names --------------------------------------------------------------------------------

    private static string PinName(PinnedRecipeData pin)
    {
        if (pin == null) return "";
        var name = TmpText.Clean(LLBase.L(pin.nameKey ?? pin.id));
        if (string.IsNullOrWhiteSpace(name) || name == pin.nameKey)
            name = !string.IsNullOrEmpty(pin.resultItemId) ? ItemText.Name(pin.resultItemId) : pin.id;
        return name;
    }

    /// <summary>"6 Copper Ore, you have 2; 3 Coal, you have 3" - what a pin needs for all its count, as the character page shows it.</summary>
    private static string NeedsText(PinnedRecipeData pin, IReadOnlyList<int> have)
    {
        var parts = new List<string>();
        for (var i = 0; i < pin.needItems.Count; i++)
        {
            var need = pin.needItems[i];
            var count = PinnedRecipesSystem.GetNeedCount(pin, need);
            var held = have != null && i < have.Count ? have[i] : PinnedRecipesSystem.GetPlayerItemCount(MainGame.PlayerData, need.id);
            parts.Add(Loc.Fmt("tooltip.need_have", held, count, ItemText.Name(need.id)));
        }
        return string.Join("; ", parts);
    }

    private static bool Complete(PinnedRecipeData pin, IReadOnlyList<int> have)
    {
        if (have == null) return false;
        for (var i = 0; i < pin.needItems.Count; i++)
            if (i >= have.Count || have[i] < PinnedRecipesSystem.GetNeedCount(pin, pin.needItems[i])) return false;
        return true;
    }

    /// <summary>"Bronze Ingot, 3 to make, all ingredients in your bag" / "..., needs 6 Copper Ore, you have 2".</summary>
    private static string PinLine(PinnedRecipeData pin, IReadOnlyList<int> have)
    {
        var head = Loc.Fmt("pins.row", PinName(pin), pin.count);
        if (pin.needItems.Count == 0) return head;
        return Complete(pin, have)
            ? $"{head}, {Loc.Get("pins.all_there")}"
            : $"{head}, {Loc.Fmt("pins.needs", NeedsText(pin, have))}";
    }

    // ---- making pins --------------------------------------------------------------------------

    private static bool CanPin(UIBaseCraftSelectionWindow window)
    {
        try { return (bool)G.SelectionCanPin.Invoke(window, null); }
        catch { return false; }
    }

    /// <summary>The "pin" stop of a window with a pin button: the recipe setup window and the alchemy table.</summary>
    internal static ButtonStop PinStop(LazyWidgetBase window) => new()
    {
        Name = Loc.Get("pins.pin_button"),
        Unavailable = () => WhyNotPin(window),
        Press = () => { Pin(window); return null; },
    };

    /// <summary>Why X would not pin anything in this window, or null when it would.</summary>
    private static string WhyNotPin(LazyWidgetBase window)
    {
        if (!PinnedRecipesSystem.IsPinningAvailable) return Loc.Get("pins.cannot_fight");
        switch (window)
        {
            case UIAlchemyWindow alchemy:
                var button = G.AlchemyPinButton(alchemy);
                return button != null && button.IsInteractable ? null : Loc.Get("pins.cannot_alchemy");
            case UIBaseCraftSelectionWindow selection:
                return CanPin(selection) ? null : Loc.Get("pins.cannot_recipe");
        }
        return null;
    }

    /// <summary>Pins through the window's own method. The pin itself is announced from <see cref="PinnedRecipesSystem.Add"/>.</summary>
    private static bool Pin(LazyWidgetBase window)
    {
        var reason = WhyNotPin(window);
        if (reason != null)
        {
            Say(reason);
            return true;
        }

        bool done;
        switch (window)
        {
            case UIAlchemyWindow alchemy:
                done = (bool)G.AlchemyPinKey.Invoke(alchemy, null);
                break;
            case UIBaseCraftSelectionWindow selection:
                done = (bool)G.SelectionPinKey.Invoke(selection, null);
                break;
            case UIBuildingWindow building:
                done = (bool)G.BuildingPin.Invoke(building, null);
                break;
            case UITownBuildingWindow town:
                done = (bool)G.TownBuildingPin.Invoke(town, null);
                break;
            default:
                return false;
        }
        Plugin.Log?.LogInfo($"[Pins] Pin key in {window.GetType().Name}: {(done ? "pinned" : "refused")}.");
        if (!done) Say(Loc.Get(window is UIAlchemyWindow ? "pins.cannot_alchemy" : window is UIBaseCraftSelectionWindow ? "pins.cannot_recipe" : "pins.cannot_building"));
        return true;
    }

    [HarmonyPatch(typeof(PinnedRecipesSystem), nameof(PinnedRecipesSystem.Add))]
    [HarmonyPostfix]
    private static void PinnedRecipesSystem_Add(PinnedRecipeData pin, int __result)
    {
        try
        {
            if (pin == null) return;
            var stored = PinnedRecipesSystem.Find(pin.type, pin.id) ?? pin;
            var line = __result > 0
                ? Loc.Fmt("pins.pinned", PinName(stored), stored.count)
                : Loc.Fmt("pins.at_max", PinName(stored));
            if (__result > 0 && stored.needItems.Count > 0)
            {
                PinnedRecipesSystem.CalcAllocation().TryGetValue(stored, out var have);
                line = Complete(stored, have) ? $"{line}. {Loc.Get("pins.all_there")}" : $"{line}. {Loc.Fmt("pins.needs", NeedsText(stored, have))}";
            }
            Say(line);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Pins] Announcing a pin failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>A pin counting down by itself: a craft finished, a building placed, a mix started.</summary>
    [HarmonyPatch(typeof(PinnedRecipesSystem), nameof(PinnedRecipesSystem.Decrement))]
    [HarmonyPrefix]
    private static void PinnedRecipesSystem_Decrement_Prefix(PinnedRecipeType type, string id, int amount, out PinnedRecipeData __state)
    {
        __state = null;
        try { __state = amount > 0 ? PinnedRecipesSystem.Find(type, id) : null; }
        catch { /* nothing said then */ }
    }

    [HarmonyPatch(typeof(PinnedRecipesSystem), nameof(PinnedRecipesSystem.Decrement))]
    [HarmonyPostfix]
    private static void PinnedRecipesSystem_Decrement(PinnedRecipeData __state)
    {
        if (__state == null) return;
        try
        {
            var still = PinnedRecipesSystem.GetPins().Contains(__state);
            var line = still ? Loc.Fmt("pins.left", PinName(__state), __state.count) : Loc.Fmt("pins.done", PinName(__state));
            Plugin.Log?.LogInfo($"[Pins] \"{line}\"");
            ScreenReader.SayProtected(line);
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Pins] Announcing a pin counting down failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- chests -------------------------------------------------------------------------------

    /// <summary>The chest's "take what the pins need" stop, or null when nothing is pinned.</summary>
    internal static ButtonStop TakeStop(UIBaseChestWindow chest)
    {
        if (!Ready || !PinnedRecipesSystem.HasPins()) return null;
        return new ButtonStop
        {
            Name = Loc.Get("pins.take_button"),
            Unavailable = () => CanTake(chest) ? null : Loc.Get("pins.take_none"),
            Press = () => Take(chest),
        };
    }

    private static bool CanTake(UIBaseChestWindow chest)
    {
        try { return (bool)G.ChestCanTake.Invoke(chest, null); }
        catch { return false; }
    }

    private static string Take(UIBaseChestWindow chest)
    {
        var bag = MainGame.PlayerData?.inventory;
        var before = Counts(bag);
        G.ChestTake.Invoke(chest, null);
        var after = Counts(bag);

        // What the bag gained is what came out of the chest.
        var taken = ChestButtons.Difference(after, before);
        Plugin.Log?.LogInfo($"[Pins] Took for the pins: {taken}.");
        return taken.Length > 0 ? Loc.Fmt("pins.took", taken) : Loc.Get("pins.took_nothing");
    }

    /// <summary>Every item the bag holds, counted through bags too, as the pins count them.</summary>
    private static Dictionary<string, int> Counts(Inventory inventory)
    {
        var counts = new Dictionary<string, int>();
        var data = inventory?.Data;
        if (data == null) return counts;
        foreach (var pin in PinnedRecipesSystem.GetPins())
            foreach (var need in pin.needItems)
                if (!counts.ContainsKey(need.id)) counts[need.id] = data.GetTotalCountInInventory(need.id);
        return counts;
    }

    private static Dictionary<string, int> _missing;
    private static float _missingAt = -10f;

    /// <summary>What the pins still lack, worked out at most twice a second: the object list asks once per chest.</summary>
    private static Dictionary<string, int> Missing()
    {
        if (_missing == null || Time.unscaledTime - _missingAt > 0.5f)
        {
            _missing = PinnedRecipesSystem.GetMissingItems();
            _missingAt = Time.unscaledTime;
        }
        return _missing;
    }

    /// <summary>
    /// "holds 12 Copper Ore, 3 Coal for your pins" for a chest in the object list - the pin bubble a
    /// sighted player sees over it (<c>PinnedChestWorldIconPresenter</c>). Null otherwise.
    /// </summary>
    internal static string ChestNote(WgoData data)
    {
        if (!Ready || data?.Definition == null || data.Inventory?.Data == null || data is ZombieWgoData) return null;
        var def = data.Definition;
        if (def.inventorySize <= 0 || !(def.OpenInMultiInventory || def.interactionType == WGODef.InteractionType.Chest)) return null;
        if (!PinnedRecipesSystem.HasPins()) return null;

        var parts = new List<string>();
        foreach (var id in Missing().Keys)
        {
            var count = data.Inventory.Data.GetTotalCountInInventory(id);
            if (count > 0) parts.Add($"{count} {ItemText.Name(id)}");
        }
        return parts.Count == 0 ? null : Loc.Fmt("pins.chest_has", string.Join(", ", parts.Take(4)));
    }

    /// <summary>"needed for a pin" for an item in a bag or chest that a pin still asks for, as the game marks it. Null otherwise.</summary>
    internal static string ItemNote(string itemId)
    {
        try
        {
            if (!Ready || string.IsNullOrEmpty(itemId) || !PinnedRecipesSystem.HasPins()) return null;
            return PinnedRecipesSystem.IsItemNeeded(itemId) ? Loc.Get("pins.item_needed") : null;
        }
        catch
        {
            return null;
        }
    }

    // ---- the character page -------------------------------------------------------------------

    /// <summary>A pin on the character page, as focus lands on it. Null for anything else.</summary>
    internal static string DescribeWidget(GamepadNavigationItem item)
    {
        if (!Ready || item == null) return null;
        var row = item.GetComponent<PinnedRecipeRowWidget>() ?? item.GetComponentInParent<PinnedRecipeRowWidget>();
        if (row == null || row.Pin == null) return null;
        try
        {
            PinnedRecipesSystem.CalcAllocation().TryGetValue(row.Pin, out var have);
            return $"{PinLine(row.Pin, have)}. {Loc.Get("pins.row_hint")}";
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[Pins] Could not describe a pin: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>"2 pinned recipes on this page" for the character page summary, or null with none.</summary>
    internal static string PageNote()
    {
        try
        {
            var count = Ready ? PinnedRecipesSystem.GetPins().Count : 0;
            return count == 0 ? null : Loc.Fmt("pins.page", count);
        }
        catch
        {
            return null;
        }
    }

    private static PinnedRecipeRowWidget FocusedRow()
    {
        if (LazyWindowsStackController.ActiveWindow is not CharacterWindow) return null;
        var focused = UiNarrator.FocusedItem;
        if (focused == null) return null;
        var row = focused.GetComponent<PinnedRecipeRowWidget>() ?? focused.GetComponentInParent<PinnedRecipeRowWidget>();
        return row != null && row.Pin != null ? row : null;
    }

    private static int CountKey()
    {
        if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.Plus) || Input.GetKeyDown(KeyCode.KeypadPlus)) return 1;
        if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) return -1;
        return 0;
    }

    private static bool TryRowKeys()
    {
        var row = FocusedRow();
        if (row == null) return false;

        var pin = row.Pin;
        var name = PinName(pin);
        if (Input.GetKeyDown(KeyCode.Delete))
        {
            PinnedRecipesSystem.Remove(pin);
            Say(Loc.Fmt("pins.removed", name));
            return true;
        }

        var step = CountKey();
        if (step == 0) return false;
        if (!row.AdjustCount(step))
        {
            Say(Loc.Fmt("pins.count", pin.count));
            return true;
        }
        Say(PinnedRecipesSystem.GetPins().Contains(pin) ? Loc.Fmt("pins.count", pin.count) : Loc.Fmt("pins.removed", name));
        return true;
    }

    // ---- keys ---------------------------------------------------------------------------------

    /// <summary>X and the pin-row keys. True when one was used.</summary>
    internal static bool TryKeys()
    {
        if (!Ready || StatusKeys.IsTyping()) return false;
        try
        {
            if (TryRowKeys()) return true;
            if (!_pinKey.Value.IsDown()) return false;

            var window = LazyWindowsStackController.ActiveWindow;
            switch (window)
            {
                case UIAlchemyWindow:
                case UIBaseCraftSelectionWindow:
                case UIBuildingWindow:
                case UITownBuildingWindow:
                    return Pin(window);
                case UIBaseChestWindow chest:
                    if (!PinnedRecipesSystem.HasPins()) Say(Loc.Get("pins.none"));
                    else if (!CanTake(chest)) Say(Loc.Get("pins.take_none"));
                    else Say(Take(chest));
                    return true;
                case UICraftWindow:
                    Say(Loc.Get("pins.open_recipe_first"));
                    return true;
            }

            SayAll();
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Pins] Key handling failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>X outside the pin windows: every pin with what it still needs.</summary>
    private static void SayAll()
    {
        var pins = PinnedRecipesSystem.GetPins();
        if (pins.Count == 0)
        {
            Say(Loc.Get("pins.none"));
            return;
        }
        var allocation = PinnedRecipesSystem.CalcAllocation();
        var lines = pins.Select(p => PinLine(p, allocation.TryGetValue(p, out var have) ? have : null));
        Say(Loc.Fmt("pins.list", pins.Count, string.Join(". ", lines)));
    }

    private static void Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Plugin.Log?.LogInfo($"[Pins] \"{text}\"");
        ScreenReader.Say(text);
    }
}
