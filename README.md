# Todoist for Command Palette

An unofficial extension for Microsoft PowerToys Command Palette. It is not affiliated with or endorsed by Doist.

- **Quick Add:** create tasks with natural-language dates, priorities, projects and existing labels.
- **Todoist: Today:** view overdue and today's tasks, open, complete or postpone them. Recurring tasks do not offer postpone because the API would remove their recurrence.
- **Dock band:** pin Todoist: Today to see the next task and complete or open it from the Dock.
- **Sort setting:** Todoist order, Priority or Time; overdue tasks always appear first.

## Prerequisites

- To run: Windows 11 with Microsoft PowerToys and Command Palette enabled.
- To build: .NET 10 SDK (template tested with 10.0.404), Windows SDK **10.0.26100.0**, and Visual Studio 2022 Build Tools or VS 2026 for Windows/MSIX targets. The IDE is optional.
- To register an unsigned development build: Windows Developer Mode, requiring admin once. For a signed MSIX, trust its certificate instead; this also requires admin once.

## Build and deploy

Build with the .NET SDK, not Visual Studio 2022's `msbuild.exe`: its .NET Framework host cannot load the .NET 10 SDK tasks (`MSB4018 ... Microsoft.Deployment.DotNet.Releases`).

```powershell
dotnet build TodoistExtension.sln -p:Configuration=Debug -p:Platform=x64
Add-AppxPackage -Register .\TodoistExtension\bin\x64\Debug\net10.0-windows10.0.26100.0\win-x64\AppxManifest.xml
Get-AppxPackage darkneoss.TodoistforCommandPalette   # expect Status: Ok
```

Use `-p:Platform=ARM64` and the matching `win-arm64` output folder on ARM machines. Visual Studio 2026's **Deploy** performs the registration step.

Open Command Palette and run **Reload**. Open the extension settings from **Add Todoist task** or **Todoist: Today**, paste your API token and select the sort order.

Get your token from [Todoist Settings → Integrations → Developer](https://app.todoist.com/app/settings/integrations/developer). It is stored in plain text in the package's LocalState `settings.json`; protect access to your Windows account. See [PRIVACY.md](PRIVACY.md).

See [VERIFICATION.md](VERIFICATION.md) for evidence and pending checks, and [the Windows 11 test kit](scripts/PRUEBA.md) for installation and manual testing. Packaging is based on the Microsoft PowerToys Command Palette extension template.
