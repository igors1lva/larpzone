# <img src="launcher/zone_icon.png" width="72" align="absmiddle" /> ZONE

**ZONE** é um emulador / camada de compatibilidade standalone para Windows x64 feito em cima da base **Larp**, para **Xbox Series S**, com foco dedicado em:
- **GPU:** **AMD Radeon RX 6600 (8 GB VRAM, RDNA 2)**
- **CPU:** **AMD Zen 3 ou superior (`-Ctarget-cpu=znver3`)**, otimizado para processadores **6 núcleos / 12 threads (Ryzen 5 5500)**
- **Memória RAM:** **32 GB** (padrão) ou **16 GB RAM** (selecionável no `ZONE_Launcher.exe`)

> **Atenção sobre compatibilidade de CPU:** os binários oficiais desta release são compilados com **`-Ctarget-cpu=znver3` + `Fat-LTO` + `codegen-units = 1` + `LLVM PGO v2`**, exigindo **AMD Zen 3 ou superior** (ou CPU com suporte equivalente). Para CPUs mais antigas/Intel, compile localmente com `-Ctarget-cpu=x86-64-v3`.

> **AVISO IMPORTANTE:** Este repositório **não contém e não disponibiliza arquivos de jogos, código de jogos, assets, saves, caches de shaders ou binários proprietários de terceiros** (como DLLs de Intel XeSS, AMD FSR ou NVIDIA DLSS/Streamline). Você deve fornecer sua própria cópia autorizada do título de Xbox Series S e os runtimes compatíveis. Este projeto é independente das desenvolvedoras e publicadoras dos jogos.

---

## Hardware de referência e foco do projeto

- **GPU alvo:** AMD Radeon **RX 6600 (8 GB VRAM, RDNA 2)** — compatível com Direct3D 12 Enhanced Barriers, Shader Model 6.6 e DXR.
- **CPU alvo:** **AMD Zen 3 ou superior** (referência: **Ryzen 5 5500, 6c/12t**), compilado com `-Ctarget-cpu=znver3`.
- **Memória RAM:** 32 GB (padrão) ou **16 GB RAM** — ambos suportados diretamente na **mesma release** através da chave `MEMORY ALLOCATION` (`16GB RAM` / `32GB RAM`) no **`ZONE_Launcher.exe`**.
- **Perfil de console:** **Xbox Series S (`--console series-s`)** para manter o orçamento de texturas/geometria dentro dos 8 GB da RX 6600.

---

## Release Unificada (`16 GB` e `32 GB RAM`)

| Perfil no Launcher | Foco de Hardware | O que é aplicado automaticamente |
|---|---|---|
| **`32GB RAM` (Padrão)** | **RX 6600 8 GB** + R5 5500 + **32 GB RAM** | `stream_budget = 2720` MB e retenção padrão de pipelines/preload em RAM para menor micro-stutter. |
| **`16GB RAM`** | **RX 6600 8 GB** + **16 GB RAM** | Ativa `LARP_KEEP_DRAWN_PIPELINES=0`, `LARP_KEEP_WORLD_LOAD=0` e `stream_budget = 2630` MB — reduz em **~1,5 a 3,5 GB** o uso de RAM/commit do Windows (mantenha o arquivo de paginação ativo em SSD). |

---

## Relatório Técnico de Desempenho (Dados Reais)

Medição real em sessão pós-reboot (**~12 min in-world**, `n=142` amostras) na configuração de referência (**RX 6600 8 GB + Ryzen 5 5500 Zen 3 + 32 GB RAM**, `--console series-s`, `1080p`, **`FSR balanced` + `XeSS FG 2x`**, `draw_scale = 70%`, `stream_budget = 2800` MB):

