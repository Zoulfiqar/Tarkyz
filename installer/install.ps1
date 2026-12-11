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
$new = "$installDir\nouveau"
$parts = "Service", "Watchdog", "App"
# Le gardien en premier, sinon il relance le service aussitot.
$services = @(
    @{ Name = "TarkyzWatchdog"; Exe = "$installDir\Watchdog\TarkyzWatchdog.exe"; Display = "Tarkyz - Surveillance"; About = "Relance le moteur de blocage de Tarkyz s'il s'arrete." },
    @{ Name = "TarkyzService";  Exe = "$installDir\Service\TarkyzService.exe";   Display = "Tarkyz - Moteur de blocage"; About = "Bloque les applis et les sites choisis dans Tarkyz." }
)

$me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw "Ouvre PowerShell en administrateur, puis relance ce script." }
if (-not [Environment]::Is64BitOperatingSystem) { throw "Tarkyz demande un Windows 64 bits." }

function Remove-Folder([string]$path) {
    # Contrairement a Remove-Item, ne suit jamais un lien vers un autre dossier.
    if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path, $true) }
}

# Tout est prepare a cote d'abord : si ca echoue, la version en place n'a pas bouge.
Remove-Folder $new
if ($Prebuilt) {
    Write-Host "1/4 Copie des fichiers..." -ForegroundColor Cyan
    foreach ($part in $parts) {
        if (-not (Test-Path "$Prebuilt\$part\*.exe")) { throw "Dossier manquant ou vide : $Prebuilt\$part" }
    }
    foreach ($part in $parts) {
        New-Item -ItemType Directory -Force "$new\$part" | Out-Null
        Copy-Item "$Prebuilt\$part\*" "$new\$part" -Recurse -Force
    }
}
else {
    Write-Host "1/4 Compilation (Release)..." -ForegroundColor Cyan
    foreach ($project in @("Service", "Service"), @("Watchdog", "Watchdog"), @("UI", "App")) {
        dotnet publish "$root\src\Tarkyz.$($project[0])\Tarkyz.$($project[0]).csproj" -c Release -o "$new\$($project[1])"
        if ($LASTEXITCODE -ne 0) { throw "La compilation a echoue." }
    }
}

