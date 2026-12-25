@echo off
rem Restarts the server in a window of its own. release.ps1 has Windows open this, so the server belongs to nobody else.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0run.ps1" -Restart
