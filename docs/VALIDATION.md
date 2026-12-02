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

The table above records the previous PowerShell candidate. The current `Install.bat` launches a compiled .NET Framework executable. The results below apply to the current public package.

A tabela acima registra o candidato anterior em PowerShell. O `Install.bat` atual abre um executável .NET Framework. Os resultados abaixo são do pacote público atual.

## Final installer and public binary / Instalador final e DLL público

| Scenario / Cenário | Evidence / Evidência |
|---|---|
| BAT on the test Windows host | Ran from Command Prompt with scripted responses, directly from an extracted ZIP in an independent folder with spaces, accents and shell metacharacters. Windows PowerShell was Restricted. / BAT executado pelo Prompt com respostas automatizadas, sem alterar a política Restricted. |
| Cold BepInEx download | Actual HTTPS download into an empty state directory. The SHA-256 matched the pinned official archive. / Download real em estado vazio e SHA-256 fixado conferido. |
| Clean install, split and uninstall | Secondary library fixture with the three verified game files, a Steam manifest and a synthetic save. Both loader and plugin installed, split enabled, then owned files removed. Original file and save sentinel hashes matched. / Instalação e remoção completas no cenário simulado, com hashes originais inalterados. |
| Real Steam installation | The final executable autodetected Steam, updated the registered installation, kept the existing split configuration and wrote a verified backup. Steam launched build 27062186 and BepInEx loaded the exact public DLL, registering 18 readers and recognizing keyboard/mouse. / Atualização e inicialização reais na Steam com o DLL público. |
| Real game-open guard and integrity | A running real WCMQ blocked an attempted fixture install. On the official installation all ten recorded original files, saves and the existing JSON matched their pre-test hashes. / Abertura real bloqueou instalação no cenário simulado. Originais, saves e JSON reais conferiram. |
| Build privacy | The public 0.1.3 artifact retains the validated DLL bytes outside the CodeView PDB-path field. A separate minimal sample built reproducibly with PDB output disabled. / Somente o caminho CodeView foi alterado no DLL público. O procedimento sem PDB passou em amostra separada. |

Pending for this installer: testing a second physical Windows PC and running the public DLL in campaign. Campaign checks include split controls, interaction glyphs, and the spell HUD. No campaign save was opened for this validation. Previously passing legacy-installer edge cases are historical evidence, separate from tests of the current executable. / Pendem teste em outro PC físico, controles e prompts em campanha com o DLL público e os cenários adicionais da ferramenta anterior que ainda não foram exercitados no executável atual.
