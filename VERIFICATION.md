# Verification evidence (0.1.3.0)

Builds and tests run on a Windows 10 build machine. Command Palette itself cannot run there, so the UI and the Dock were verified by hand on a Windows 11 PC.

## Automated

- `dotnet test`: **159 passed, 0 failed** (`--blame-hang-timeout 60s`, no hangs).
- Debug x64 build: 0 errors, only **APPX1707**, the Command Palette SDK WinMD notice.
- Release build for x64 and ARM64: 0 errors, plus **IL2104**, an aggregate from the Windows SDK projection with no site in our code.
- Smoke test: `TodoistExtension.exe -RegisterProcessAsComServer` stays alive at 5 s.
- Checked by reflection without a COM host:
  - the top-level commands;
  - the task context menu (Complete with Ctrl+Enter, the reschedule targets, Show in Dock, Open in browser);
  - "Use in Dock" on projects;
  - the Dock band, with a project source.
- Live API facts and SDK/Dock findings: [docs/api-notes.md](docs/api-notes.md).

## Manual (Windows 11)

- Sideloaded with the kit in [scripts/](scripts/), following [scripts/PRUEBA.md](scripts/PRUEBA.md).
- Quick Add, the Today, Inbox and Projects pages, the Dock band, and the upgrade path 0.1.0.0 → 0.1.3.0 were exercised. The user approved 0.1.3.0.
