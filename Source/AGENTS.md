# Working on this app

This is a WinUI 3 app built with the
[Windows App SDK](https://learn.microsoft.com/windows/apps/windows-app-sdk/).

## Use the WinApp CLI

The [WinApp CLI](https://github.com/microsoft/WinAppCli) handles the
Windows-specific parts of app development. Install it with:

```powershell
winget install Microsoft.winappcli --source winget
```

A sample of the commands it provides:

| Command | Use it to |
|---------|-----------|
| `winapp run` | Build and launch the app with full MSIX package identity |
| `winapp find-ui "<query>"` | Find a working WinUI code example before writing a control from scratch |
| `winapp ui inspect -a <app>` | Inspect the running app's UI element tree |
| `winapp ui invoke\|set-value\|send-keys` | Drive the UI to verify a change works |
| `winapp ui screenshot -a <app>` | Capture the window as a PNG |
| `winapp manifest` | Create and modify `Package.appxmanifest` |
| `winapp package` / `winapp sign` | Build and code-sign an MSIX for distribution |
| `winapp cert` | Create a development signing certificate |

Prefer these over hand-rolled scripts for packaging, signing, and UI verification.

## Development workflow

1. From the project directory, run `dotnet build` and fix any build errors.
2. Launch with `dotnet run`. Keep the app running and use another terminal
   for UI verification.
3. Run `winapp ui inspect -a <app> --interactive`, replacing `<app>` with
   the app's process name or PID. Use the reported selectors with
   `winapp ui invoke` or `winapp ui set-value` to exercise the changed UI,
   then inspect again to confirm the expected result. For visual changes,
   capture a screenshot with `winapp ui screenshot -a <app> -o screenshot.png`.

## Discovering commands

The list above is only a sample. Every command documents itself — check the
help before guessing at syntax:

```powershell
winapp --help
winapp <command> --help
winapp --cli-schema      # full command tree as JSON, for tooling
```

## WinUI skills

The [WinUI plugin](https://github.com/microsoft/WinAppCli/tree/main/plugins/winui)
provides skills for design, development, UI testing, and packaging.
Install it for GitHub Copilot CLI with:

```powershell
copilot plugin marketplace add microsoft/WinAppCli
copilot plugin install winui@winappcli
```

For Claude Code or Codex, follow the
[installation instructions](https://github.com/microsoft/WinAppCli#-using-with-ai-coding-agents).

## Permanent Version-Wise Backup Policy (MANDATORY)

Every official application version MUST have a complete, SHA-256-verified backup under:

```text
D:\MTM Interest Calculator Backups\
├── Application Versions\Version-XXX\
├── Database Snapshots\
├── Pre-Rollback Backups\
├── Backup Logs\
├── Backup-History.csv
├── Create-Backup.bat
├── Restore-App-Version.bat
└── Verify-Backups.bat
```

Rules for all future development sessions:
1. **Never overwrite or auto-delete** any existing `Version-XXX` backup.
2. Before modifying code for a new official version, confirm the previous version has a `VERIFIED_PASS` backup via `Verify-Backups.bat`.
3. After completing and testing a new official version, run `D:\MTM Interest Calculator Backups\Create-Backup.bat` (or `Create-Backup.ps1`) and verify `PASS` status.
4. Keep **application rollback** (`Option 1 — Restore Application Only`) and **historical database rollback** (`Option 2`) strictly separated. Never overwrite live accounting data automatically.
5. **Secondary physical backup**: Mirror all version backups and database snapshots to an independent physical/external drive configured via `secondaryBackupPath` in `backup-config.json`. A separate partition on the same physical disk (e.g., `C:` and `D:` on `Disk 0`) is NOT an independent secondary backup and must be rejected with a warning. When the secondary destination is offline, retain the `D:` backup and queue sync in `pending-sync.json` to resume when available.
