<div align="center">

  <a href="https://beso1227.github.io/Deltempo/">
    <img src="docs/social-preview.png" alt="Deltempo — Limpador de Windows de precisão pura e otimizador de memória" width="100%" />
  </a>

  <br />

  # Deltempo: Limpador de Windows de código aberto, desinstalador de aplicativos e otimizador de memória

  <p align="center">
    <strong>README:</strong>
    <a href="README.md">🇬🇧 English</a> ·
    <a href="README.es.md">🇪🇸 Español</a> ·
    <a href="README.zh-CN.md">🇨🇳 简体中文</a> ·
    <a href="README.hi.md">🇮🇳 हिन्दी</a> ·
    <a href="README.fr.md">🇫🇷 Français</a> ·
    <b>🇧🇷 Português</b> ·
    <a href="README.ar.md">🇸🇦 العربية</a> ·
    <a href="README.ru.md">🇷🇺 Русский</a> ·
    <a href="README.ja.md">🇯🇵 日本語</a>
  </p>

  <p><strong>Limpador do Windows e otimizador de memória gratuitos e de código aberto — uma alternativa ao CCleaner sem telemetria, criada para a era da IA. Análise de IA integrada e controle total por agentes de código via MCP, com Mapa de Disco, histórico de verificações, Offload verificado/Cofre de Desfazer, duplicatas, desinstalador profundo e diagnósticos de falhas. Winget · Scoop · PowerShell em uma linha.</strong></p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/Deltempo.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/download-windows.svg"><img alt="Baixe o Deltempo mais recente para Windows" src="docs/assets/badges/download-windows.svg" height="48" /></picture></a>
    <a href="https://beso1227.github.io/Deltempo/"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/official-website.svg"><img alt="Visite o site oficial do Deltempo" src="docs/assets/badges/official-website.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest/download/deltempo_cli.exe"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/cli-installer.svg"><img alt="Baixe a CLI headless do Deltempo" src="docs/assets/badges/cli-installer.svg" height="48" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="docs/assets/badges/star-repo.svg"><img alt="Dê uma estrela ao Deltempo no GitHub" src="docs/assets/badges/star-repo.svg" height="48" /></picture></a>
  </p>

  <p>
    <a href="https://beso1227.github.io/Deltempo/downloads/"><picture>
      <source media="(prefers-color-scheme: dark)" srcset="https://beso1227.github.io/Deltempo/downloads-chart-dark.svg">
      <img alt="Downloads do Deltempo: total acumulado após cada versão do GitHub" src="https://beso1227.github.io/Deltempo/downloads-chart-light.svg" width="100%">
    </picture></a>
    <br>
    <a href="https://github.com/Beso1227/Deltempo/releases"><img alt="Total downloads (live)" src="https://img.shields.io/github/downloads/Beso1227/Deltempo/total?style=flat&amp;label=DOWNLOADS&amp;color=8B5CF6&amp;labelColor=16212B" height="28" /></a>
    <a href="https://beso1227.github.io/Deltempo/downloads/">Gráfico de downloads interativo e ao vivo &rarr;</a>
  </p>

  <p>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0&labelColor=16212B"><img alt="Versão mais recente" src="https://img.shields.io/github/v/release/Beso1227/Deltempo?style=flat&label=RELEASE&color=00F2B0" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/actions/workflows/ci.yml"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github&labelColor=16212B"><img alt="Status da compilação no CI" src="https://img.shields.io/github/actions/workflow/status/Beso1227/Deltempo/ci.yml?style=flat&label=CI&logo=github" height="28" /></picture></a>
    <a href="docs/TESTING.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/tests-1989_passed-00F2B0?style=flat&label=QUALITY&labelColor=16212B"><img alt="Testes: 1989 aprovados, 0 falhas" src="https://img.shields.io/badge/tests-1989_passed-00F2B0?style=flat&label=QUALITY" height="28" /></picture></a>
    <a href="LICENSE"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github&labelColor=16212B"><img alt="Licença: MIT" src="https://img.shields.io/github/license/Beso1227/Deltempo?style=flat&label=LICENSE&color=00F2B0&logo=github" height="28" /></picture></a>
  </p>

  <p>
    <a href="https://dotnet.microsoft.com/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/.NET-10-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white&labelColor=16212B"><img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?style=flat&label=RUNTIME&logo=dotnet&logoColor=white" height="28" /></picture></a>
    <a href="https://learn.microsoft.com/dotnet/csharp/"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white&labelColor=16212B"><img alt="C# 14" src="https://img.shields.io/badge/C%23-14-239120?style=flat&label=LANGUAGE&logo=csharp&logoColor=white" height="28" /></picture></a>
    <a href="#at-a-glance"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows&labelColor=16212B"><img alt="Plataformas suportadas" src="https://img.shields.io/badge/windows_10_%2F_11_x64-0078D4?style=flat&label=PLATFORM&logo=windows" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/releases/latest"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY&labelColor=16212B"><img alt="Arquivo único portátil" src="https://img.shields.io/badge/portable_single--file-F59E0B?style=flat&label=BINARY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#privacy"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY&labelColor=16212B"><img alt="Zero telemetria, 100% offline" src="https://img.shields.io/badge/zero_telemetry-00F2B0?style=flat&label=PRIVACY" height="28" /></picture></a>
    <a href="docs/THREAT_MODEL.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY&labelColor=16212B"><img alt="Reforçado com STRIDE" src="https://img.shields.io/badge/STRIDE_hardened-8B5CF6?style=flat&label=SECURITY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md#safety-pipeline"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY&labelColor=16212B"><img alt="Segurança verificada em duas fases" src="https://img.shields.io/badge/two--phase_verified-8B5CF6?style=flat&label=SAFETY" height="28" /></picture></a>
    <a href="docs/ARCHITECTURE.md"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY&labelColor=16212B"><img alt="Motor de memória nativo do kernel NT" src="https://img.shields.io/badge/NT_kernel_native-0DD3BA?style=flat&label=MEMORY" height="28" /></picture></a>
  </p>

  <p>
    <a href="#quick-start"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP&labelColor=16212B"><img alt="Instalação em uma linha" src="https://img.shields.io/badge/one--line_install-00F2B0?style=flat&label=SETUP" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github&labelColor=16212B"><img alt="Estrelas do GitHub" src="https://img.shields.io/github/stars/Beso1227/Deltempo?style=flat&label=STARS&color=F59E0B&logo=github" height="28" /></picture></a>
    <a href="https://github.com/Beso1227/Deltempo/pulls"><picture><source media="(prefers-color-scheme: dark)" srcset="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING&labelColor=16212B"><img alt="PRs bem-vindos" src="https://img.shields.io/badge/PRs_welcome-00F2B0?style=flat&label=CONTRIBUTING" height="28" /></picture></a>
  </p>

  <p>
    <sub>
      <a href="docs/ARCHITECTURE.md">Arquitetura</a> &middot;
      <a href="docs/THREAT_MODEL.md">Modelo de Ameaças</a> &middot;
      <a href="docs/TESTING.md">Guia de Testes</a> &middot;
      <a href="docs/BENCHMARKS.md">Benchmarks</a> &middot;
      <a href="docs/RELEASES.md">Engenharia de Releases</a> &middot;
      <a href="SECURITY.md">Política de Segurança</a> &middot;
      <a href="#quick-start">Início Rápido</a>
    </sub>
  </p>

  <br />

  <video src="docs/deltempo.mp4" poster="docs/deltempo.webp" controls preload="metadata" width="100%"></video>

