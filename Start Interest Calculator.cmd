@echo off
cd /d "%~dp0"
where py >nul 2>nul
if %errorlevel%==0 (
    py -3 "%~dp0launcher.py" %*
) else (
    where python >nul 2>nul
    if %errorlevel%==0 (
        python "%~dp0launcher.py" %*
    ) else (
        echo Python 3 is required for automatic folder creation.
        echo Install Python 3, or open index.html in Chrome or Edge and choose a folder.
        pause
        exit /b 1
    )
)
if errorlevel 1 pause
