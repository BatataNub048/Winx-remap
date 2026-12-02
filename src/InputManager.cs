using System.Text.Json;
using BalioStudio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngine.InputSystem.Utilities;

namespace WinxControlOverhaul;

internal sealed class InputManager
{
    private readonly Dictionary<int, PlayerActions> players = new();
    private readonly string keyboardMap;
    private readonly string gamepadMap;
    private readonly Profile profile;

    public InputManager(Profile profile)
    {
        keyboardMap = CreateMapJson(profile, gamepad: false);
        gamepadMap = CreateMapJson(profile, gamepad: true);
        this.profile = profile;
    }

    public bool TryRead(int playerId, bool gamepad, out ActionState state)
    {
        state = default;
        if (!players.TryGetValue(playerId, out var player))
            return false;

        var map = gamepad ? player.Gamepad : player.Keyboard;
        if (map is null || !map.Available)
            return false;

        state = new ActionState(map.Jump.WasPressedThisFrame(), map.Jump.IsPressed(),
            map.Interact.WasPressedThisFrame(), map.Interact.IsPressed());
        return true;
    }

    internal InputAction GetDisplayedInteraction(int playerId, bool gamepad)
    {
        if (!players.TryGetValue(playerId, out var player))
            return null;
        var map = gamepad ? player.Gamepad : player.Keyboard;
        return map is { Available: true } ? map.Interact : null;
    }

    public void Initialize(InputControlManager.NS_PlayerInput input)
    {
        if (players.Remove(input.playerId, out var previous))
            previous.Dispose();

        var player = new PlayerActions(input);
        try
        {
            if (input.playerId == 0 && keyboardMap.Length != 0)
                player.Keyboard = new ActionMap(keyboardMap);
            if (gamepadMap.Length != 0)
                player.Gamepad = new ActionMap(gamepadMap);

            player.UpdateDevices();
            ReserveFlightKeyIfNeeded(player);
            players.Add(input.playerId, player);
        }
        catch
        {
            player.Dispose();
            throw;
        }
    }

    public void RefreshDevices()
    {
        foreach (var player in players.Values)
        {
            player.UpdateDevices();
            ReserveFlightKeyIfNeeded(player);
        }
    }

    public string DescribePlayer(int playerId)
    {
        if (!players.TryGetValue(playerId, out var player))
            return $"P{playerId}: mapa ainda não inicializado";
        return $"P{playerId}: teclado/mouse={player.Keyboard?.Available == true}; controle={player.Gamepad?.Available == true}";
    }

    private void ReserveFlightKeyIfNeeded(PlayerActions player)
    {
        if (profile.ReservesFlightKey && player.Keyboard is { Available: true })
            player.MoveFlightBinding(profile.FlightKeyWhenFReserved);
        else
            player.RestoreFlightBinding();
    }

    public void Dispose()
    {
        foreach (var player in players.Values)
            player.Dispose();
        players.Clear();
    }