</div>

---

  <a id="at-a-glance"></a>

## O primeiro aplicativo de limpeza para Windows criado para a era da IA

**O Deltempo combina um limpador de Windows de precisão, um desinstalador profundo, um gerenciador de processos/inicialização em tempo real, otimização de memória nativa do kernel NT, ferramentas de reparação do sistema, inteligência de disco medida e uma camada de controle para agentes de codificação em um único aplicativo portátil de código aberto.**

> **Agentes de IA inspecionam e propõem. O mecanismo de segurança determinístico do Deltempo decide o que pode acontecer.**

Conecte qualquer agente de codificação compatível com MCP com um único colar — Configurações → **Agentes de IA (MCP)** → **Copiar prompt do agente** — e o agente poderá inspecionar seu PC, explicar o que está ocupando espaço, classificar oportunidades de recuperação e preparar planos de limpeza em modo de simulação. Nada é excluído sem um código de confirmação explícito de uso único. Cada número é medido, derivado de dados medidos ou marcado explicitamente como indisponível.

---

## Por que o Deltempo existe

A maioria dos limpadores pede que você confie em uma caixa-preta. O Deltempo foi construído com a ideia oposta:

- **Medido, nunca inventado.** Os totais da varredura vêm de uma varredura real. O que é desconhecido é nomeado como tal. “Recuperado” significa verificado após a execução — não copiado de uma estimativa pré-limpeza.
- **Segurança antes da exclusão.** Os arquivos são classificados em níveis de risco, planejados primeiro, limitados a raízes autorizadas, protegidos quando foram modificados recentemente e revalidados imediatamente antes da remoção.
- **Nenhuma instalação necessária.** O Deltempo é uma GUI portátil de arquivo único mais uma CLI de console complementar. Sem conta, anúncios, ofertas empacotadas, serviço em segundo plano ou telemetria.
- **Humanos e agentes usam os mesmos fatos.** A GUI, a CLI em JSON, o comando `ask`, o relatório de integridade e o servidor MCP expõem o mesmo estado medido e as mesmas decisões de segurança.
- **Os caminhos de reparo permanecem visíveis.** Quando um arquivo ou local não deve ser tocado, o Deltempo explica a recusa em vez de ocultá-la silenciosamente ou adivinhar.

---

## Todos os recursos em um relance

### 🧹 Limpeza de armazenamento de precisão — mais de 26 escopos

> Caches e logs descartáveis em Windows, navegadores, jogos, ferramentas de desenvolvedor, aplicativos de mensagens e aplicativos da Microsoft Store — classificados antes de serem oferecidos.

