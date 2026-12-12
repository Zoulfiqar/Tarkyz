# Essai grandeur nature : installe Tarkyz, verifie les blocages et les triches, desinstalle.
# Change l'heure, le fichier hosts et les services : uniquement sur les machines jetables de GitHub.
#   powershell -File essai.ps1 -Package <dossier contenant build\ et installer\> [-Setup <Tarkyz-installation.exe>]
# Avec -Setup, la premiere installation passe par l'installateur, comme chez les gens.

param([Parameter(Mandatory)][string]$Package, [string]$Setup)

if ($env:GITHUB_ACTIONS -ne "true" -or $env:RUNNER_ENVIRONMENT -ne "github-hosted") {
    throw "Cet essai ne se lance que sur les machines de GitHub."
}

$ErrorActionPreference = "Stop"
$Package = (Resolve-Path $Package).Path
$installDir = "$env:ProgramFiles\Tarkyz"
$data = "$env:ProgramData\Tarkyz"
$local = "$env:LOCALAPPDATA\Tarkyz"
$app = "$installDir\App\Tarkyz.exe"
$hostsFile = "$env:SystemRoot\System32\drivers\etc\hosts"
$work = Join-Path $env:RUNNER_TEMP "essai"
$shots = Join-Path $env:RUNNER_TEMP "captures"
New-Item -ItemType Directory -Force $work, $shots | Out-Null

# Une erreur inattendue doit se voir sur la page de GitHub, avec la ligne en cause.
trap {
    Write-Host "::error title=Essai Tarkyz::Essai interrompu ligne $($_.InvocationInfo.ScriptLineNumber) : $($_.Exception.Message -replace '[\r\n]+', ' ')"
    exit 1
}

$script:passed = 0
$script:failures = @()

function Check([string]$name, [int]$seconds, [scriptblock]$test) {
    # Le chronometre ne depend pas de l'horloge, que l'essai deregle expres.
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $detail = ""
    do {
        try { $ok = [bool](& $test); $detail = "" } catch { $ok = $false; $detail = " ($($_.Exception.Message))" }
        if (-not $ok) { Start-Sleep -Milliseconds 500 }
    } while (-not $ok -and $watch.Elapsed.TotalSeconds -lt $seconds)
    if ($ok) {
        $script:passed++
        Write-Host ("[ok] {0} ({1:0} s)" -f $name, $watch.Elapsed.TotalSeconds) -ForegroundColor Green
    }
    else {
        $script:failures += $name
        Write-Host "::error title=Essai Tarkyz::$name$detail"
    }
}

function New-Rule([string[]]$Apps = @(), [string[]]$Sites = @(), [switch]$Session, [switch]$Strict) {
    $now = [DateTime]::UtcNow
    [ordered]@{
        Id = [Guid]::NewGuid().ToString("N"); Name = "Essai"; Enabled = $true; StrictMode = [bool]$Strict
        BlockedApps = $Apps; BlockedDomains = $Sites
        ManuallyActive = [bool]$Session
        ManualSessionStartedUtc = $(if ($Session) { $now.ToString("o") } else { $null })
        ManualSessionEndsUtc = $(if ($Session) { $now.AddMinutes(30).ToString("o") } else { $null })
        Schedule = $null; DailyLimitMinutes = $null; UsedSeconds = 0; UsedDay = $null
        CreatedUtc = $now.AddHours(-1).ToString("o")
    }
}

function Set-Rules([object[]]$rules) {
    $json = ConvertTo-Json -InputObject @($rules) -Depth 6
    $file = "$data\rules.json"
    for ($try = 1; ; $try++) {
        try {
            [IO.File]::WriteAllText("$file.essai", $json)
            icacls "$file.essai" /setowner "*S-1-5-32-544" | Out-Null
            if (Test-Path $file) { [IO.File]::Replace("$file.essai", $file, [NullString]::Value) } else { [IO.File]::Move("$file.essai", $file) }
            return
        }
        catch { if ($try -ge 20) { throw }; Start-Sleep -Milliseconds 200 }   # le service etait en train de le lire
    }
}

