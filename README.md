<div align="center">
  <a href="https://myusufgultekin.web.app/"><img src="./assets/myg-project-banner.svg" alt="MYG ORKESTRA — MYG Tech" width="100%"></a>
  <p><img src="https://img.shields.io/badge/C%23-.NET_10-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10"> <img src="https://img.shields.io/badge/WPF-DESKTOP-0078D4?style=for-the-badge&logo=windows&logoColor=white" alt="WPF"> <img src="https://img.shields.io/badge/AI-AGENTS-7C3AED?style=for-the-badge" alt="AI agents"></p>
  <p><a href="https://myusufgultekin.web.app/">MYG TECH</a> · <a href="https://github.com/nicewo">GitHub Profile</a></p>
</div>

---

﻿# MyG Orkestra

**Your local AI agent for Windows.**

MyG Orkestra is a modular desktop assistant designed to connect AI models with controlled local computer operations.

The goal is to build an assistant that can understand natural-language instructions, plan tasks, work with development tools, execute bounded operations, inspect results, and recover from errors.

## Vision

- Multi-provider AI: OpenAI, Anthropic Claude, and Google Gemini
- Native desktop application using C# and WPF
- .NET 10 and modern Windows development
- PowerShell-based local task execution
- Autonomous task planning and result verification
- File, Git, build, and test workflows
- Persistent task history and configurable security policies
- Future voice interaction and extensible tools

## Architecture

```text
MyG.Orkestra/
├── MyG.Orkestra.slnx
├── MyG.Orkestra.App/
├── MyG.Orkestra.Core/
├── MyG.Orkestra.Agents/
├── MyG.Orkestra.Providers/
├── MyG.Orkestra.LocalAgent/
├── MyG.Orkestra.Infrastructure/
├── MyG.Orkestra.Tests/
├── README.md
├── LICENSE
└── .gitignore
```

The architecture represents the planned structure. Additional projects will be introduced incrementally as implementation progresses.

## Technology Stack

- C#
- .NET 10
- WPF
- PowerShell
- Git and GitHub

## Development Status

**Phase 1 — Foundation**

The initial milestone is a working desktop interface with text-based interaction. AI integrations, controlled local execution, and autonomous task workflows will follow in separate stages.

## Ekran görüntüleri

Görüntüler uydurma demo veriyle üretilmiştir (`tools\screenshots.ps1`); gerçek sohbet, anahtar veya sağlayıcı isteği içermez.

![Görev akışı](docs/screenshots/01-gorev-akisi.png)
![Araç ve izin politikası](docs/screenshots/02-arac-izin-politikasi.png)
![API ayarları](docs/screenshots/03-api-ayarlari.png)

## Security

- Least-privilege execution
- Restricted working directories
- Validated tool requests
- Process timeouts and cancellation
- Auditable operation logs
- No unrestricted execution of model-generated commands
- API credentials excluded from source control

## Requirements

- Windows 10 or Windows 11
- .NET 10 SDK
- Visual Studio 2026 with the .NET desktop development workload

## Build

```powershell
dotnet build .\MyG.Orkestra.slnx
```

## Run

```powershell
dotnet run --project .\MyG.Orkestra.App\MyG.Orkestra.App.csproj
```

## License

This project is licensed under the MIT License. See [LICENSE](LICENSE).

---

**MyGTech · MyG Orkestra**
