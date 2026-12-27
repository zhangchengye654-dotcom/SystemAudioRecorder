@echo off
setlocal
cd /d "%~dp0"
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File "%~dp0tools\build.ps1" %*
if errorlevel 1 (
    echo Build failed.
    exit /b 1
)
echo Build complete: bin\SystemAudioRecorder.exe
endlocal
