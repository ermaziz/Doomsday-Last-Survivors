@echo off
setlocal
set "PATH=%PATH%;C:\Program Files\7-Zip"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish-all.ps1" %*
set "EXITCODE=%ERRORLEVEL%"
endlocal & exit /b %EXITCODE%
