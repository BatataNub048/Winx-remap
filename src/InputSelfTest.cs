using BepInEx.Logging;
using System.Buffers.Binary;
using BalioStudio;
using BalioStudio.Winx;
using BalioStudio.Winx.OWMiniGames;
using BalioStudio.Winx.Props;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Users;
using UnityEngineInternal.Input;

namespace WinxControlOverhaul;

internal static class InputSelfTest
{
    public static void Run(ManualLogSource log)
    {
        CheckStandForms(log);
        if (Environment.GetCommandLineArgs().Contains("-wco-focus-013"))
            return;
        CheckPropPrefab(log);
        var json = InputManager.CreateMapJson(new Profile(), gamepad: false);
        var first = new InputManager.ActionMap(json);
        var second = new InputManager.ActionMap(json);
        var padA = InputSystem.AddDevice("Keyboard", "WCOTestA");
        var padB = InputSystem.AddDevice("Keyboard", "WCOTestB");
        var userA = InputUser.PerformPairingWithDevice(padA);
        var userB = InputUser.PerformPairingWithDevice(padB);
        try
        {
            first.SetDevices(userA.pairedDevices, gamepad: false);
            second.SetDevices(userB.pairedDevices, gamepad: false);
            Check(first.Jump.controls.Count == 1 && first.Interact.controls.Count == 1,
                $"bindings do jogador A: {first.Jump.controls.Count}/{first.Interact.controls.Count}; "
                + $"paths {first.Jump.bindings.Count}/{first.Interact.bindings.Count}; "
                + $"pareados {userA.pairedDevices.Count}; "
                + $"teclado {padA.layout}/{padA.name}");
            Check(second.Jump.controls.Count == 1 && second.Interact.controls.Count == 1, "bindings do jogador B");
            Send(padA, Key.Space);
            Check(first.Jump.WasPressedThisFrame() && first.Jump.IsPressed()
                && !first.Interact.WasPressedThisFrame(), "Espaço aciona Jump");
            VerifyNativeRouting(first);
            Check(!second.Jump.WasPressedThisFrame(), "dispositivo A isolado do usuário B");
            InputSystem.Update();
            Check(first.Jump.IsPressed() && !first.Jump.WasPressedThisFrame(), "retenção sem novo pulso");
            Send(padA);
            Check(first.Jump.WasReleasedThisFrame() && !first.Jump.IsPressed(), "soltura de Jump");
            Send(padB, Key.F);
            Check(second.Interact.WasPressedThisFrame() && !second.Jump.WasPressedThisFrame()
                && !first.Interact.WasPressedThisFrame(), "F aciona apenas Interact no usuário B");
            VerifyNativeRouting(second);
            CheckGlyph(second.Interact, gamepad: false, PromptDevice.Keyboard, "f");
            log.LogInfo("Teste de entrada aprovado: pressão, retenção, soltura e isolamento de dois usuários virtuais.");
        }
        finally
        {
            first.Dispose();
            second.Dispose();
            userA.UnpairDevicesAndRemoveUser();
            userB.UnpairDevicesAndRemoveUser();
            InputSystem.RemoveDevice(padA);
            InputSystem.RemoveDevice(padB);
        }
        CheckAdditionalDevice("Mouse", "<Mouse>", "leftButton", "rightButton",
            0x4D4F5553, 30, 192, 193);
        CheckAdditionalDevice("Gamepad", "<Gamepad>", "buttonSouth", "buttonNorth",
            0x47504144, 28, 6, 4);
        CheckSpellPrompt(log);
        log.LogInfo("Teste de entrada aprovado: mouse e controle virtuais com dois comandos separados.");
        log.LogInfo("Teste de glifos aprovado: teclado, mouse, controle, seleção de clique e SpriteSet.");
    }

