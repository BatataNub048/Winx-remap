using System.Text.Json;
using BepInEx;

namespace WinxControlOverhaul;

internal sealed class Profile
{
    public string Mode { get; init; } = "original";
    public bool Probe { get; init; }
    public bool InteractionDiagnostics { get; init; }
    public string[] Jump { get; init; } = new[] { "<Keyboard>/space" };
    public string[] Interact { get; init; } = new[] { "<Keyboard>/f" };
    public string FlightKeyWhenFReserved { get; init; } = "<Keyboard>/g";
    public bool Split => Mode == "split";
    public bool ReservesFlightKey => Jump.Concat(Interact).Contains("<Keyboard>/f", StringComparer.OrdinalIgnoreCase);

    public static Profile Load()
    {
        var path = Path.Combine(Paths.ConfigPath, "WinxControlOverhaul.json");
        if (!File.Exists(path))
            return new Profile();

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        var profile = new Profile
        {
            Mode = root.TryGetProperty("profile", out var mode) ? mode.GetString() ?? "" : "original",
            Probe = root.TryGetProperty("probe", out var probe) && probe.GetBoolean(),
            InteractionDiagnostics = root.TryGetProperty("interactionDiagnostics", out var trace) && trace.GetBoolean(),
            Jump = ReadBindings(root, "jump", "<Keyboard>/space"),
            Interact = ReadBindings(root, "interact", "<Keyboard>/f"),
            FlightKeyWhenFReserved = root.TryGetProperty("flightKeyWhenFReserved", out var flightKey)
                ? flightKey.GetString() ?? "" : "<Keyboard>/g"
        };
        if (profile.Mode is not ("original" or "split"))
            throw new InvalidDataException("Perfil desconhecido. Use original ou split.");
        if (profile.Jump.Intersect(profile.Interact, StringComparer.OrdinalIgnoreCase).Any())
            throw new InvalidDataException("Jump e Interact têm um binding idêntico.");
        if (profile.Split && profile.ReservesFlightKey &&
            (!profile.FlightKeyWhenFReserved.StartsWith("<Keyboard>/", StringComparison.OrdinalIgnoreCase)
            || profile.FlightKeyWhenFReserved.Length <= "<Keyboard>/".Length
            || profile.Jump.Concat(profile.Interact)
                .Contains(profile.FlightKeyWhenFReserved, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("Escolha uma tecla de voo diferente dos bindings de Jump e Interact.");
        return profile;
    }

    private static string[] ReadBindings(JsonElement root, string name, string fallback)
    {
        if (!root.TryGetProperty(name, out var bindings))
            return new[] { fallback };

        var paths = bindings.EnumerateArray().Select(item => item.GetString() ?? "").ToArray();
        if (paths.Length == 0 || paths.Any(path => !path.StartsWith('<') || !path.Contains(">/")))
            throw new InvalidDataException($"Bindings inválidos em {name}.");
        return paths;
    }
}

