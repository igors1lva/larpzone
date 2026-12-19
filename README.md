# <img src="launcher/zone_icon.png" width="36" align="absmiddle" /> ZONE

**ZONE** é um emulador / camada de compatibilidade standalone para Windows x64 feito em cima da base **Larp**, para **Xbox Series S** com foco total em placas **AMD Radeon RX 6600 (8 GB VRAM, RDNA 2)**, aliado a processadores **6 núcleos / 12 threads (Ryzen 5 5500)** e **32 GB de RAM** (com suporte integrado para **16 GB** e **32 GB de RAM**).

> **AVISO IMPORTANTE:** Este repositório **não contém e não disponibiliza arquivos de jogos, código de jogos, assets, saves, caches de shaders ou binários proprietários de terceiros** (como DLLs de Intel XeSS, AMD FSR ou NVIDIA DLSS/Streamline). Você deve fornecer sua própria cópia autorizada do título de Xbox Series S e os runtimes compatíveis. Este projeto é independente das desenvolvedoras e publicadoras dos jogos.

---

## Hardware de referência e foco do projeto

- **GPU alvo:** AMD Radeon **RX 6600 (8 GB VRAM, RDNA 2)** — compatível com Direct3D 12 Enhanced Barriers, Shader Model 6.6 e DXR.
- **CPU alvo:** AMD **Ryzen 5 5500 (6c/12t)** ou equivalente `x86-64-v3` (AVX2, FMA, BMI2).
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

Medição real em sessão de teste na configuração de referência (**RX 6600 8 GB + Ryzen 5 5500 + 32 GB RAM**, perfil `--console series-s`, preset **`FSR balanced` + `XeSS FG 2x`**):

| Métrica | Mínimo (`min`) | `p10` | Mediana (`med`) | `p90` | Máximo (`max`) |
|---|---:|---:|---:|---:|---:|
| **FPS Nativo (`Title FPS`)** | `22.5 FPS` | `22.7 FPS` | `26.7 FPS` | `30.8 FPS` | `40.5 FPS` |
| **FPS com Frame Gen (`XeSS FG 2x`)** | `44.1 FPS` | — | `52.9 FPS` | — | `61.8 FPS` |

- **Uso de GPU / CPU:** `GPU Busy` em `99%–100%` · `Prep` (CPU): `2.6 ms` (mediana) · `OnGPU` (FG): `2.5 ms` (mediana).
- **Memória de Vídeo (VRAM):** pico de **`6527 MB`** (dentro do orçamento de ~`6857–6890 MB` do Windows, sem estouro de VRAM).

---

## Principais otimizações incluídas no ZONE

### 1. Gerenciamento de 8 GB VRAM (RDNA 2)
- **Slabs reduzidos (`4 MiB`) e spare cap (`32 MiB`)** em placas abaixo de 10 GiB (`ownedslab.rs`, `host.rs`, `cardmem.rs`), evitando fragmentação e quedas bruscas de memória.
- **Teto de 60% de VRAM na retenção de pipelines (`PRELOAD_CARD_TENTHS = 6`):** evita que warm-starts lotem a VRAM antes do Frame Generation alocar seus buffers (`0x887A0006`).
- **Preservação de DCC/HTILE em layouts SRV (`LARP_KEEP_SRV_LAYOUT=1`)** e limite de mipmaps mantidos em VRAM (`LARP_KEPT_MIPS_MB=128`).
- **`stream_budget = 2720` MB** calibrado para sessões longas com Frame Generation ligado sem estourar os ~7,0–7,2 GB de budget do Windows.

### 2. Otimizações para CPU 6c/12t (Ryzen 5 5500)
- **Prioridade dedicada para gravação (`LARP_OPT_RECORD_PRIORITY=1`):** prioriza as threads que alimentam a fila gráfica para evitar gargalo de CPU no início da sessão.
- **Menos contenção de threads:** `LARP_PRELOAD_THREADS=2`, `LARP_DSTORAGE_WORKERS=3`, `LARP_JOIN_WAKE=1` e `LARP_WAIT_SPIN_US=10`.
- **Reaproveitamento de buffers scratch (`SUBMIT_SCRATCH` em `host.rs` e `BatchScratch::copied_there` em `barriers.rs`):** reduz alocações por submissão e lote de barreiras.
- **Fila `submitahead` controlada (`MOST_QUEUED = 16`):** evita acúmulo excessivo de listas à frente que dispara TDR (`0x887A0006`).

### 3. Qualidade visual, Ghosting e Shaders
- **Suporte a Intel XeSS + XeSS Frame Generation (`xess.rs`, `xefg.rs`):** permite o **modo híbrido (`upscaler = fsr` `balanced` + `frame_generator = xess` `2x`)**, mantendo o custo leve do FSR no upscaling e eliminando o rastro/ghosting em alta velocidade do FSR FG.
- **Ordem de barreiras corrigida no `fsr::dispatch`** para recursos aliased (`motion vectors` / `reactive`).
- **Fast-paths de float selecionáveis via `LARP_HOST_FLOAT`** no RDNA 2 (`0` padrão seguro, `4` = `med3` nativo, `5` = `FMax/FMin` + `med3` — *alterar esta flag recompila o cache de shaders*).
- **Nitidez ajustada:** `LARP_MIP_BIAS=-0.25` e `FG_INPUTS = 16` para retenção segura de buffers de entrada do FG.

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
2. No card **CURRENT GAME** (ou na aba **Pre-sets**), clique em **Alterar / Procurar Pasta...** e selecione a pasta onde está sua cópia autorizada (`game_scarlett_master.exe`).
3. Em **MEMORY ALLOCATION**, escolha **`32GB RAM`** ou **`16GB RAM`** conforme a memória do seu PC (e marque **Skip Intro** se quiser pular o vídeo inicial).
4. Clique em **PLAY**: se as DLLs de **AMD FSR**, **Intel XeSS + XeSS FG** ou **D3D12 Agility SDK** ainda não estiverem em `bin\`, o launcher avisará e permitirá baixar tudo automaticamente (ou prosseguir nativamente sem upscaler).

> **Dica de estabilidade no Windows:** na aba **Saves** do launcher você encontra o botão **Aplicar TDR 10s (Admin)** (ou execute `bin\larp.exe tdr --delay 10` como Administrador e reinicie o PC) para evitar erros `0x887A0005` / `0x887A0006` em sessões longas.

---

## Licença

Este projeto foi desenvolvido em cima da base **Larp** e é distribuído sob a licença **GPL-3.0** (veja [`LICENSE`](LICENSE)).
