namespace GraveyardKeeper2Accessibility;

/// <summary>
/// The chest window's "put every item the chest already holds into it" button.
///
/// <para>
/// It sits in the header of the player's side and is a mouse button: in gamepad mode the game
/// hides it (<c>InventoryHeaderWidget.ApplyMoveAllSimilarBtnVisibility</c>) behind
/// <c>GameKey.MoveAllItemsFromPlayer</c>, a controller button with no keyboard binding. So, as
/// with the corpse panel's take-body button (see <see cref="BodyWindowsReader"/>), the mod adds one
/// stop above the window's own: Up arrow from the top row of either side lands on it, Enter (or
/// the move-item key) presses it, Down goes back to where focus was. Since 2026-12-03 the stop is one
/// of <see cref="ButtonStops"/>, and Up again reaches the chest's new "take what your pins need".
/// Covers every <c>UIBaseChestWindow</c>: plain, conveyor, vegetable and wine chests.
/// </para>
/// </summary>
internal static class ChestButtons
{
    private static readonly AccessTools.FieldRef<UIBaseChestWindow, MultiInventoryWidget> LeftWidget =
        AccessTools.FieldRefAccess<UIBaseChestWindow, MultiInventoryWidget>("leftMultiInventoryWidget");

    private static readonly AccessTools.FieldRef<LazyWidget<UIBaseChestWindowData>, UIBaseChestWindowData> WindowData =
        AccessTools.FieldRefAccess<LazyWidget<UIBaseChestWindowData>, UIBaseChestWindowData>("data");

    // Virtual: the conveyor chests override it to do nothing while a slot is being assigned.
    private static readonly MethodInfo AllToChestPressed = AccessTools.Method(typeof(UIBaseChestWindow), "OnAllToChestPressed");

    /// <summary>
    /// The chest's stops, above its top row: "move all identical items" (not in a take-only chest)
    /// and, since the 2026-12-03 update, "take what your pins need" (see <see cref="PinsReader"/>).
    /// </summary>
    internal static void Init() => ButtonStops.Register(window =>
    {
        if (window is not UIBaseChestWindow chest) return null;
        var stops = new List<ButtonStop>();
        if (!TakeOnly(chest))
            stops.Add(new ButtonStop { Name = MoveAllLabel(), Unavailable = () => Available(chest, out var r) ? null : r, Press = () => MoveAll(chest) });
        var pinned = PinsReader.TakeStop(chest);
        if (pinned != null) stops.Add(pinned);
        return new ButtonStops.StopSet { Edge = GUIDirection.Up, Stops = stops };
    });

    private static bool Available(UIBaseChestWindow window, out string reason)
    {
        reason = null;
        if (window is UIConveyorChestWindow { IsItemSelectionModActive: true })
        {
            reason = Loc.Get("chest.all_similar_choosing");
            return false;
        }
        var left = LeftWidget(window);
        if (left == null || !left.IsMoveAllSimilarBtnInteractable)
        {
            reason = Loc.Get("chest.all_similar_none");
            return false;
        }
        return true;
    }

    private static string MoveAllLabel()
    {
        var label = TmpText.Clean(LLBase.L("btn_hint_move_all_identical_items"));
        return string.IsNullOrWhiteSpace(label) || label == "btn_hint_move_all_identical_items" ? Loc.Get("chest.all_similar_button") : label;
    }

    private static string MoveAll(UIBaseChestWindow window)
    {
        // The player's side loses exactly what the chest takes, so what moved is the difference
        // between before and after. The game's OnItemsRemove is no help here: for this move it
        // reports the container ("Inventar"), not the items taken out of it.
        var source = WindowData(window)?.FirstMultiInventoryData?.SelectedWidgetData?.Inventory;
        var before = Counts(source);
        AllToChestPressed.Invoke(window, null);
        var moved = Difference(before, Counts(source));
        Plugin.Log?.LogInfo($"[Chest] Moved all similar items into the chest: {moved}.");
        return moved.Length > 0 ? Loc.Fmt("menu.moved", moved) : Loc.Get("chest.all_similar_done");
    }

    /// <summary>"3 Plank, Salt" - what went down from one count to the other.</summary>
    internal static string Difference(Dictionary<string, int> before, Dictionary<string, int> after) =>
        string.Join(", ", before
            .Select(kv => (id: kv.Key, count: kv.Value - (after.TryGetValue(kv.Key, out var left) ? left : 0)))
            .Where(p => p.count > 0)
            .Select(p => p.count > 1 ? $"{p.count} {ItemText.Name(p.id)}" : ItemText.Name(p.id)));

    /// <summary>
    /// A chest the player may only take from (<c>TakeOnlySerializedItemProperty</c>, since the
    /// 2026-10-13 update). The game hides the move-all button there and silently refuses any item
    /// moved in.
    /// </summary>
    internal static bool TakeOnly(UIBaseChestWindow window)
    {
        var chest = window == null ? null : WindowData(window)?.SecondMultiInventoryData?.SelectedWidgetData?.Inventory;
        return chest != null && chest.BlocksPlayerItemInsert;
    }

    /// <summary>How many of each item an inventory holds at the top level - bags are left alone by the move.</summary>
    internal static Dictionary<string, int> Counts(Inventory inventory)
    {
        var counts = new Dictionary<string, int>();
        var items = inventory?.Data?.Inventory;
        if (items == null) return counts;
        foreach (var item in items)
        {
            if (item == null || item.IsEmpty || string.IsNullOrEmpty(item.id)) continue;
            counts[item.id] = (counts.TryGetValue(item.id, out var n) ? n : 0) + Math.Max(1, item.Count);
        }
        return counts;
    }
}