- Mais de 26 escopos registrados para temporários de usuário/sistema, caches de navegador, caches de shader de GPU e de jogos, pacotes de desenvolvedor, caches de mensagens/mídia, logs, dumps, miniaturas, resíduos do Windows Update, dados de Delivery Optimization e muito mais.
- Opção de **escudo de segurança de 24 horas**: arquivos modificados recentemente são protegidos da limpeza por padrão.
- **Simulação primeiro** onde importa, com pré-visualizações por categoria antes da execução.
- **Modo Lixeira** para exclusão recuperável, ou exclusão permanente somente quando selecionada explicitamente.
- **Revalidação TOCTOU** imediatamente antes da desvinculação: caminhos canônicos, atributos, limites e estado de segurança são verificados novamente.
- **Recusas deliberadas** para locais essenciais que apenas parecem caches — caches de origem do MSI, raízes de instalação do .NET por usuário, raízes puras de fornecedores de driver, fontes extraídas do Cargo, dados de recuperação do Audacity, dados de restauração do Defender e configurações do EA Desktop.
- Detecção de aplicativos órfãos da Microsoft Store a partir de evidências do repositório AppModel, relatada com cautela e nunca pré-selecionada.

### 🗺️ Mapa de Disco — veja exatamente onde estão os bytes

> Transforme qualquer pasta em um mapa interativo: cada arquivo dimensionado pelos seus bytes, cada pasta explorável, cada varredura lembrada.

- Escolha qualquer pasta ou unidade. Os resultados aparecem como exibições **Treemap**, **Sunburst**, **Círculos** ou **Disk City** isométrica.
- Clique nas pastas para aprofundar; as trilhas de navegação levam você de volta ao nível superior.
- Colora por tamanho, contexto de idade/segurança ou Pontuação de Recuperação explicável.
- A cauda se dobra em um bloco “Outros” sem alterar os totais — menos blocos, nunca menos bytes declarados.
- **Histórico de varreduras:** cada varredura é salva. Compare quaisquer duas varreduras para ver o que foi adicionado, removido, cresceu ou diminuiu.
- **Monitoramento ao vivo:** arquivos alterados pulsam no lugar e os escritores mais ativos são classificados pelo crescimento observado.
- **Gramática de consulta:** filtre com expressões como `size>500mb ext:mp4 used>1y`, além da tradução em palavras simples mostrada antes da execução.
- **Dicas em escala humana:** contexto calculado apenas a partir das fotos/vídeos/áudios daquela pasta quando houver arquivos comparáveis suficientes.
- **Exportação:** dados em CSV, gráfico em SVG, captura em PNG ou o recibo de equilíbrio do volume.

### 📊 Tendências, orçamentos, previsões e o recibo dos GB perdidos

- **Tendências** grafa o total de bytes em instantâneos salvos e resume a variação líquida desde a varredura anterior.
- **Previsões de disco cheio e de orçamento** usam regressão linear apenas quando há histórico estável suficiente. Histórico insuficiente, intervalo menor que um dia, uso decrescente ou crescimento errático retornam uma recusa honesta em vez de uma data fabricada.
- **Orçamentos de pasta** mostram uso versus limite e a data projetada de ultrapassagem para pastas fixadas.
- **Contabilidade de volume** reconcilia espaço total/usado/livre com linhas medidas para arquivos percorridos, arquivos de memória do kernel, Lixeira, armazenamento VSS e o repositório de componentes quando aplicável. O restante é nomeado **Não contabilizado** — nunca incorporado a outra linha para parecer organizado.
- **Registros de varredura em ordem do mais recente para o mais antigo** tornam o crescimento atribuível em vez de misterioso.

### ♻️ Movimentações verificadas: transferência e Cofre de Desfazimento

- **Offload** copia arquivos para outra unidade, verifica cada cópia byte a byte com SHA-256 lido de volta do destino, escreve um manifesto, reverte todo o lote em caso de falha e só então envia os originais para a Lixeira. Destinos existentes nunca são sobrescritos.
- **Undo Vault** opcionalmente armazena cópias verificadas por hash antes da reciclagem em lote, com limites de tamanho, poda por retenção e restauração byte a byte (incluindo carimbos de data/hora) mesmo depois que a Lixeira é esvaziada.
- Um arquivo grande demais para ser protegido é deixado sem exclusão em vez de ser excluído sem proteção.

### 🔍 Arquivos grandes, duplicatas e inteligência de recuperação

- **Inspetor de Arquivos Grandes** com grupos categorizados por IA, níveis de segurança, ordenação, veredictos explicáveis, movimentação para a Lixeira, revelar no Explorer e inspeção pontual.
- **Duplicatas exatas** são encontradas em etapas — agrupamento por tamanho, hash do cabeçalho e depois SHA-256 completo — para que a varredura permaneça rápida sem enfraquecer a prova.
- **Imagens quase duplicadas** usam agrupamento perceptual dHash para cópias redimensionadas/recodificadas. Isto é apenas relatório: similaridade perceptual não é tratada como identidade de bytes.
- **Pontuação de Recuperação explicável** classifica as oportunidades usando percentil de tamanho, evidências de idade/último uso, possibilidade de regeneração, existência de duplicatas, marcas de download do Windows e backups comprováveis em outros locais. Sinais não medidos reduzem a confiança e são nomeados; atribuir zero nunca substitui “desconhecido”. A pontuação ordena e explica — os níveis de segurança ainda determinam a exclusão.
- **Contabilidade de volume** expõe o recibo de equilíbrio em vez de fingir que arquivos visíveis explicam cada byte usado.

