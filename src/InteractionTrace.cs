using System.Reflection;
using BalioStudio;
using BalioStudio.Winx;
using BalioStudio.Winx.OWMiniGames;
using BalioStudio.Winx.Props;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WinxControlOverhaul;

internal static class InteractionTrace
{
    private static ManualLogSource log;
    private static string profile;
    private static int remaining = 800;
    private static int lastProp, lastBothFrame = -1;
    private static InputAction spellAction, flightAction;
    private static (int Id, bool Ready, bool IgnoreVoice, int Form, bool Ground, bool Flying)? lastStand;
    internal static bool Enabled => log != null && remaining > 0;

    internal static void Install(ManualLogSource logger, string mode)
    {
        var harmony = new Harmony(Plugin.Id + ".trace");
        try
        {
            void Observe(Type type, string method, string hook) => harmony.Patch(
                AccessTools.DeclaredMethod(type, method), postfix: new HarmonyMethod(typeof(InteractionTrace), hook));
            Observe(typeof(OWMiniGameCaller), "CanLaunchNow", nameof(Stand));
            Observe(typeof(OWMiniGameCaller), "TickFromManager", nameof(Tick));
            Observe(typeof(PropInteractionManager), "SetCurrent", nameof(Prop));
            Observe(typeof(SpellManager), "CastSpellByIndex", nameof(Spell));
            Observe(typeof(PlayerController), "TakeOff", nameof(Flight));
            Observe(typeof(PlayerController), "LandFromFlight", nameof(Flight));
            Observe(typeof(PlayerController), "ReadInputs", nameof(SharedBinding));
            log = logger;
            profile = mode;
            Write("início");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            logger.LogWarning($"Diagnóstico indisponível: {error.Message}");
        }
    }

    private static void Write(string data)
    {
        if (!Enabled) return;
        remaining--;
        log.LogInfo($"WCO-DIAG frame={Time.frameCount} perfil={profile} {data}");
        if (remaining == 0)
            log.LogInfo("WCO-DIAG limite de 800 eventos atingido nesta sessão.");
    }

    private static string Display(ButtonManager button)
    {
        if (button == null) return "componente=ausente glifo=desconhecido";
        var renderer = button.sprite;
        var glyph = renderer != null ? renderer.sprite : button.spriteUI?.sprite;
        return $"componente={button.name} jogador={button.DisplayedPlayerID} enum={button.buttonControler} " +
            $"ativo={button.gameObject.activeInHierarchy} renderer={renderer?.enabled} alfa={renderer?.color.a} glifo={glyph?.name}";
    }

    internal static void Glyph(ButtonManager button, string owner, PromptAction role, Sprite native, Sprite shown, bool replaced)
    {
        try
        {
            var binding = PromptBinding.For(role, button.DisplayedPlayerID, WorldActionPatches.PrimaryUsesGamepad());
            Write($"contexto={owner} ação={role} binding={binding?.ControlName ?? "nativo"} dispositivo={binding?.Device} " +
                $"origem={native.name} substituído={replaced} altura={shown.bounds.size.y} {Display(button)}");
        }
        catch (Exception e) { Stop(e); }
    }

    internal static void Press(MethodBase method) =>
        Write($"contexto={method.DeclaringType?.Name}.{method.Name} jogador=0 ação=Interact leitura=pressionada");

    private static void Stand(OWMiniGameCaller __instance, bool __0, bool __result)
    {
        if (!Enabled || !__instance.playerIn || __0) return;
        try
        {
            var player = OpenWorld.Instance?.Player;
            var state = (__instance.GetInstanceID(), __result, __0, (int?)player?.playerSwapper?.CurrentForm ?? -1,
                player != null && player.isGrounded, player != null && player.isFlying);
            if (state == lastStand) return;
            lastStand = state;
            var button = __instance.promptFeerie?.button;
            var native = BsInputManager.GetPad(0)?.ButtonAction?.actionMap?.FindAction(
                BsInputManager.GetButtonName(__instance.launchButton));
            var pad = BsInputManager.Instance != null && BsInputManager.Instance.IsPrimaryGamepadActive();
            var binding = WorldActionPatches.IsActive && (int)__instance.launchButton == 0
                ? PromptBinding.For(PromptAction.Interact, 0, pad) : null;
            binding ??= PromptBinding.Select(native, pad, false);
            Write($"contexto=OWMiniGameCaller.CanLaunchNow estande={__instance.name} jogador=0 forma={state.Item4} " +
                $"chão={state.Item5} voo={state.Item6} disponível={__instance.isAvailable} liberado={__result} " +
                $"ação={__instance.launchButton} binding={binding?.ControlName} dispositivo={binding?.Device} {Display(button)}");
        }
        catch (Exception e) { Stop(e); }
    }

    private static void Tick(OWMiniGameCaller __instance, bool __result)
    {
        if (Enabled && __result) Write($"contexto=OWMiniGameCaller.TickFromManager jogador=0 estande={__instance.name} lançamento=aceito");
    }

    private static void Prop(PropInteractionManager __instance)
    {
        if (!Enabled) return;
        try
        {
            var prop = __instance.current;
            if (prop == null) { lastProp = 0; return; }
            var id = prop.GetInstanceID();
            if (id == lastProp) return;
            lastProp = id;
            Write($"contexto=PropInteractionManager.SetCurrent objeto={prop.name} ação={__instance.interactButton} {Display(__instance.promptButton)}");
        }
        catch (Exception e) { Stop(e); }
    }

    private static void Spell(SpellManager __instance, int __0)
    {
        if (Enabled) Write($"contexto=SpellManager.CastSpellByIndex jogador=0 slot={__0} bolaDeFogo={__instance.IsCastingFireBall}");
    }

    private static void Flight(PlayerController __instance, MethodBase __originalMethod)
    {
        if (Enabled) Write($"contexto=PlayerController.{__originalMethod.Name} jogador=0 voo={__instance.isFlying}");
    }

    private static void SharedBinding()
    {
        if (!Enabled) return;
        try
        {
            var flight = InputControlManager.GetPlayerInput(0)?.ActionR2;
            if (flight == null || !flight.WasPressedThisFrame() || Time.frameCount == lastBothFrame) return;
            if (flight != flightAction)
            {
                flightAction = flight;
                spellAction = flight.actionMap?.FindAction(BsInputManager.GetButtonName((BsInputManager.Button)4));
            }
            if (spellAction == null || !spellAction.WasPressedThisFrame() || flight.activeControl == null ||
                flight.activeControl != spellAction.activeControl) return;
            lastBothFrame = Time.frameCount;
            Write($"contexto=PlayerController.ReadInputs jogador=0 ações=ActionR2+Action2 binding={flight.activeControl.path}");
        }
        catch (Exception e) { Stop(e); }
    }

    private static void Stop(Exception error)
    {
        log?.LogWarning($"Diagnóstico interrompido: {error.Message}");
        remaining = 0;
    }
}
