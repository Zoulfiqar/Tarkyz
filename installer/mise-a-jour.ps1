# Tarkyz - mise a jour. Lancee par le bouton "installer" de l'appli, avec les droits administrateur.
#
# Ce script vit dans Program Files et telecharge lui-meme, dans un dossier reserve aux
# administrateurs : aucun autre programme ne peut glisser ses fichiers a la place.
# -Force : reinstalle la derniere version publiee, meme si elle n'est pas plus recente.

param([switch]$Force)

$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"
try { $Host.UI.RawUI.WindowTitle = "Mise a jour de Tarkyz" } catch { }

$installDir = "$env:ProgramFiles\Tarkyz"
$stage = "$installDir\telechargement"
$site = "https://github.com/Zoulfiqar/Tarkyz/releases"

function Remove-Folder([string]$path) {
    # Contrairement a Remove-Item, ne suit jamais un lien vers un autre dossier.
    if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path, $true) }
}

function ConvertTo-Version([string]$text) {
    $parts = @($text.Split(".")) + "0", "0"
    New-Object Version ([int]$parts[0]), ([int]$parts[1]), ([int]$parts[2])
}

$code = 0
try {
    $me = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $me.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw "Il faut les droits administrateur." }
    if ($PSScriptRoot -ne $installDir) { throw "Ce script se lance depuis Tarkyz, une fois installe." }
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

    # "latest" renvoie vers la page de la derniere version : son nom est la fin de l'adresse.
    $request = [Net.WebRequest]::Create("$site/latest")
    $request.AllowAutoRedirect = $false
    $request.UserAgent = "Tarkyz"
    $request.Timeout = 30000
    $response = $request.GetResponse()
    $address = $response.Headers["Location"]
    $response.Close()
    if ($address -notmatch "^$([regex]::Escape($site))/tag/v(\d{1,4}\.\d{1,4}(\.\d{1,4})?)$") { throw "GitHub n'a pas donne de version." }
    $latest = $Matches[1]
    $installed = (Get-Item "$installDir\App\Tarkyz.exe").VersionInfo.ProductVersion.Split("+")[0]

    if (-not $Force -and (ConvertTo-Version $latest) -le (ConvertTo-Version $installed)) {
        Write-Host "Tarkyz $installed est deja la derniere version." -ForegroundColor Green
    }
    else {
        Write-Host "Telechargement de Tarkyz $latest (environ 150 Mo)..." -ForegroundColor Cyan
        Remove-Folder $stage
        New-Item -ItemType Directory $stage | Out-Null
        $zip = "$stage\Tarkyz-installation.zip"
        $web = New-Object Net.WebClient
        $web.Headers.Add("User-Agent", "Tarkyz")
        $web.DownloadFile("$site/download/v$latest/Tarkyz-installation.zip.sha256", "$zip.sha256")
        $web.DownloadFile("$site/download/v$latest/Tarkyz-installation.zip", $zip)

        Write-Host "Verification..." -ForegroundColor Cyan
        $expected = ([IO.File]::ReadAllText("$zip.sha256").Trim() -split "\s+")[0]
        if ($expected -notmatch "^[0-9a-fA-F]{64}$" -or (Get-FileHash $zip -Algorithm SHA256).Hash -ne $expected) {
            throw "Le fichier telecharge est abime ou a ete modifie : rien n'a ete installe."
        }

        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, "$stage\paquet")
        & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass `
            -File "$stage\paquet\installer\install.ps1" -Prebuilt "$stage\paquet\build"
        if ($LASTEXITCODE -ne 0) { throw "L'installation a echoue." }
    }
}
catch {
    $code = 1
    Write-Host "La mise a jour n'a pas abouti : $($_.Exception.Message)" -ForegroundColor Yellow
    Write-Host "Tu peux reessayer plus tard, ou la telecharger sur $site"
}
finally {
    try { Remove-Folder $stage } catch { }
}
Start-Sleep -Seconds $(if ($code) { 20 } else { 3 })
exit $code
