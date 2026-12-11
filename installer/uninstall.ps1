# Tarkyz - desinstallation. Se lance aussi depuis Parametres > Applications.
# C'est la porte de sortie ultime : elle retire toujours les blocages proprement.

$ErrorActionPreference = "Continue"
$installDir = "$env:ProgramFiles\Tarkyz"

$me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Start-Process "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -Verb RunAs -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    exit
}
Set-Location $env:SystemRoot   # pour ne pas occuper le dossier a supprimer

function Remove-Folder([string]$path) {
    # Contrairement a Remove-Item, ne suit jamais un lien vers un autre dossier.
    try { if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path, $true) } }
    catch { Write-Host "Il reste des fichiers dans $path : tu peux les supprimer a la main." -ForegroundColor Yellow }
}

if ((Read-Host "Desinstaller Tarkyz ? (o/N)").Trim() -ne "o") { exit }

# Desinstaller reste toujours possible, mais pas sur un coup de tete.
$strict = $false
try {
    $rules = Get-Content "$env:ProgramData\Tarkyz\rules.json" -Raw -ErrorAction Stop | ConvertFrom-Json
    $strict = [bool]($rules | ForEach-Object { $_ } | Where-Object { $_.StrictMode -and $_.Enabled })
} catch { }
if ($strict) {
    Write-Host "Tu as des regles en mode strict. Pour desinstaller quand meme, recopie cette phrase :" -ForegroundColor Yellow
    $phrase = "je renonce a mon objectif aujourd'hui et je l'assume"
    Write-Host "  $phrase"
    if ((Read-Host "Ta phrase").Trim() -ne $phrase) {
        Write-Host "Ce n'est pas la bonne phrase : rien n'a change." -ForegroundColor Green
        Start-Sleep -Seconds 4
        exit 1
    }
}
$deleteData = (Read-Host "Supprimer aussi tes regles, ton profil et ton temps d'ecran ? (o/N)").Trim() -eq "o"

# Desactives d'abord, sinon ils se relancent l'un l'autre.
foreach ($name in "TarkyzWatchdog", "TarkyzService") {
    Set-Service $name -StartupType Disabled -ErrorAction SilentlyContinue
}
foreach ($name in "TarkyzWatchdog", "TarkyzService") {
    Stop-Service $name -Force -ErrorAction SilentlyContinue
    sc.exe delete $name | Out-Null
}
Get-Process Tarkyz, TarkyzService, TarkyzWatchdog -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

# Retirer le bloc Tarkyz du fichier hosts, et lui seul (Latin-1 : les autres lignes restent intactes).
$hostsFile = "$env:SystemRoot\System32\drivers\etc\hosts"
try {
    $encoding = [Text.Encoding]::GetEncoding(28591)
    $out = New-Object Collections.Generic.List[string]
    $inside = $false
    $found = $false
    foreach ($line in [IO.File]::ReadAllLines($hostsFile, $encoding)) {
        $text = $line.Trim()
        if ($text -eq "# >>> Tarkyz managed block (do not edit by hand) >>>") { $inside = $true; $found = $true; continue }
        if ($text -eq "# <<< Tarkyz managed block <<<") { $inside = $false; continue }
        if ($inside -and ($text.StartsWith("127.0.0.1`t") -or $text.StartsWith("::1`t"))) { continue }
        $out.Add($line)
    }
    if ($found) { [IO.File]::WriteAllLines($hostsFile, $out, $encoding) }
}
catch {
    Write-Host "Le fichier hosts n'a pas pu etre nettoye : $($_.Exception.Message)" -ForegroundColor Yellow
}
ipconfig /flushdns | Out-Null

Remove-Item "$([Environment]::GetFolderPath('CommonStartup'))\Tarkyz.lnk" -ErrorAction SilentlyContinue
Remove-Item "$([Environment]::GetFolderPath('CommonPrograms'))\Tarkyz.lnk" -ErrorAction SilentlyContinue
Remove-Item "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Tarkyz" -Recurse -ErrorAction SilentlyContinue
foreach ($browser in "Microsoft\Edge", "Google\Chrome", "Mozilla") {
    Remove-Item "HKLM:\SOFTWARE\$browser\NativeMessagingHosts\com.tarkyz.navigateur" -Recurse -ErrorAction SilentlyContinue
}
Remove-Folder $installDir
if ($deleteData) {
    Remove-Folder "$env:ProgramData\Tarkyz"
    Remove-Folder "$env:LOCALAPPDATA\Tarkyz"
}

Write-Host "Tarkyz est desinstalle." -ForegroundColor Green
Start-Sleep -Seconds 4
