# Validation / Validação

- Campaign (project owner): 0.1.3 fixes confirmed on Steam build 27062186.
- Isolated Unity tests: mission denial, glyph dimensions and pivot, fallback after a partial renderer write, and distinct flight/fireball inputs. The virtual controller test covered the west button.
- The public installer receives its own filesystem and package tests. The published binary is derived from the validated DLL by changing only its CodeView PDB path. The open game is never used as an installation test target.

O responsável pelo projeto confirmou as correções jogando na build 27062186. Os testes isolados exercitaram o aviso de missão, dimensões e pivô do glifo, restauração após falha de escrita, separação de voo e magia e o botão oeste em um controle virtual. Consulte o relatório de distribuição para cenários do instalador.

## Distribution tests / Testes da distribuição

| Scenario / Cenário | Result / Resultado |
|---|---|
| ZIP extracted to a path with spaces, accents, brackets, ampersand and exclamation mark | Internal manifest matched. / Manifesto interno conferiu. |
| Clean installation in a simulated secondary Steam library on another drive | Installed with the exact pinned loader ZIP and the package DLL. / Instalação concluída com os ZIPs fixados. |
| Profiles, defaults, manual path and support export | Split, Original, Reset, Status and Logs completed under Windows PowerShell 5.1. |
| Update from 0.1.2 | Updated DLL verified. Prior DLL and JSON preserved. / DLL antigo e JSON preservados. |
| Interrupted install and update | Simulated journals recovered successfully. / Recuperação dos registros de interrupção simulados. |
| Invalid build, checksum, missing or corrupt loader, process open | Refusal before installation. The process case used a harmless surrogate. / Recusa antes de instalar. O teste de processo usou um substituto inofensivo. |
| Clean uninstall, reinstall using preexisting loader, removal with another mod | Passed with a synthetic third-party marker. / Passou com um arquivo de terceiro simulado. |
| Game files and saves | All three protected game binaries in the fixture retained the original hashes. The synthetic save sentinel remained identical. / Os três arquivos originais da cópia e o save simulado mantiveram os hashes. |
| Public DLL startup | BepInEx loaded 0.1.3 in the isolated Unity lab and registered 18 readers. / O DLL público carregou no laboratório isolado. |

The installer logic ran in Windows PowerShell 5.1 from the extracted files via a test harness. The direct BAT route was blocked by the machine's Restricted policy. Full double-click installation on a different physical PC, live game-open refusal, first-run network download through the installer and campaign with the public DLL are pending. The official loader endpoint responded over HTTPS. The tests used a local copy of its pinned archive.

A lógica do instalador rodou em Windows PowerShell 5.1 por uma sonda, usando os arquivos extraídos. A execução direta do BAT foi bloqueada pela política Restricted. Permanecem pendentes o duplo clique em outro PC físico, a recusa com o jogo real em execução, o primeiro download de ponta a ponta pelo instalador e a campanha com o DLL público. O endpoint oficial respondeu por HTTPS e os testes usaram uma cópia local do ZIP fixado.