    private static void CheckStandForms(ManualLogSource log)
    {
        var previous = OpenWorld.Instance;
        var root = new GameObject("WCOTestStand");
        root.SetActive(false);
        try
        {
            var world = root.AddComponent(Il2CppType.Of<OpenWorld>()).Cast<OpenWorld>();
            var player = root.AddComponent(Il2CppType.Of<PlayerController>()).Cast<PlayerController>();
            var swapper = root.AddComponent(Il2CppType.Of<PlayerSwapper>()).Cast<PlayerSwapper>();
            world.Player = player;
            OpenWorld.Instance = world;
            player.playerSwapper = swapper;
            player.controlsEnabled = true;
            var focused = Environment.GetCommandLineArgs().Contains("-wco-focus-013");
            foreach (var form in focused ? Array.Empty<PlayerSwapper.PlayerForm>() :
                new[] { PlayerSwapper.PlayerForm.Casual, PlayerSwapper.PlayerForm.Winx })
            {
                swapper.currentForm = form;
                player.isGrounded = true;
                player.isFlying = false;
                Check(OWMiniGameCaller.CanPlayerUseStandNow(false), $"elegibilidade em solo {form}");
                player.isFlying = true;
                Check(!OWMiniGameCaller.CanPlayerUseStandNow(false), $"bloqueio em voo {form}");
                log.LogInfo($"Estande nativo forma={form}: disponível no chão, bloqueado em voo.");
            }
            player.isGrounded = true;
            player.isFlying = false;
            CheckStandInputs(root, swapper, log);
        }
        finally
        {
            OpenWorld.Instance = previous;
            UnityEngine.Object.Destroy(root);
        }
    }

    private static void CheckPropPrefab(ManualLogSource log)
    {
        var prefab = Resources.Load("PropInteractionPrompt", Il2CppType.Of<GameObject>())?.TryCast<GameObject>();
        Check(prefab != null, "recurso PropInteractionPrompt da build");
        var button = prefab.GetComponentInChildren(Il2CppType.Of<ButtonManager>(), true)?.TryCast<ButtonManager>();
        Check(button != null, "componente ButtonManager do prefab");
        var source = button.sprite ?? button.GetComponentInChildren(Il2CppType.Of<SpriteRenderer>(), true)?.TryCast<SpriteRenderer>();
        var native = source?.sprite;
        Check(native != null, "sprite de origem no prefab");
        var glyph = PromptGlyphs.Get(new PromptBinding(PromptDevice.Keyboard, "F", "f"));
        var fitted = PromptGlyphs.FitWorld(glyph, native);
        Check(fitted != null && Mathf.Approximately(native.rect.height / native.pixelsPerUnit,
            fitted.rect.height / fitted.pixelsPerUnit), "escala de mundo do glifo de interação");
        Check(PromptGlyphs.FitWorld(glyph, null) == null && source.sprite == native, "fallback preserva a fonte");
        log.LogInfo($"Prefab PropInteractionPrompt: alvo={source.name}, nativo={native.name}, enum={button.buttonControler}, " +
            $"altura nativa={native.rect.height / native.pixelsPerUnit}, altura 0.1.2={glyph.bounds.size.y}, altura ajustada={fitted.bounds.size.y}.");
    }

    private static bool SkipTestLaunch() => false;

    private static string deniedKey;

    private static bool ObserveDeniedNotice(string __0)
    {
        deniedKey = __0;
        return false;
    }

