namespace GraveyardKeeper2Accessibility;

/// <summary>
/// Keeps button prompts on the device the player actually uses, although <see cref="UiNarrator"/>
/// tells the game a gamepad is attached.
///
/// Up to build 27081932, <c>ControllerIconLibrary.UpdateStandaloneIcons</c> put the keyboard
/// icons back unconditionally, so hints read "[E]" and "[F]" despite the forced flag. Build
/// 27123206 (2026-12-19) made it call <c>RefreshFromInput</c>, which asks
/// <see cref="LazyInput.IsGamepadActive"/>. That property returns the forced flag, so every hint
/// turned into "xbox button A".
///
/// The real device is still tracked: <c>LazyInput</c>'s private <c>isGamepadActive</c> flips on
/// whichever of keyboard or gamepad was last touched, and fires <c>OnInputChanged</c>, which the
/// icon library listens to. So while the library picks its icon set, the forced flag is switched
/// off and put back straight after. Window navigation never sees the difference.
/// </summary>
[HarmonyPatch]
internal static class InputGlyphs
{
    private static readonly FieldInfo StateForced = AccessTools.Field(typeof(LazyInput), "isStateForced");

    internal static void Init(ManualLogSource log)
    {
        try
        {
            if (StateForced == null)
            {
                log.LogError("[UI] LazyInput.isStateForced not found; button hints will show controller glyphs.");
                return;
            }
            new Harmony(PluginInfo.Guid + ".glyphs").PatchAll(typeof(InputGlyphs));
            log.LogInfo("[UI] Button hints follow the device in use (keyboard or gamepad).");
        }
        catch (Exception ex)
        {
            log.LogError($"[UI] Could not patch button hint icons: {ex.GetType().Name}: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(ControllerIconLibrary), "UpdateInputDeviceForPC")]
    [HarmonyPrefix]
    private static void BeforePick(out bool __state)
    {
        __state = (bool)StateForced.GetValue(null);
        StateForced.SetValue(null, false);
    }

    [HarmonyPatch(typeof(ControllerIconLibrary), "UpdateInputDeviceForPC")]
    [HarmonyFinalizer]
    private static void AfterPick(bool __state) => StateForced.SetValue(null, __state);
}
