@echo off
setlocal
call "%~dp0Tools\Environment.cmd"
cd /d "%PROJECT_ROOT%"
"%DOTNET_ROOT%\dotnet.exe" build "Game\Threadbound.csproj" --nologo -v minimal -p:NuGetAudit=false -p:RestoreIgnoreFailedSources=true
if errorlevel 1 exit /b 1
start "" "%GODOT_GUI%" --path "%PROJECT_ROOT%\Game"