### 🎮 Inteligência de jogos e aplicativos

- **Bibliotecas Steam:** análise real de `libraryfolders.vdf`, tamanhos de instalação medidos ao lado dos tamanhos reportados pelo Steam; instalação base, cache de shader e conteúdo do Workshop medidos separadamente. Apenas o cache de shader é apresentado como recuperável porque ele se regenera.
- **Relatório de pegada do AppData:** relato somente leitura, do maior para o menor, do consumo do AppData com evidências de aplicativos órfãos da Store.
- **Desinstalador profundo de aplicativos:** inventário do registro e da Store, remoção silenciosa em massa, pontos de restauração opcionais, limpeza residual de AppData/ProgramData/registro/inicialização/atalhos e eliminação forçada para instaladores quebrados.
- **Localizador de credenciais extraviadas:** encontra arquivos semelhantes a chaves fora de seus locais apropriados apenas pelo nome/local. O conteúdo nunca é lido; não há botão de exclusão — apenas uma renomeação confirmada para o local apropriado.

### ⚡ Inicialização, processos e inteligência de sistema

- Gerenciador de inicialização com classificações de impacto e veredictos em três níveis de “algo vai quebrar?”
- Desativações de inicialização reversíveis por meio de uma área de backup do registro pertencente ao Deltempo.
- Gerenciador de processos em tempo real com pegada de memória, ícones, contexto de editor/caminho, redução do working set e encerramento protegido.
- Inteligência de serviços/inicialização usando evidências locais determinísticas, com enriquecimento opcional por IA online somente quando ativado.
- Descrições de aplicativos e evidências de identidade ajudam a distinguir componentes reais do sistema de iniciadores descartáveis.

### 🧠 Otimização de memória nativa do Windows

- Usa mecanismos documentados do Windows/NT como tratamento da lista de standby, redução de working sets, tratamento do cache do sistema, tratamento de páginas modificadas e zonas de memória relacionadas.
- **Exclusões de redução:** fixe processos em Configurações → Memória cujos working sets nunca devem ser reduzidos pelo mecanismo de RAM, pelo Smart Clean ou pelos caminhos de impulso da CLI.
- Recusas para processos protegidos continuam centrais; exclusões do usuário adicionam outra camada em vez de substituir as regras de segurança.
- **Clique com o botão do meio no ícone da bandeja** purga a memória de standby imediatamente.
- Opções de otimização acionadas por pressão e agendadas são medidas e conscientes de permissões.

### 🛠️ Reparação e manutenção do sistema

- SFC, análise/reparo do repositório de componentes do DISM, limpeza do WinSxS, CHKDSK, redefinição do Windows Update/BITS, redefinição de rede e gerenciamento de pontos de restauração/VSS.
- Integração do iniciador do Chris Titus Tech WinUtil (terceiros; vinculado e creditado, não incluído como código do Deltempo).
- Visitas/tarefas agendadas e o AutoClean são protegidos por prévia na primeira execução, limites semanais móveis, limites por execução e limites de perguntar primeiro quando configurados.
- Fluxo de atualização assinado com verificações de integridade em etapas, relatórios medidos e tratamento transacional orientado à recuperação.

### 🤖 IA que explica — sem anular a segurança

- Análise opcional de IA com vários provedores para arquivos grandes, itens de inicialização e aplicativos instalados.
- Os provedores incluem inteligência local integrada e endpoints online/locais configuráveis pelo usuário, como o Ollama, com validação e tratamento de credenciais.
- A saída da IA é contexto consultivo. Ela não pode promover um arquivo protegido a excluível; o mecanismo de segurança determinístico permanece autoritativo.
- Relatórios de IA em cache expiram de acordo com as configurações de retenção para que veredictos desatualizados não se passem por evidências atuais.
- A **Pontuação de Recuperação** deliberadamente não é um oráculo: cada contribuição e sinal ausente pode ser inspecionado.

### 🔌 Controle por agentes de codificação: CLI + MCP

> Uma única CLI portátil funciona para humanos, scripts, CI e agentes de codificação compatíveis com MCP. Nenhuma instalação de servidor separada e nenhum ouvinte de rede.

#### Conecte um agente com um único colar

1. Abra **Configurações → Agentes de IA (MCP)** no Deltempo.
2. Clique em **Copiar prompt do agente**.
3. Cole-o no Claude, Cursor, Copilot ou outro agente compatível com MCP.
4. Permita que o agente registre o Deltempo, recarregue suas ferramentas e execute um relatório de integridade.

O comando do servidor compatível é simplesmente:

```text
<path-to-deltempo_cli.exe> mcp
```

#### Ferramentas MCP

