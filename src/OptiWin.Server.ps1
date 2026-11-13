#requires -Version 5.1
# Serveur local de l'interface d'OptiWin.
# Il sert le dossier ui/ et expose le moteur en JSON, uniquement sur cette machine (127.0.0.1),
# protégé par un jeton aléatoire que seule la fenêtre ouverte par OptiWin connaît.
# Dépend de OptiWin.Core.ps1 (à charger avant).

$script:OWSrv = $null

$script:OWCsp = "default-src 'none'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'"

function Write-OWLog {
    param([string]$Message)
    try {
        if (-not (Test-Path -LiteralPath $script:OWStateDir)) {
            New-Item -ItemType Directory -Path $script:OWStateDir -Force | Out-Null
        }
        $line = '{0}  {1}' -f (Get-Date).ToString('s'), $Message
        [IO.File]::AppendAllText((Join-Path $script:OWStateDir 'optiwin.log'), $line + "`r`n", (New-Object System.Text.UTF8Encoding $false))
    }
    catch { }
}

function New-OWToken {
    $bytes = New-Object byte[] 24
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Get-OWFreePort {
    param([int]$Preferred)
    foreach ($candidate in @($Preferred, 0)) {
        try {
            $probe = New-Object System.Net.Sockets.TcpListener ([System.Net.IPAddress]::Loopback), $candidate
            $probe.Start()
            $port = $probe.LocalEndpoint.Port
            $probe.Stop()
            return $port
        }
        catch { }
    }
    throw 'Aucun port local disponible.'
}

function Get-OWAccentColor {
    # Couleur d'accentuation de Windows, stockée en 0xAABBGGRR.
    try {
        $e = Get-OWRegEntry 'HKCU\Software\Microsoft\Windows\DWM' 'AccentColor'
        if ($e.ValueExists) {
            $v = [int]$e.Value
            return ('#{0:x2}{1:x2}{2:x2}' -f ($v -band 0xFF), (($v -shr 8) -band 0xFF), (($v -shr 16) -band 0xFF))
        }
    }
    catch { }
    return $null
}

function Get-OWAppPath {
    param([string]$Exe)
    foreach ($hive in 'HKCU', 'HKLM') {
        try {
            $e = Get-OWRegEntry "$hive\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$Exe" ''
            if ($e.ValueExists -and $e.Value) { return ([string]$e.Value).Trim('"') }
        }
        catch { }
    }
    return $null
}

function Open-OWWindow {
    # Ouvre l'interface dans une fenêtre sans barre d'adresse (Edge ou Chrome), sinon dans le navigateur par défaut.
    param([string]$Url)

    $candidates = New-Object System.Collections.Generic.List[string]
    $bases = @(${env:ProgramFiles(x86)}, $env:ProgramFiles, $env:LOCALAPPDATA) | Where-Object { $_ }
    $fromRegistry = Get-OWAppPath 'msedge.exe'
    if ($fromRegistry) { $candidates.Add($fromRegistry) }
    foreach ($base in $bases) { $candidates.Add((Join-Path $base 'Microsoft\Edge\Application\msedge.exe')) }
    $fromRegistry = Get-OWAppPath 'chrome.exe'
    if ($fromRegistry) { $candidates.Add($fromRegistry) }
    foreach ($base in $bases) { $candidates.Add((Join-Path $base 'Google\Chrome\Application\chrome.exe')) }

    foreach ($exe in $candidates) {
        if (-not (Test-Path -LiteralPath $exe)) { continue }
        try {
            Start-Process -FilePath $exe -ArgumentList @("--app=$Url", '--window-size=1120,800') -ErrorAction Stop
            return
        }
        catch { Write-OWLog "Ouverture avec $exe impossible : $($_.Exception.Message)" }
    }
    Start-Process $Url
}

# ---------------------------------------------------------------------------
# Réponses HTTP
# ---------------------------------------------------------------------------

function Send-OWBytes {
    param($Context, [int]$Status, [string]$ContentType, [byte[]]$Bytes)
    if ($null -eq $Bytes) { $Bytes = New-Object byte[] 0 }
    $res = $Context.Response
    $res.StatusCode = $Status
    $res.ContentType = $ContentType
    $res.Headers.Set('Cache-Control', 'no-store')
    $res.Headers.Set('X-Content-Type-Options', 'nosniff')
    $res.Headers.Set('Referrer-Policy', 'no-referrer')
    $res.Headers.Set('Content-Security-Policy', $script:OWCsp)
    $res.ContentLength64 = $Bytes.Length
    try { $res.OutputStream.Write($Bytes, 0, $Bytes.Length) } finally { $res.Close() }
}

function Send-OWJson {
    param($Context, [int]$Status, $Body)
    $json = ConvertTo-Json -InputObject $Body -Depth 8 -Compress
    Send-OWBytes $Context $Status 'application/json; charset=utf-8' ([Text.Encoding]::UTF8.GetBytes($json))
}

function Read-OWJsonBody {
    param($Request)
    if (-not $Request.HasEntityBody) { return $null }
    if ($Request.ContentLength64 -gt 65536) { throw 'Requête trop volumineuse.' }
    $reader = New-Object System.IO.StreamReader $Request.InputStream, ([Text.Encoding]::UTF8)
    try { $text = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if (-not $text) { return $null }
    return ($text | ConvertFrom-Json)
}

# ---------------------------------------------------------------------------
# Données envoyées à l'interface
# ---------------------------------------------------------------------------

function ConvertTo-OWTweakDto {
    param($Tweak, $Status, [hashtable]$State)
    $entry = $State[[string]$Tweak.Id]
    $appliedAt = $null
    if ($entry) {
        $appliedAt = $entry.AppliedAt
        # PowerShell 7 convertit les dates du JSON en [datetime] : on revient au format ISO.
        if ($appliedAt -is [datetime]) { $appliedAt = $appliedAt.ToString('s') } else { $appliedAt = [string]$appliedAt }
    }
    return [ordered]@{
        id          = [string]$Tweak.Id
        module      = [string]$Tweak.Module
        section     = if ($Tweak.Section) { [string]$Tweak.Section } else { $null }
        title       = [string]$Tweak.Title
        why         = [string]$Tweak.Why
        recommended = [bool]$Tweak.Recommended
        advanced    = [bool]$Tweak.Advanced
        admin       = [bool]$Tweak.Admin
        reversible  = [bool]$Tweak.Reversible
        kind        = [string]$Tweak.Kind
        restart     = if ($Tweak.Restart) { [string]$Tweak.Restart } else { $null }
        warning     = if ($Tweak.Warning) { [string]$Tweak.Warning } else { $null }
        preview     = if ($Tweak.Preview) { [string]$Tweak.Preview } else { $null }
        tech        = @(Get-OWTechLines $Tweak)
        status      = [string]$Status.Status
        reason      = if ($Status.Reason) { [string]$Status.Reason } else { $null }
        byOptiWin   = [bool]$entry
        appliedAt   = $appliedAt
    }
}

function Get-OWPendingDto {
    $srv = $script:OWSrv
    return [ordered]@{ explorer = [int]$srv.PendingExplorer; session = [bool]$srv.PendingSession; reboot = [bool]$srv.PendingReboot }
}

function Add-OWPending {
    param($Tweak)
    $srv = $script:OWSrv
    switch ([string]$Tweak.Restart) {
        'Explorer' { $srv.PendingExplorer = [int]$srv.PendingExplorer + 1 }
        'Session' { $srv.PendingSession = $true }
        'Redemarrage' { $srv.PendingReboot = $true }
    }
}

function Get-OWTweakDtos {
    # Statut à jour des réglages demandés. -SkipSlow reporte les vérifications lentes (winget, applis).
    param([string[]]$Ids, [switch]$SkipSlow)
    $srv = $script:OWSrv
    $state = Read-OWState
    $list = foreach ($id in $Ids) {
        $t = $srv.TweakById[$id]
        if (-not $t) { continue }
        ConvertTo-OWTweakDto $t (Get-OWTweakStatus -Tweak $t -Build $srv.Build -SkipSlow:$SkipSlow) $state
    }
    return @($list)
}

function Get-OWServerState {
    $srv = $script:OWSrv
    $modules = foreach ($m in $srv.Data.Modules) {
        [ordered]@{ key = $m.Key; label = $m.Label; description = $m.Description; optIn = [bool]$m.OptIn }
    }
    return [ordered]@{
        app     = [ordered]@{
            version = '1.0'
            windows = if ($srv.Build -ge 22000) { 'Windows 11' } else { 'Windows 10' }
            build   = [int]$srv.Build
            isAdmin = [bool]$srv.IsAdmin
            accent  = (Get-OWAccentColor)
        }
        modules = @($modules)
        tweaks  = @(Get-OWTweakDtos -Ids $srv.Order -SkipSlow)
        pending = (Get-OWPendingDto)
    }
}

# ---------------------------------------------------------------------------
# Activer / annuler
# ---------------------------------------------------------------------------

function Invoke-OWElevated {
    # Relance la ligne de commande d'OptiWin en administrateur pour les réglages système.
    # Windows affiche sa demande d'autorisation ; renvoie un message d'erreur, ou $null si tout va bien.
    param([ValidateSet('Apply', 'Restore')][string]$Action, [string[]]$Ids)

    $exe = (Get-Process -Id $PID).Path
    $cli = Join-Path $script:OWRoot 'OptiWin.ps1'
    $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $arguments = @(
        '-NoProfile', '-ExecutionPolicy', 'Bypass', '-WindowStyle', 'Hidden',
        '-File', "`"$cli`"", "-$Action", '-Id', ($Ids -join ','), '-Force', '-NoRestart',
        '-TargetSid', $sid, '-StateDir', "`"$($script:OWStateDir)`""
    )
    try {
        Start-Process -FilePath $exe -ArgumentList $arguments -Verb RunAs -Wait -WindowStyle Hidden -ErrorAction Stop
        return $null
    }
    catch {
        Write-OWLog "Élévation refusée ou impossible : $($_.Exception.Message)"
        return "L'autorisation administrateur a été refusée."
    }
}

function Invoke-OWServerChange {
    param([string[]]$Ids, [bool]$On)

    $srv = $script:OWSrv
    $ids = @($Ids | Where-Object { $_ -and $srv.TweakById.ContainsKey($_) } | Select-Object -Unique)
    $outcome = [ordered]@{}
    $direct = New-Object System.Collections.Generic.List[object]
    $elevated = New-Object System.Collections.Generic.List[object]

    if ($On) {
        foreach ($id in $ids) {
            $t = $srv.TweakById[$id]
            $status = Get-OWTweakStatus -Tweak $t -Build $srv.Build
            if ($status.Status -eq 'Applique') {
                $outcome[$id] = @{ ok = $true; error = $null }
            }
            elseif ($status.Status -eq 'NonApplicable' -or $status.Status -eq 'Erreur') {
                $outcome[$id] = @{ ok = $false; error = "Ce réglage ne peut pas être activé sur ce PC : $($status.Reason)." }
            }
            elseif ($t.Admin -and -not $srv.IsAdmin) { $elevated.Add($t) }
            else { $direct.Add($t) }
        }

        if ($direct.Count -gt 0) {
            foreach ($r in (Invoke-OWApply -Tweaks $direct.ToArray())) {
                $outcome[$r.Id] = @{ ok = [bool]$r.Ok; error = $r.Error }
                if ($r.Ok) { Add-OWPending $srv.TweakById[$r.Id] }
            }
        }
        if ($elevated.Count -gt 0) {
            $failure = Invoke-OWElevated -Action Apply -Ids @($elevated | ForEach-Object { $_.Id })
            foreach ($t in $elevated) {
                $ok = $false
                if (-not $failure) { try { $ok = [bool](Test-OWTweak $t) } catch { } }
                $message = if ($ok) { $null } elseif ($failure) { $failure } else { "Le réglage n'a pas pu être appliqué." }
                $outcome[$t.Id] = @{ ok = $ok; error = $message }
                if ($ok) { Add-OWPending $t }
            }
        }
    }
    else {
        $state = Read-OWState
        foreach ($id in $ids) {
            $t = $srv.TweakById[$id]
            if (-not $state.ContainsKey($id)) { $outcome[$id] = @{ ok = $true; error = $null } }
            elseif ($t.Admin -and -not $srv.IsAdmin) { $elevated.Add($t) }
            else { $direct.Add($t) }
        }

        if ($direct.Count -gt 0) {
            foreach ($r in (Invoke-OWUndo -Ids @($direct | ForEach-Object { $_.Id }) -TweakById $srv.TweakById)) {
                $outcome[$r.Id] = @{ ok = [bool]$r.Ok; error = $r.Error }
                if ($r.Ok -and $srv.TweakById[$r.Id].Reversible) { Add-OWPending $srv.TweakById[$r.Id] }
            }
        }
        if ($elevated.Count -gt 0) {
            $failure = Invoke-OWElevated -Action Restore -Ids @($elevated | ForEach-Object { $_.Id })
            $after = Read-OWState
            foreach ($t in $elevated) {
                $ok = (-not $failure) -and (-not $after.ContainsKey($t.Id))
                $message = if ($ok) { $null } elseif ($failure) { $failure } else { "L'annulation a échoué." }
                $outcome[$t.Id] = @{ ok = $ok; error = $message }
                if ($ok) { Add-OWPending $t }
            }
        }
    }

    $results = foreach ($id in $ids) {
        $o = $outcome[$id]
        if (-not $o) { $o = @{ ok = $false; error = "Le réglage n'a pas pu être modifié." } }
        [ordered]@{ id = $id; ok = [bool]$o.ok; error = $o.error }
    }
    return [ordered]@{
        results = @($results)
        tweaks  = @(Get-OWTweakDtos -Ids $ids)
        pending = (Get-OWPendingDto)
    }
}

# ---------------------------------------------------------------------------
# Routage
# ---------------------------------------------------------------------------

function Invoke-OWRoute {
    param($Context)

    $srv = $script:OWSrv
    $req = $Context.Request
    $path = $req.Url.AbsolutePath
    $method = $req.HttpMethod

    if ($path -ne '/api/bye') { $srv.ByeAt = $null }

    if (-not $path.StartsWith('/api/', [StringComparison]::Ordinal)) {
        $file = $srv.Static[$path]
        if ($method -ne 'GET' -or -not $file) {
            Send-OWJson $Context 404 @{ error = 'Introuvable' }
            return
        }
        Send-OWBytes $Context 200 $file.Type ([IO.File]::ReadAllBytes($file.Path))
        return
    }

    # Seule la fenêtre ouverte par OptiWin connaît le jeton ; une autre page web ne peut pas appeler l'API.
    $given = $req.Headers['X-OptiWin-Token']
    if (-not $given -and $path -eq '/api/bye') { $given = $req.QueryString['t'] }
    $origin = $req.Headers['Origin']
    if (($given -cne $srv.Token) -or ($origin -and $origin -ne $srv.Origin)) {
        Send-OWJson $Context 403 @{ error = 'Accès refusé' }
        return
    }

    switch ("$method $path") {
        'GET /api/state' {
            Send-OWJson $Context 200 (Get-OWServerState)
            return
        }
        'GET /api/check' {
            $id = [string]$req.QueryString['id']
            if (-not $srv.TweakById.ContainsKey($id)) {
                Send-OWJson $Context 404 @{ error = 'Réglage inconnu' }
                return
            }
            Send-OWJson $Context 200 ([ordered]@{ tweaks = @(Get-OWTweakDtos -Ids @($id)); pending = (Get-OWPendingDto) })
            return
        }
        'POST /api/apply' {
            $body = Read-OWJsonBody $req
            $ids = @($body.ids | ForEach-Object { [string]$_ })
            Send-OWJson $Context 200 (Invoke-OWServerChange -Ids $ids -On $true)
            return
        }
        'POST /api/undo' {
            $body = Read-OWJsonBody $req
            $ids = @($body.ids | ForEach-Object { [string]$_ })
            Send-OWJson $Context 200 (Invoke-OWServerChange -Ids $ids -On $false)
            return
        }
        'POST /api/restart-explorer' {
            Restart-OWExplorer
            $srv.PendingExplorer = 0
            Send-OWJson $Context 200 ([ordered]@{ pending = (Get-OWPendingDto) })
            return
        }
        'POST /api/ping' {
            Send-OWJson $Context 200 @{ ok = $true }
            return
        }
        'POST /api/bye' {
            # La fenêtre se ferme (ou se recharge) : on s'arrête dans quelques secondes si elle ne revient pas.
            $srv.ByeAt = [DateTime]::UtcNow.AddSeconds(5)
            Send-OWJson $Context 200 @{ ok = $true }
            return
        }
        default {
            Send-OWJson $Context 404 @{ error = 'Introuvable' }
            return
        }
    }
}

# ---------------------------------------------------------------------------
# Démarrage
# ---------------------------------------------------------------------------

function Start-OWServer {
    param([string]$Root = $script:OWRoot, [int]$PreferredPort = 47815, [switch]$NoWindow)

    $data = Get-OWData -Root $Root
    $tweakById = @{}
    $order = New-Object System.Collections.Generic.List[string]
    foreach ($t in $data.Tweaks) {
        $tweakById[[string]$t.Id] = $t
        $order.Add([string]$t.Id)
    }

    $types = @{
        '.html' = 'text/html; charset=utf-8'
        '.css'  = 'text/css; charset=utf-8'
        '.js'   = 'text/javascript; charset=utf-8'
        '.svg'  = 'image/svg+xml'
    }
    $static = @{}
    foreach ($f in Get-ChildItem -LiteralPath (Join-Path $Root 'ui') -File) {
        $type = $types[$f.Extension.ToLowerInvariant()]
        if ($type) { $static["/$($f.Name)"] = @{ Path = $f.FullName; Type = $type } }
    }
    if (-not $static['/index.html']) { throw "Le dossier « ui » d'OptiWin est introuvable ou incomplet." }
    $static['/'] = $static['/index.html']

    # 127.0.0.1 d'abord ; « localhost » en secours si Windows refuse le premier.
    $listener = $null
    $origin = $null
    foreach ($hostName in '127.0.0.1', 'localhost') {
        $port = Get-OWFreePort -Preferred $PreferredPort
        $candidate = New-Object System.Net.HttpListener
        $candidate.Prefixes.Add("http://${hostName}:$port/")
        try {
            $candidate.Start()
            $listener = $candidate
            $origin = "http://${hostName}:$port"
            break
        }
        catch {
            Write-OWLog "Écoute sur ${hostName}:$port impossible : $($_.Exception.Message)"
            try { $candidate.Close() } catch { }
        }
    }
    if (-not $listener) { throw "Impossible d'ouvrir le serveur local d'OptiWin (voir optiwin.log dans $($script:OWStateDir))." }

    $script:OWSrv = @{
        Data            = $data
        TweakById       = $tweakById
        Order           = $order.ToArray()
        Static          = $static
        Token           = (New-OWToken)
        Origin          = $origin
        Build           = (Get-OWBuild)
        IsAdmin         = (Test-OWAdmin)
        PendingExplorer = 0
        PendingSession  = $false
        PendingReboot   = $false
        ByeAt           = $null
    }
    $srv = $script:OWSrv
    $url = "$origin/?t=$($srv.Token)"
    Write-OWLog "Démarré sur $origin (build $($srv.Build), admin : $($srv.IsAdmin))."

    if ($NoWindow) { Write-Host "OptiWin : $url" }
    else {
        Open-OWWindow $url
        Write-Host 'OptiWin est ouvert dans sa fenêtre.' -ForegroundColor Green
        Write-Host "Si aucune fenêtre n'apparaît, copiez cette adresse dans votre navigateur :"
        Write-Host "  $url" -ForegroundColor Cyan
    }

    # Une requête à la fois : simple, et suffisant pour une seule fenêtre.
    $pending = $listener.GetContextAsync()
    $lastSeen = [DateTime]::UtcNow
    $lastTick = $lastSeen
    try {
        while ($true) {
            if ($pending.Wait(250)) {
                $context = $pending.Result
                $pending = $listener.GetContextAsync()
                try { Invoke-OWRoute $context }
                catch {
                    $message = $_.Exception.Message
                    Write-OWLog "Erreur sur $($context.Request.HttpMethod) $($context.Request.Url.AbsolutePath) : $message"
                    try { Send-OWJson $context 500 @{ error = $message } } catch { }
                }
                $lastSeen = [DateTime]::UtcNow
                $lastTick = $lastSeen
            }

            $now = [DateTime]::UtcNow
            # Après une mise en veille, on laisse à la fenêtre le temps de se manifester.
            if (($now - $lastTick).TotalSeconds -gt 30) { $lastSeen = $now }
            $lastTick = $now

            if ($srv.ByeAt -and $now -gt $srv.ByeAt) { break }
            # Sans nouvelle de la fenêtre pendant 3 minutes (elle envoie un signe toutes les 20 s), on s'arrête.
            if (($now - $lastSeen).TotalSeconds -gt 180) { break }
        }
    }
    finally {
        try { $listener.Stop(); $listener.Close() } catch { }
        Write-OWLog 'Arrêté.'
    }
}
