using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal sealed class WinxSetup
{
    private const string Plugin = "BepInEx/plugins/WinxControlOverhaul.dll";
    private const string Profile = "BepInEx/config/WinxControlOverhaul.json";
    private const string LoaderSha = "5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4";
    private const string LoaderUrl = "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip";
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static readonly string Package = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly StringComparison IgnoreCase = StringComparison.OrdinalIgnoreCase;
    private readonly Dictionary<string, object> compatibility = Read(Path.Combine(Package, "compatibility.json"));
    private readonly string root, stateDir, stateFile, pendingFile;

    private WinxSetup(string game, string state)
    {
        root = Path.GetFullPath(game).TrimEnd(Path.DirectorySeparatorChar);
        stateDir = Path.GetFullPath(state).TrimEnd(Path.DirectorySeparatorChar);
        if (stateDir.Equals(root, IgnoreCase) || stateDir.StartsWith(root + "\\", IgnoreCase))
            throw new IOException("O estado precisa ficar fora do jogo / State must be outside the game folder.");
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("Pasta do jogo inválida / Invalid game folder.");
        stateFile = Path.Combine(stateDir, "install.json");
        pendingFile = Path.Combine(stateDir, "pending-setup.json");
    }

    private static int Main(string[] args)
    {
        try
        {
            var command = args.Length == 0 ? "menu" : args[0];
            var game = Option(args, "--game") ?? FindGame();
            if (command == "menu")
            {
                if (game != null)
                {
                    Console.WriteLine("Steam: " + game);
                    Console.Write("Enter = usar / use, M = selecionar pasta / choose folder: ");
                    if (string.Equals(Console.ReadLine(), "m", IgnoreCase)) game = null;
                }
                if (game == null)
                {
                    Console.Write("Pasta de WCMQ.exe / Folder containing WCMQ.exe: ");
                    game = (Console.ReadLine() ?? "").Trim().Trim('"');
                }
            }
            if (string.IsNullOrWhiteSpace(game)) throw new IOException("Jogo Steam não localizado / Steam game not found.");
            var setup = new WinxSetup(game, Option(args, "--state") ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinxControlOverhaulSteam"));
            if (command == "menu") setup.Menu();
            else setup.Run(command, Option(args, "--profile") == "original" ? "original" : "split");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static string Option(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private void Menu()
    {
        var commands = new[] { "", "install", "split", "original", "status", "logs", "uninstall", "", "reset" };
        while (true)
        {
            Console.WriteLine("\n1 Instalar ou atualizar / Install or update\n2 Ativar split / Use split\n3 Perfil original / Original controls\n" +
                "4 Verificar / Verify\n5 Coletar logs / Collect logs\n6 Desinstalar / Uninstall\n7 Sair / Exit\n8 Restaurar padrão / Reset defaults");
            var answer = Console.ReadLine();
            if (answer == null || answer == "7") return;
            int index;
            if (!int.TryParse(answer, out index) || index < 1 || index >= commands.Length) continue;
            try
            {
                var profile = "split";
                if (index == 1 || index == 8)
                {
                    Console.Write("Enter = split (recomendado / recommended), O = original: ");
                    if (string.Equals(Console.ReadLine(), "o", IgnoreCase)) profile = "original";
                }
                if (index == 6)
                {
                    Console.Write("Remover / Remove? [S/Y]: ");
                    var confirm = (Console.ReadLine() ?? "").ToUpperInvariant();
                    if (confirm != "S" && confirm != "Y") continue;
                }
                Run(commands[index], profile);
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); }
        }
    }

    private void Run(string command, string profile)
    {
        Directory.CreateDirectory(stateDir);
        using (File.Open(Path.Combine(stateDir, "manager.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            if (File.Exists(Path.Combine(stateDir, "pending.json")))
                throw new IOException("Recupere a operação anterior com WinxSteam.ps1 / Recover the previous operation with WinxSteam.ps1.");
            Recover();
            var state = ReadState();
            switch (command)
            {
                case "status":
                    Console.WriteLine("Steam build " + VerifyGame());
                    Console.WriteLine(state == null ? "Sem instalação gerenciada / No managed installation." :
                        "SHA-256 " + Hash(GamePath(Plugin)));
                    if (state != null && Hash(GamePath(Plugin)) != Files(state)[Plugin].ToString())
                        throw new IOException("DLL divergente / Installed DLL checksum mismatch.");
                    break;
                case "logs": ExportLogs(); break;
                case "install":
                    Closed();
                    if (state == null) Install(profile); else Update(state);
                    break;
                case "split":
                case "original":
                case "reset":
                    Closed();
                    if (state == null) throw new IOException("Instale o mod primeiro / Install the mod first.");
                    if (command != "original")
                    {
                        VerifyGame();
                        if (Hash(GamePath(Plugin)) != Files(state)[Plugin].ToString())
                            throw new IOException("SHA-256 do DLL divergente / DLL checksum mismatch.");
                    }
                    string config = GamePath(Profile);
                    if (command == "reset" && File.Exists(config))
                        File.Copy(config, Path.Combine(stateDir, "profile-" + Guid.NewGuid().ToString("N") + ".json"));
                    var settings = command == "reset" || !File.Exists(config) ? DefaultProfile(profile) : Read(config);
                    if (command != "reset") settings["profile"] = command;
                    Write(config, settings);
                    Console.WriteLine("Perfil / Profile: " + settings["profile"]);
                    break;
                case "uninstall":
                    Closed();
                    if (state != null) Uninstall(state);
                    break;
                default: throw new ArgumentException("Opção inválida / Invalid command.");
            }
        }
    }

    private string VerifyGame()
    {
        var apps = Directory.GetParent(root).Parent.FullName;
        var manifest = File.ReadAllText(Path.Combine(apps, "appmanifest_" + compatibility["appId"] + ".acf"));
        var build = Field(manifest, "buildid");
        if (Field(manifest, "appid") != compatibility["appId"].ToString() ||
            build != compatibility["publicSteamBuild"].ToString())
            throw new IOException("Build Steam incompatível / Unsupported Steam build: " + build);
        foreach (var entry in Map(Map(compatibility["builds"])[build]))
            if (Hash(GamePath(entry.Key)) != entry.Value.ToString())
                throw new IOException("Arquivo original divergente / Original file mismatch: " + entry.Key);
        return build;
    }

    private static Dictionary<string, object> DefaultProfile(string profile)
    {
        var settings = Read(Path.Combine(Package, "config", "WinxControlOverhaul.json"));
        settings["profile"] = profile;
        return settings;
    }

    private void Install(string profile)
    {
        var build = VerifyGame();
        var plugin = VerifiedPlugin();
        var markers = LoaderMarkers().ToList();
        bool shared = markers.Contains("BepInEx", StringComparer.OrdinalIgnoreCase);
        if (markers.Any(x => !shared || !LoaderPath(x) && !x.Equals("BepInEx", IgnoreCase) && !x.Equals("dotnet", IgnoreCase)))
            throw new IOException("Componentes conflitantes / Conflicting components: " + string.Join(", ", markers));
        var zip = GetLoader();
        var inputs = new Dictionary<string, Action<string>>();
        using (var archive = ZipFile.OpenRead(zip))
        {
            foreach (var entry in archive.Entries.Where(e => e.Name.Length != 0 && e.FullName != "changelog.txt"))
            {
                string relative = entry.FullName;
                if (!LoaderPath(relative)) throw new IOException("Entrada inesperada / Unexpected loader entry: " + relative);
                if (shared)
                {
                    using (var stream = entry.Open())
                        if (Hash(GamePath(relative)) != Hash(stream))
                            throw new IOException("BepInEx existente difere / Existing loader differs: " + relative);
                }
                else inputs.Add(relative, target => entry.ExtractToFile(target));
            }
            inputs.Add(Profile, target => File.WriteAllText(target, Json.Serialize(DefaultProfile(profile))));
            inputs.Add(Plugin, target => File.Copy(plugin, target));
            CommitInstall(build, shared, inputs);
        }
    }

    private void CommitInstall(string build, bool shared, Dictionary<string, Action<string>> inputs)
    {
        var staging = Path.Combine(stateDir, "stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var state = NewState(build, shared);
            var files = Files(state);
            var staged = new Dictionary<string, string>();
            var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in inputs)
            {
                string destination = GamePath(item.Key);
                if (Exists(destination) || Exists(destination + ".wco-setup"))
                    throw new IOException("Destino ocupado / Destination already exists: " + item.Key);
                for (var dir = Path.GetDirectoryName(destination); !Directory.Exists(dir); dir = Path.GetDirectoryName(dir))
                    directories.Add(Relative(dir));
                var temporary = Path.Combine(staging, staged.Count.ToString());
                item.Value(temporary);
                staged.Add(item.Key, temporary);
                files.Add(item.Key, Hash(temporary));
            }
            var journal = new Dictionary<string, object>(state) { { "operation", "install" }, { "directories", directories.ToArray() } };
            Write(pendingFile, journal);
            Closed();
            foreach (var item in staged)
                StageCopy(item.Value, GamePath(item.Key), false);
            Write(stateFile, state);
            File.Delete(pendingFile);
            Console.WriteLine("Instalado / Installed. Perfil / Profile: " + Read(GamePath(Profile))["profile"]);
        }
        catch { Recover(); throw; }
        finally
        {
            foreach (var file in Directory.GetFiles(staging)) File.Delete(file);
            Directory.Delete(staging);
        }
    }

    private void Update(Dictionary<string, object> state)
    {
        var build = VerifyGame();
        string input = VerifiedPlugin(), target = GamePath(Plugin);
        string prior = Hash(target), next = Hash(input);
        if (prior != Files(state)[Plugin].ToString()) throw new IOException("DLL instalado foi alterado / Installed DLL changed.");
        if (prior == next) { Console.WriteLine("Já atualizado / Already up to date."); return; }
        string backup = Backup(prior);
        if (!File.Exists(backup)) File.Copy(target, backup);
        if (Hash(backup) != prior || Exists(target + ".wco-setup")) throw new IOException("Backup ou estágio inválido / Invalid backup or stage.");
        Write(pendingFile, new { root = root, operation = "update", previous = prior, next = next });
        try
        {
            Closed();
            StageCopy(input, target, true);
            Files(state)[Plugin] = next;
            state["build"] = build;
            Write(stateFile, state);
            File.Delete(pendingFile);
            Console.WriteLine("Atualizado / Updated. Perfil preservado / Profile preserved.");
        }
        catch { Recover(); throw; }
    }

    private void Recover()
    {
        if (!File.Exists(pendingFile)) return;
        Closed();
        var journal = Read(pendingFile);
        if (!root.Equals(journal["root"].ToString(), IgnoreCase))
            throw new IOException("Recuperação pertence a outra pasta / Recovery belongs to another folder.");
        var state = ReadState();
        switch (journal["operation"].ToString())
        {
            case "install":
                if (state == null)
                {
                    var files = Files(journal);
                    foreach (var entry in files)
                        if (File.Exists(Owned(entry.Key)) && Hash(Owned(entry.Key)) != entry.Value.ToString())
                            throw new IOException("Arquivo alterado após interrupção / Interrupted file changed.");
                    foreach (var item in files.Keys)
                    {
                        DeleteFile(Owned(item));
                        DeleteFile(Owned(item) + ".wco-setup");
                    }
                    foreach (var relative in ((object[])journal["directories"]).Select(x => x.ToString()).OrderByDescending(x => x.Length))
                        DeleteEmpty(ManagedDirectory(relative));
                }
                break;
            case "update":
                var plugin = GamePath(Plugin);
                var current = Hash(plugin);
                var expected = Files(state)[Plugin].ToString();
                if (current != expected)
                {
                    string prior = journal["previous"].ToString(), next = journal["next"].ToString();
                    if (current != next || expected != prior || Hash(Backup(prior)) != prior)
                        throw new IOException("Recuperação não pôde confirmar integridade / Recovery could not verify integrity.");
                    DeleteFile(plugin + ".wco-setup");
                    StageCopy(Backup(prior), plugin, true);
                }
                DeleteFile(plugin + ".wco-setup");
                break;
            default: throw new IOException("Operação de recuperação desconhecida / Unknown recovery operation.");
        }
        File.Delete(pendingFile);
        Console.WriteLine("Recuperado / Recovered.");
    }

    private void Uninstall(Dictionary<string, object> state)
    {
        var files = Files(state);
        if (File.Exists(GamePath(Plugin)) && Hash(GamePath(Plugin)) != files[Plugin].ToString())
            throw new IOException("DLL instalado foi alterado / Installed DLL changed.");
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool shared = state.ContainsKey("sharedLoader") && Convert.ToBoolean(state["sharedLoader"]);
        var managed = ScanManaged().ToList();
        shared = shared || LoaderMarkers().Any(x => !LoaderPath(x) && !x.Equals("BepInEx", IgnoreCase) && !x.Equals("dotnet", IgnoreCase)) ||
            managed.Any(x => !files.ContainsKey(x) && !Generated(x)) ||
            files.Any(x => x.Key != Profile && File.Exists(Owned(x.Key)) && Hash(Owned(x.Key)) != x.Value.ToString());
        IEnumerable<string> remove = shared ? new[] { Plugin, Profile } : files.Keys.Concat(managed.Where(Generated)).Distinct();
        foreach (var relative in remove)
        {
            string path = GamePath(relative);
            DeleteFile(path);
            for (var dir = Path.GetDirectoryName(path); !dir.Equals(root, IgnoreCase); dir = Path.GetDirectoryName(dir))
                directories.Add(dir);
        }
        if (!shared)
            foreach (var dir in directories.OrderByDescending(x => x.Length)) DeleteEmpty(dir);
        File.Delete(stateFile);
        Console.WriteLine(shared ? "Mod removido. Carregador preservado / Mod removed. Loader preserved." :
            "Mod e carregador exclusivo removidos / Mod and owned loader removed.");
    }

    private IEnumerable<string> ScanManaged()
    {
        foreach (var prefix in new[] { "BepInEx", "dotnet" })
            foreach (var path in Scan(GamePath(prefix))) yield return Relative(path);
    }

    private static IEnumerable<string> Scan(string path)
    {
        if (!Directory.Exists(path)) yield break;
        foreach (var entry in Directory.EnumerateFileSystemEntries(path))
        {
            RejectLink(entry);
            if (Directory.Exists(entry))
                foreach (var nested in Scan(entry)) yield return nested;
            else yield return entry;
        }
    }

    private static bool Generated(string relative)
    {
        return Regex.IsMatch(relative, @"^BepInEx/(?:interop/|unity-libs/|cache/|config/BepInEx\.cfg$|(?:ErrorLog|LogOutput)\.log$)", RegexOptions.IgnoreCase);
    }

    private IEnumerable<string> LoaderMarkers()
    {
        var markers = new HashSet<string>(new[] { "BepInEx", "dotnet", "winhttp.dll", ".doorstop_version", "doorstop_config.ini",
            "version.dll", "dxgi.dll", "dinput8.dll", "winmm.dll", "d3d11.dll", "d3d12.dll", "xinput1_3.dll", "xinput1_4.dll",
            "dsound.dll", "MelonLoader", "Mods", "Plugins", "UserData", "ReShade.ini", "reshade-shaders", "steam_appid.txt" },
            StringComparer.OrdinalIgnoreCase);
        return Directory.EnumerateFileSystemEntries(root).Select(Path.GetFileName)
            .Where(x => markers.Contains(x) || Regex.IsMatch(x, @"\.(asi|addon|addon64)$", RegexOptions.IgnoreCase));
    }

    private static bool LoaderPath(string relative)
    {
        return Regex.IsMatch(relative, @"^(BepInEx/|dotnet/|winhttp\.dll$|\.doorstop_version$|doorstop_config\.ini$)", RegexOptions.IgnoreCase);
    }

    private string GetLoader()
    {
        var cached = Path.Combine(stateDir, "BepInEx-be.793-x64.zip");
        if (!File.Exists(cached))
        {
            Console.WriteLine("Baixando / Downloading official BepInEx be.793...");
            var pending = cached + "." + Guid.NewGuid().ToString("N") + ".download";
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                using (var client = new WebClient()) client.DownloadFile(LoaderUrl, pending);
                if (Hash(pending) != LoaderSha) throw new IOException("SHA-256 do download divergente / Download checksum mismatch.");
                File.Move(pending, cached);
            }
            finally { DeleteFile(pending); }
        }
        if (Hash(cached) != LoaderSha) throw new IOException("SHA-256 do BepInEx divergente / Loader checksum mismatch.");
        Console.WriteLine("BepInEx SHA-256 " + LoaderSha);
        return cached;
    }

    private static string VerifiedPlugin()
    {
        var dll = Path.Combine(Package, "payload", "WinxControlOverhaul.dll");
        var expected = File.ReadAllText(Path.ChangeExtension(dll, ".sha256")).Trim();
        if (Hash(dll) != expected) throw new IOException("SHA-256 do plugin divergente / Plugin checksum mismatch.");
        return dll;
    }

    private void ExportLogs()
    {
        var target = Path.Combine(stateDir, "diagnostics", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        foreach (var name in new[] { "LogOutput.log", "ErrorLog.log" })
        {
            var source = GamePath("BepInEx/" + name);
            if (!File.Exists(source)) continue;
            using (var input = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(input))
            {
                var text = reader.ReadToEnd();
                foreach (var path in new[] { root, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
                    if (path.Length != 0) text = Regex.Replace(text, Regex.Escape(path), "[LocalPath]", RegexOptions.IgnoreCase);
                File.WriteAllText(Path.Combine(target, name), Regex.Replace(text, @"\b7656119\d{10}\b", "[SteamID]"));
            }
        }
        Console.WriteLine("Revise antes de compartilhar / Review before sharing: " + target);
    }

    private static string FindGame()
    {
        var clients = new[] {
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
        };
        foreach (var client in clients.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct())
        {
            var libraries = new List<string> { client };
            var vdf = Path.Combine(client, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match match in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\"));
            foreach (var library in libraries)
            {
                var apps = Path.Combine(library, "steamapps");
                var manifest = Path.Combine(apps, "appmanifest_5189950.acf");
                if (!File.Exists(manifest)) continue;
                var directory = Field(File.ReadAllText(manifest), "installdir");
                if (directory.Length == 0 || directory == "." || directory == ".." ||
                    directory.IndexOfAny(new[] { '/', '\\', ':' }) >= 0) continue;
                string game = Path.Combine(apps, "common", directory);
                if (File.Exists(Path.Combine(game, "WCMQ.exe"))) return game;
            }
        }
        return null;
    }

    private static string Field(string manifest, string name)
    {
        return Regex.Match(manifest, "\"" + name + "\"\\s+\"([^\"]+)\"").Groups[1].Value;
    }
    private Dictionary<string, object> NewState(string build, bool shared)
    {
        return new Dictionary<string, object> { { "appId", compatibility["appId"] }, { "root", root },
            { "build", build }, { "sharedLoader", shared }, { "files", new Dictionary<string, object>() } };
    }
    private Dictionary<string, object> ReadState()
    {
        if (!File.Exists(stateFile)) return null;
        var state = Read(stateFile);
        if (!root.Equals(state["root"].ToString(), IgnoreCase) || !Equals(state["appId"], compatibility["appId"]))
            throw new IOException("Registro pertence a outra instalação / State belongs to a different installation.");
        foreach (var path in Files(state).Keys) Owned(path);
        return state;
    }
    private string Owned(string relative)
    {
        if (relative != Plugin && relative != Profile && !LoaderPath(relative))
            throw new IOException("Arquivo fora do manifesto / File outside ownership manifest: " + relative);
        return GamePath(relative);
    }
    private string ManagedDirectory(string relative)
    {
        if (relative != "dotnet" && relative != "BepInEx" && !LoaderPath(relative))
            throw new IOException("Pasta inesperada / Unexpected directory: " + relative);
        return GamePath(relative);
    }
    private string GamePath(string relative)
    {
        if (relative.IndexOfAny(new[] { '\\', ':' }) >= 0 || relative.Split('/').Any(x => x.Length == 0 || x == "." || x == ".." || x.EndsWith(".") || x.EndsWith(" ")))
            throw new IOException("Caminho inválido / Invalid path: " + relative);
        var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', '\\')));
        if (!path.StartsWith(root + "\\", IgnoreCase)) throw new IOException("Caminho fora do jogo / Path outside game.");
        for (var part = path; part.Length >= root.Length; part = Path.GetDirectoryName(part)) RejectLink(part);
        return path;
    }
    private string Relative(string path) { return path.Substring(root.Length + 1).Replace('\\', '/'); }
    private string Backup(string sha)
    {
        if (!Regex.IsMatch(sha, "^[0-9A-F]{64}$")) throw new IOException("SHA-256 inválido / Invalid checksum.");
        return Path.Combine(stateDir, "previous-" + sha + ".dll");
    }
    private static void RejectLink(string path)
    {
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Link detectado / Reparse point found: " + path);
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
    }
    private static bool Exists(string path) { return File.Exists(path) || Directory.Exists(path); }
    private static void Closed()
    {
        if (Process.GetProcessesByName("WCMQ").Length != 0)
            throw new IOException("Feche Moonlight Quest / Close Moonlight Quest first.");
    }
    private static void DeleteFile(string path) { if (File.Exists(path)) File.Delete(path); }
    private static void DeleteEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any()) Directory.Delete(path);
    }
    private static void StageCopy(string source, string target, bool replace)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        var temporary = target + ".wco-setup";
        RejectLink(temporary);
        File.Copy(source, temporary);
        if (replace) File.Replace(temporary, target, null);
        else File.Move(temporary, target);
    }
    private static string Hash(string path) { using (var stream = File.OpenRead(path)) return Hash(stream); }
    private static string Hash(Stream stream)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }
    private static Dictionary<string, object> Read(string path) { return Map(Json.DeserializeObject(File.ReadAllText(path))); }
    private static Dictionary<string, object> Map(object value) { return (Dictionary<string, object>)value; }
    private static Dictionary<string, object> Files(Dictionary<string, object> record) { return Map(record["files"]); }
    private static void Write(string path, object value)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, Json.Serialize(value) + Environment.NewLine);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally { DeleteFile(temporary); }
    }
}