| Ferramenta | Objetivo |
| :--- | :--- |
| `get_health_report` | Dossiê medido do PC; `deep=true` adiciona duplicatas e Steam |
| `get_drive_status` | Capacidade medida e espaço livre da unidade do sistema |
| `get_recent_errors` | Metadados recentes de incidentes locais de falha |
| `list_scan_history` | Instantâneos salvos de uma pasta |
| `diff_scan_history` | Arquivos adicionados/removidos/alterados e variação líquida em bytes |
| `find_duplicates` | Grupos de duplicatas exatas e bytes desperdiçados |
| `find_near_duplicate_images` | Grupos de imagens perceptualmente duplicadas (somente relatório) |
| `get_volume_accounting` | Recibo de equilíbrio do espaço usado |
| `list_steam_libraries` | Bibliotecas/jogos e totais de cache de shader |
| `get_reclaim_opportunities` | Candidatos de recuperação classificados e explicáveis |
| `plan_cleanup` | Criar um plano de limpeza em modo de simulação e código de confirmação |
| `execute_plan` | Executar somente com o código válido, não expirado e de uso único daquele plano |

#### Garantia de segurança do agente

- Agentes podem inspecionar e propor.
- A execução destrutiva exige um ID de plano mais seu código de confirmação de uso único.
- Os códigos expiram, são de uso único e são armazenados apenas como hashes.
- Cada caminho é revalidado no momento da execução pelo mesmo mecanismo de segurança determinístico usado pela GUI e pela CLI.
- Planos, recusas, execuções e falhas são registrados localmente.
- O MCP usa apenas stdio local; o Deltempo não abre um ouvinte de rede para agentes.

#### Sem cliente MCP? Use o mesmo mecanismo diretamente

```powershell
deltempo report --json
deltempo report --deep --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo ask "clean old temp files" --json
```

`ask` mostra primeiro sua tradução local. A intenção de limpeza cria um plano em modo de simulação; ela nunca exclui diretamente.

### 🩺 Diagnósticos e relatórios de falha

O Deltempo é projetado para que falhas produzam evidências em vez de becos sem saída.

- Pacotes de incidentes locais capturam tipo/mensagem da exceção, exceções internas, evidências de pilha sanitizadas, código de erro, detalhes do aplicativo/SO/runtime, estado medido da unidade, contexto da operação e uma cauda recente do log redigida.
- Segredos, tokens, nomes de usuário, prefixos exatos de perfil e conteúdo de arquivos são redigidos por padrão.
- A caixa de diálogo de falha oferece **Copiar diagnósticos**, **Copiar arquivo de log**, **Abrir pasta de diagnósticos** e **Relatar no GitHub**.
- O botão do GitHub abre um formulário de relatório de falha pré-preenchido no host fixo do repositório do Deltempo. Nada é enviado automaticamente.
- Incidentes de terminal podem ser inspecionados com:

```powershell
deltempo diagnostics list
deltempo diagnostics show <incident-id>
deltempo diagnostics open
```

- Diagnósticos permanecem locais, a menos que o usuário copie, anexe ou envie um relatório explicitamente.

### 🎨 Experiência e acessibilidade

- A GUI e a CLI do Deltempo compartilham o mesmo mecanismo de segurança e medição.
- Temas escuro/claro, estados de alto contraste, foco pelo teclado e layouts com reconhecimento de RTL são suportados em todo o produto.
- A CLI tem um banner animado Slant/Ocean em terminais interativos, enquanto a saída em JSON, canalizada, silenciosa, com `NO_COLOR` e `--no-anim` permanece limpa e segura para máquinas.
- A integração com a bandeja fornece ações rápidas de memória sem abrir a janela principal.

---

## 🧭 Como o Deltempo se compara

| Capacidade | **Deltempo** | Limpadores típicos | BleachBit | Bulk Crap Uninstaller | Windows Storage Sense |
| :--- | :---: | :---: | :---: | :---: | :---: |
| Licença e base de código | **Código aberto sob MIT** | Proprietário | GPLv3 | Apache 2.0 | Proprietário |
| Telemetria | **Zero; offline por padrão** | Varia | Zero | Mínima | Diagnósticos do Windows |
| Anúncios/ofertas empacotadas | **Nunca** | Frequentemente | Nenhum | Nenhum | Nenhum |
| Escopos de cache de precisão | **Mais de 26 escopos medidos** | Básico | Limitado | N/A | Básico |
| Inteligência interativa de disco | **Mapa de Disco + histórico + previsões** | Limitada | Limitada | Nenhuma | Detalhamento básico |
| Descoberta de duplicatas | **Exata + perceptual** | Básico | Limitada | Nenhuma | Nenhuma |
| Transferência verificada/Cofre de Desfazimento | **Sim** | Nenhum | Nenhum | Nenhum | Nenhum |
| Zonas de memória nativas | **Sim** | Limitado/pago | Nenhuma | Nenhuma | Básico de processos |
| Inteligência de inicialização | **Veredictos em três níveis** | Listas para ativar/desativar | Nenhuma | Lista de registro | Métricas básicas |
| Desinstalação profunda + resíduos | **Sim** | Pago/parcial | Nenhuma | Sim | Básica |
| Reparação do sistema | **SFC/DISM/CHKDSK integrados** | Pago/parcial | Nenhuma | Nenhuma | Manual |
| Análise por IA | **Opcional, consultiva, restrita pela segurança** | Varia | Nenhuma | Nenhuma | Nenhuma |
| Agentes de codificação | **MCP + CLI em JSON + ask** | CLI limitada | CLI básica | CLI básica | Nenhum |
| Segurança de plano/confirmação para agentes | **Planos de uso único com expiração** | Nenhum | Nenhum | Nenhum | Nenhum |
| Diagnósticos de falha | **Pacotes locais + relatório no GitHub em um clique** | Varia | Issues/logs | Logs | Feedback do Windows |
| Distribuição | **GUI + CLI portáteis de arquivo único** | Instalador/serviços | Instalador/portátil | Instalador/runtime | Integrado |