| Métrica | Mínimo (`min`) | `p10` | Mediana (`med`) | `p90` | Máximo (`max`) |
|---|---:|---:|---:|---:|---:|
| **FPS Nativo (`Title FPS`)** | `19.2 FPS` | `25.0 FPS` | **`29.5 FPS`** | `30.0 FPS` | `30.1 FPS` |
| **FPS com Frame Gen (`XeSS FG 2x`)** | `38.6 FPS` | `49.9 FPS` | **`58.8 FPS`** | `60.0 FPS` | `60.4 FPS` |
| **P99 Frametime** | `33.8 ms` | `33.9 ms` | **`39.7 ms`** | `54.2 ms` | `126.0 ms` |
| **`PREP_MS` (CPU)** | `0.4 ms` | `1.7 ms` | **`2.9 ms`** | `5.2 ms` | `7.3 ms` |

- **Por faixa de draws:**
  - `1000–4999` draws (`n=86`): **`30.0 FPS`** med | `PREP = 2.4 ms` | `P99 = 34.1 ms`
  - `5000–6999` draws (`n=40`): **`26.9 FPS`** med | `PREP = 3.6 ms` | `P99 = 50.8 ms`
  - `7000–8499` draws (`n=13`): **`25.7 FPS`** med | `PREP = 4.5 ms` | `P99 = 52.4 ms`
  - `8500+` draws (`n=3`, até `9962`): **`22.5 FPS`** med | `PREP = 6.6 ms` | `P99 = 55.4 ms`
- **Memória de Vídeo (VRAM):** pico de **`6559 MB`** (final **`6283 MB`**) dentro do budget de **`7272 MB`** — tendência **estável/negativa (`-5.62 MB/min` em regime estável)**, **`0` estouros**, **`0` warnings** e **`0` erros**.
- **Stutters `>100 ms`:** **0** durante o gameplay (todos os 8 eventos ocorreram apenas no carregamento inicial).

---

## Principais otimizações incluídas no ZONE

### 1. Gerenciamento de 8 GB VRAM (RDNA 2)
- **Heaps de placa menores (`32 MiB` / spare `16 MiB`)** em GPUs `< 10 GiB` (`heaps.rs`), liberando o último heap vazio sob pressão de VRAM.
- **Slabs reduzidos (`2 MiB` RT/geometria e `4 MiB` owned)** em placas `< 10 GiB` (`rt.rs`, `pieces.rs`, `ownedslab.rs`, `host.rs`, `cardmem.rs`), evitando fragmentação e estouros.
- **Teto de 50% de VRAM na retenção de pipelines (`PRELOAD_CARD_TENTHS = 5`)** e `trim_cold_working_set()`.
- **Preservação de DCC/HTILE em layouts SRV (`LARP_KEEP_SRV_LAYOUT=1`)** e limite de mipmaps mantidos em VRAM (`LARP_KEPT_MIPS_MB=128`).
- **`stream_budget = 2800` MB** calibrado para sessões longas com `XeSS FG 2x` ligado (~700–1000 MB de folga).

### 2. Otimizações para CPU AMD Zen 3+ / 6c/12t (Ryzen 5 5500)
- **Compilação dedicada:** `-Ctarget-cpu=znver3` + **`Fat-LTO`** + **`codegen-units = 1`** + **`LLVM PGO v2`** coletado em rotas densas (7k–10k draws).
- **Descompressão acelerada (`libdeflater 1.27.1`, C/AVX2):** substituiu `zlib-rs` em todos os 3 caminhos de descompressão (`dstorage.rs`, `sgd5.rs`, `native.rs`, todos com `thread_local!`). No profiling com Tracy, `dstorage: inflate` respondia por **46,6% do tempo de CPU** — com `libdeflate` + `LARP_DSTORAGE_WORKERS=2`, o `PREP_MS` caiu **22%–34%**.
- **`LARP_SUBRENDER_WORKERS=6` + `LARP_OPT_RECORD_PRIORITY=1`:** casa **1:1 com os 6 núcleos físicos** do Ryzen 5 5500, eliminando disputa de SMT entre 8 threads `HIGHEST`.
- **`pieces.rs` fast-path:** evita `submissions().1` e `NEXT_REST.store` em `settle()` quando não há itens vencidos, e pula `sort_unstable()`/`dedup()` em `meeting()` com `<= 1` elemento.
- **Frame pacing & cache:** `LARP_EVEN_PACING=1`, `LARP_SWAP_BUFFERS=3` (triple buffering), `LARP_COPY_MEMO=1`, `LARP_TEXTURE_AT_CACHE=1`, `LARP_DEFER_DISCARDS=1`, `LARP_SUBMIT_AHEAD=1`, `LARP_JOIN_WAKE=1`, `LARP_WAIT_SPIN_US=10`.

