@echo off
rem Opens the admin window: every account, with premium, kicking, banning and renaming.
rem It only works on the PC the server runs on, and the server has to be running.
set "URL=http://localhost:5180/admin"
set "EDGE=%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe"
if not exist "%EDGE%" set "EDGE=%ProgramFiles%\Microsoft\Edge\Application\msedge.exe"
if exist "%EDGE%" (
    rem A window of its own, with no browser around it, kept apart from your own browsing.
    start "" "%EDGE%" --app=%URL% --window-size=1100,780 --user-data-dir="%LOCALAPPDATA%\WhileYouWereOut\admin-window" --no-first-run
) else (
    start "" %URL%
)
