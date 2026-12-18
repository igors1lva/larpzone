# ZONE

**ZONE** é um fork standalone para Windows x64 baseado no [`larp`](https://github.com/larpcity/larp), focado na emulação de **GTA 6 (versão Xbox Series S)** com otimizações específicas para placas **AMD Radeon RX 6600 (8 GB VRAM, RDNA 2)**, processadores **6 núcleos / 12 threads (Ryzen 5 5500)** e **32 GB de RAM**.

> **AVISO IMPORTANTE:** Este repositório **não contém e não disponibiliza arquivos do jogo, código do jogo, assets, saves, caches de shaders ou binários proprietários de terceiros** (como DLLs de Intel XeSS, AMD FSR ou NVIDIA DLSS/Streamline). Você deve fornecer sua própria cópia autorizada do título de Xbox Series S e os runtimes compatíveis. Este projeto é independente da desenvolvedora e da publicadora do jogo.

---

## Hardware de referência e foco do projeto

- **GPU alvo:** AMD Radeon **RX 6600 (8 GB VRAM, RDNA 2)** — compatível com Direct3D 12 Enhanced Barriers, Shader Model 6.6 e DXR.
- **CPU alvo:** AMD **Ryzen 5 5500 (6c/12t)** ou equivalente `x86-64-v3` (AVX2, FMA, BMI2).
- **Memória RAM:** 32 GB (para folga de commit do Windows e cache de paginação). Para sistemas com **16 GB de RAM**, há uma release paralela dedicada (`v1.0.0-16gb`) com `LARP_KEEP_DRAWN_PIPELINES=0` e `LARP_KEEP_WORLD_LOAD=0` em `presets/rx6600-r55500-16gb/` (economiza ~1.5–3.5 GB de RAM/commit; recomenda-se manter o arquivo de paginação do Windows ativo em SSD).
- **Perfil de console:** **Xbox Series S (`--console series-s`)** para manter o orçamento de texturas/geometria dentro dos 8 GB da RX 6600.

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
   O script compila `cargo build --release --offline -p larp` com `-C target-cpu=x86-64-v3`, copia o executável para `release\bin\larp.exe`, copia o launcher `ZONE_LAUNCHER.cmd` e os presets de `presets\rx6600-r55500\` para `release\`.

---

## Como executar com o Launcher CMD

Na pasta `release\` (ou na pasta onde você extraiu o `zone-win64.zip`):
1. Execute **`configurar_arquivos.bat`**, cole o caminho completo da pasta onde está a sua cópia autorizada do jogo (`game_scarlett_master.exe`) e aperte **Enter**. Ele grava `LARP_GAME_DIR`, `LARP_CACHE_DIR` e `LARP_DATA_DIR` no `user.env`, verifica se as DLLs de **AMD FSR**, **Intel XeSS + XeSS FG** e **D3D12 Agility SDK** estão em `bin\` e, se faltarem, pergunta **`(Y/N)`** para baixá-las automaticamente das fontes oficiais.
2. Dê um duplo clique em **`ZONE_LAUNCHER.cmd`** para iniciar o jogo em modo **Xbox Series S** com todas as otimizações ativas (`FSR balanced` + `XeSS FG 2x`).

> **Dica de estabilidade no Windows:** caso ocorra erro `0x887A0005` / `0x887A0006` (`TDR`) após sessões longas, execute `bin\larp.exe tdr --delay 10` em um terminal como **Administrador** e reinicie o PC para aumentar o timeout do driver de vídeo de 2s para 10s.

---

## Créditos e Licença

Este projeto é distribuído sob a licença **GPL-3.0** (veja [`LICENSE`](LICENSE)).
Baseado no trabalho original de:
- [`larpcity/larp`](https://github.com/larpcity/larp)
- [`skuza-oss/vodka`](https://github.com/skuza-oss/vodka)
- [`VGLALALA/vodka-rdna`](https://github.com/VGLALALA/vodka-rdna)
- `ka1qux/clancy-larp` e `MrEikka/jaxe`
