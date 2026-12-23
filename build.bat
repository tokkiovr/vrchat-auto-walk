@echo off
rem Builds "VRChat Auto Walk.exe" with the C# compiler that comes with Windows.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:winexe /win32icon:AutoWalk.ico /resource:AutoWalk.ico "/out:VRChat Auto Walk.exe" AutoWalk.cs
if errorlevel 1 (echo Build failed. If Auto Walk is running, exit it from the tray first.) else echo Built "VRChat Auto Walk.exe".
if not "%1"=="/q" pause