function Get-HostsText { [IO.File]::ReadAllText($hostsFile) }
function Test-Blocked([string]$site) { (Get-HostsText) -match "(?m)^127\.0\.0\.1\t$([regex]::Escape($site))\r?$" }
function Test-Running([string]$service) { (Get-Service $service).Status -eq "Running" }
function Get-ServicePid([string]$service) { (Get-CimInstance Win32_Service -Filter "Name='$service'").ProcessId }
function Test-Restarted([string]$service, [int]$before) {
    $now = Get-ServicePid $service
    (Test-Running $service) -and $now -ne 0 -and $now -ne $before
}
# Demande l'arret sans l'attendre, et rend le processus d'avant. Stop-Service attend de voir le service
# arrete : si le gardien le relance entre deux coups d'oeil, il croit l'arret rate et dit "stop failed".
function Request-Stop([string]$service) {
    $before = Get-ServicePid $service
    (Get-Service $service).Stop()
    $before
}

function Invoke-Script([string]$path, [string[]]$arguments, [string[]]$answers) {
    $powershell = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $all = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", $path) + $arguments
    $ErrorActionPreference = "Continue"
    if ($answers) { $answers | & $powershell @all | Out-Host } else { & $powershell @all | Out-Host }
    $LASTEXITCODE
}

function Save-Screenshot([string]$name) {
    try {
        Add-Type -AssemblyName System.Windows.Forms, System.Drawing
        $area = [Windows.Forms.Screen]::PrimaryScreen.Bounds
        $image = New-Object Drawing.Bitmap $area.Width, $area.Height
        $graphics = [Drawing.Graphics]::FromImage($image)
        $graphics.CopyFromScreen($area.Location, [Drawing.Point]::Empty, $area.Size)
        $image.Save("$shots\$name.png")
        $graphics.Dispose(); $image.Dispose()
    }
    catch { Write-Host "Capture impossible : $($_.Exception.Message)" }
}

function Stop-App {
    Get-Process Tarkyz -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Seconds 2
}

$hasScreen = [Diagnostics.Process]::GetCurrentProcess().SessionId -ne 0
# Sans ecran, la fermeture des applis et l'interface ne seraient pas essayees : l'essai doit echouer, pas passer en silence.
if (-not $hasScreen) {
    Write-Host "::error title=Essai Tarkyz::Pas d'ecran sur cette machine : fermeture des applis et interface impossibles a essayer."
    exit 1
}

$hostsBefore = (Get-HostsText).TrimEnd()

# Un faux jeu a bloquer.
$game = "$work\tarkyz-jeu.exe"
Add-Type -OutputAssembly $game -OutputType ConsoleApplication -TypeDefinition 'public class Jeu { public static void Main() { System.Threading.Thread.Sleep(600000); } }'
$disguised = "$work\travail.exe"
Copy-Item $game $disguised

Write-Host "`n=== Installation"
if ($Setup) {
    $code = (Start-Process (Resolve-Path $Setup).Path -ArgumentList "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART" -Wait -PassThru).ExitCode
    if (Test-Path "$env:TEMP\Tarkyz-installation.log") { Get-Content "$env:TEMP\Tarkyz-installation.log" | Out-Host }
    Check "L'installateur .exe se termine sans erreur" 1 { $code -eq 0 }
}
else {
    $code = Invoke-Script "$Package\installer\install.ps1" @("-Prebuilt", "$Package\build")
    Check "L'installation se termine sans erreur" 1 { $code -eq 0 }
}
if ($code -ne 0) { Get-Service Tarkyz* | Out-Host; exit 1 }   # la suite n'aurait pas de sens
Check "Les deux services tournent" 15 { (Test-Running TarkyzService) -and (Test-Running TarkyzWatchdog) }
Check "Tarkyz est dans Parametres > Applications" 1 { (Get-ItemProperty "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Tarkyz").DisplayName -eq "Tarkyz" }
Check "Tarkyz est lance au demarrage de session" 1 { Test-Path "$([Environment]::GetFolderPath('CommonStartup'))\Tarkyz.lnk" }
Check "Le dossier des regles est reserve aux administrateurs" 10 {
    $who = @((Get-Acl $data).Access | ForEach-Object { $_.IdentityReference.Translate([Security.Principal.SecurityIdentifier]).Value } | Sort-Object -Unique)
    ($who -join ",") -eq "S-1-5-18,S-1-5-32-544"
}
Start-Sleep -Seconds 3
Stop-App

