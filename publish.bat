@echo off
set VERSION=%1
if "%VERSION%"=="" set VERSION=1.0.0
dotnet publish Vibes/Vibes.csproj -c Release -r win-x64 -p:Version=%VERSION% -o publish
