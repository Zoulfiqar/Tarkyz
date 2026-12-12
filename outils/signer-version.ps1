# Tarkyz - signature des versions publiees. A lancer sur le PC de l'auteur, avec Windows PowerShell
# 5.1 (celui de Windows) ou PowerShell 7.
#
# La mise a jour en un clic (installer\mise-a-jour.ps1) n'installe une version que si sa signature
# correspond a une cle publique ecrite dans ce script. La cle privee ne va jamais sur GitHub : un
# compte ou un jeton GitHub vole ne suffit donc pas a faire installer une version piegee.
#
# Une seule fois, creer la cle (depuis le dossier Tarkyz) :
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\outils\signer-version.ps1 -NouvelleCle
#   (puis commiter installer\mise-a-jour.ps1, et garder une copie de la cle et du mot de passe
#    hors de ce PC, sur une cle USB par exemple)
#
# A chaque version, une fois le brouillon cree par la compilation sur GitHub :
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\outils\signer-version.ps1 -Version v0.4
#   Avec l'outil gh, le zip est telecharge depuis le brouillon et la signature y est ajoutee.
#   Sans gh : telecharger le zip du brouillon, ajouter -Zip <chemin du zip>, puis deposer a la main
#   le fichier Tarkyz-installation.zip.sig dans le brouillon. Il reste a relire et publier.