Write-Host "`n=== Sites"
Set-Rules @(New-Rule -Sites "reddit.com", "microsoft.com" -Session)
Check "Un site est bloque" 15 { Test-Blocked "reddit.com" }
Check "Ses sous-domaines aussi" 1 { (Test-Blocked "www.reddit.com") -and (Test-Blocked "old.reddit.com") -and (Test-Blocked "redd.it") }
Check "Windows envoie le site bloque dans le vide" 15 { [Net.Dns]::GetHostAddresses("reddit.com") | Where-Object { [Net.IPAddress]::IsLoopback($_) } }
Check "Microsoft ne peut pas etre bloque" 1 { (Get-HostsText) -notmatch "microsoft\.com" }
[IO.File]::WriteAllText($hostsFile, "$hostsBefore`r`n")
Check "Effacer le blocage a la main ne sert a rien" 15 { Test-Blocked "reddit.com" }
Set-Rules @()
Check "Le site est libere a la fin" 15 { -not (Test-Blocked "reddit.com") }
Check "Le fichier hosts est revenu comme avant" 1 { (Get-HostsText).TrimEnd() -eq $hostsBefore }

$planned = New-Rule -Sites "reddit.com"
$planned.Schedule = @{ Days = @(0..6); StartTime = "00:00:00"; EndTime = "23:59:59" }
Set-Rules @($planned)
Check "Une regle a horaires bloque toute seule" 15 { Test-Blocked "reddit.com" }
Set-Rules @()

if ($hasScreen) {
    Write-Host "`n=== Applis"
    Set-Rules @(New-Rule -Apps "tarkyz-jeu.exe" -Session)
    Start-Sleep -Seconds 5
    $process = Start-Process $game -PassThru -WindowStyle Hidden
    Check "Une appli bloquee se ferme des son ouverture" 8 { $process.HasExited }
    $process = Start-Process $disguised -PassThru -WindowStyle Hidden
    Check "Une appli renommee est demasquee" 8 { $process.HasExited }

    Set-Rules @()
    Start-Sleep -Seconds 5
    $process = Start-Process $game -PassThru -WindowStyle Hidden
    Start-Sleep -Seconds 4
    Check "Une appli libre reste ouverte" 1 { -not $process.HasExited }
    Set-Rules @(New-Rule -Apps "tarkyz-jeu.exe" -Session)
    Start-Sleep -Seconds 40
    Check "Une appli deja ouverte garde une minute" 1 { -not $process.HasExited }
    Check "Elle se ferme apres cette minute" 45 { $process.HasExited }

    Set-Rules @()
    Start-Sleep -Seconds 4
    $process = Start-Process $game -PassThru -WindowStyle Hidden
    $limited = New-Rule -Apps "tarkyz-jeu.exe" -Sites "reddit.com"
    $limited.DailyLimitMinutes = 1
    $limited.UsedSeconds = 45
    $limited.UsedDay = (Get-Date).ToString("yyyy-MM-dd")
    Set-Rules @($limited)
    Check "La limite par jour bloque une fois atteinte" 60 { Test-Blocked "reddit.com" }
    Stop-Process $process -Force -ErrorAction SilentlyContinue
    Set-Rules @()
}

Write-Host "`n=== Triches"
$before = Request-Stop TarkyzService
Check "Le service arrete est relance" 30 { Test-Restarted TarkyzService $before }
$before = Get-ServicePid TarkyzService
Stop-Process -Id $before -Force
Check "Le service tue est relance" 30 { Test-Restarted TarkyzService $before }

Set-Rules @(New-Rule -Sites "reddit.com" -Session -Strict)
Check "Une regle stricte bloque" 15 { Test-Blocked "reddit.com" }
$before = Request-Stop TarkyzWatchdog
Check "Le gardien arrete est relance pendant un blocage strict" 40 { Test-Restarted TarkyzWatchdog $before }

Stop-Service w32time -Force -ErrorAction SilentlyContinue
$real = [DateTime]::UtcNow
$watch = [Diagnostics.Stopwatch]::StartNew()
try {
    Set-Date -Date ($real.AddHours(2).ToLocalTime()) | Out-Null
    Start-Sleep -Seconds 10
    $moved = ([DateTime]::UtcNow - $real).TotalMinutes -gt 60
    Check "Avancer l'heure de Windows ne libere rien" 1 { $moved -and (Test-Blocked "reddit.com") }
}
finally { Set-Date -Date (($real + $watch.Elapsed).ToLocalTime()) | Out-Null }