Write-Host "2/4 Mise en place..." -ForegroundColor Cyan
try {
    # Une version deja installee : ses services sont desactives avant d'etre arretes, sinon ils se relancent l'un l'autre.
    $existing = @($services | Where-Object { Get-Service $_.Name -ErrorAction SilentlyContinue })
    foreach ($svc in $existing) { Set-Service $svc.Name -StartupType Disabled }
    foreach ($svc in $existing) { Stop-Service $svc.Name -Force }
    # L'appli ouverte verrouillerait ses propres fichiers.
    Get-Process Tarkyz, TarkyzService, TarkyzWatchdog -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 2

    foreach ($part in $parts) {
        Remove-Folder "$installDir\$part"
        [IO.Directory]::Move("$new\$part", "$installDir\$part")
    }
    Remove-Folder $new

    foreach ($svc in $services) {
        if (-not (Get-Service $svc.Name -ErrorAction SilentlyContinue)) {
            New-Service -Name $svc.Name -BinaryPathName "`"$($svc.Exe)`"" -DisplayName $svc.Display -Description $svc.About -StartupType Automatic | Out-Null
        }
        # Redemarrage automatique en cas de plantage / arret force du processus
        sc.exe failure $svc.Name reset= 86400 actions= restart/2000/restart/2000/restart/5000 | Out-Null
    }
}
finally {
    # Meme si quelque chose a echoue, les services deja la repartent.
    Write-Host "3/4 Demarrage..." -ForegroundColor Cyan
    foreach ($name in "TarkyzService", "TarkyzWatchdog") {
        if (Get-Service $name -ErrorAction SilentlyContinue) {
            Set-Service $name -StartupType Automatic -ErrorAction Continue
            Start-Service $name -ErrorAction Continue
        }
    }
}
Start-Sleep -Seconds 2
foreach ($svc in $services) {
    if ((Get-Service $svc.Name).Status -ne "Running") { throw "Le service $($svc.Name) n'a pas demarre." }
}

Write-Host "4/4 Raccourcis..." -ForegroundColor Cyan
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut("$([Environment]::GetFolderPath('CommonStartup'))\Tarkyz.lnk")
$lnk.TargetPath = "$installDir\App\Tarkyz.exe"
$lnk.Arguments = "--demarrage"   # reste discret pres de l'horloge
$lnk.Save()

$lnk = $shell.CreateShortcut("$([Environment]::GetFolderPath('CommonPrograms'))\Tarkyz.lnk")
$lnk.TargetPath = "$installDir\App\Tarkyz.exe"
$lnk.Save()

# L'extension de navigateur a le droit de demander a Tarkyz quels sites sont bloques, et rien d'autre.
$bridge = "$installDir\Navigateur"
New-Item -ItemType Directory -Force $bridge | Out-Null
$hostName = "com.tarkyz.navigateur"
$common = [ordered]@{ name = $hostName; description = "Tarkyz"; path = "$installDir\App\Tarkyz.exe"; type = "stdio" }
$manifests = @{
    "chromium.json" = $common + @{ allowed_origins = @("chrome-extension://lpiecbkneelkjkfjkbpaelcdlomlkcma/") }
    "firefox.json"  = $common + @{ allowed_extensions = @("tarkyz@zoulfiqar.github.io") }
}
# L'extension elle-meme : on l'ajoute a son navigateur depuis ce dossier, qui suit les mises a jour.
if (Test-Path "$root\extension\manifest.json") {
    Remove-Folder "$installDir\Extension"
    Copy-Item "$root\extension" "$installDir\Extension" -Recurse -Exclude "*.ps1"
}
foreach ($file in $manifests.Keys) { [IO.File]::WriteAllText("$bridge\$file", (ConvertTo-Json $manifests[$file])) }
foreach ($browser in @("Microsoft\Edge", "chromium.json"), @("Google\Chrome", "chromium.json"), @("Mozilla", "firefox.json")) {
    $key = "HKLM:\SOFTWARE\$($browser[0])\NativeMessagingHosts\$hostName"
    New-Item $key -Force | Out-Null
    Set-Item $key -Value "$bridge\$($browser[1])"
}

# Tarkyz apparait dans Parametres > Applications, avec son bouton Desinstaller.
Copy-Item "$PSScriptRoot\uninstall.ps1", "$PSScriptRoot\mise-a-jour.ps1" $installDir -Force
$version = (Get-Item "$installDir\App\Tarkyz.exe").VersionInfo.ProductVersion.Split("+")[0]
$key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Tarkyz"
New-Item $key -Force | Out-Null
foreach ($value in @{
    DisplayName     = "Tarkyz"
    DisplayVersion  = $version
    Publisher       = "Tarkyz"
    DisplayIcon     = "$installDir\App\Tarkyz.exe"
    InstallLocation = $installDir
    UninstallString = "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -File `"$installDir\uninstall.ps1`""
}.GetEnumerator()) { New-ItemProperty $key -Name $value.Key -Value $value.Value -Force | Out-Null }
foreach ($flag in "NoModify", "NoRepair") { New-ItemProperty $key -Name $flag -Value 1 -PropertyType DWord -Force | Out-Null }

Write-Host "Tarkyz est installe. Il s'ouvre, et tu le retrouveras dans le menu Demarrer." -ForegroundColor Green
if (Test-Path "$installDir\Extension") { Write-Host "Extension pour ton navigateur, a ajouter si tu veux : $installDir\Extension" }
# Par l'explorateur : l'appli s'ouvre ainsi sans droits administrateur.
Start-Process explorer.exe "`"$installDir\App\Tarkyz.exe`""
