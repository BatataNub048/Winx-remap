# Build / Compilação

Use Windows x64 and an SDK capable of building `net6.0`, such as the .NET 6 SDK. Prepare a local copy of the compatible Steam installation with the exact BepInEx archive documented in [THIRD-PARTY.md](THIRD-PARTY.md). Start the game through Steam once to generate `BepInEx/interop`, then close it. Keep all generated references local.

Use o Windows x64 com um SDK que compile `net6.0`, como o .NET 6. Gere `BepInEx/interop` iniciando sua própria instalação Steam com a versão indicada do carregador. Feche o jogo e passe a pasta real como `GameRoot`. Mantenha as referências geradas fora do repositório.

```powershell
$game = Read-Host 'Steam game directory'
dotnet build src/WinxControlOverhaul.csproj -c Release "-p:GameRoot=$game" -o out
```

The published 0.1.3 candidate uses the campaign-validated Release DLL. `tools/SanitizeCodeView.cjs` rewrites only the local CodeView PDB path, verifies that all other bytes match and writes a separate file. It requires Node.js for preparation only. The installer needs neither the SDK nor Node.js. Keep PDBs and intermediates out of public assets. A local rebuild can have a different checksum.

O candidato público deriva do DLL validado. O script de preparação reescreve apenas o caminho do PDB em CodeView e verifica que os outros bytes são idênticos. Node.js é necessário apenas para essa preparação. Uma compilação local pode produzir outro hash.