    private static void CheckStandInputs(GameObject root, PlayerSwapper swapper, ManualLogSource log)
    {
        // A local stand exercises native TickFromManager, including its normal eligibility and priority tests.
        // Suppress only the final scene transition in this isolated startup fixture.
        var hooks = new Harmony(Plugin.Id + ".test-stand");
        var oldInput = BsInputManager.Instance;
        var oldCore = CoreGameManager.instanceRef;
        var oldButtonCore = ButtonCoreManager.Instance;
        var oldButtonReference = ButtonManager.cg;
        var keyboard = InputSystem.AddDevice("Keyboard", "WCOTestStandKeyboard");
        var mouse = InputSystem.AddDevice("Mouse", "WCOTestStandMouse");
        var pad = InputSystem.AddDevice("Gamepad", "WCOTestStandPad");
        var user = InputUser.PerformPairingWithDevice(keyboard);
        user = InputUser.PerformPairingWithDevice(mouse, user);
        user = InputUser.PerformPairingWithDevice(pad, user);
        var mini = new GameObject("WCOTestDames");
        mini.SetActive(false);
        GameObject standPrompt = null;
        GameObject propPrompt = null;
        var definition = ScriptableObject.CreateInstance(Il2CppType.Of<OWMiniGameDefinition>()).Cast<OWMiniGameDefinition>();
        var asset = InputActionAsset.FromJson(@"{""maps"":[{""name"":""Player"",""actions"":[{""name"":""ButtonAction"",""type"":""Button""},{""name"":""Action2"",""type"":""Button""},{""name"":""ActionR2"",""type"":""Button""}],
            ""bindings"":[{""action"":""ButtonAction"",""path"":""<Keyboard>/space""},{""action"":""Action2"",""path"":""<Keyboard>/g""},
            {""action"":""Action2"",""path"":""<Mouse>/leftButton""},{""action"":""Action2"",""path"":""<Gamepad>/buttonWest""},
            {""action"":""ActionR2"",""path"":""<Keyboard>/f""},{""action"":""ActionR2"",""path"":""<Gamepad>/rightTrigger""}]}]}");
        try
        {
            var input = new InputControlManager.NS_PlayerInput { playerId = 0, m_InputUser = user,
                ButtonAction = asset.FindAction("ButtonAction"), ActionR2 = asset.FindAction("ActionR2"),
                Action2 = asset.FindAction("Action2"), m_ActionMapButton = new() };
            input.m_ActionMapButton.Add("ButtonAction", input.ButtonAction);
            user.AssociateActionsWithUser(asset.Cast<IInputActionCollection>());
            asset.Enable();
            var manager = root.AddComponent(Il2CppType.Of<BsInputManager>()).Cast<BsInputManager>();
            BsInputManager.Instance = manager;
            manager.cg = root.AddComponent(Il2CppType.Of<CoreGameManager>()).Cast<CoreGameManager>();
            manager.cg.Players = new CoreGameManager.GamePlayer[] { new() { pad = input } };
            WorldActionPatches.InitializePlayer(input);
            var split = Profile.Load().Split;
            Check(WorldActionPatches.IsActive == split, "perfil de teste ativo");
            var resource = Resources.Load("PropInteractionPrompt", Il2CppType.Of<GameObject>()).Cast<GameObject>();
            CheckRefreshDependencies(root, manager.cg, resource, split, log);
            var props = root.AddComponent(Il2CppType.Of<PropInteractionManager>()).Cast<PropInteractionManager>();
            props.EnsurePrompt();
            propPrompt = props.prompt;
            var button = props.promptButton;
            var sprite = button?.sprite?.sprite;
            Check(sprite != null && sprite.bounds.size.y > 0, "ícone do prompt instanciado pela loja");
            Check(sprite.name.StartsWith("WCO Keyboard F", StringComparison.Ordinal) == split,
                $"glifo do perfil no prompt instanciado: {sprite.name}");
            log.LogInfo($"EnsurePrompt real: glifo={sprite.name}, altura={sprite.bounds.size.y}, " +
                $"renderer habilitado={button.sprite.enabled}, alfa={button.sprite.color.a}.");
            Send(keyboard, Key.G);
            Check(input.Action2.WasPressedThisFrame() != split && input.ActionR2.WasPressedThisFrame() == split,
                "G sem sobreposição no mapa do jogador");
            Send(keyboard);
            SendState(mouse, 0x4D4F5553, 30, new[] { 192 });
            Check(input.Action2.WasPressedThisFrame() && !input.ActionR2.IsPressed(), "bola de fogo no clique esquerdo");
            SendState(mouse, 0x4D4F5553, 30, Array.Empty<int>());
            SendState(pad, 0x47504144, 28, new[] { 7 });
            Check(input.Action2.WasPressedThisFrame() && !input.ActionR2.IsPressed(), "Action2 no controle");
            SendState(pad, 0x47504144, 28, Array.Empty<int>());
            log.LogInfo($"G isolado, clique esquerdo e botão oeste aprovados no mapa do perfil {(split ? "split" : "original")}.");
            var stand = root.AddComponent(Il2CppType.Of<OWMiniGameCaller>()).Cast<OWMiniGameCaller>();
            var game = mini.AddComponent(Il2CppType.Of<OWDames>()).Cast<OWDames>();
            game.enabled = false;
            game.definition = definition;
            mini.SetActive(true);
            game.idleDisabled = true;
            stand.game = game;
            standPrompt = UnityEngine.Object.Instantiate(resource).Cast<GameObject>();
            standPrompt.SetActive(false);
            stand.showWhenClose = standPrompt;
            stand.playerIn = stand.isAvailable = stand.isInitialized = true;
            stand.launchButton = (BsInputManager.Button)0;
            var shared = new CallerTicker.SharedState();
            hooks.Patch(AccessTools.DeclaredMethod(typeof(OWMiniGameCaller), "Launch", new[] { typeof(bool) }),
                prefix: new HarmonyMethod(typeof(InputSelfTest), nameof(SkipTestLaunch)));
            if (Environment.GetCommandLineArgs().Contains("-wco-focus-013"))
            {
                hooks.Patch(AccessTools.DeclaredMethod(typeof(ActionDeniedNotice), "Show",
                    new[] { typeof(string), typeof(float), typeof(float) }),
                    prefix: new HarmonyMethod(typeof(InputSelfTest), nameof(ObserveDeniedNotice)));
                shared.QuestManagerAlive = shared.LastQuestInProgress = shared.QuestBlocksSideActivities = true;
                foreach (var key in new[] { Key.Space, Key.F })
                {
                    Send(keyboard);
                    Send(keyboard, key);
                    deniedKey = null;
                    var accepted = stand.TickFromManager(ref shared);
                    var expected = split ? key == Key.F : key == Key.Space;
                    Check(!accepted && deniedKey == (expected ? "KEY_UI_ACTIVITY_LOCKED_MISSION" : null),
                        $"aviso de missão para {key}");
                    log.LogInfo($"Bloqueio nativo: tecla={key}, aviso={deniedKey ?? "ausente"}, lançamento={accepted}.");
                }
                return;
            }
            foreach (var form in new[] { PlayerSwapper.PlayerForm.Casual, PlayerSwapper.PlayerForm.Winx })
            {
                swapper.currentForm = form;
                Check(stand.CanLaunchNow(false), $"CanLaunchNow em solo {form}");
                foreach (var key in new[] { Key.Space, Key.F })
                {
                    Send(keyboard);
                    Send(keyboard, key);
                    stand.infoCardShown = true;
                    var accepted = stand.TickFromManager(ref shared);
                    var shown = standPrompt.GetComponentInChildren(Il2CppType.Of<ButtonManager>(), true)
                        .Cast<ButtonManager>().sprite.sprite;
                    Check(standPrompt.activeInHierarchy && shown != null &&
                        shown.name.StartsWith("WCO Keyboard F", StringComparison.Ordinal) == split, "prompt ativo do estande");
                    log.LogInfo($"OWDames entrada real do estande: forma={form}, tecla={key}, lançamento aceito={accepted}, glifo={shown.name}.");
                    Check(accepted == (split ? key == Key.F : key == Key.Space), $"roteamento no estande {form}/{key}");
                }
            }
        }
        finally
        {
            // Disconnect OnDeviceChange while the temporary UI dependencies still exist.
            if (standPrompt != null) UnityEngine.Object.DestroyImmediate(standPrompt);
            if (propPrompt != null) UnityEngine.Object.DestroyImmediate(propPrompt);
            hooks.UnpatchSelf();
            BsInputManager.Instance = oldInput;
            CoreGameManager.instanceRef = oldCore;
            ButtonCoreManager.Instance = oldButtonCore;
            ButtonManager.cg = oldButtonReference;
            asset.Disable();
            user.UnpairDevicesAndRemoveUser();
            InputSystem.RemoveDevice(keyboard);
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(pad);
            UnityEngine.Object.Destroy(asset);
            UnityEngine.Object.Destroy(mini);
            UnityEngine.Object.Destroy(definition);
        }
    }

    private static void CheckRefreshDependencies(GameObject root, CoreGameManager core, GameObject resource,
        bool split, ManualLogSource log)
    {
        var holder = new GameObject("WCORefreshFixture");
        holder.SetActive(false);
        var clone = UnityEngine.Object.Instantiate(resource, holder.transform);
        try
        {
            var button = clone.GetComponentInChildren(Il2CppType.Of<ButtonManager>(), true).Cast<ButtonManager>();
            var native = button.sprite.sprite;
            CoreGameManager.instanceRef = core;
            ButtonManager.cg = core;
            if (!split)
            {
                ButtonCoreManager.Instance = null;
                var reproduced = false;
                try { button.Refresh(); }
                catch (Il2CppException error) when (error.Message.Contains("NullReferenceException"))
                {
                    reproduced = true;
                }
                Check(reproduced, "Refresh nativo sem ButtonCoreManager");
                log.LogInfo("NullReferenceException reproduzida no Refresh nativo em original com CoreGameManager presente e ButtonCoreManager ausente.");
            }
            var buttons = root.AddComponent(Il2CppType.Of<ButtonCoreManager>()).Cast<ButtonCoreManager>();
            ButtonCoreManager.Instance = buttons;
            buttons.ButtonsDB = Enumerable.Range(0, 8).Select(_ => new ButtonCoreManager.ButtonSpriteMap
            {
                SpriteMap = Enumerable.Repeat(native, 32).ToArray()
            }).ToArray();
            button.Refresh();
            Check(button.sprite.sprite == native, "Refresh nativo com dependências configuradas");
            var replacement = PromptGlyphs.FitWorld(PromptGlyphs.Get(new PromptBinding(PromptDevice.Keyboard, "F", "f")), native);
            Check(Mathf.Approximately(replacement.bounds.size.y, native.bounds.size.y)
                && Vector2.Distance(replacement.pivot / replacement.rect.size, native.pivot / native.rect.size) < 0.01f,
                "altura e pivô do sprite de mundo");
            button.sprite.sprite = replacement;
            Check(PromptPatches.ApplyGlyph(button, native, null, button.SpriteSet) == native,
                "glifo nativo restaurado quando a resolução falha");
            var restored = false;
            try
            {
                PromptPatches.ApplyGlyph(button, native, replacement, sprite =>
                {
                    button.sprite.sprite = sprite;
                    throw new InvalidOperationException("falha injetada no setter");
                });
            }
            catch (InvalidOperationException error) when (error.Message == "falha injetada no setter")
            {
                restored = button.sprite.sprite == native;
            }
            Check(restored, "glifo nativo restaurado após escrita parcial");
            log.LogInfo("Refresh com dependências aprovado. Altura, pivô e restauração após falha de resolução e escrita aprovados.");
        }
        finally
        {
            UnityEngine.Object.Destroy(holder);
        }
    }

    private static void CheckAdditionalDevice(string layout, string path, string jump, string interact,
        uint format, int size, int jumpBit, int interactBit)
    {
        var profile = new Profile { Jump = new[] { $"{path}/{jump}" }, Interact = new[] { $"{path}/{interact}" } };
        var gamepad = layout == "Gamepad";
        var map = new InputManager.ActionMap(InputManager.CreateMapJson(profile, gamepad));
        var device = InputSystem.AddDevice(layout, $"WCOTest{layout}");
        var user = InputUser.PerformPairingWithDevice(device);
        try
        {
            map.SetDevices(user.pairedDevices, gamepad);
            Check(map.Available, $"bindings de {layout}");
            CheckGlyph(map.Jump, gamepad, gamepad ? PromptDevice.Gamepad : PromptDevice.Mouse, jump);
            SendState(device, format, size, new[] { jumpBit });
            Check(map.Jump.WasPressedThisFrame() && !map.Interact.IsPressed(), $"Jump com {layout}");
            SendState(device, format, size, Array.Empty<int>());
            SendState(device, format, size, new[] { interactBit });
            Check(map.Interact.WasPressedThisFrame() && !map.Jump.IsPressed(), $"Interact com {layout}");
        }
        finally
        {
            map.Dispose();
            user.UnpairDevicesAndRemoveUser();
            InputSystem.RemoveDevice(device);
        }
    }

    private static void CheckSpellPrompt(ManualLogSource log)
    {
        var names = new[] { 4, 2, 1, 9 }.Select(value => BsInputManager.GetButtonName((BsInputManager.Button)value));
        log.LogInfo($"Ações nativas dos slots esquerda/superior/direita e voo: {string.Join(", ", names)}.");
        var profile = new Profile
        {
            Jump = new[] { "<Keyboard>/enter", "<Mouse>/leftButton" }
        };
        var map = new InputManager.ActionMap(InputManager.CreateMapJson(profile, gamepad: false));
        var keyboard = InputSystem.AddDevice("Keyboard", "WCOTestSpellKeyboard");
        var mouse = InputSystem.AddDevice("Mouse", "WCOTestSpellMouse");
        var user = InputUser.PerformPairingWithDevice(keyboard);
        user = InputUser.PerformPairingWithDevice(mouse, user);
        var root = new GameObject("WCOTestGlyph");
        root.SetActive(false);
        try
        {
            map.SetDevices(user.pairedDevices, gamepad: false);
            var binding = PromptBinding.Select(map.Jump, gamepad: false, preferMouse: true);
            Check(binding is { Device: PromptDevice.Mouse, ControlName: "leftButton" },
                "preferência pelo clique realmente associado à ação");
            var sprite = PromptGlyphs.Get(binding.Value);
            var renderer = root.AddComponent(Il2CppType.Of<SpriteRenderer>()).Cast<SpriteRenderer>();
            var button = root.AddComponent(Il2CppType.Of<ButtonManager>()).Cast<ButtonManager>();
            button.sprite = renderer;
            button.SpriteSet(sprite);
            Check(renderer.sprite == sprite, "sprite aplicado pelo renderer nativo do jogo");
        }
        finally
        {
            UnityEngine.Object.Destroy(root);
            map.Dispose();
            user.UnpairDevicesAndRemoveUser();
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
        }
    }

    private static void CheckGlyph(InputAction action, bool gamepad, PromptDevice device, string controlName)
    {
        var binding = PromptBinding.Select(action, gamepad, preferMouse: true);
        Check(binding is { } value && value.Device == device && value.ControlName == controlName,
            $"controle resolvido para glifo {device}/{controlName}");
        var sprite = PromptGlyphs.Get(binding.Value);
        Check(sprite != null && sprite.rect.width > 0 && sprite == PromptGlyphs.Get(binding.Value),
            $"sprite gerado e reutilizado: {controlName}");
    }

    private static void Send(InputDevice device, params Key[] keys) =>
        SendState(device, 0x4B455953, 16, keys.Select(key => (int)key).ToArray());

    private static unsafe void SendState(InputDevice device, uint format, int size, int[] bits)
    {
        // Unity 6000.3.18f1 uses a 20-byte InputEvent header and a FourCC at offset 20.
        const int stateOffset = 24;
        Span<byte> packet = stackalloc byte[stateOffset + size];
        packet.Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(packet, 0x53544154); // STAT
        BinaryPrimitives.WriteUInt16LittleEndian(packet[4..], (ushort)packet.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(packet[6..], checked((ushort)device.deviceId));
        BinaryPrimitives.WriteInt64LittleEndian(packet[8..], BitConverter.DoubleToInt64Bits(NativeInputSystem.currentTime));
        BinaryPrimitives.WriteUInt32LittleEndian(packet[20..], format);
        foreach (var bit in bits)
            packet[stateOffset + bit / 8] |= (byte)(1 << (bit % 8));
        fixed (byte* address = packet)
            NativeInputSystem.QueueInputEvent((IntPtr)address);
        InputSystem.Update();
    }

    private static void Check(bool condition, string test)
    {
        if (!condition)
            throw new InvalidOperationException(test);
    }

    private static void VerifyNativeRouting(InputManager.ActionMap map) =>
        WorldActionPatches.VerifyRouting(new InputManager.ActionState(
            map.Jump.WasPressedThisFrame(), map.Jump.IsPressed(),
            map.Interact.WasPressedThisFrame(), map.Interact.IsPressed()));
}
