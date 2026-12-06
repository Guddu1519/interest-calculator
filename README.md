# Interest Calculator for Windows

Interest Calculator is a recreated C# / .NET 10 / WinUI 3 desktop application for calculating overdue interest and generating Party/Office Interest Debit Notes (PDNs).

Created & managed by **Garvit Jain** — [links.garvitjain.in](https://links.garvitjain.in)

## Distribution (`release/`)

- `release/InterestCalculator-Setup.exe`: Standalone Windows x64 installer (no admin privileges required).
- `release/InterestCalculator-Windows-x64.zip`: Contains **only** `InterestCalculator-Setup.exe` for sharing with other PCs.

## Installation & First Launch

1. Extract `InterestCalculator-Setup.exe` from the ZIP (or run `InterestCalculator-Setup.exe` directly).
2. Complete the installer wizard — all required application and runtime files are installed automatically, along with Start Menu and optional Desktop shortcuts.
3. On **first launch only**, the app asks where you want to store your local data (`interest-calculator-data.json`, defaulting to `Documents\Interest Calculator Data`). You can change this location later in **Settings**.
4. No personal data, debit notes, or company details are bundled inside the installer or executable.

## Source & Build

- `Source/`: Complete WinUI 3 / .NET 10 project (`InterestCalculatorNative.csproj`), views (`CalculatorPage`, `RegisterPage`, `SettingsPage`), services (`AppConfig`, `DataStore`, `InterestEngine`, `LedgerParser`, `PdfRenderer`, `PrintService`), and Inno Setup script (`Source/Installer/InterestCalculator.iss`).
