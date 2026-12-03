namespace GraveyardKeeper2Accessibility;

/// <summary>
/// One button the game hides in gamepad mode, made reachable by the arrow keys.
/// </summary>
internal sealed class ButtonStop
{
    /// <summary>The button's name, already translated: "Take what your pins need".</summary>
    internal string Name;

    /// <summary>Why it cannot be pressed now, or null when it can.</summary>
    internal Func<string> Unavailable;

    /// <summary>Presses it. Returns what to say afterwards, or null when the press speaks for itself.</summary>
    internal Func<string> Press;
}

/// <summary>
/// Buttons the game shows only to the mouse (and puts behind a controller button in gamepad mode),
/// reached as extra stops at one edge of a window's own navigation.
///
/// <para>
/// The user wants such buttons found by arrowing and pressed with Enter, not only by a hotkey
/// (2026-09-25). <see cref="BodyWindowsReader"/> and <see cref="PrMachineReader"/> each grew their
/// own stop before this; the 2026-12-03 update added five more hidden buttons (alchemy recipes,
/// pinning in three windows, taking pinned items from a chest), so the stop moved here.
/// </para>
///
/// <para>
/// A window offers stops through a provider: the edge they sit beyond and the buttons, in order.
/// An arrow towards that edge that does not move the game's focus lands on the first stop; the same
/// arrow again goes to the next one, the opposite arrow goes back, and from the first stop back to
/// the control the player came from. An arrow across the edge says the stop again. While a stop is
/// current the game's focus is taken off the control underneath, so Enter cannot act on it by
/// accident. Enter or the move-item key presses the stop; F8 repeats it.
/// </para>
/// </summary>
internal static class ButtonStops
{
    internal sealed class StopSet
    {
        internal GUIDirection Edge;
        internal List<ButtonStop> Stops;
    }

    private static readonly List<Func<LazyWidgetBase, StopSet>> Providers = new();

    private static LazyWidgetBase _window;
    private static StopSet _set;
    private static int _index = -1;
    private static GamepadNavigationItem _returnItem;

    /// <summary>Adds a window's stops. The provider returns null when the window is not its own.</summary>
    internal static void Register(Func<LazyWidgetBase, StopSet> provider) => Providers.Add(provider);

    internal static void Reset()
    {
        _window = null;
        _set = null;
        _index = -1;
        _returnItem = null;
    }

    private static StopSet SetFor(LazyWidgetBase window)
    {
        if (window == null) return null;
        foreach (var provider in Providers)
        {
            try
            {
                var set = provider(window);
                if (set != null && set.Stops != null && set.Stops.Count > 0) return set;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[Stops] A button provider failed: {ex.GetType().Name}: {ex.Message}");
            }
        }
        return null;
    }

    /// <summary>Whether a stop is current. Clears itself when the window changed or the game focused something.</summary>
    private static bool OnStop()
    {
        if (_set == null) return false;
        var window = LazyWindowsStackController.ActiveWindow;
        if (window == null || window != _window ||
            window.GetComponentInChildren<GamepadNavigationController>()?.FocusedItem != null)
        {
            Reset();
            return false;
        }

        // The buttons can change while the player is on them (a pin made, a recipe applied).
        var fresh = SetFor(window);
        if (fresh == null) { Reset(); return false; }
        _set = fresh;
        _index = Mathf.Clamp(_index, 0, _set.Stops.Count - 1);
        return true;
    }

    private static string Text(ButtonStop stop)
    {
        var reason = stop.Unavailable?.Invoke();
        return reason == null ? Loc.Fmt("body.take_stop", stop.Name) : Loc.Fmt("body.take_stop_disabled", stop.Name, reason);
    }

    private static void Say(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Plugin.Log?.LogInfo($"[Stops] \"{text}\"");
        ScreenReader.Say(text);
    }

    private static GUIDirection Opposite(GUIDirection d) => d switch
    {
        GUIDirection.Up => GUIDirection.Down,
        GUIDirection.Down => GUIDirection.Up,
        GUIDirection.Left => GUIDirection.Right,
        _ => GUIDirection.Left,
    };

    /// <summary>An arrow key. True when a stop used it.</summary>
    internal static bool TryArrow(GamepadNavigationController controller, GUIDirection direction)
    {
        try
        {
            if (OnStop())
            {
                if (direction == _set.Edge)
                {
                    if (_index < _set.Stops.Count - 1) _index++;
                    Say(Text(_set.Stops[_index]));
                    return true;
                }
                if (direction == Opposite(_set.Edge))
                {
                    if (_index > 0)
                    {
                        _index--;
                        Say(Text(_set.Stops[_index]));
                        return true;
                    }
                    var back = _returnItem;
                    Reset();
                    if (back != null && back.isActiveAndEnabled) controller.SetFocusedItem(back);
                    else controller.FocusOnFirstActive();
                    return true;
                }
                Say(Text(_set.Stops[_index]));
                return true;
            }

            var window = LazyWindowsStackController.ActiveWindow;
            var set = SetFor(window);
            if (set == null || direction != set.Edge) return false;

            // Towards the edge: the game either moves focus, leaves it, or wraps round. Only "leaves
            // it" means the edge was reached, so the wrap is switched off for this one step.
            var before = controller.FocusedItem;
            var loop = controller.loopVerticalNavigation;
            controller.loopVerticalNavigation = false;
            try { controller.Navigate(direction); }
            finally { controller.loopVerticalNavigation = loop; }
            // Moved, or focused a first control in a window where nothing had focus yet.
            if (controller.FocusedItem != before) return true;

            _window = window;
            _set = set;
            _index = 0;
            _returnItem = controller.FocusedItem ?? before;
            _returnItem?.Unfocus();
            Say(Text(set.Stops[0]));
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Stops] Arrow on a button stop failed: {ex.GetType().Name}: {ex.Message}");
            Reset();
            return false;
        }
    }

    /// <summary>Enter or the move-item key. False when no stop is current.</summary>
    internal static bool TryPress()
    {
        if (!OnStop()) return false;
        var stop = _set.Stops[_index];
        try
        {
            var reason = stop.Unavailable?.Invoke();
            if (reason != null)
            {
                Say(reason);
                return true;
            }
            Plugin.Log?.LogInfo($"[Stops] Pressing '{stop.Name}'.");
            Say(stop.Press?.Invoke());

            // The window may have redrawn and focused a control; the stop then follows the game.
            OnStop();
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogError($"[Stops] Pressing '{stop.Name}' failed: {ex.GetType().Name}: {ex.Message}");
        }
        return true;
    }

    /// <summary>F8: the current stop again.</summary>
    internal static bool TryRepeat()
    {
        if (!OnStop()) return false;
        Say(Text(_set.Stops[_index]));
        return true;
    }
}