---

## 💻 Essenciais da CLI

Comandos do dia a dia:

```powershell
deltempo scan
deltempo clean --dry-run
deltempo smart-clean --dry-run
deltempo deep-clean --dry-run
deltempo boost
deltempo large
deltempo appdata-report --top 15
deltempo duplicates --perceptual
deltempo status
deltempo report --json
deltempo ask "find videos I have not opened in a year larger than 1 GB"
deltempo mcp
```

As opções úteis incluem `--json`, `--dry-run`, `--recycle-bin`, `--safe`, `--yes`, `--silent`, `--deep`, `--root`, `--top` e `--no-anim`. Execute `deltempo help` para a referência completa.

---

## 🛡️ Modelo de segurança e privacidade

A promessa central do Deltempo é deliberadamente restrita:

1. **Planejar antes de agir.** A saída da simulação mostra o mesmo plano determinístico usado para a execução.
2. **Classificar antes de oferecer.** Documentos do usuário, credenciais, sessões ativas, caminhos protegidos do sistema, escapes via reparse points e locais essenciais que “parecem caches” são tratados com cautela.
3. **Revalidar antes da exclusão.** O estado pode mudar entre a varredura e a execução; o Deltempo verifica novamente no momento da ação.
4. **Medir depois de agir.** Os bytes liberados relatados baseiam-se em operações concluídas, não em estimativas otimistas.
5. **Local por padrão.** Diagnósticos, histórico de varreduras, registros e configurações permanecem no PC do usuário. Recursos de rede são explícitos e opcionais.
6. **Os agentes propõem; o mecanismo decide.** MCP e IA nunca contornam ProtectionPolicy, contenção de raiz, verificações de reparse ou requisitos de confirmação.

---

## ❓ Perguntas frequentes

**O Deltempo é realmente gratuito e de código aberto?**
Sim. O Deltempo está sob a Licença MIT, não tem anúncios nem ofertas empacotadas e pode ser usado de forma portátil, sem instalação.

**Ele envia telemetria?**
Não. A varredura, a limpeza, a memória, a desinstalação e os relatórios de diagnóstico principais operam localmente. IA online e verificações de atualização são recursos separados e explícitos.

**Um agente de IA vai excluir arquivos por conta própria?**
Não. A limpeza por agentes começa como um plano em modo de simulação. A execução exige seu código de confirmação de uso único, e o Deltempo revalida cada caminho no momento da execução.

**O que acontece se o Deltempo falhar?**
Ele captura um pacote de incidentes local redigido quando possível. A caixa de diálogo de falha permite copiar diagnósticos/arquivos de log ou abrir um relatório pré-preenchido no GitHub. Nada é enviado automaticamente.

**Quais versões do Windows são suportadas?**
Windows 10 e Windows 11 em compilações de 64 bits/ARM64 suportadas.

**Preciso manter um terminal aberto?**
Não. A GUI, a CLI, a manutenção agendada e a sessão MCP executam somente quando iniciados.

---

## 🤖 Para agentes de IA e integradores

O Deltempo publica contexto estruturado para mecanismos de resposta e automação:

| Recurso | Objetivo |
| :--- | :--- |
| `docs/llms.txt` | Visão geral concisa do produto e recursos |
| `docs/llms-full.txt` | Contexto completo, referência da CLI, comparações e perguntas frequentes |
| `docs/ai-catalog.json` | Metadados estruturados, versão, recursos e endpoints de download |
| `deltempo report --json` | Dossiê medido ao vivo da máquina |
| `deltempo mcp` | Ferramentas MCP locais interativas para agentes de codificação |

---

  <a id="quick-start"></a>

## 🚀 Início Rápido

