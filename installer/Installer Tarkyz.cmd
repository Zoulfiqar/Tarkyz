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

echo Tarkyz va :
echo   - installer deux services Windows qui appliquent tes blocages ;
echo   - modifier le fichier hosts de Windows pour bloquer les sites ;
echo   - fermer les applis que tu auras choisi de bloquer ;
echo   - s'ouvrir a chaque demarrage de session.
echo.
echo Pour tout retirer : Parametres, Applications, Tarkyz, Desinstaller.
echo Ferme cette fenetre pour annuler, ou appuie sur une touche pour installer.
pause >nul

powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0installer\install.ps1" -Prebuilt "%~dp0build"
pause