    internal static string CreateMapJson(Profile profile, bool gamepad)
    {
        static bool IsKeyboardOrMouse(string path) =>
            path.StartsWith("<Keyboard>", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("<Mouse>", StringComparison.OrdinalIgnoreCase);

        var jump = profile.Jump.Where(path => gamepad != IsKeyboardOrMouse(path)).ToArray();
        var interact = profile.Interact.Where(path => gamepad != IsKeyboardOrMouse(path)).ToArray();
        if (jump.Length == 0 || interact.Length == 0)
            return "";

        return JsonSerializer.Serialize(new
        {
            name = "WinxControlOverhaul",
            maps = new[]
            {
                new
                {
                    name = "World",
                    id = Guid.NewGuid(),
                    actions = new[]
                    {
                        new { name = "Jump", type = "Button", id = Guid.NewGuid(), expectedControlType = "Button" },
                        new { name = "Interact", type = "Button", id = Guid.NewGuid(), expectedControlType = "Button" }
                    },
                    bindings = jump.Select(path => new { action = "Jump", path, id = Guid.NewGuid() })
                        .Concat(interact.Select(path => new { action = "Interact", path, id = Guid.NewGuid() }))
                }
            }
        });
    }

    internal readonly record struct ActionState(bool JumpPressed, bool JumpHeld, bool InteractPressed, bool InteractHeld);

    private sealed class PlayerActions
    {
        private readonly InputControlManager.NS_PlayerInput input;
        private readonly Dictionary<int, (string Original, string Replacement)> flightOverrides = new();
        private readonly Dictionary<int, (string Original, string Replacement)> spellOverrides = new();
        public ActionMap Keyboard { get; set; }
        public ActionMap Gamepad { get; set; }

        public PlayerActions(InputControlManager.NS_PlayerInput input) => this.input = input;

        public void UpdateDevices()
        {
            var devices = input.m_InputUser.valid ? input.m_InputUser.pairedDevices : default;
            Keyboard?.SetDevices(devices, gamepad: false);
            Gamepad?.SetDevices(devices, gamepad: true);
        }

        public void MoveFlightBinding(string replacement)
        {
            var action = input.ActionR2;
            OverrideMatchingPaths(action, "<Keyboard>/f", replacement, flightOverrides);
            if (flightOverrides.Count != 0 && input.Action2 is { } spell && HasMouseBinding(spell))
                OverrideMatchingPaths(spell, replacement, "", spellOverrides);
        }

        private static bool HasMouseBinding(InputAction action)
        {
            for (var i = 0; i < action.bindings.Count; i++)
                if (string.Equals(action.bindings[i].effectivePath, "<Mouse>/leftButton", StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        private static void OverrideMatchingPaths(InputAction action, string path, string replacement,
            Dictionary<int, (string Original, string Replacement)> overrides)
        {
            for (var i = 0; i < action.bindings.Count; i++)
            {
                var binding = action.bindings[i];
                if (!string.Equals(binding.effectivePath, path, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (overrides.TryAdd(i, (binding.overridePath, replacement)))
                    action.ApplyBindingOverride(i, replacement);
            }
        }

        public void RestoreFlightBinding()
        {
            RestoreOverrides(input.Action2, spellOverrides);
            RestoreOverrides(input.ActionR2, flightOverrides);
        }

        private static void RestoreOverrides(InputAction action, Dictionary<int, (string Original, string Replacement)> overrides)
        {
            foreach (var (index, binding) in overrides)
                if (action.bindings[index].overridePath == binding.Replacement)
                    action.ApplyBindingOverride(index, binding.Original);
            overrides.Clear();
        }

        public void Dispose()
        {
            RestoreFlightBinding();
            Keyboard?.Dispose();
            Gamepad?.Dispose();
        }
    }

    internal sealed class ActionMap
    {
        private readonly InputActionAsset asset;
        private InputUser user;
        private readonly List<int> deviceIds = new();
        public InputAction Jump { get; }
        public InputAction Interact { get; }
        public bool Available { get; private set; }

        public ActionMap(string json)
        {
            asset = InputActionAsset.FromJson(json);
            Jump = asset.FindAction("World/Jump", true);
            Interact = asset.FindAction("World/Interact", true);
        }

        public void SetDevices(ReadOnlyArray<InputDevice> devices, bool gamepad)
        {
            var selected = new List<InputDevice>();
            for (var i = 0; i < devices.Count; i++)
            {
                var device = devices[i];
                var desktop = device.TryCast<Keyboard>() != null || device.TryCast<Mouse>() != null;
                if (gamepad != desktop)
                    selected.Add(device);
            }
            if (deviceIds.SequenceEqual(selected.Select(device => device.deviceId)))
                return;

            asset.Disable();
            Available = false;
            if (user.valid)
                user.UnpairDevicesAndRemoveUser();
            deviceIds.Clear();
            if (selected.Count == 0)
                return;

            // Keep the game's action collection on its own user. The mirror owns only the two custom actions.
            user = InputUser.CreateUserWithoutPairedDevices();
            foreach (var device in selected)
            {
                user = InputUser.PerformPairingWithDevice(device, user);
                deviceIds.Add(device.deviceId);
            }
            user.AssociateActionsWithUser(asset.Cast<IInputActionCollection>());
            asset.Enable();
            Available = Jump.controls.Count != 0 && Interact.controls.Count != 0;
        }

        public void Dispose()
        {
            asset.Disable();
            if (user.valid)
                user.UnpairDevicesAndRemoveUser();
            UnityEngine.Object.Destroy(asset);
        }
    }
}