### 3. Qualidade visual, Ghosting e Flicker
- **Modo híbrido (`upscaler = fsr` `balanced` + `frame_generator = xess` `2x`):** custo leve do FSR no upscaling e **zero ghosting** do `XeSS FG 2x` (diferente do FSR 3.1.6 FG em RDNA 2).
- **Correção de flicker/shimmering no asfalto próximo:** `LARP_MIP_BIAS=0` + `texture_level_bias = -0.5` (reduz o duplo realce sobre o `-1.5` nativo da Series S) + `pom_quality = medium`, `deepsurface_quality = high`, `decal_quality = high`.
- **Ordem de barreiras corrigida no `fsr::dispatch`** para recursos aliased (`motion vectors` / `reactive`).
- **Fast-paths de float selecionáveis via `LARP_HOST_FLOAT`** no RDNA 2 (`0` padrão seguro, `4` = `med3` nativo, `5` = `FMax/FMin` + `med3` — *alterar esta flag recompila o cache de shaders*).

---

## Como compilar por conta própria (Windows x64)

### Pré-requisitos
1. **Rust** (`rustup` com toolchain MSVC/Windows `x86_64-pc-windows-msvc`).
2. **LLVM / Clang** (`clang-cl` e `lld-link` instalados em `C:\Program Files\LLVM\bin`).
3. **Windows SDK / CRT:** via [`xwin`](https://github.com/JakeShadle/xwin) em `%USERPROFILE%\.xwin` (ou Visual Studio Build Tools com SDK do Windows).
4. **DirectX Shader Compiler (`dxc.exe`):** instalado via Windows SDK ou [DirectXShaderCompiler](https://github.com/microsoft/DirectXShaderCompiler/releases) no `PATH` (ou definido na variável `DXC`).

### Build automático com o script
1. Abra o **PowerShell** ou **Prompt de Comando** na pasta raiz do repositório.
2. Execute:
   ```cmd
   BUILD_ZONE.cmd
   ```
   O script compila `cargo build --release -p larp` com `-C target-cpu=x86-64-v3`, compila o `ZONE_Launcher.exe` (em `launcher/`), copia o executável para `release\bin\larp.exe` e aplica os presets de `presets\rx6600-r55500\` em `release\`.

---

## Como executar com o `ZONE_Launcher.exe`

Na pasta `release\` (ou na pasta onde você extraiu o `zone-win64.zip`):
1. Abra **`ZONE_Launcher.exe`** (interface gráfica sem janela de CMD).
2. No card **CURRENT GAME** (ou na aba **Pre-sets**), clique em **Alterar / Procurar Pasta...** e selecione a pasta onde está sua cópia autorizada (executável do jogo).
3. Em **MEMORY ALLOCATION**, escolha **`32GB RAM`** ou **`16GB RAM`** conforme a memória do seu PC (e marque **Skip Intro** se quiser pular o vídeo inicial).
4. Clique em **PLAY**: se as DLLs de **AMD FSR**, **Intel XeSS + XeSS FG** ou **D3D12 Agility SDK** ainda não estiverem em `bin\`, o launcher avisará e permitirá baixar tudo automaticamente (ou prosseguir nativamente sem upscaler).

> **Dica de estabilidade no Windows:** na aba **Saves** do launcher você encontra o botão **Aplicar TDR 10s (Admin)** (ou execute `bin\larp.exe tdr --delay 10` como Administrador e reinicie o PC) para evitar erros `0x887A0005` / `0x887A0006` em sessões longas.

---

## Licença

Este projeto foi desenvolvido em cima da base **Larp** e é distribuído sob a licença **GPL-3.0** (veja [`LICENSE`](LICENSE)).
