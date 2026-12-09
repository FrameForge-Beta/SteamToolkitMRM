<div align="center">

# 🎮 Steam Toolkit MRM

**O teu progresso na Steam, sempre protegido.**

**Aplicativo nativo para Windows de backup automático, compressão inteligente, gestão de versões fixadas e sincronização na nuvem com o TeleDisco MRM.**

[![Versão](https://img.shields.io/badge/Versão-V6_(6.0.0)-8B5CF6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/FrameForge-Beta/SteamToolkitMRM/releases/latest)
[![Plataforma](https://img.shields.io/badge/.NET-10.0_WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Linguagem](https://img.shields.io/badge/Linguagem-C%23_%2F_XAML-7C3AED?style=for-the-badge&logo=csharp&logoColor=white)](https://learn.microsoft.com/dotnet/csharp/)
[![TeleDisco Sync](https://img.shields.io/badge/TeleDisco_MRM-Sincronia_Nativa-2AABEE?style=for-the-badge&logo=telegram&logoColor=white)](https://github.com/FrameForge-Beta/TeleDisco-MRM)

<br/>

<img src="docs/screenshot-v6.jpg" alt="Steam Toolkit MRM V6 - Painel Principal" width="900" style="border-radius: 10px; box-shadow: 0 4px 20px rgba(0,0,0,0.5);" />

</div>

---

## 📖 Sobre o Projeto

O **Steam Toolkit MRM** é uma aplicação nativa de ambiente de trabalho para Windows (**C# / .NET 10 / WPF**) criada para proteger automaticamente os dados da tua biblioteca **Steam** e **Lua Tools**. Funciona de forma 100% independente (sem depender de plugins externos), com interface moderna em tema obsidiana-violeta, monitorização silenciosa em segundo plano e integração nativa na nuvem com o **[TeleDisco MRM](https://github.com/FrameForge-Beta/TeleDisco-MRM)**.

---

## ✨ Novidades e Funcionalidades Principais (V6)

### 1. 💾 Backups Automáticos e Dashboard Inteligente (`Backups`)
- **Cópia completa da Steam:** Protege `userdata`, `appcache/stats` e `depotcache`, mantendo compatibilidade total com o formato `BackupSteamMRM-*`.
- **Monitorização automática de jogos:** Cria backups sozinho ao **iniciar** e/ou ao **fechar** qualquer jogo na Steam enquanto o app estiver aberto (inclusive minimizado na bandeja).
- **Dashboard em tempo real:** 3 cartões de resumo no topo com **Total de backups**, **Fixados (protegidos)** e **Espaço em disco**.
- **Pesquisa instantânea:** Filtra todo o histórico de backups por nome ou data em tempo real.
- **Gestão completa:** Fixa (`◆ Fixado`), renomeia, restaura (preservando ficheiros não relacionados) ou apaga backups com 1 clique.

### 2. 📦 Compressão Inteligente (ZIP e 7Z)
- **Automática ou manual:** Comprime backups em `.zip` ou `.7z` para poupar espaço em disco.
- **Proteção contra eliminação:** Backups fixados ou comprimidos manualmente ficam protegidos contra a limpeza automática de limite de histórico.

### 3. ☁️ Sincronização na Nuvem com TeleDisco MRM (`Sincronização`)
- **Aba dedicada exclusiva:** Liga o Steam Toolkit MRM diretamente ao **[TeleDisco MRM](https://github.com/FrameForge-Beta/TeleDisco-MRM)** através de ponte local segura.
- **3 modos de destino:**
  - **Só no PC** (armazenamento local padrão).
  - **PC + TeleDisco** (mantém cópia local e clone automático na nuvem).
  - **Só no TeleDisco** (envia para o TeleDisco e remove do PC após confirmação para poupar espaço).
- **Envio automático e reconexão contínua:** Assim que ativares a sincronia uma vez, o app reconecta automaticamente quando o TeleDisco abrir e envia backups existentes sem duplicar.
- **Backups fixados imunes na nuvem:** O estado `◆ Fixado` é sincronizado com o TeleDisco — backups fixados **nunca** são apagados pela limpeza automática.
- **Checklist visual em tempo real:** Indicador de ligação (verde/amarelo/cinza), barra de progresso e lista individual de cada backup (`✓ No TeleDisco`, `⏳ Pendente`, `◆ Fixado`).

### 4. 🎨 Interface Moderna e Personalização (`Definições`)
- **Tema Obsidiana-Violeta:** Interface redesenhada com caixas de seleção vetoriais arredondadas, cartões organizados em 2 colunas e seletor de cor de destaque personalizada.
- **Multi-idioma:** Português, English, Español e Русский.
- **Sistema & Utilidades:** Arranque com o Windows minimizado na bandeja do sistema e acesso direto ao utilitário **Ludusavi** incluído.

---

## 🛠️ Tecnologias Utilizadas

| Componente | Tecnologia | Descrição |
|---|---|---|
| **Runtime & Linguagem** | **C# · .NET 10.0 (Windows)** | Código nativo assíncrono, rápido e autossuficiente (`win-x64`). |
| **Interface Gráfica** | **WPF / XAML** | UI escura obsidiana-violeta moderna com controlos customizados. |
| **Ponte na Nuvem** | **HTTP Local (`127.0.0.1` + Bearer Token)** | Comunicação segura e leve com o **TeleDisco MRM**. |
| **Saves de Jogos** | **Ludusavi (embutido)** | Utilitário complementar verificado por SHA-256 oficial. |
| **Empacotamento** | **Inno Setup 6 (LZMA2) · ZIP** | Instalador Windows sem precisar instalar .NET + versão portátil. |

---

## 📁 Estrutura do Projeto

```text
SteamToolkitMRM/
├── docs/                  # Captura de ecrã da interface V6
├── installer/             # Script Inno Setup 6 (SteamToolkitMRM.iss)
├── native/                # Aplicação Windows WPF em C# (.NET 10)
│   ├── App.xaml           # Paleta obsidiana-violeta e estilos globais
│   ├── BackupService.cs   # Motor de backup, compressão, limpeza e sync
│   ├── MainWindow.xaml    # Interface principal (Backups, Sincronização, Definições)
│   ├── Models.cs          # Modelos de configurações e metadados (Pinned)
│   ├── TeleDiscoBridge.cs # Cliente HTTP local para o TeleDisco MRM
│   └── Localization.cs    # Suporte multi-idioma (PT / EN / ES / RU)
├── native.tests/          # Testes automatizados do motor de backup
└── build-distributions.ps1# Script oficial de build (Portátil + Instalador)
```

---

## 🛡️ Segurança e Proteção dos Backups

- ✔️ **Restauração não destrutiva:** Restaura apenas as pastas do backup, preservando outros ficheiros da Steam.
- ✔️ **Proteção dupla para fixados (`◆ Fixado`):** Nem a limpeza local nem a limpeza no TeleDisco apagam backups fixados.
- ✔️ **Sem injeção nem plugins:** Funciona como app nativo do Windows sem modificar processos nem ficheiros executáveis da Steam.

---

## 🚀 Como Instalar ou Compilar

### Opção 1: Instalador Oficial (Recomendado)
1. Acede às [Releases](https://github.com/FrameForge-Beta/SteamToolkitMRM/releases/latest).
2. Transfere e executa **`SteamToolkitMRM-V6-Setup.exe`** (não precisa instalar o .NET à parte).

### Opção 2: Versão Portátil
1. Transfere **`SteamToolkitMRM-V6-Portatil.zip`** nas [Releases](https://github.com/FrameForge-Beta/SteamToolkitMRM/releases/latest).
2. Extrai para qualquer pasta e executa **`SteamToolkitMRM.exe`**.

### Opção 3: Compilar a partir do Código-Fonte
Requer [.NET 10 SDK](https://dotnet.microsoft.com/) e **Inno Setup 6** (para o instalador):

```powershell
git clone https://github.com/FrameForge-Beta/SteamToolkitMRM.git
cd SteamToolkitMRM
dotnet run --project .\native\SteamToolkitMRM.csproj
dotnet test .\native.tests\SteamToolkitMRM.Tests.csproj
.\build-distributions.ps1
```

---

## 📄 Licença

Consulte [LICENSE](./LICENSE) e [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md) para detalhes de licenciamento.

*Steam e Lua Tools são marcas registradas dos seus respetivos proprietários. Este projeto é independente e não é afiliado nem endossado pela Valve ou Lua Tools.*
