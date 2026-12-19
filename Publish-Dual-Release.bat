@echo off
setlocal enabledelayedexpansion
title Build & Publish Dual Release (GitHub EXE + Microsoft Store MSIXUPLOAD)

cd /d "%~dp0"
set "ROOT_DIR=%CD%"

echo ==================================================
echo   MTM Interest Calculator - Dual Release Publisher
echo ==================================================
echo Working directory: %ROOT_DIR%
echo.

:: 1. Bump version, run tests, and build both EXE & Microsoft Store packages
echo [1/4] Running tests and building EXE + MSIXUPLOAD...
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT_DIR%\Build-Releases.ps1" -BumpPatch
if errorlevel 1 (
    echo [ERROR] Build-Releases.ps1 failed.
    pause
    exit /b 1
)

for /f "usebackq delims=" %%v in (`powershell -NoProfile -Command "$c=Get-Content '%ROOT_DIR%\Source\InterestCalculatorNative.csproj' -Raw; if($c -match '<Version>(\d+\.\d+\.\d+)</Version>'){Write-Output $Matches[1]}"`) do set "APP_VER=%%v"
set "EXE_FILE=%ROOT_DIR%\Releases\EXE\InterestCalculator-v%APP_VER%-Setup.exe"
set "STORE_FILE=%ROOT_DIR%\Releases\MicrosoftStore\InterestCalculator-v%APP_VER%-x64.msixupload"

echo.
echo Built version: v%APP_VER%
echo   EXE   : %EXE_FILE%
echo   Store : %STORE_FILE%
echo.

:: 2. Commit & push clean source files to GitHub
echo [2/4] Committing and pushing to GitHub (main)...
git add -A
git status --short
echo.
set /p COMMIT_MSG=Enter commit message [leave blank for Release v%APP_VER%]: 
if "!COMMIT_MSG!"=="" set "COMMIT_MSG=Release v!APP_VER!"

git diff --cached --quiet
if errorlevel 1 (
    git commit -m "!COMMIT_MSG!"
) else (
    echo No source file changes to commit.
)

git push -u origin main
if errorlevel 1 (
    echo [ERROR] git push failed.
    pause
    exit /b 1
)

:: 3. Create GitHub Release and upload Setup EXE
set "TAG=v%APP_VER%"
echo.
echo [3/4] Publishing %TAG% to GitHub Releases...
gh release create "%TAG%" "%EXE_FILE%" --latest --title "MTM Interest Calculator %TAG%" --notes "Standalone Windows x64 installer (InterestCalculator-v%APP_VER%-Setup.exe) v%APP_VER%. Created & managed by Garvit Jain (https://links.garvitjain.in)."
if errorlevel 1 (
    echo [WARN] GitHub Release upload failed, but source code was pushed to main.
) else (
    echo [SUCCESS] GitHub Release %TAG% published with Setup EXE!
)

:: 4. Ask user whether to open Microsoft Store upload window
echo.
choice /C YN /N /M "GitHub is uploaded. Do you want to upload this on Microsoft Store? (Y/N): "
if errorlevel 2 (
    echo Skipping Microsoft Store upload. Closing...
    timeout /t 2 >nul
    exit /b 0
)

echo.
echo [4/4] Opening Microsoft Store package folder and Partner Center...
explorer /select,"%STORE_FILE%"
start "" "https://partner.microsoft.com/en-us/dashboard/products/9NVQC8L8KKR5/overview"

echo.
echo Done! Drag InterestCalculator-v%APP_VER%-x64.msixupload into Partner Center to submit the Store update.
pause
endlocal
