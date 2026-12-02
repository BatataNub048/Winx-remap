# Dependencies and license proposal / Dependências e proposta de licença

The installer ZIP contains the Winx Control Overhaul plugin and project files. On installation it obtains the original upstream Windows x64 BepInEx IL2CPP archive over HTTPS and verifies SHA-256 `5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4`. No upstream runtime DLLs or game files are included in this ZIP. The unmodified loader is installed as separate files. The links below provide upstream source and license terms.

O ZIP contém o plugin e arquivos do projeto. Na instalação, obtém o ZIP oficial Windows x64 por HTTPS e verifica o SHA-256 acima. O carregador é instalado sem alterações em arquivos separados. O ZIP do mod exclui os binários do carregador e do jogo. Os links seguintes apontam para o código e os termos aplicáveis.

| Dependency | Pinned upstream source | License notice |
|---|---|---|
| BepInEx 6.0.0-be.793 | [Source at dbc82f0](https://github.com/BepInEx/BepInEx/tree/dbc82f05b8ea34833de5b6a723eb60dd8398e0b1), [official downloads](https://builds.bepinex.dev/projects/bepinex_be) | [LGPL 2.1](licenses/BepInEx.txt) |
| HarmonyX 2.10.2 | [Source](https://github.com/BepInEx/HarmonyX/tree/v2.10.2) | [MIT](licenses/HarmonyX.txt) |
| Il2CppInterop 1.5.3 | [Source](https://github.com/BepInEx/Il2CppInterop/tree/v1.5.3) | [LGPL 3 and its incorporated GPL terms](licenses/Il2CppInterop.txt) |

Other components of the official upstream archive, including its bundled runtime and Doorstop, remain subject to their upstream terms. Build references to Unity and the game come from the user's own local installation. Rendering uses Windows and locally generated sprites. The distribution includes no font files, game assets or game-generated assemblies.

Os demais componentes do ZIP oficial, incluindo o runtime e o Doorstop, seguem os seus próprios termos. As referências Unity e do jogo são locais. Os glifos são gerados em execução usando o Windows, sem distribuição de fontes ou assets do jogo.

The project notices acknowledge the LGPL libraries used at runtime, preserve upstream notices and keep the library files separate and replaceable. The project adds no terms restricting debugging modifications to those libraries. A future release bundling upstream binaries would need its own notice and corresponding-source review under the exact license of each bundled component. The standalone installer uses the system .NET Framework and ships no Microsoft runtime. / O instalador usa o .NET Framework do sistema. Os avisos das bibliotecas LGPL são preservados, e os arquivos permanecem separados e substituíveis. Uma eventual redistribuição de binários de terceiros exigiria nova revisão dos avisos e das obrigações de código-fonte.

## Recommendation pending approval / Recomendação pendente

**MIT for the project's own code, scripts and documentation**. It permits modification and redistribution with attribution. The runtime references separately replaceable libraries, and the package preserves their independent notices and upstream source links. MIT would apply only to project-owned material. Approval from the maintainer and inclusion of the agreed license text are required before public release. These notices do not grant a project license.

**MIT para o código, os scripts e a documentação próprios do projeto**. Permite modificação e redistribuição com atribuição. As bibliotecas permanecem separadas e substituíveis, com os avisos e links de código-fonte próprios. A adoção e o texto final dependem de aprovação antes da publicação.
