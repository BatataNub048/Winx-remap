@echo off
setlocal DisableDelayedExpansion
"%~dp0WinxSetup.exe" %*
if errorlevel 1 pause