param(
    [string]$Version,
    [switch]$NouvelleCle,
    [string]$Cle = (Join-Path $HOME "tarkyz-publication.cle"),
    [string]$Zip
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version 2

$repo = "Zoulfiqar/Tarkyz"
$updater = Join-Path (Split-Path -Parent $PSScriptRoot) "installer\mise-a-jour.ps1"
$marker = "# CLE-DE-PUBLICATION"
$iterations = 600000
$sha256 = [Security.Cryptography.HashAlgorithmName]::SHA256
$pss = [Security.Cryptography.RSASignaturePadding]::Pss

function Read-Password([string]$prompt) {
    $secure = Read-Host $prompt -AsSecureString
    (New-Object Net.NetworkCredential("", $secure)).Password
}

# 32 octets pour AES-256, 32 pour HMAC-SHA256, tires du mot de passe (PBKDF2-SHA256).
function Get-FileKeys([string]$password, [byte[]]$salt, [int]$rounds) {
    $kdf = [Security.Cryptography.Rfc2898DeriveBytes]::new($password, $salt, $rounds, $sha256)
    try { , $kdf.GetBytes(64) } finally { $kdf.Dispose() }
}

function Get-Mac([byte[]]$keys, [byte[]]$data) {
    $hmac = [Security.Cryptography.HMACSHA256]::new([byte[]]$keys[32..63])
    try { , $hmac.ComputeHash($data) } finally { $hmac.Dispose() }
}

function Protect-PrivateKey([string]$xml, [string]$password) {
    $random = [Security.Cryptography.RandomNumberGenerator]::Create()
    $salt = [byte[]]::new(16); $random.GetBytes($salt); $random.Dispose()
    $keys = Get-FileKeys $password $salt $iterations
    $aes = [Security.Cryptography.Aes]::Create()
    $aes.Key = [byte[]]$keys[0..31]
    $aes.GenerateIV()
    $plain = [Text.Encoding]::UTF8.GetBytes($xml)
    $cipher = $aes.CreateEncryptor().TransformFinalBlock($plain, 0, $plain.Length)
    $iv = $aes.IV
    $aes.Dispose()
    $mac = Get-Mac $keys ([byte[]]($iv + $cipher))
    [ordered]@{
        format = "tarkyz-cle-1"; kdf = "pbkdf2-sha256"; iterations = $iterations
        salt = [Convert]::ToBase64String($salt); iv = [Convert]::ToBase64String($iv)
        data = [Convert]::ToBase64String($cipher); mac = [Convert]::ToBase64String($mac)
    } | ConvertTo-Json
}

function Unprotect-PrivateKey([string]$path, [string]$password) {
    $file = Get-Content $path -Raw | ConvertFrom-Json
    if ($file.format -ne "tarkyz-cle-1") { throw "$path n'est pas une cle de publication Tarkyz." }
    $iv = [Convert]::FromBase64String($file.iv)
    $cipher = [Convert]::FromBase64String($file.data)
    $keys = Get-FileKeys $password ([Convert]::FromBase64String($file.salt)) ([int]$file.iterations)
    $mac = Get-Mac $keys ([byte[]]($iv + $cipher))
    if ([Convert]::ToBase64String($mac) -ne $file.mac) { throw "Mauvais mot de passe, ou fichier de cle abime." }
    $aes = [Security.Cryptography.Aes]::Create()
    $aes.Key = [byte[]]$keys[0..31]
    $aes.IV = $iv
    try { [Text.Encoding]::UTF8.GetString($aes.CreateDecryptor().TransformFinalBlock($cipher, 0, $cipher.Length)) }
    finally { $aes.Dispose() }
}

# Doit rester identique au message verifie par Test-Signature dans installer\mise-a-jour.ps1.
function Get-Message([string]$tag, [string]$hash) {
    [Text.Encoding]::UTF8.GetBytes("Tarkyz-installation.zip`n$tag`n$($hash.ToLowerInvariant())`n")
}

function Get-PinnedKeys {
    $text = Get-Content $updater -Raw
    [regex]::Matches($text, "'(<RSAKeyValue>.*?</RSAKeyValue>)'") | ForEach-Object { $_.Groups[1].Value }
}

function Test-Gh { [bool](Get-Command gh -ErrorAction SilentlyContinue) }

if ($NouvelleCle) {
    if (Test-Path $Cle) { throw "$Cle existe deja : choisis un autre chemin avec -Cle, ou garde celle-ci." }
    $text = Get-Content $updater -Raw
    if (-not $text.Contains($marker)) { throw "Repere $marker introuvable dans $updater" }
    $password = Read-Password "Mot de passe de la cle (long, et note-le en lieu sur)"
    if ($password.Length -lt 12) { throw "Choisis un mot de passe d'au moins 12 caracteres." }
    if ($password -ne (Read-Password "Le meme, encore une fois")) { throw "Les deux mots de passe different." }

    Write-Host "Creation de la cle (quelques secondes)..." -ForegroundColor Cyan
    # Cree en memoire seulement : rien n'est garde dans le magasin de cles de Windows.
    $rsa = [Security.Cryptography.RSACryptoServiceProvider]::new(3072)
    $rsa.PersistKeyInCsp = $false
    $private = $rsa.ToXmlString($true)
    $public = $rsa.ToXmlString($false)
    $rsa.Dispose()
    [IO.File]::WriteAllText($Cle, (Protect-PrivateKey $private $password))

    # Relit la cle tout de suite : un fichier qu'on ne pourrait pas rouvrir ne sert a rien.
    if ((Unprotect-PrivateKey $Cle $password) -ne $private) { throw "La cle enregistree ne se relit pas." }

    [IO.File]::WriteAllText($updater, $text.Replace($marker, "'$public'`n    $marker"))
    Write-Host "Cle privee : $Cle" -ForegroundColor Green
    Write-Host "Cle publique ajoutee a installer\mise-a-jour.ps1 : commite ce fichier." -ForegroundColor Green
    Write-Host "Garde une copie de la cle privee et du mot de passe hors de ce PC. Ne la mets jamais sur GitHub." -ForegroundColor Yellow
    return
}

if ($Version -notmatch '^v\d{1,4}\.\d{1,4}(\.\d{1,4})?$') { throw "Donne la version comme son tag : -Version v0.4 (ou -NouvelleCle)" }
if (-not (Test-Path $Cle)) { throw "Cle introuvable : $Cle (cree-la avec -NouvelleCle)" }
$keys = @(Get-PinnedKeys)
if ($keys.Count -eq 0) { throw "installer\mise-a-jour.ps1 ne contient aucune cle publique." }

$work = Join-Path ([IO.Path]::GetTempPath()) "tarkyz-signature-$Version"
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory $work | Out-Null
$downloaded = $false
try {
    if (-not $Zip) {
        if (-not (Test-Gh)) { throw "L'outil gh n'est pas installe : telecharge le zip du brouillon et ajoute -Zip <chemin>." }
        Write-Host "Telechargement du zip du brouillon $Version..." -ForegroundColor Cyan
        gh release download $Version --repo $repo --pattern "Tarkyz-installation.zip*" --dir $work
        if ($LASTEXITCODE -ne 0) { throw "gh n'a pas pu telecharger la version $Version." }
        $Zip = Join-Path $work "Tarkyz-installation.zip"
        $downloaded = $true
        # L'empreinte calculee par la compilation doit correspondre au zip qu'on va signer.
        $expected = ((Get-Content "$Zip.sha256" -Raw).Trim() -split "\s+")[0]
        if ((Get-FileHash $Zip -Algorithm SHA256).Hash -ne $expected) { throw "Le zip ne correspond pas a son empreinte .sha256." }
    }
    $hash = (Get-FileHash $Zip -Algorithm SHA256).Hash
    Write-Host "SHA-256 : $($hash.ToLowerInvariant())"

    $rsa = [Security.Cryptography.RSACng]::new()
    $rsa.FromXmlString((Unprotect-PrivateKey $Cle (Read-Password "Mot de passe de la cle")))
    $message = Get-Message $Version $hash
    $signature = $rsa.SignData($message, $sha256, $pss)
    $rsa.Dispose()

    # Verifie avec les cles du script de mise a jour, comme le fera le PC de l'utilisateur.
    $ok = $false
    foreach ($key in $keys) {
        $check = [Security.Cryptography.RSACng]::new()
        $check.FromXmlString($key)
        if ($check.VerifyData($message, $signature, $sha256, $pss)) { $ok = $true }
        $check.Dispose()
    }
    if (-not $ok) { throw "Cette cle ne correspond a aucune cle publique de installer\mise-a-jour.ps1." }

    $sig = Join-Path $work "Tarkyz-installation.zip.sig"
    [IO.File]::WriteAllText($sig, [Convert]::ToBase64String($signature))
    if (Test-Gh) {
        gh release upload $Version $sig --repo $repo --clobber
        if ($LASTEXITCODE -ne 0) { throw "gh n'a pas pu ajouter la signature a $Version. Elle est dans $sig" }
        Write-Host "Signature ajoutee a $Version. Relis le brouillon, puis publie-le." -ForegroundColor Green
    }
    else {
        Write-Host "Signature prete : $sig" -ForegroundColor Green
        Write-Host "Depose ce fichier dans le brouillon $Version sur GitHub, relis-le, puis publie-le."
    }
}
finally {
    if ($downloaded -and (Test-Path $Zip)) { Remove-Item $Zip -Force }
}
