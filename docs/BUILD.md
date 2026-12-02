# Build / Compilação

Use Windows x64 and an SDK capable of building `net6.0`, such as the .NET 6 SDK. Prepare a local copy of the compatible Steam installation with the exact BepInEx archive documented in [THIRD-PARTY.md](THIRD-PARTY.md). Start the game through Steam once to generate `BepInEx/interop`, then close it. Keep all generated references local.

Use o Windows x64 com um SDK que compile `net6.0`, como o .NET 6. Gere `BepInEx/interop` iniciando sua própria instalação Steam com a versão indicada do carregador. Feche o jogo e passe a pasta real como `GameRoot`. Mantenha as referências geradas fora do repositório.

```powershell
$game = Read-Host 'Steam game directory'
dotnet build src/WinxControlOverhaul.csproj -c Release "-p:GameRoot=$game" -p:DebugType=None -p:DebugSymbols=false -p:Deterministic=true -o out
```

The published 0.1.3 candidate uses the campaign-validated Release DLL. `tools/SanitizeCodeView.cjs` rewrites only the local CodeView PDB path, verifies that all other bytes match and writes a separate file. It requires Node.js for preparation only. The installer needs neither the SDK nor Node.js. Keep PDBs and intermediates out of public assets. A local rebuild can have a different checksum.

O candidato público deriva do DLL validado. O script de preparação reescreve apenas o caminho do PDB em CodeView e verifica que os outros bytes são idênticos. Node.js é necessário apenas para essa preparação. Uma compilação local pode produzir outro hash.

For future builds, the project maps its source directory with `PathMap`; the command above also suppresses PDBs and their CodeView paths at compilation. For repeatable output, use the same SDK, exact source revision, matching locally generated references, and the same build arguments. A minimal SDK 8 test built in two different directories produced identical DLLs with no PDB or CodeView record. The validated 0.1.3 game plugin was not rebuilt.

Em compilações futuras, use o mapeamento `PathMap` do projeto e as opções de Release acima para suprimir o PDB e o caminho CodeView. Fixe SDK, revisão, referências locais e argumentos para reproduzir a saída. Uma amostra mínima com SDK 8 foi compilada em dois diretórios e gerou DLLs idênticos sem PDB nem CodeView. O plugin validado da 0.1.3 foi reaproveitado.

`tools/Pack.ps1` builds the standalone installer with the Windows .NET Framework compiler and creates the manifest and ZIP SHA-256. Use its optional `-TestedInstaller` argument to retain the exact executable used for pre-release validation. Archive the source from the reviewed Git tag. The end user needs no compiler, PowerShell script execution, or Node.js.
