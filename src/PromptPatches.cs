using BalioStudio;
using BalioStudio.Winx;
using BalioStudio.Winx.Props;
using BalioStudio.Winx.OWMiniGames;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace WinxControlOverhaul;

internal static class PromptPatches
{
    private const string Id = Plugin.Id + ".prompts";
    private static readonly Dictionary<int, PromptVisual> Visuals = new();
    private static readonly Dictionary<(int, PromptAction), ButtonManager[]> Roots = new();
    private static readonly Dictionary<PromptAction, Sprite> FrameGlyphs = new();
    private static readonly HashSet<(PromptAction, PromptBinding)> Reported = new();
    private static ManualLogSource log;
    private static bool diagnostics;
    private static bool failed;
    private static int lastFrame = -1;
    private static int nextCleanup;

    public static void Install(ManualLogSource logger, bool probe)
    {
        log = logger;
        diagnostics = probe;
        var harmony = new Harmony(Id);
        void Patch<T>(string method, string hook, bool before = false)
        {
            var target = AccessTools.DeclaredMethod(typeof(T), method)
                ?? throw new MissingMethodException(typeof(T).FullName, method);
            var patch = new HarmonyMethod(typeof(PromptPatches), hook);
            harmony.Patch(target, prefix: before ? patch : null, postfix: before ? null : patch);
        }

        try
        {
            Patch<ButtonManager>("Refresh", nameof(RefreshGlyph));
            Patch<InteractionPromptFeerie>("SyncSprite", nameof(BeforeFeerie), before: true);
            Patch<Interactable>("SetPrompt", nameof(ShowInteractable), before: true);
            Patch<Interactable>("Update", nameof(InteractablePrompt));
            Patch<Chest>("Update", nameof(ChestPrompt));
            Patch<CaptiveNPC>("Update", nameof(NpcPrompt));
            Patch<DialogueQuestTarget>("Update", nameof(QuestTargetPrompt));
            Patch<Teleporter>("Update", nameof(TeleporterPrompt));
            Patch<PropInteractionManager>("EnsurePrompt", nameof(PropPrompt));
            Patch<QuestCaller>("TickFromManager", nameof(QuestPrompt));
            Patch<MGCaller>("TickFromManager", nameof(MiniGamePrompt));
            Patch<OWMiniGameCaller>("TickFromManager", nameof(StandPrompt));
            Patch<BossCaller>("Update", nameof(BossPrompt));
            Patch<QuestProximityPickup>("Update", nameof(PickupPrompt));
            Patch<InvestigationClue>("Update", nameof(CluePrompt));
            Patch<InvestigationSuspect>("Update", nameof(SuspectPrompt));
            Patch<ChaseApproachTarget>("Update", nameof(ChasePrompt));
            Patch<SpellUIManager>("Update", nameof(BeforeSpellHud), before: true);
            Patch<SpellUISlot>("IsKeyboardGlyph", nameof(ClassifyGlyph));
            Patch<FlightControlsHint>("Evaluate", nameof(FlightPrompt));
            logger.LogInfo("Prompts de interação, magias e voo conectados aos bindings ativos.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            logger.LogError($"Correção visual indisponível nesta build: {error}");
        }
    }

    private static void InteractablePrompt(Interactable __instance) =>
        TrackRoot(__instance.promptUI, PromptAction.Interact);

    private static void ShowInteractable(Interactable __instance, bool __0)
    {
        if (__0)
            TrackRoot(__instance.promptUI, PromptAction.Interact);
    }

    private static void ChestPrompt(Chest __instance) => TrackRoot(__instance.interactionUI, PromptAction.Interact);
    private static void NpcPrompt(CaptiveNPC __instance) => TrackRoot(__instance.interactionPrompt, PromptAction.Interact);
    private static void QuestTargetPrompt(DialogueQuestTarget __instance) =>
        TrackRoot(__instance.interactionIndicator, PromptAction.Interact);
    private static void TeleporterPrompt(Teleporter __instance) => TrackRoot(__instance.showWhenClose, PromptAction.Interact);
    private static void QuestPrompt(QuestCaller __instance) => TrackRoot(__instance.showWhenClose, PromptAction.Interact);
    private static void MiniGamePrompt(MGCaller __instance) => TrackRoot(__instance.showWhenClose, PromptAction.Interact);
    private static void StandPrompt(OWMiniGameCaller __instance)
    {
        if (__instance.launchButton == (BsInputManager.Button)0 && __instance.playerIn)
            TrackRoot(__instance.showWhenClose, PromptAction.Interact);
    }
    private static void BossPrompt(BossCaller __instance) => TrackRoot(__instance.showWhenClose, PromptAction.Interact);
    private static void PickupPrompt(QuestProximityPickup __instance) => TrackRoot(__instance.interactionIndicator, PromptAction.Interact);
    private static void CluePrompt(InvestigationClue __instance) => TrackRoot(__instance.inspectIndicator, PromptAction.Interact);
    private static void SuspectPrompt(InvestigationSuspect __instance)
    {
        TrackRoot(__instance.interactionIndicator, PromptAction.Interact);
        TrackRoot(__instance.listenIndicator, PromptAction.Interact);
        TrackRoot(__instance.accuseIndicator, PromptAction.Interact);
    }
    private static void ChasePrompt(ChaseApproachTarget __instance) =>
        TrackRoot(__instance.interactionIndicator, PromptAction.Interact);
    private static void FlightPrompt(FlightControlsHint __instance) => TrackRoot(__instance.takeOffEntry, PromptAction.Flight);

    private static void PropPrompt(PropInteractionManager __instance)
    {
        if (__instance.interactButton == (BsInputManager.Button)0)
            Track(__instance.promptButton, PromptAction.Interact);
    }

    private static void BeforeSpellHud(SpellUIManager __instance)
    {
        TrackSpell(__instance.slotLeft, PromptAction.SpellLeft);
        TrackSpell(__instance.slotUp, PromptAction.SpellUp);
        TrackSpell(__instance.slotRight, PromptAction.SpellRight);
    }

    private static void TrackSpell(SpellUISlot slot, PromptAction role)
    {
        if (failed || slot == null || slot.assignedSpell == null || slot.linkedVisuals == null)
            return;
        try
        {
            // Match SpellUISlot.FindGlyph, which takes the first linked visual with a ButtonManager image.
            foreach (var root in slot.linkedVisuals)
            {
                if (root == null)
                    continue;
                var button = root.GetComponent(Il2CppType.Of<ButtonManager>())?.TryCast<ButtonManager>();
                if (button == null || button.spriteUI == null)
                    continue;
                Track(button, role);
                break;
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private static void TrackRoot(GameObject root, PromptAction role, [CallerMemberName] string owner = "")
    {
        if (failed || root == null || !root.activeInHierarchy)
            return;
        try
        {
            var key = (root.GetInstanceID(), role);
            if (!Roots.TryGetValue(key, out var buttons))
            {
                var found = root.GetComponentsInChildren(Il2CppType.Of<ButtonManager>(), true);
                buttons = found.Select(component => component.TryCast<ButtonManager>())
                    .Where(button => Eligible(button, role)).ToArray();
                Roots.Add(key, buttons);
            }
            foreach (var button in buttons)
                Track(button, role, owner);
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private static bool Eligible(ButtonManager button, PromptAction role) =>
        button != null && (role != PromptAction.Interact ||
            button.buttonControler == ButtonManager.ButtonController.buttonAction);

    private static void Track(ButtonManager button, PromptAction role, [CallerMemberName] string owner = "")
    {
        if (failed || !Eligible(button, role))
            return;
        try
        {
            var id = button.GetInstanceID();
            if (!Visuals.TryGetValue(id, out var visual) || visual.Button != button)
            {
                visual = new PromptVisual(button, role);
                Visuals[id] = visual;
            }
            visual.Role = role;
            visual.Owner = owner;
            Apply(visual);
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private static void BeforeFeerie(InteractionPromptFeerie __instance) => RefreshGlyph(__instance.button);

    private static void RefreshGlyph(ButtonManager __instance)
    {
        if (failed || __instance == null)
            return;
        try
        {
            if (Visuals.TryGetValue(__instance.GetInstanceID(), out var visual) && visual.Button == __instance)
                Apply(visual);
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    private static void Apply(PromptVisual visual)
    {
        var button = visual.Button;
        if (visual.Unavailable)
            return;
        try
        {
            // SpriteSet gives SpriteRenderer priority, even on a prefab with both targets.
            var renderer = button.sprite;
            var current = renderer != null ? renderer.sprite : button.spriteUI?.sprite;
            if (current == null)
            {
                visual.NativeGlyph = null;
                visual.AppliedGlyph = null;
                return;
            }
            if (current != visual.AppliedGlyph)
                visual.NativeGlyph = current;
            var native = visual.NativeGlyph;
            if (native == null)
                return;
            var glyph = Eligible(button, visual.Role) && button.DisplayedPlayerID == 0
                ? GetFrameGlyph(visual.Role) : null;
            if (glyph != null && renderer != null)
            {
                if (visual.Template != native || visual.BaseGlyph != glyph || visual.Fitted == null)
                {
                    visual.Fitted = PromptGlyphs.FitWorld(glyph, native);
                    visual.Template = native;
                    visual.BaseGlyph = glyph;
                }
                glyph = visual.Fitted;
            }
            var target = glyph != null ? glyph : native;
            if (current != target)
                current = ApplyGlyph(button, native, target, button.SpriteSet);
            visual.AppliedGlyph = glyph;
            if (InteractionTrace.Enabled && (!visual.Traced || visual.LastShown != current))
            {
                visual.Traced = true;
                visual.LastShown = current;
                InteractionTrace.Glyph(button, visual.Owner, visual.Role, native, current, glyph != null);
            }
        }
        catch (Exception error)
        {
            visual.Unavailable = true;
            Restore(visual);
            log.LogWarning($"Glifo nativo preservado em {visual.Owner}: {error.Message}");
        }
    }

    internal static Sprite ApplyGlyph(ButtonManager button, Sprite native, Sprite replacement, Action<Sprite> set)
    {
        var renderer = button.sprite;
        var image = button.spriteUI;
        var target = replacement != null ? replacement : native;
        if (target == null || (renderer == null && image == null))
            return native;

        try
        {
            set(target);
            var shown = renderer != null ? renderer.sprite : image.sprite;
            if (shown != target)
                throw new InvalidOperationException("Destino visual não confirmou o sprite.");
            return shown;
        }
        catch
        {
            // SpriteSet may fail after writing the visible sprite. Restore it without calling the failing setter again.
            if (renderer != null)
                renderer.sprite = native;
            else if (image != null)
                image.sprite = native;
            throw;
        }
    }

    private static void Restore(PromptVisual visual)
    {
        try
        {
            var button = visual.Button;
            if (button == null || visual.AppliedGlyph == null || visual.NativeGlyph == null)
                return;
            var current = button.sprite != null ? button.sprite.sprite : button.spriteUI?.sprite;
            if (current == visual.AppliedGlyph || current == null)
                button.SpriteSet(visual.NativeGlyph);
        }
        catch (Exception error) { log.LogWarning($"Restauração do glifo: {error.Message}"); }
    }

    private static Sprite GetFrameGlyph(PromptAction role)
    {
        var frame = Time.frameCount;
        if (frame != lastFrame)
        {
            lastFrame = frame;
            FrameGlyphs.Clear();
            if (frame >= nextCleanup)
            {
                nextCleanup = frame + 600;
                foreach (var id in Visuals.Where(entry => entry.Value.Button == null).Select(entry => entry.Key).ToArray())
                    Visuals.Remove(id);
                foreach (var key in Roots.Where(entry => entry.Value.All(button => button == null)).Select(entry => entry.Key).ToArray())
                    Roots.Remove(key);
            }
        }
        if (FrameGlyphs.TryGetValue(role, out var sprite))
            return sprite;
        var binding = PromptBinding.For(role, 0, WorldActionPatches.PrimaryUsesGamepad());
        sprite = binding is { } resolved ? PromptGlyphs.Get(resolved) : null;
        FrameGlyphs.Add(role, sprite);
        if (diagnostics && binding is { } displayed && Reported.Add((role, displayed)))
            log.LogInfo($"Glifo {role}: {displayed.Device}/{displayed.ControlName} ({displayed.Label}).");
        return sprite;
    }

    private static void ClassifyGlyph(Sprite __0, ref bool __result)
    {
        if (!__result && !failed && PromptGlyphs.IsDesktopGlyph(__0))
            __result = true;
    }

    private static void Fail(Exception error)
    {
        if (failed)
            return;
        failed = true;
        log.LogError($"Correção visual desativada. As entradas permanecem ativas. {error}");
        foreach (var visual in Visuals.Values)
            Restore(visual);
        Visuals.Clear();
        Roots.Clear();
    }

    private sealed class PromptVisual
    {
        public ButtonManager Button { get; }
        public PromptAction Role { get; set; }
        public Sprite NativeGlyph { get; set; }
        public Sprite AppliedGlyph { get; set; }
        public string Owner { get; set; }
        public bool Unavailable, Traced;
        public Sprite LastShown;
        public Sprite Template, BaseGlyph, Fitted;

        public PromptVisual(ButtonManager button, PromptAction role) => (Button, Role) = (button, role);
    }
}
