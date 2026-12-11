@echo off
rem Installe Tarkyz en un double-clic : demande les droits administrateur, puis lance install.ps1.
rem Ce fichier va a cote des dossiers "build" et "installer".
title Installation de Tarkyz

if not exist "%~dp0build\App\Tarkyz.exe" (
    echo Extrais d'abord tout le dossier compresse : clic droit, "Extraire tout".
    pause
    exit /b 1
)

net session >nul 2>&1
if errorlevel 1 (
    set "SELF=%~f0"
    powershell -NoProfile -Command "Start-Process -FilePath $env:SELF -Verb RunAs"
    exit /b
)

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\install.ps1" -Prebuilt "%~dp0build"
pause
