using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace WinxControlOverhaul;

[BepInPlugin(Id, "Winx Control Overhaul", "0.1.3")]
public sealed class Plugin : BasePlugin
{
    internal const string Id = "winx.control.overhaul";

    public override void Load()
    {
        var harmony = new Harmony(Id);
        try
        {
            var build = Compatibility.Verify();
            var profile = Profile.Load();
            Log.LogInfo($"Build {build} verificada. Perfil {profile.Mode}.");
            if (profile.Probe)
                InfrastructureProbe.Install(harmony, Log);
            if (profile.InteractionDiagnostics || Environment.GetCommandLineArgs().Contains("-wco-interaction-diagnostics"))
                InteractionTrace.Install(Log, profile.Mode);
            if (profile.Split)
            {
                WorldActionPatches.Install(harmony, profile, Log);
                PromptPatches.Install(Log, profile.Probe);
            }
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Log.LogError($"Mod desativado: {error}");
        }
    }
}

internal static class InfrastructureProbe
{
    private static ManualLogSource log;
    private static bool observed;

    public static void Install(Harmony harmony, ManualLogSource logger)
    {
        log = logger;
        var game = Assembly.Load("Assembly-CSharp");
        var update = AccessTools.DeclaredMethod(game.GetType("SteamManager", throwOnError: true), "Awake")
            ?? throw new MissingMethodException("SteamManager.Awake");
        harmony.Patch(update, prefix: new HarmonyMethod(typeof(InfrastructureProbe), nameof(Observe)),
            finalizer: new HarmonyMethod(typeof(InfrastructureProbe), nameof(ObserveExit)));
        logger.LogInfo("Sonda instalada em SteamManager.Awake.");
    }

    private static void Observe(out bool __state)
    {
        __state = !observed;
        if (observed)
            return;

        observed = true;
        log!.LogInfo("Sonda executada pelo jogo: SteamManager.Awake.");
        if (Environment.GetCommandLineArgs().Contains("-wco-input-self-test")
            && UnityEngine.Application.companyName == "WCO Sandbox Lab!")
        {
            try
            {
                InputSelfTest.Run(log);
            }
            catch (Exception error)
            {
                log.LogError($"Teste de entrada falhou: {error}");
            }
        }
    }

    private static void ObserveExit(bool __state)
    {
        if (__state)
            log.LogInfo("Finalizador executado pelo jogo: SteamManager.Awake.");
    }
}