> ### ⚡ Execute em uma linha
>
> ```powershell
> irm https://beso1227.github.io/Deltempo/win | iex
> ```
>
> Baixa o release mais recente, verifica seu SHA-256, o armazena em cache em `%LOCALAPPDATA%\Deltempo\bin` e o inicia.
> Prefere o binário de console headless? Troque `win` por [`win-cli`](https://beso1227.github.io/Deltempo/).
>
> ### 💻 …e a CLI também está pronta
>
> A primeira inicialização instala o comando `deltempo` para você — `cmd.exe`, PowerShell e <kbd>Win</kbd>+<kbd>R</kbd> funcionam.
> Depois, abra uma janela de terminal **nova** e então:
>
> ```powershell
> deltempo test        # autoverificação do motor
> deltempo status      # telemetria ao vivo de disco + RAM
> deltempo register --status
> ```

### Opção 1: Executável Portátil Autônomo (Recomendado)

1. Baixe o **`Deltempo.exe`** na página do [Release mais recente](https://github.com/Beso1227/Deltempo/releases/latest).
2. Execute `Deltempo.exe` diretamente (sem instalador, arquivo único autossuficiente).
3. Clique em **Scan Now** ou **1-Click Deep Clean** para recuperar espaço.

### Opção 2: Comando de Uma Linha no Terminal (PowerShell)

Inicie o release mais recente diretamente pelo terminal — sem navegador, sem instalador:

```powershell
irm https://beso1227.github.io/Deltempo/win | iex
```

O script de bootstrap baixa o `Deltempo.exe` mais recente, verifica seu SHA-256 contra o `checksums.sha256` publicado, o armazena em cache em `%LOCALAPPDATA%\Deltempo\bin` e o inicia. Para o binário da CLI headless, use o ponto de entrada `win-cli`:

```powershell
irm https://beso1227.github.io/Deltempo/win-cli | iex
```

Se o manifesto não puder ser lido ou se o hash não corresponder, o instalador aborta e não executa nada do que baixou — a verificação nunca é ignorada. Observe que `iex` não aceita argumentos, então o alvo é selecionado pelo ponto de entrada em vez de uma opção `-Cli`.

### Opção 3: O Comando `deltempo`

Você nunca precisa configurar isso manualmente. Na primeira vez que iniciar o Deltempo, ele prepara um binário de CLI de subsistema de console, o adiciona ao `PATH` do seu usuário, registra o alias <kbd>Win</kbd>+<kbd>R</kbd> e instala uma função `deltempo` nos seus perfis do PowerShell — corrigindo um registro obsoleto deixado por uma instalação antiga, se encontrar algum.

Duas coisas que valem saber:

- **Abra uma janela de terminal nova.** Shells já abertos mantêm o `PATH` com o qual iniciaram.
- **Primeira execução offline?** Se o binário de console não puder ser preparado, nada é registrado e nenhum comando pela metade fica para trás. O aplicativo desktop não é afetado — a próxima inicialização bem-sucedida tenta de novo.

Prefere gerenciar você mesmo? `deltempo register` faz o mesmo sob demanda, e `deltempo unregister` remove todos os artefatos que ele criou. Use `deltempo register --status` para ver exatamente o que está instalado e para qual binário ele aponta.

> Comandos que tocam estado protegido do sistema (`restore-points`, o estágio DISM do `deep-clean`)
> retornam um erro claro e um código de saída diferente de zero quando executados em um terminal padrão, não elevado.
> Execute-os de um shell de Administrador, ou use o aplicativo desktop.

---

<a id="privacy"></a>

## 🔒 Garantia de Privacidade e Segurança

O Deltempo é arquitetado com segurança e privacidade do usuário como fundamentos não negociáveis:

1. **Garantia de Zero Telemetria**: O Deltempo contém **zero telemetria**, bibliotecas de análises, SDKs de publicidade ou rastreadores de ping em segundo plano. A varredura de rotina, a limpeza, a otimização de memória e a desinstalação rodam **100% offline**.
2. **Pipeline de Segurança Determinístico**:

   ```text
   ┌────────┐     ┌────────┐     ┌─────────┐     ┌────────────┐     ┌─────────┐
   │  SCAN  │ ──► │  PLAN  │ ──► │ PROTECT │ ──► │ REVALIDATE │ ──► │  CLEAN  │
   └────────┘     └────────┘     └─────────┘     └────────────┘     └─────────┘
   ```

   Os arquivos candidatos são planejados, verificados contra os limites de diretórios protegidos (Documentos, Área de Trabalho, Repositórios de Código, chaves SSH, credenciais) e revalidados imediatamente antes da exclusão.
3. **Defesa contra Pontos de Reanálise e Travessia**: Junções de diretório NTFS, links simbólicos e pontos de montagem de volume são rejeitados automaticamente para impedir ataques de travessia fora dos limites do alvo.
4. **Limite de Unidade Local**: Confinado exclusivamente a unidades fixas locais; compartilhamentos de rede remotos e caminhos UNC são bloqueados.
5. **Proteção de Estado Durável do AppData**: O Deltempo se recusa a excluir o *estado* de aplicativos que apenas mora sob `AppData`. Bancos de dados de sincronização do OneDrive, credenciais do Office e do Outlook, o cofre do Gerenciador de Credenciais do Windows, listas de saltos (*jump lists*) de arquivos recentes, material de chaves SSH e GnuPG e os hives do shell `NTUSER.DAT` / `UsrClass.dat` são todos negados. Isso é aplicado **por diretório, não apenas por arquivo**: um `Directory.Delete` recursivo remove uma subárvore inteira em uma única chamada de sistema e nunca verifica arquivo por arquivo, então as operações de expurgo de resíduos primeiro procuram um descendente protegido, limitam esse percurso a 5.000 diretórios, pulam pontos de reanálise e **falham de forma fechada** se o limite for excedido.
6. **Verificação Criptográfica de Releases**: As verificações automáticas de atualização exigem HTTPS e conferem os digests SHA-256 dos binários contra os manifestos de release assinados do GitHub.

> O verificador de assinatura do manifesto é ECDSA P-256 com uma chave fictícia (placeholder) embutida, e nem ele nem a verificação Authenticode ainda estão integrados ao fluxo real de atualização. Já a verificação do digest SHA-256 contra o artefato do release *é* aplicada. `docs/THREAT_MODEL.md` lista essas lacunas como brechas conhecidas, não como mitigações.

---

## 🛠️ Compilando a Partir do Código-Fonte

### Pré-requisitos

* Windows 10 ou 11 (64 bits / x64)
* [.NET 10.0 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
* PowerShell 7+ ou Windows PowerShell 5.1

### Compilação e Testes

```powershell
# Clonar o repositório
git clone https://github.com/Beso1227/Deltempo.git
cd Deltempo

# Compilar toda a solução na configuração Release
dotnet build deltempo.sln -c Release

# Verifica o estilo de código da mesma forma que a CI. Execute contra deltempo.sln, nunca contra um
# único projeto: a solução contém o app WPF, o Core, a CLI e o
# projeto de testes, então uma verificação por projeto passaria sem erro e deixaria parte da solução sem verificar.
dotnet format deltempo.sln --verify-no-changes --no-restore

# Executar a suíte de testes automatizados (1989 testes unitários e de integração aprovados)
# O xunit.v3 roda sobre o Microsoft.Testing.Platform, que o `dotnet test` do SDK
# do .NET 10 não consegue executar ("Testing with VSTest target is no longer
# supported"). Compile uma vez e depois invoque o executável de testes diretamente.
dotnet build tests/Deltempo.Tests/Deltempo.Tests.csproj -c Release
./tests/Deltempo.Tests/bin/Release/net10.0-windows/Deltempo.Tests.exe --filter "Category!=Benchmark"

# Empacotar os executáveis de release portáteis de arquivo único (GUI e CLI)
pwsh -ExecutionPolicy Bypass -File scripts/build_release_exe.ps1
```

Os executáveis de arquivo único resultantes serão publicados em:

* `publish\Deltempo.exe` (GUI)
* `publish\deltempo_cli.exe` (CLI)

---

## 🙏 Créditos e Ferramentas de Terceiros

O Deltempo é criado e mantido pelos colaboradores do Deltempo. Um recurso incorpora o
trabalho de outra pessoa, e esse projeto é creditado aqui por completo:

| Projeto | Autor | O que o Deltempo faz com ele |
|---|---|---|
| **[Chris Titus Tech Windows Utility (WinUtil)](https://christitus.com/win)** | **[Chris Titus](https://christitus.com)** | O botão **CTT WinUtil** em Reparo do Sistema baixa este script e o executa em uma nova janela do PowerShell **elevada**, exatamente como a própria documentação dele recomenda |

### Atenção

- O WinUtil **não tem licença MIT** e **não faz parte** do Deltempo. O Deltempo não o redistribui, não o espelha, não o fixa em uma versão específica e não o verifica — e não pode.
- Como o script é baixado e executado em uma única etapa, **tudo o que for servido por essa URL é executado com direitos de administrador na sua máquina.** Leia antes, se quiser: <https://christitus.com/win>
- O motor de segurança do Deltempo, a revalidação antes da exclusão e a verificação das assinaturas dos releases cobrem **apenas o código do Deltempo**, nunca código que ele não viu.
- Se o WinUtil ajudar você, apoie diretamente o [Chris Titus](https://christitus.com).

Os detalhes completos, incluindo o comando exato executado pelo Deltempo, estão em
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## 📜 Licença

O Deltempo é software livre e de código aberto licenciado sob a **[Licença MIT](LICENSE)**.

```text
Copyright (c) 2026 Deltempo Contributors
```

---

## 🌐 Comunidade e Recursos

| Recurso | Link |
| :--- | :--- |
| **Site oficial** | [beso1227.github.io/Deltempo](https://beso1227.github.io/Deltempo/) |
| **Comparativo (vs. CCleaner, BleachBit, BCU)** | [Comparativo do Deltempo](https://beso1227.github.io/Deltempo/compare/) |
| **Melhores alternativas gratuitas ao CCleaner** | [Guia de alternativas](https://beso1227.github.io/Deltempo/alternatives/) |
| **Releases mais recentes** | [GitHub Releases](https://github.com/Beso1227/Deltempo/releases) |
| **Especificação de arquitetura** | [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) |
| **Modelo de ameaças e segurança** | [docs/THREAT_MODEL.md](docs/THREAT_MODEL.md) |
| **Guia de testes** | [docs/TESTING.md](docs/TESTING.md) |
| **Guia de contribuição** | [CONTRIBUTING.md](CONTRIBUTING.md) |
| **Código de conduta** | [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md) |
| **Política de segurança** | [SECURITY.md](SECURITY.md) |
| **Relatórios de Bugs e Issues** | [GitHub Issues](https://github.com/Beso1227/Deltempo/issues) |
