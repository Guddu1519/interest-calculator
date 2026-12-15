# Native Windows app

This is the C# / .NET 10 / WinUI 3 / XAML edition of Interest Calculator. It uses native Windows controls and PDFsharp 6.2.4 for party PDF files. It has no browser view and works offline.

## Build

On Windows 10 or 11 with the .NET 10 SDK:

```powershell
dotnet build -p:Platform=x64
dotnet run -p:Platform=x64
```

To make a self-contained release folder:

```powershell
dotnet publish -c Release -p:Platform=x64 -r win-x64 --self-contained true
```

The publish output is under `bin/Release/net10.0-windows10.0.26100.0/win-x64/publish/`. Distribute the complete folder. The app writes data to `Documents\\Interest Calculator Data\\interest-calculator-data.json` and makes that folder automatically. Back up the JSON from Settings. Do not put company data in the source repository.

This build is unsigned. Downloaded EXEs may trigger Windows SmartScreen until the app has a trusted signature and reputation.
