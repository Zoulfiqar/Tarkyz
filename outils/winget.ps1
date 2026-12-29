# Prepare la fiche winget d'une version deja publiee, pour que « winget install Zoulfiqar.Tarkyz » marche.
# N'installe rien et n'envoie rien : il ecrit trois fichiers dans dist\winget, et les fait verifier par winget.
#   powershell -NoProfile -ExecutionPolicy Bypass -File .\outils\winget.ps1 [-Version v0.9]
# Sans -Version : la derniere version publiee. Ensuite, l'auteur propose le dossier a microsoft/winget-pkgs.

param([string]$Version)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$id = "Zoulfiqar.Tarkyz"
$site = "https://github.com/Zoulfiqar/Tarkyz"
$schema = "1.12.0"

$which = if ($Version) { "tags/$Version" } else { "latest" }
$release = Invoke-RestMethod "https://api.github.com/repos/Zoulfiqar/Tarkyz/releases/$which"
if ($release.draft -or $release.prerelease) { throw "$($release.tag_name) n'est pas encore publiee." }
if ($release.tag_name -notmatch '^v(\d+(\.\d+){1,3})$') { throw "Version inattendue : $($release.tag_name)" }
$number = $Matches[1]

$exe = $release.assets | Where-Object { $_.name -eq "Tarkyz-installation.exe" }
if (-not $exe) { throw "Pas de Tarkyz-installation.exe dans $($release.tag_name)." }
# L'empreinte calculee par GitHub, comparee a celle que la CI a publiee a cote.
if ($exe.digest -notmatch '^sha256:([0-9a-f]{64})$') { throw "GitHub ne donne pas l'empreinte de l'installateur." }
$hash = $Matches[1]
$published = Invoke-WebRequest "$($exe.browser_download_url).sha256" -UseBasicParsing
$text = if ($published.Content -is [byte[]]) { [Text.Encoding]::UTF8.GetString($published.Content) } else { $published.Content }
if ($text.Trim([char]0xFEFF, ' ', "`r", "`n").Split(' ')[0] -ne $hash) { throw "Les deux empreintes de l'installateur different : ne publie rien." }

# PowerShell 7 lit la date tout seul, Windows PowerShell la laisse en texte.
$date = ([datetime]$release.published_at).ToUniversalTime().ToString("yyyy-MM-dd")
$folder = Join-Path (Split-Path -Parent $PSScriptRoot) "dist\winget\manifests\z\Zoulfiqar\Tarkyz\$number"
New-Item -ItemType Directory -Force $folder | Out-Null

$files = @{}
$files["$id.yaml"] = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $number
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
"@
$files["$id.installer.yaml"] = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $number
MinimumOSVersion: 10.0.0.0
InstallerType: inno
Scope: machine
ElevationRequirement: elevatesSelf
UpgradeBehavior: install
ProductCode: Tarkyz
ReleaseDate: $date
Installers:
- Architecture: x64
  InstallerUrl: $($exe.browser_download_url)
  InstallerSha256: $($hash.ToUpper())
ManifestType: installer
ManifestVersion: $schema
"@
$files["$id.locale.en-US.yaml"] = @"
# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $number
PackageLocale: en-US
Publisher: Tarkyz
PublisherUrl: https://github.com/Zoulfiqar
PublisherSupportUrl: $site/issues
PackageName: Tarkyz
PackageUrl: $site
License: MIT
LicenseUrl: $site/blob/main/LICENSE
ShortDescription: A free app and website blocker for Windows, with schedules, a strict mode and a Pomodoro timer.
Description: |-
  Tarkyz closes the apps and websites that distract you, when you decide.
  It installs two Windows services and edits its own section of the hosts file, so it asks for administrator rights.
  No account, no ads, no telemetry.
Moniker: tarkyz
Tags:
- app-blocker
- focus
- pomodoro
- productivity
- screen-time
- website-blocker
ReleaseNotesUrl: $($release.html_url)
ManifestType: defaultLocale
ManifestVersion: $schema
"@

$utf8 = New-Object Text.UTF8Encoding $false
foreach ($name in $files.Keys) { [IO.File]::WriteAllText("$folder\$name", $files[$name].Replace("`r`n", "`n") + "`n", $utf8) }

winget validate --manifest $folder --disable-interactivity
if ($LASTEXITCODE -ne 0) { throw "winget refuse cette fiche." }
Write-Host "Fiche prete pour Tarkyz $number : $folder" -ForegroundColor Green
