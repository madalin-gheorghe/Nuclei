@echo off
setlocal
set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules;%ProgramFiles%\WindowsPowerShell\Modules"
powershell.exe -NoProfile -STA -ExecutionPolicy RemoteSigned -File "%~dp0Review-Remaining.ps1" -OpenReview
set "result=%errorlevel%"
if not "%result%"=="0" pause
exit /b %result%
