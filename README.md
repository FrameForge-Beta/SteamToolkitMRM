# Steam Toolkit MRM (V6)

**Aplicativo nativo para Windows (WPF / .NET 10) para criar, gerir, comprimir, restaurar e sincronizar na nuvem os teus backups da Steam e Lua Tools.**

O **Steam Toolkit MRM** funciona de forma 100% independente no Windows (sem precisar de plugins externos), com interface moderna em tema escuro violeta, monitorização automática da Steam em segundo plano e integração nativa com o **TeleDisco MRM**.

![Interface do Steam Toolkit MRM V6](./docs/screenshot-v6.jpg)

---

## Download (V6)

Baixe a versão mais recente em [GitHub Releases](https://github.com/FrameForge-Beta/SteamToolkitMRM/releases/latest):

- **Instalador Windows (`SteamToolkitMRM-V6-Setup.exe`):** Instalação rápida e autossuficiente (não precisa instalar o .NET à parte) com atalho opcional na área de trabalho e desinstalador integrado.
- **Versão Portátil (`SteamToolkitMRM-V6-Portatil.zip`):** Basta extrair e abrir `SteamToolkitMRM.exe` em qualquer pasta ou pen drive.

---

## Funcionalidades Principais

### Gestão e Automação de Backups
- **Backup completo da Steam:** Guarda `userdata`, `appcache/stats` e `depotcache`, preservando o formato compatível `BackupSteamMRM-*`.
- **Monitorização automática:** Cria backups automaticamente ao **iniciar** e/ou ao **fechar** qualquer jogo da Steam enquanto o app estiver aberto (incluindo minimizado na bandeja).
- **Dashboard e pesquisa instantânea:** Painel superior com **Total de backups**, **Fixados (protegidos)** e **Espaço em disco**, além de barra de pesquisa rápida por nome ou data.
- **Proteção contra apagamento (`◆ Fixado`):** Fixe backups importantes para que nunca sejam removidos pela limpeza automática de limite de histórico.
- **Restauração segura:** Restaura qualquer backup (pasta ou arquivo comprimido) mantendo intactos ficheiros não relacionados.
- **Renomeação personalizada:** Dê nomes fáceis de identificar aos seus backups (ex.: antes de atualizar um jogo ou instalar mods).

### Compressão Inteligente (ZIP e 7Z)
- **Compressão automática ou manual:** Comprima backups em `.zip` ou `.7z` para economizar espaço em disco.
- **Proteção extra:** Backups comprimidos manualmente são automaticamente marcados como protegidos contra eliminação.

### Sincronização na Nuvem com TeleDisco MRM (Aba `☁ Sincronização`)
- **3 modos de destino:**
  - **Só no PC** (armazenamento local padrão).
  - **PC + TeleDisco** (mantém cópia local e clone automático no TeleDisco MRM).
  - **Só no TeleDisco** (envia para a nuvem e remove a cópia local após confirmação para liberar espaço em disco).
- **Reconexão e envio automático:** Assim que a sincronia for ativada uma vez, o app reconecta automaticamente quando o TeleDisco MRM abrir e envia backups existentes sem duplicar.
- **Backups fixados protegidos na nuvem:** O estado `◆ Fixado` é sincronizado com o TeleDisco MRM — backups fixados **nunca** são apagados pela limpeza automática.
- **Painel visual de sincronização:** Indicador de ligação em tempo real, barra de progresso e checklist individual mostrando cada backup (`✓ No TeleDisco`, `⏳ Pendente` e `◆ Fixado`).

### Personalização e Sistema
- **Interface moderna:** Tema escuro obsidiana-violeta com seletor de cor de destaque personalizada.
- **Multi-idioma:** Português, English, Español e Русский.
- **Arranque com o Windows e bandeja:** Opção para iniciar com o Windows minimizado na bandeja do sistema.
- **Integração com Ludusavi:** Botão rápido para abrir o utilitário Ludusavi incluído no pacote.

---

## Compilar e Testar

Requisitos: **.NET 10 SDK**, **Inno Setup 6** e acesso à internet (para transferir e validar o SHA-256 oficial do Ludusavi).

```powershell
dotnet run --project .\native\SteamToolkitMRM.csproj
dotnet test .\native.tests\SteamToolkitMRM.Tests.csproj
.\build-distributions.ps1
```

Consulte [LICENSE](./LICENSE) e [THIRD-PARTY-NOTICES.md](./THIRD-PARTY-NOTICES.md) para detalhes de licenciamento.

*Steam e Lua Tools são marcas registradas dos seus respetivos proprietários. Este projeto é independente e não é afiliado nem endossado pela Valve ou Lua Tools.*
