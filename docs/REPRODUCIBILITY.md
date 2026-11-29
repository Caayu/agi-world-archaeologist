# Guia de Reprodutibilidade Científica (`REPRODUCIBILITY.md`)

## 1. Ambiente de Referência e Versões Fixadas

| Componente | Versão Exata Utilizada | Escopo e Método de Instalação |
| :--- | :--- | :--- |
| Sistema Operacional | Windows 11 x64 (`10.0.26300`) | Máquina local (Ryzen 7 5800X, RX 7700 XT 12 GB, 32 GB RAM) |
| `.NET SDK` | `10.0.404` (LTS, Runtime `10.0.15`) | Escopo de usuário em `%USERPROFILE%\.dotnet` (`global.json` fixado) |
| `Mutagen.Bethesda.Skyrim` | `0.54.4` | Fixado em `Directory.Packages.props` |
| `Mutagen.Bethesda.Core` | `0.54.4` | Fixado em `Directory.Packages.props` |
| `niflysharp` | `2.0.4` | Fixado em `Directory.Packages.props` |
| `DuckDB.NET.Data.Full` | `1.5.6.1` | Fixado em `Directory.Packages.props` |
| `Parquet.Net` | `6.1.0` | Fixado em `Directory.Packages.props` |
| `xunit` / `Test.Sdk` | `2.9.3` / `18.12.0` | Fixado em `Directory.Packages.props` |
| `uv` | `0.13.10` | Escopo de usuário em `%USERPROFILE%\.local\bin\uv.exe` |
| `Python` | `3.12.9` (CPython isolado em `.venv`) | Fixado em `pyproject.toml` + `uv.lock` |
| Pacotes Python | `duckdb==1.5.6`, `pyarrow==19.0.1`, `numpy==2.2.3`, `scipy==1.15.2`, `networkx==3.4.2` | Fixados em `pyproject.toml` + `uv.lock` |

## 2. Hashes SHA-256 dos Binários Oficiais Auditados

Extraídos em modo somente leitura de `C:\Program Files (x86)\Steam\steamapps\common\Skyrim Special Edition` (`Steam AppID 489830`, `BuildID 24914197`, `SkyrimSE.exe 1.7.104.0`):

- `Data/Skyrim.esm` (`249.752.131` bytes): `e198c3b85e5e48e0...` (hash integral completo em `data/manifests/provenance_official-dlc.json`)
- `Data/Update.esm` (`19.121.864` bytes): `b298b0f65fa0127f...`
- `Data/Dawnguard.esm` (`25.884.488` bytes): `fc8f92cb7ed55217...`
- `Data/HearthFires.esm` (`3.979.105` bytes): `0f681496771e6d19...`
- `Data/Dragonborn.esm` (`64.664.159` bytes): `635f21a938a17b86...`
- `Data/_ResourcePack.esl` (`78.483` bytes): `3479f3aa9002e28d...`
- `Data/ccBGSSSE001-Fish.esm` (`1.425.176` bytes): `0036c3bb38754d16...`
- `Data/ccQDRSSE001-SurvivalMode.esl` (`240.724` bytes): `0aeb0734128137f7...`
- `Data/ccBGSSSE037-Curios.esl` (`37.476` bytes): `75209dbb177ea27f...`
- `Data/ccBGSSSE025-AdvDSGS.esm` (`812.873` bytes): `070784062525ac87...`

## 3. Sequência Completa de Reprodução do Zero

A partir da raiz `agi-world-archaeologist/`:

```powershell
# 1. Sincronizar ambiente Python isolado
& "$env:USERPROFILE\.local\bin\uv.exe" sync --python 3.12.9

# 2. Compilar a solução C# e executar a suíte de testes automatizados
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
& "$env:DOTNET_ROOT\dotnet.exe" build WorldArchaeologist.sln -c Release -m:2
& "$env:DOTNET_ROOT\dotnet.exe" test WorldArchaeologist.sln -c Release -m:2

# 3. Descobrir instalação e gerar manifesto de proveniência
.\world-archaeologist.cmd discover
.\world-archaeologist.cmd inspect --game skyrim-se --scope official-dlc

# 4. Extrair todos os plugins e os 22 archives BSA (com concorrência controlada = 2)
.\world-archaeologist.cmd extract --game skyrim-se --scope free-cc --concurrency 2

# 5. Executar todas as análises científicas nos escopos independentes
.\world-archaeologist.cmd analyze --domain all --scope vanilla
.\world-archaeologist.cmd analyze --domain all --scope official-dlc
.\world-archaeologist.cmd analyze --domain all --scope free-cc

# 6. Gerar matriz de verificação e dashboard HTML científico offline
.\world-archaeologist.cmd report --scope official-dlc

# 7. Validar integridade dos artefatos e invariantes científicos
.\world-archaeologist.cmd validate
.\world-archaeologist.cmd status
```

## 4. Consultas SQL Diretas sobre o Banco Analítico

Qualquer pesquisador pode inspecionar diretamente `data/archaeologist.duckdb` em modo somente leitura:

```powershell
.\.venv\Scripts\python.exe -c "import duckdb; con = duckdb.connect('data/archaeologist.duckdb', read_only=True); print(con.execute('SELECT claim_id, verdict, claimed_value, observed_value FROM verification_claims').fetchall())"
```
