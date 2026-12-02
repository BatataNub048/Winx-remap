using BalioStudio;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace WinxControlOverhaul;

internal enum PromptAction { Interact, SpellLeft, SpellUp, SpellRight, Flight }
internal enum PromptDevice { Keyboard, Mouse, Gamepad }

internal readonly record struct PromptBinding(PromptDevice Device, string Label, string ControlName)
{
    internal static PromptBinding? For(PromptAction role, int playerId, bool gamepad)
    {
        // All readers covered here explicitly poll player 0. Other slots keep their native UI.
        if (playerId != 0 || !WorldActionPatches.IsActive)
            return null;

        InputAction action;
        if (role == PromptAction.Interact)
        {
            action = WorldActionPatches.GetDisplayedInteraction(playerId, gamepad);
        }
        else
        {
            var player = InputControlManager.GetPlayerInput(playerId);
            if (player == null)
                return null;
            // SpellUIManager orders slots left/up/right. HandleSpellCasting maps them to buttons 4/2/1.
            var button = role switch
            {
                PromptAction.SpellLeft => (BsInputManager.Button)4,
                PromptAction.SpellUp => (BsInputManager.Button)2,
                PromptAction.SpellRight => (BsInputManager.Button)1,
                _ => (BsInputManager.Button)9
            };
            action = player.ButtonAction?.actionMap?.FindAction(BsInputManager.GetButtonName(button));
        }

        var preferMouse = role is PromptAction.SpellLeft or PromptAction.SpellUp or PromptAction.SpellRight;
        return Select(action, gamepad, preferMouse);
    }

    internal static PromptBinding? Select(InputAction action, bool gamepad, bool preferMouse)
    {
        if (action == null || !action.enabled)
            return null;

        PromptBinding? first = null;
        var controls = action.controls;
        for (var i = 0; i < controls.Count; i++)
        {
            var control = controls[i];
            var device = control.device;
            var kind = device.TryCast<Keyboard>() != null ? PromptDevice.Keyboard
                : device.TryCast<Mouse>() != null ? PromptDevice.Mouse : PromptDevice.Gamepad;
            if (gamepad != (kind == PromptDevice.Gamepad))
                continue;

            var label = control.shortDisplayName;
            if (kind == PromptDevice.Keyboard && control.TryCast<KeyControl>() is { } key)
            {
                if (key.keyCode == Key.Space)
                    label = "Space";
                else if (string.IsNullOrWhiteSpace(label))
                    label = key.displayName;
            }
            if (string.IsNullOrWhiteSpace(label))
                label = control.displayName;
            if (string.IsNullOrWhiteSpace(label))
                label = control.name;

            var binding = new PromptBinding(kind, label, control.name);
            if (preferMouse && kind == PromptDevice.Mouse)
                return binding;
            first ??= binding;
        }
        return first;
    }
}
