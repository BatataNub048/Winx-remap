using System.Reflection;
using BalioStudio;
using BalioStudio.Winx;
using BalioStudio.Winx.Props;
using BalioStudio.Winx.OWMiniGames;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace WinxControlOverhaul;

internal static class WorldActionPatches
{
    private enum Context { Original, Jump, Interact, JumpEligibility }

    private readonly record struct Scope(
        Context Context, InputManager.ActionState Input, bool IgnoreInteractionZone, bool Resolved = true,
        bool UseCustom = true, MethodBase Reader = null, bool Stand = false);

    [ThreadStatic] private static Scope current;
    private static InputManager inputs;
    private static ManualLogSource log;
    private static Func<int, bool> layerBlocked;
    private static Func<bool> dialogueVisible;
    private static Func<BsInputManager, bool> primaryGamepadActive;
    private static bool enabled;
    private static bool diagnostics;
    private static bool loggedJump, loggedInteract;
    private static string lastPlayerState;

    internal static InputAction GetDisplayedInteraction(int playerId, bool gamepad) =>
        enabled ? inputs.GetDisplayedInteraction(playerId, gamepad) : null;

    internal static bool IsActive => enabled;

    internal static bool PrimaryUsesGamepad()
    {
        var manager = BsInputManager.Instance;
        return manager != null && primaryGamepadActive(manager);
    }

    private static readonly (Type Type, string Method)[] InteractionReaders =
    {
        (typeof(Interactable), "Update"),
        (typeof(Chest), "Update"),
        (typeof(Chest), "HandleInput"),
        (typeof(CaptiveNPC), "Update"),
        (typeof(CaptiveNPC), "HandleInteractionInput"),
        (typeof(DialogueQuestTarget), "Update"),
        (typeof(Teleporter), "Update"),
        (typeof(PropInteractionManager), "Update"),
        (typeof(PropEffectStaged), "ActionPressed"),
        (typeof(QuestProximityPickup), "Update"),
        (typeof(QuestCaller), "TickFromManager"),
        (typeof(MGCaller), "TickFromManager"),
        (typeof(BossCaller), "Update"),
        (typeof(ChaseApproachTarget), "Update"),
        (typeof(InvestigationClue), "Update"),
        (typeof(InvestigationSuspect), "Update"),
        (typeof(InvestigationSuspect), "UpdateAccuseInput")
    };

    public static void Install(Harmony harmony, Profile profile, ManualLogSource logger)
    {
        inputs = new InputManager(profile);
        log = logger;
        diagnostics = profile.Probe;
        layerBlocked = Resolve(typeof(InputControlManager), "IsInputBlocked", typeof(int))
            .CreateDelegate<Func<int, bool>>();
        dialogueVisible = Resolve(typeof(DialogueQuestTarget), "IsDialogueOnScreen")
            .CreateDelegate<Func<bool>>();
        primaryGamepadActive = Resolve(typeof(BsInputManager), "IsPrimaryGamepadActive")
            .CreateDelegate<Func<BsInputManager, bool>>();

        void Scoped(Type type, string method, string prefix)
        {
            var original = AccessTools.GetDeclaredMethods(type).Single(candidate => candidate.Name == method);
            harmony.Patch(original, prefix: Patch(prefix), finalizer: Patch(nameof(EndScope)));
        }

        Scoped(typeof(PlayerController), "ReadInputs", nameof(BeginJump));
        Scoped(typeof(PlayerController), "CanJump", nameof(BeginJumpEligibility));
        foreach (var (type, method) in InteractionReaders)
            Scoped(type, method, nameof(BeginInteract));
        Scoped(typeof(OWMiniGameCaller), "TickFromManager", nameof(BeginStand));

        var buttonSignature = new[] { typeof(int), typeof(BsInputManager.Button) };
        harmony.Patch(Resolve(typeof(BsInputManager), "GetButtonDown", buttonSignature),
            prefix: Patch(nameof(ReadPress)));
        harmony.Patch(Resolve(typeof(BsInputManager), "GetButton", buttonSignature),
            prefix: Patch(nameof(ReadHeld)));
        harmony.Patch(Resolve(typeof(OpenWorld), "HasPlayerInInterractableZone"),
            prefix: Patch(nameof(ReadInteractionZone)));

        harmony.Patch(Resolve(typeof(InputControlManager.NS_PlayerInput), "Initialization",
            typeof(UnityEngine.InputSystem.InputActionAsset)), postfix: Patch(nameof(InitializePlayer)));
        foreach (var method in new[] { "NS_OnDeviceChange", "NS_AssignKeyboardAndMouseToPlayer0",
                     "NS_AssignJoystickToPlayerId", "NS_UnAssignControlers" })
        {
            var original = AccessTools.GetDeclaredMethods(typeof(InputControlManager))
                .Single(candidate => candidate.Name == method);
            harmony.Patch(original, postfix: Patch(nameof(RefreshDevices)));
        }

        enabled = true;
        log.LogInfo($"Separação experimental registrada em {InteractionReaders.Length + 1} leitores de interação.");
    }

    private static MethodInfo Resolve(Type type, string method, params Type[] parameters) =>
        AccessTools.DeclaredMethod(type, method, parameters)
        ?? throw new MissingMethodException(type.FullName, method);

    private static HarmonyMethod Patch(string name) => new(typeof(WorldActionPatches), name);

