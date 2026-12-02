# Winx Control Overhaul

[Read in English](README.md)

Mod comunitário não oficial para **Winx Club – Moonlight Quest**, sem associação com os desenvolvedores ou a publicadora do jogo.

A versão **0.1.3** é compatível com a edição Steam para Windows x64, App ID **5189950**, build **27062186** (Unity 6000.3.18f1, IL2CPP). Novas builds precisam de validação.

| Perfil | Controles |
|---|---|
| Split (recomendado) | Espaço pula, F interage, G decola ou pousa e o clique esquerdo conjura a bola de fogo. Os prompts de interação e a HUD de magias acompanham as atribuições ativas. |
| Original | Usa os comandos nativos do jogo. |

## Instalação, atualização e remoção

1. Baixe o ZIP e o SHA-256 na página de [Releases do GitHub](https://github.com/BatataNub048/Winx-remap/releases). Confira o ZIP com `certutil -hashfile "Winx Control Overhaul - 0.1.3.zip" SHA256` e compare com o hash publicado.
2. Feche o jogo, extraia o ZIP inteiro e abra **Install.bat**. Confirme a pasta detectada ou selecione a pasta do `WCMQ.exe` em `steamapps/common` na biblioteca Steam.
3. Escolha **1** para instalar ou atualizar. Quando necessário, o instalador baixa a versão oficial fixada do carregador. O primeiro download requer internet. É possível fornecer o ZIP oficial correspondente por `-LoaderZip` ao chamar o script diretamente.
4. Inicie o jogo pela Steam. Use **2** ou **3** para trocar de perfil, **4** para verificar a build e o DLL, **5** para coletar diagnóstico e **6** para desinstalar com o jogo fechado.

O BAT usa o Windows PowerShell 5.1 e respeita a política de execução do sistema. Em modo Restricted, ou quando o Windows exige assinatura, o script sem assinatura pode ser bloqueado. Use um ambiente autorizado a executá-lo. O instalador usa as permissões normais da biblioteca Steam.

## Configuração

Com o jogo fechado, edite `BepInEx/config/WinxControlOverhaul.json`. As opções são `profile` (`split` ou `original`), `jump` e `interact` (listas de caminhos Unity Input System como `<Keyboard>/space`), e `flightKeyWhenFReserved` (tecla de voo quando o perfil split reserva F). Pulo e interação precisam de caminhos distintos. Para personalizar um controle, configure as duas ações. A opção **8** guarda uma cópia do JSON e restaura o padrão. `interactionDiagnostics` vem desativado. Deixe `probe` no padrão.

## Compatibilidade e suporte

O instalador reutiliza um BepInEx preexistente se os arquivos necessários coincidirem com os da versão fixada. Arquivos compartilhados e outros mods são preservados. Proxies desconhecidos, carregadores modificados e builds do jogo sem validação interrompem a operação com uma mensagem. Se a instalação ou atualização for interrompida, o instalador recupera a operação na próxima execução com o jogo fechado. Arquivos originais do jogo e saves ficam fora do manifesto.

O responsável pelo projeto confirmou as correções da 0.1.3 em campanha. O laboratório cobriu o bloqueio por missão, a separação das teclas e a restauração de glifos. Consulte [a matriz de validação](docs/VALIDATION.md) para ver o alcance da distribuição e os casos pendentes.

Use [GitHub Issues](https://github.com/BatataNub048/Winx-remap/issues) para relatar problemas ou enviar sugestões. Informe build, perfil, dispositivo, cena, passos e resultados esperado e observado. Revise os logs antes de compartilhá-los. A [compilação](docs/BUILD.md) e os [avisos de dependências](docs/THIRD-PARTY.md) estão documentados separadamente.
