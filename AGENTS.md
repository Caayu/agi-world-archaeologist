# AGENTS.md — AGI Research: World Archaeologist v0.1

## 1. Propósito do Repositório

`agi-world-archaeologist` é o laboratório de arqueologia digital e engenharia quantitativa de mundos virtuais da **AGI Research**, construído para extrair, normalizar, medir e validar princípios estruturais de construção de mundos abertos (iniciando por *The Elder Scrolls V: Skyrim Special Edition*) em suporte científico ao RPG original em desenvolvimento sobre a **AGI Engine** (C++20 / DirectX 12).

## 2. Regras Invioláveis para Agentes e Contribuidores

1. **Somente Leitura Estrita na Instalação do Jogo:**
   - Jamais modifique, limpe, reordene ou grave qualquer arquivo no diretório de instalação de *Skyrim Special Edition*, em `%LOCALAPPDATA%\Skyrim Special Edition` ou em pastas de *saves*.
   - Todos os arquivos `.esm`, `.esl`, `.esp` e `.bsa` devem ser abertos exclusivamente com `FileAccess.Read` / `BinaryOverlay`.
2. **Proteção Estrita de Propriedade Intelectual:**
   - Nunca exporte, versione ou incorpore nos relatórios malhas `.nif`, texturas `.dds`, áudios `.fuz`/`.xwm`, animações `.hkx` ou textos integrais de livros (`BOOK.BookText`) e diálogos (`INFO`).
   - Nunca importe assets ou composições literais da Bethesda para o repositório da `AGI Engine`.
   - O diretório `data/` (banco `.duckdb` e datasets `.parquet` locais) permanece fora do controle de versão (`.gitignore`).
3. **Isolamento do Repositório da AGI Engine:**
   - Este repositório é 100% independente. Jamais modifique código, shaders, cenas ou o roadmap da `AGI Engine`.
4. **Rigor Epistêmico Obrigatório:**
   - Separe sempre **Definição Lógica** (`base_objects`), **Recurso Geométrico** (`meshes`), **Aparência** (`textures`), **Instância Posicionada** (`instances`) e **Estado** (`IsPersistent`, `IsInitiallyDisabled`, `IsDeleted`, `OwnerKey`).
   - Nunca conte um *override* (`OriginPlugin != SourcePlugin`) como um novo registro original.
   - Classifique toda métrica em uma das 6 categorias epistêmicas: `Observed`, `Derived`, `Estimated`, `Inferred`, `Hypothesis` ou `Unavailable`.
5. **Eficiência e Convivência com o Desenvolvimento da Engine:**
   - Mantenha a concorrência padrão limitada (`MaxConcurrency = 2`, prioridade de processo `BelowNormal`, DuckDB limitado a `2 threads` e `4GB` de RAM) para nunca degradar compilações ou benchmarks simultâneos da `AGI Engine`.
   - Nunca utilize LLMs para classificar registros em lote; toda inferência semântica em `SemanticClassifier` e nos módulos Python deve ser determinística, auditável e reproduzível.

## 3. Fluxo Técnico de Trabalho

- **Build & Testes C# (.NET 10 LTS):**
  ```powershell
  $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
  & "$env:DOTNET_ROOT\dotnet.exe" build WorldArchaeologist.sln -c Release -m:2
  & "$env:DOTNET_ROOT\dotnet.exe" test WorldArchaeologist.sln -c Release -m:2
  ```
- **Execução da CLI:**
  ```powershell
  .\world-archaeologist.cmd discover
  .\world-archaeologist.cmd inspect --game skyrim-se --scope official-dlc
  .\world-archaeologist.cmd extract --game skyrim-se --scope free-cc --concurrency 2
  .\world-archaeologist.cmd analyze --domain all --scope official-dlc
  .\world-archaeologist.cmd report --scope official-dlc
  .\world-archaeologist.cmd validate
  ```
- **Ambiente Python Isolado (`uv`):**
  Gerenciado exclusivamente em `.venv/` via `pyproject.toml` e `uv.lock` (Python `3.12.9`, `duckdb==1.5.6`, `pyarrow==19.0.1`, `numpy==2.2.3`, `scipy==1.15.2`, `networkx==3.4.2`).
