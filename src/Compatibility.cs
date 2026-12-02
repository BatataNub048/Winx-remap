using System.Security.Cryptography;
using System.Text.Json;
using BepInEx;

namespace WinxControlOverhaul;

internal static class Compatibility
{
    public static string Verify()
    {
        using var resource = typeof(Compatibility).Assembly.GetManifestResourceStream("WinxControlOverhaul.compatibility.json")
            ?? throw new InvalidOperationException("Lista de builds ausente.");
        using var manifest = JsonDocument.Parse(resource);
        var actual = new Dictionary<string, string>(StringComparer.Ordinal);
        using var sha = SHA256.Create();
        foreach (var build in manifest.RootElement.GetProperty("builds").EnumerateObject())
        {
            var match = true;
            foreach (var file in build.Value.EnumerateObject())
            {
                if (!actual.TryGetValue(file.Name, out var hash))
                {
                    using var input = File.OpenRead(Path.Combine(Paths.GameRootPath, file.Name));
                    hash = Convert.ToHexString(sha.ComputeHash(input));
                    actual.Add(file.Name, hash);
                }
                match &= hash == file.Value.GetString();
            }
            if (match)
                return build.Name;
        }
        throw new InvalidOperationException("Assinatura do jogo desconhecida. Revalide o mod para a build instalada.");
    }
}
