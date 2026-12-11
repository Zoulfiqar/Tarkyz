# Tarkyz - desinstallation (PowerShell ADMINISTRATEUR)
# Remarque : si une regle en Mode Strict est active, utilise d'abord le deblocage
# d'urgence dans l'appli. Ce script reste la porte de sortie ultime : il retire
# toujours les blocages proprement (fichier hosts + executables masques).

$ErrorActionPreference = "Continue"
$installDir = "$env:ProgramFiles\Tarkyz"

# Arreter le watchdog EN PREMIER, sinon il relance le service aussitot.
foreach ($name in @("TarkyzWatchdog", "TarkyzService")) {
    Stop-Service $name -Force -ErrorAction SilentlyContinue
    sc.exe delete $name | Out-Null
}

# Nettoyer le bloc Tarkyz du fichier hosts
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"
$lines = Get-Content $hosts
$out = @(); $inside = $false
foreach ($l in $lines) {
    if ($l.Trim() -like "# >>> Tarkyz managed block*") { $inside = $true; continue }
    if ($l.Trim() -like "# <<< Tarkyz managed block*") { $inside = $false; continue }
    if (-not $inside) { $out += $l }
}
Set-Content -Path $hosts -Value $out
ipconfig /flushdns | Out-Null

# Restaurer les executables masques
$manifest = "$env:ProgramData\Tarkyz\hidden_exes.json"
if (Test-Path $manifest) {
    foreach ($e in (Get-Content $manifest -Raw | ConvertFrom-Json)) {
        if (Test-Path $e.BackupPath) {
            Remove-Item $e.OriginalPath -Force -ErrorAction SilentlyContinue
            Move-Item $e.BackupPath $e.OriginalPath -Force
        }
    }
}

Remove-Item "$([Environment]::GetFolderPath('CommonStartup'))\Tarkyz.lnk" -ErrorAction SilentlyContinue
Remove-Item "$([Environment]::GetFolderPath('CommonPrograms'))\Tarkyz.lnk" -ErrorAction SilentlyContinue
Get-Process Tarkyz -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
Remove-Item $installDir -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "Tarkyz desinstalle. (Les regles restent dans $env:ProgramData\Tarkyz si tu reinstalles.)" -ForegroundColor Green
