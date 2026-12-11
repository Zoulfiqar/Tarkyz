# Tarkyz - installation des services Windows
# A lancer dans PowerShell en tant qu'ADMINISTRATEUR, depuis le dossier Tarkyz :
#   powershell -ExecutionPolicy Bypass -File .\installer\install.ps1
#
# Sur une machine sans SDK .NET (ex. la VM de test), passer un dossier deja compile
# contenant Service\, Watchdog\ et App\ (publication autonome) :
#   powershell -ExecutionPolicy Bypass -File .\installer\install.ps1 -Prebuilt .\build

param([string]$Prebuilt)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$installDir = "$env:ProgramFiles\Tarkyz"

if ($Prebuilt) {
    Write-Host "1/4 Copie des fichiers deja compiles depuis $Prebuilt..." -ForegroundColor Cyan
    foreach ($part in "Service", "Watchdog", "App") {
        if (-not (Test-Path "$Prebuilt\$part")) { throw "Dossier manquant : $Prebuilt\$part" }
    }
    # Les services tournent peut-etre deja (reinstallation) : on les arrete avant de copier.
    foreach ($name in "TarkyzWatchdog", "TarkyzService") {
        Stop-Service $name -Force -ErrorAction SilentlyContinue
    }
    # L'interface ouverte verrouillerait ses propres fichiers.
    Get-Process Tarkyz -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2
    foreach ($part in "Service", "Watchdog", "App") {
        New-Item -ItemType Directory -Force "$installDir\$part" | Out-Null
        Copy-Item "$Prebuilt\$part\*" "$installDir\$part" -Recurse -Force
    }
}
else {
    Write-Host "1/4 Compilation (Release)..." -ForegroundColor Cyan
    dotnet publish "$root\src\Tarkyz.Service\Tarkyz.Service.csproj"   -c Release -o "$installDir\Service"
    dotnet publish "$root\src\Tarkyz.Watchdog\Tarkyz.Watchdog.csproj" -c Release -o "$installDir\Watchdog"
    dotnet publish "$root\src\Tarkyz.UI\Tarkyz.UI.csproj"             -c Release -o "$installDir\App"
}

Write-Host "2/4 Creation des services..." -ForegroundColor Cyan
foreach ($svc in @(
    @{ Name = "TarkyzService";  Exe = "$installDir\Service\TarkyzService.exe";   Display = "Tarkyz - Moteur de blocage" },
    @{ Name = "TarkyzWatchdog"; Exe = "$installDir\Watchdog\TarkyzWatchdog.exe"; Display = "Tarkyz - Surveillance" }
)) {
    if (Get-Service $svc.Name -ErrorAction SilentlyContinue) {
        Stop-Service $svc.Name -Force -ErrorAction SilentlyContinue
        sc.exe delete $svc.Name | Out-Null
        Start-Sleep -Seconds 2
    }
    New-Service -Name $svc.Name -BinaryPathName "`"$($svc.Exe)`"" -DisplayName $svc.Display -StartupType Automatic | Out-Null

    # Redemarrage automatique en cas de plantage / arret force du processus
    sc.exe failure $svc.Name reset= 86400 actions= restart/2000/restart/2000/restart/5000 | Out-Null
}

Write-Host "3/4 Demarrage..." -ForegroundColor Cyan
Start-Service TarkyzService
Start-Service TarkyzWatchdog

Write-Host "4/4 Lancement de l'appli au demarrage de session..." -ForegroundColor Cyan
$startup = [Environment]::GetFolderPath("CommonStartup")
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut("$startup\Tarkyz.lnk")
$lnk.TargetPath = "$installDir\App\Tarkyz.exe"
$lnk.Save()

# Raccourci dans le menu Demarrer
$lnk = $shell.CreateShortcut("$([Environment]::GetFolderPath('CommonPrograms'))\Tarkyz.lnk")
$lnk.TargetPath = "$installDir\App\Tarkyz.exe"
$lnk.Save()

Write-Host "Tarkyz est installe. Il s'ouvre, et tu le retrouveras dans le menu Demarrer." -ForegroundColor Green
# Par l'explorateur : l'appli s'ouvre ainsi sans droits administrateur.
Start-Process explorer.exe "`"$installDir\App\Tarkyz.exe`""
