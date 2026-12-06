# Windows launcher

`Launcher.cs` builds the small, windowless **Interest Calculator.exe** at the top of the release folder. It starts the native WinUI app from the adjacent **App** folder. It does not host a browser or change the calculator logic.

On Windows, build it with the .NET Framework C# compiler:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /target:winexe /platform:x64 /reference:System.Windows.Forms.dll /win32icon:..\native\Assets\AppIcon.ico /out:"Interest Calculator.exe" Launcher.cs
```

The native app and launcher are unsigned. A downloaded copy may show a Windows SmartScreen warning.