Check "Un autre programme ne peut pas commander le service" 1 {
    $pipe = New-Object IO.Pipes.NamedPipeClientStream ".", "TarkyzServicePipe", ([IO.Pipes.PipeDirection]::InOut)
    try {
        $pipe.Connect(5000)
        $message = [Text.Encoding]::UTF8.GetBytes('{"Command":0}')
        try {
            $pipe.Write([BitConverter]::GetBytes($message.Length), 0, 4)
            $pipe.Write($message, 0, $message.Length)
            $pipe.Read((New-Object byte[] 4), 0, 4) -eq 0
        }
        catch [IO.IOException] { $true }   # le service a raccroche
    }
    finally { $pipe.Dispose() }
}

if ($hasScreen) {
    Write-Host "`n=== Interface"
    Remove-Item "$local\profile.json", "$local\erreurs.txt" -ErrorAction SilentlyContinue
    Start-Process $app
    Check "Tarkyz s'ouvre la premiere fois" 40 { (Get-Process Tarkyz).MainWindowHandle -ne 0 }
    Start-Sleep -Seconds 6
    Save-Screenshot "1-premiere-ouverture"
    Stop-App

    New-Item -ItemType Directory -Force $local | Out-Null
    [IO.File]::WriteAllText("$local\profile.json", "{}")
    Start-Process $app -ArgumentList "--demarrage"
    Start-Sleep -Seconds 12
    Check "Au demarrage de Windows, Tarkyz reste discret" 1 { $p = Get-Process Tarkyz; @($p).Count -eq 1 -and $p.MainWindowHandle -eq 0 }
    Start-Process $app
    Check "Relancer Tarkyz affiche la fenetre" 20 { (Get-Process Tarkyz | Where-Object { $_.MainWindowHandle -ne 0 }) }
    Check "Il n'y a qu'un seul Tarkyz" 10 { @(Get-Process Tarkyz).Count -eq 1 }
    Check "L'appli parle au service" 30 {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
        $window = [Windows.Automation.AutomationElement]::FromHandle((Get-Process Tarkyz).MainWindowHandle)
        $window.FindAll([Windows.Automation.TreeScope]::Descendants, [Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.Name -like "*service actif*" -or $_.Current.Name -like "*service running*" }
    }
    Start-Sleep -Seconds 4
    Save-Screenshot "2-accueil"
    Check "Aucune erreur dans l'appli" 1 { -not (Test-Path "$local\erreurs.txt") }
    if (Test-Path "$local\erreurs.txt") { Get-Content "$local\erreurs.txt" | Out-Host }
}

Write-Host "`n=== Navigateurs"
$extension = "$installDir\Extension"
Check "L'extension est installee avec Tarkyz" 1 { Test-Path "$extension\manifest.json" }
Check "Le lien avec les navigateurs repond" 1 {
    # Comme le ferait Edge : lancer Tarkyz, et lire ce qu'il ecrit.
    $start = New-Object Diagnostics.ProcessStartInfo $app, "chrome-extension://essai/"
    $start.UseShellExecute = $false; $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true
    $bridge = [Diagnostics.Process]::Start($start)
    try {
        $read = { param($count)
            $bytes = New-Object byte[] $count; $at = 0
            while ($at -lt $count) {
                $task = $bridge.StandardOutput.BaseStream.ReadAsync($bytes, $at, $count - $at)
                if (-not $task.Wait(20000) -or $task.Result -eq 0) { throw "pas de reponse" }
                $at += $task.Result
            }
            , $bytes }
        $length = [BitConverter]::ToInt32((& $read 4), 0)
        $message = [Text.Encoding]::UTF8.GetString((& $read $length)) | ConvertFrom-Json
        $bridge.StandardInput.Close()
        $message.service -and ($message.sites | Where-Object { $_.domain -eq "reddit.com" -and $_.strict }) -and $bridge.WaitForExit(10000)
    }
    finally { if (-not $bridge.HasExited) { $bridge.Kill() } }
}

function Test-Browser([string]$name, [string]$driver, [string]$portOption, [int]$port, [hashtable]$capabilities, [string]$scheme, [string]$addon) {
    if (-not (Test-Path $driver)) { Write-Host "::warning title=Essai Tarkyz::$name n'est pas pilotable sur cette machine : extension non essayee."; return }
    $process = $null
    $script:base = "http://127.0.0.1:$port"
    $session = $null
    function Send([string]$method, [string]$path, $body) {
        $options = @{ Method = $method; Uri = "$script:base$path"; TimeoutSec = 60 }
        if ($null -ne $body) { $options.Body = [Text.Encoding]::UTF8.GetBytes((ConvertTo-Json $body -Depth 8)); $options.ContentType = "application/json" }
        try { (Invoke-RestMethod @options).value }
        catch {
            # Le pilote explique l'erreur dans sa reponse : la montrer plutot qu'un simple "500".
            $why = [string]$_.ErrorDetails.Message
            if (-not $why) { throw }
            throw ($why.Substring(0, [Math]::Min(400, $why.Length)) -replace '\s+', ' ')
        }
    }
    try {
        for ($try = 1; ; $try++) {
            $process = Start-Process $driver -ArgumentList $portOption -PassThru -WindowStyle Hidden
            $ready = $false
            for ($i = 0; $i -lt 20 -and -not $ready -and -not $process.HasExited; $i++) {
                Start-Sleep -Seconds 1
                try { $ready = (Send GET "/status").ready } catch { }
            }
            if ($ready) { break }
            Stop-Process $process -Force -ErrorAction SilentlyContinue
            if ($try -ge 3) { throw "le pilote ne demarre pas" }
        }
        $session = "/session/" + (Send POST "/session" @{ capabilities = @{ alwaysMatch = $capabilities } }).sessionId
        if ($addon) { Send POST "$session/moz/addon/install" @{ path = $addon; temporary = $true } | Out-Null }
        Start-Sleep -Seconds 5
        # Firefox interdit aux essais de toucher aux pages d'extension : on lit le titre sur son onglet.
        $title = {
            if (-not $addon) { return Send GET "$session/title" }
            Send POST "$session/moz/context" @{ context = "chrome" } | Out-Null
            try { Send POST "$session/execute/sync" @{ script = "return gBrowser.selectedBrowser.contentTitle"; args = @() } }
            finally { Send POST "$session/moz/context" @{ context = "content" } | Out-Null }
        }
        Check "$name montre la page de Tarkyz a la place du site" 40 {
            try { Send POST "$session/url" @{ url = "https://www.reddit.com/r/test" } | Out-Null } catch { }
            Start-Sleep -Seconds 2
            (Send GET "$session/url").StartsWith($scheme)
        }
        if (-not $addon) { Check "$name compte les tentatives" 5 { (Send POST "$session/execute/sync" @{ script = "return document.body.innerText"; args = @() }) -match "tentative aujourd|attempt today" } }
        Check "$name dit quel site est bloque" 15 { $now = & $title; if ($now -like "Reddit est bloqu*" -or $now -like "Reddit is blocked*") { $true } else { throw "titre : $now" } }
        try { [IO.File]::WriteAllBytes("$shots\page-$name.png", [Convert]::FromBase64String((Send GET "$session/screenshot"))) } catch { }
        Set-Rules @()
        Check "$name dit quand le site est libre" 20 { $now = & $title; if ($now -eq "Reddit est libre" -or $now -eq "Reddit is free") { $true } else { throw "titre : $now" } }
    }
    catch { $script:failures += "Essai de $name"; Write-Host "::error title=Essai Tarkyz::Essai de $name interrompu : $($_.Exception.Message -replace '[\r\n]+', ' ')" }
    finally {
        if ($session) { try { Send DELETE $session | Out-Null } catch { } }
        if ($process) { Stop-Process $process -Force -ErrorAction SilentlyContinue }
        Set-Rules @(New-Rule -Sites "reddit.com" -Session -Strict)   # comme avant
        Start-Sleep -Seconds 4
    }
}

if ($hasScreen) {
    powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\..\..\extension\preparer.ps1" | Out-Host
    $xpi = "$work\tarkyz.xpi"
    Copy-Item "$PSScriptRoot\..\..\dist\tarkyz-firefox.zip" $xpi
    Test-Browser "Edge" "$env:EDGEWEBDRIVER\msedgedriver.exe" "--port=9515" 9515 @{
        browserName = "MicrosoftEdge"
        "ms:edgeOptions" = @{ args = @("--headless=new", "--no-first-run", "--load-extension=$extension", "--disable-features=DisableLoadExtensionCommandLineSwitch") }
    } "chrome-extension://" ""
    Test-Browser "Firefox" "$env:GECKOWEBDRIVER\geckodriver.exe" "--port 4444 --allow-system-access" 4444 @{ browserName = "firefox"; "moz:firefoxOptions" = @{ args = @("-headless") } } "moz-extension://" $xpi
}

Write-Host "`n=== Mise a jour et desinstallation"
$here = (Get-Item $app).VersionInfo.ProductVersion
$code = Invoke-Script "$installDir\mise-a-jour.ps1" @()
Check "Chercher une mise a jour fonctionne" 1 { $code -eq 0 -and (Get-Item $app).VersionInfo.ProductVersion -eq $here }
$code = Invoke-Script "$installDir\mise-a-jour.ps1" @("-Force")
# Juste apres une sortie, la version publiee peut etre celle-ci : elle se reinstalle alors a l'identique.
$release = Invoke-RestMethod "https://api.github.com/repos/Zoulfiqar/Tarkyz/releases/latest" -Headers @{ "User-Agent" = "Tarkyz-essai" }
$latest = $release.tag_name.TrimStart("v")
$same = $here -like "$latest*"
# Une fois la cle de l'auteur dans le script, une version n'est installee que si elle porte sa signature.
$keyed = (Get-Content "$installDir\mise-a-jour.ps1" -Raw) -match "'<RSAKeyValue>"
$signed = @($release.assets | Where-Object { $_.name -eq "Tarkyz-installation.zip.sig" }).Count -gt 0
if (-not $keyed -or $signed) {
    Check "La derniere version publiee se telecharge et s'installe" 15 { $code -eq 0 -and ($same -or (Get-Item $app).VersionInfo.ProductVersion -ne $here) -and (Test-Running TarkyzService) }
}
else {
    Check "Une version sans signature est refusee" 1 { $code -ne 0 -and (Get-Item $app).VersionInfo.ProductVersion -eq $here -and (Test-Running TarkyzService) }
}
Check "Le telechargement est nettoye" 1 { -not (Test-Path "$installDir\telechargement") }
[IO.File]::WriteAllText("$installDir\App\vieux.txt", "reste d'une ancienne version")
$code = Invoke-Script "$Package\installer\install.ps1" @("-Prebuilt", "$Package\build")
Check "La mise a jour se termine sans erreur" 1 { $code -eq 0 }
Check "Les services tournent apres la mise a jour" 15 { (Test-Running TarkyzService) -and (Test-Running TarkyzWatchdog) }
Check "La mise a jour garde les regles" 15 { (Test-Blocked "reddit.com") -and (Test-Path "$data\rules.json") }
Check "La mise a jour retire les vieux fichiers" 1 { -not (Test-Path "$installDir\App\vieux.txt") }

$phrase = "je renonce a mon objectif aujourd'hui et je l'assume"
$code = Invoke-Script "$installDir\uninstall.ps1" @() @("o", "n'importe quoi")
Check "Sans la phrase, une regle stricte empeche de desinstaller" 1 { $code -eq 1 -and (Test-Running TarkyzService) }
$code = Invoke-Script "$installDir\uninstall.ps1" @() @("o", $phrase, "o")
Check "Les services sont retires" 20 { -not (Get-Service Tarkyz* -ErrorAction SilentlyContinue) }
Check "Les fichiers sont retires" 1 { -not (Test-Path $installDir) -and -not (Test-Path $data) -and -not (Test-Path $local) }
Check "Les raccourcis sont retires" 1 { -not (Test-Path "$([Environment]::GetFolderPath('CommonStartup'))\Tarkyz.lnk") -and -not (Test-Path "$([Environment]::GetFolderPath('CommonPrograms'))\Tarkyz.lnk") }
Check "Tarkyz n'est plus dans Parametres > Applications" 1 { -not (Test-Path "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Tarkyz") }
Check "Les navigateurs ne connaissent plus Tarkyz" 1 { -not (Test-Path "HKLM:\SOFTWARE\Microsoft\Edge\NativeMessagingHosts\com.tarkyz.navigateur") -and -not (Test-Path "HKLM:\SOFTWARE\Mozilla\NativeMessagingHosts\com.tarkyz.navigateur") }
Check "Le fichier hosts est intact" 1 { (Get-HostsText).TrimEnd() -eq $hostsBefore }

$total = $script:passed + $script:failures.Count
Write-Host "::notice title=Essai Tarkyz::$($script:passed) verifications reussies sur $total"
if ($script:failures) { exit 1 }
exit 0
