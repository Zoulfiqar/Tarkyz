# Prepare les deux fichiers a envoyer aux boutiques d'extensions, dans dist\ :
#   powershell -ExecutionPolicy Bypass -File .\extension\preparer.ps1

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dist = "$root\dist"
New-Item -ItemType Directory -Force $dist | Out-Null

foreach ($browser in "edge", "firefox") {
    $stage = Join-Path ([IO.Path]::GetTempPath()) "tarkyz-$browser-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $stage | Out-Null
    try {
        Copy-Item "$PSScriptRoot\*" $stage -Recurse -Exclude "*.ps1"

        # Chaque boutique refuse, ou signale, ce qui ne concerne que l'autre.
        $manifest = [IO.File]::ReadAllText("$PSScriptRoot\manifest.json") | ConvertFrom-Json
        $manifest.PSObject.Properties.Remove("key")   # sert seulement aux essais : la boutique donne la sienne
        if ($browser -eq "edge") {
            $manifest.PSObject.Properties.Remove("browser_specific_settings")
            $manifest.background.PSObject.Properties.Remove("scripts")
        }
        else {
            $manifest.PSObject.Properties.Remove("minimum_chrome_version")
            $manifest.background.PSObject.Properties.Remove("service_worker")
        }
        [IO.File]::WriteAllText("$stage\manifest.json", ($manifest | ConvertTo-Json -Depth 6))

        # tar plutot que Compress-Archive, dont les chemins en \ sont refuses par Firefox.
        $zip = "$dist\tarkyz-$browser.zip"
        if (Test-Path $zip) { Remove-Item $zip }
        $names = @(Get-ChildItem $stage | ForEach-Object Name)
        & "$env:SystemRoot\System32\tar.exe" -a -c -f $zip -C $stage @names
        if ($LASTEXITCODE -ne 0) { throw "La preparation pour $browser a echoue." }
        Write-Host "Pret : $zip"
    }
    finally { [IO.Directory]::Delete($stage, $true) }
}
