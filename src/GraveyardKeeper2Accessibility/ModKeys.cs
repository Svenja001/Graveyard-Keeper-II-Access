namespace GraveyardKeeper2Accessibility;

/// <summary>
/// Every key the mod binds goes through here, so the startup check can compare all of them with the
/// game's keyboard bindings - not just the status keys - and so a default that turned out to clash
/// can be moved for players who already have a config file.
/// </summary>
internal static class ModKeys
{
    private sealed class Entry
    {
        internal string Name;
        internal ConfigEntry<KeyboardShortcut> Config;
        internal bool SharedOnPurpose;
    }

    private static readonly List<Entry> Entries = new();

    /// <summary>
    /// Binds a key. <paramref name="sharedOnPurpose"/> marks a key that deliberately does what the
    /// game's own key on it does in the same place (F starts a craft, as the game's Action does), so
    /// the clash check stays quiet about it.
    /// </summary>
    internal static ConfigEntry<KeyboardShortcut> Bind(ConfigFile config, string section, string key,
        KeyboardShortcut defaultValue, string description, bool sharedOnPurpose = false)
    {
        var entry = config.Bind(section, key, defaultValue, description);
        Entries.Add(new Entry { Name = key, Config = entry, SharedOnPurpose = sharedOnPurpose });
        return entry;
    }

    /// <summary>
    /// A default that moved: a config still holding the old default gets the new one. A key the
    /// player chose themselves is left alone.
    /// </summary>
    internal static ConfigEntry<KeyboardShortcut> Moved(this ConfigEntry<KeyboardShortcut> entry, KeyboardShortcut oldDefault)
    {
        if (entry.Value.ToString() == oldDefault.ToString() && entry.Value.ToString() != ((KeyboardShortcut)entry.DefaultValue).ToString())
        {
            Plugin.Log?.LogInfo($"[Keys] {entry.Definition.Key}: moved from {oldDefault} to {entry.DefaultValue}, " +
                                "because the old key is one of the game's own.");
            entry.Value = (KeyboardShortcut)entry.DefaultValue;
        }
        return entry;
    }

    /// <summary>Mod keys, by main key, for keys pressed without modifiers.</summary>
    /// <summary>
    /// Every keyboard key except the modifiers below, checked once for "is something else held".
    /// </summary>
    private static KeyCode[] _blockKeys;

    /// <summary>
    /// <see cref="KeyboardShortcut.IsDown"/> without its blind spot for controllers. BepInEx refuses
    /// a shortcut while any other key code is held, and its list includes every
    /// <c>JoystickButton</c> code. A controller in the player's hands, or one whose button the legacy
    /// input reports as stuck, silenced all of the mod's keys for a whole session (2026-12-19, the
    /// object list said nothing after loading a save with a controller). Same rule here, with
    /// keyboard keys only.
    /// </summary>
    internal static bool Down(this KeyboardShortcut shortcut)
    {
        var main = shortcut.MainKey;
        if (main == KeyCode.None || !Input.GetKeyDown(main)) return false;

        var mods = shortcut.Modifiers;
        foreach (var m in mods)
            if (!Input.GetKey(m)) return false;

        _blockKeys ??= ((KeyCode[])Enum.GetValues(typeof(KeyCode)))
            .Where(c => c != KeyCode.None && (c < KeyCode.Mouse0 || c > KeyCode.Mouse6) && c < KeyCode.JoystickButton0)
            .Distinct()
            .ToArray();
        foreach (var c in _blockKeys)
            if (c != main && Input.GetKey(c) && !mods.Contains(c)) return false;
        return true;
    }

    internal static IEnumerable<(KeyCode Key, string Name)> Unshared() =>
        Entries.Where(e => !e.SharedOnPurpose && e.Config.Value.Modifiers.Count() == 0 && e.Config.Value.MainKey != KeyCode.None)
               .Select(e => (e.Config.Value.MainKey, e.Name));
}