    internal static void InitializePlayer(InputControlManager.NS_PlayerInput __instance)
    {
        if (!enabled)
            return;
        try
        {
            inputs.Initialize(__instance);
            if (__instance.playerId == 0)
                TracePlayerState();
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    private static void RefreshDevices()
    {
        if (!enabled)
            return;
        try
        {
            inputs.RefreshDevices();
            TracePlayerState();
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    private static void TracePlayerState()
    {
        if (!diagnostics)
            return;
        var state = inputs.DescribePlayer(0);
        if (state == lastPlayerState)
            return;
        lastPlayerState = state;
        log.LogInfo(state);
    }

    private static bool TryGetWorldActions(out InputManager.ActionState input, out bool blocked)
    {
        input = default;
        blocked = false;
        if (!enabled)
            return false;

        var useGamepad = PrimaryUsesGamepad();
        if (!inputs.TryRead(0, useGamepad, out input))
            return false;

        var pause = PauseManager.Instance;
        blocked = layerBlocked(0) || dialogueVisible() || (pause != null && pause.IsPaused());
        return true;
    }

    private static void BeginJump(PlayerController __instance, out Scope __state)
    {
        __state = current;
        current = default;
        try
        {
            if (!TryGetWorldActions(out var input, out var blocked))
                return;
            if (blocked)
            {
                __instance.jumpBufferedUntil = float.NegativeInfinity;
                input = default;
            }
            current = new Scope(Context.Jump, input, input.JumpPressed);
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    private static void BeginJumpEligibility(PlayerController __instance, out Scope __state)
    {
        __state = current;
        current = default;
        try
        {
            if (!__instance.jumpPressed || !TryGetWorldActions(out var input, out var blocked) || blocked)
                return;
            var hasBufferedPress = __instance.jumpBufferedUntil >= __instance.frameUnscaledTime;
            current = new Scope(Context.JumpEligibility, input, input.JumpPressed || hasBufferedPress);
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    private static void BeginInteract(MethodBase __originalMethod, out Scope __state)
    {
        __state = current;
        current = new Scope(Context.Interact, default, false, Resolved: false, UseCustom: false, Reader: __originalMethod);
    }

    private static void BeginStand(OWMiniGameCaller __instance, MethodBase __originalMethod, out Scope __state)
    {
        __state = current;
        current = __instance.launchButton == (BsInputManager.Button)0
            ? new Scope(Context.Interact, default, false, Resolved: false, UseCustom: false, Reader: __originalMethod, Stand: true)
            : default;
    }

    private static bool ResolveInteractionScope()
    {
        if (current.Resolved)
            return current.UseCustom;
        try
        {
            var useCustom = TryGetWorldActions(out var input, out var blocked);
            current = current with { Input = blocked ? default : input, Resolved = true, UseCustom = useCustom };
            return useCustom;
        }
        catch (Exception error)
        {
            Disable(error);
            return false;
        }
    }

    private static void EndScope(Scope __state) => current = __state;

    private static bool ReadPress(int __0, BsInputManager.Button __1, ref bool __result)
    {
        if (!enabled || __0 != 0 || __1 != (BsInputManager.Button)0)
            return true;
        switch (current.Context)
        {
            case Context.Jump:
                __result = current.Input.JumpPressed;
                if (diagnostics && __result && !loggedJump)
                {
                    loggedJump = true;
                    log.LogInfo("Primeira pressão Jump roteada ao leitor de salto.");
                }
                return false;
            case Context.Interact when ResolveInteractionScope():
                __result = current.Input.InteractPressed;
                if (__result && InteractionTrace.Enabled && current.Reader != null)
                    InteractionTrace.Press(current.Reader);
                // Both stand branches read exactly once. Launch and denial callbacks retain native inputs.
                if (current.Stand)
                    current = default;
                if (diagnostics && __result && !loggedInteract)
                {
                    loggedInteract = true;
                    log.LogInfo("Primeira pressão Interact roteada a um leitor de interação.");
                }
                return false;
            default:
                return true;
        }
    }

    private static bool ReadHeld(int __0, BsInputManager.Button __1, ref bool __result)
    {
        if (!enabled || __0 != 0 || __1 != (BsInputManager.Button)0)
            return true;
        switch (current.Context)
        {
            case Context.Jump:
                __result = current.Input.JumpHeld;
                return false;
            case Context.Interact when ResolveInteractionScope():
                __result = current.Input.InteractHeld;
                return false;
            default:
                return true;
        }
    }

    private static bool ReadInteractionZone(ref bool __result)
    {
        if (!enabled || !current.IgnoreInteractionZone)
            return true;
        __result = false;
        return false;
    }

    internal static void VerifyRouting(InputManager.ActionState state)
    {
        if (!enabled)
            return;
        var previous = current;
        var action = (BsInputManager.Button)0;
        try
        {
            current = new Scope(Context.Jump, state, state.JumpPressed);
            if (BsInputManager.GetButtonDown(0, action) != state.JumpPressed
                || BsInputManager.GetButton(0, action) != state.JumpHeld)
                throw new InvalidOperationException("O detour nativo não roteou Jump.");
            current = new Scope(Context.Interact, state, false);
            if (BsInputManager.GetButtonDown(0, action) != state.InteractPressed
                || BsInputManager.GetButton(0, action) != state.InteractHeld)
                throw new InvalidOperationException("O detour nativo não roteou Interact.");
        }
        finally
        {
            current = previous;
        }
    }

    private static void Disable(Exception error)
    {
        enabled = false;
        current = default;
        log.LogError($"Separação desativada. Restaurando a entrada original. {error}");
        try
        {
            inputs.Dispose();
        }
        catch (Exception cleanupError)
        {
            log.LogError($"Falha ao liberar o perfil. Reinicie com profile original. {cleanupError}");
        }
    }
}
