<#
.SYNOPSIS
    Local run: Ollama + docker compose + Cloudflare quick tunnel, then points perfume's Instagram (Meta) and bags's
    Telegram webhooks at the new tunnel URL. Reads .env (Instagram needs Tenants__perfume__Meta__AppId, __AppSecret and
    __VerifyToken; Telegram needs Tenants__bags__Telegram__BotToken).
.EXAMPLE
    ./scripts/dev/start-local.ps1              # everything
    ./scripts/dev/start-local.ps1 -NoTunnel    # local only
#>
param([switch]$NoTunnel)
$ErrorActionPreference = 'Stop'
Set-Location (Join-Path $PSScriptRoot '..\..')
New-Item -ItemType Directory -Force .local | Out-Null

function Test-Up($url) { try { [void](Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 5); $true } catch { $false } }
function Wait-Up($url, $seconds) {
    $end = (Get-Date).AddSeconds($seconds)
    while (-not (Test-Up $url)) { if ((Get-Date) -gt $end) { throw "$url not reachable" }; Start-Sleep 2 }
}
$cfg = @{}
Get-Content .env | Where-Object { $_ -match '^\s*([A-Za-z_]\w*)\s*=\s*(.*)$' } | ForEach-Object { $cfg[$Matches[1]] = $Matches[2] }

# 1. Ollama (local embeddings)
if (-not (Test-Up 'http://localhost:11434')) { Start-Process ollama serve -WindowStyle Hidden; Wait-Up 'http://localhost:11434' 30 }
if (-not (ollama list | Select-String bge-m3)) { & { $ErrorActionPreference = 'Continue'; ollama pull bge-m3 2>&1 | Out-Null } }

# 2. Tunnel first, so the Telegram URL is in .env before the API starts
if (-not $NoTunnel) {
    Get-Process cloudflared -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-Item .local\cloudflared.log -ErrorAction SilentlyContinue
    Start-Process cloudflared 'tunnel --no-autoupdate --url http://localhost:5080' -WindowStyle Hidden -RedirectStandardError .local\cloudflared.log
    $tunnel = $null
    for ($i = 0; -not $tunnel -and $i -lt 45; $i++) {
        Start-Sleep 1
        $tunnel = (Select-String -Path .local\cloudflared.log -Pattern 'https://[\w-]+\.trycloudflare\.com' -ErrorAction SilentlyContinue | Select-Object -First 1).Matches.Value
    }
    if (-not $tunnel) { throw 'No tunnel URL; see .local\cloudflared.log' }
    Write-Host "Tunnel: $tunnel" -ForegroundColor Green

    if ($cfg.Tenants__bags__Telegram__BotToken) {
        $lines = (Get-Content .env) -notmatch '^Tenants__bags__Telegram__WebhookUrl='
        [IO.File]::WriteAllLines("$PWD\.env", [string[]]($lines + "Tenants__bags__Telegram__WebhookUrl=$tunnel/webhooks/bags/telegram"))  # no BOM
    }
}

# 3. Docker stack (recreates the api container when .env changed)
# Windows PowerShell turns native stderr (docker's progress output) into errors under 'Stop'; rely on the exit code.
& { $ErrorActionPreference = 'Continue'; docker compose up -d --build 2>&1 | ForEach-Object { "$_" } }
if ($LASTEXITCODE) { throw 'docker compose up failed' }
Wait-Up 'http://localhost:5080/health' 240

# 4. Meta: Instagram webhook (shared by all tenants, routed by account) -> tunnel. Uses perfume's Meta app.
#    Meta verifies the callback immediately, so the API must be reachable.
$metaAppId = $cfg.Tenants__perfume__Meta__AppId
if ($tunnel -and $metaAppId) {
    Wait-Up "$tunnel/health" 90
    $api = "https://graph.facebook.com/v24.0/$metaAppId/subscriptions"
    $token = "$metaAppId|$($cfg.Tenants__perfume__Meta__AppSecret)"
    Invoke-RestMethod -Method Post $api -Body @{
        object = 'instagram'; callback_url = "$tunnel/webhooks/meta/instagram"; fields = 'messages,messaging_postbacks'
        verify_token = $cfg.Tenants__perfume__Meta__VerifyToken; access_token = $token
    } | Out-Null
    (Invoke-RestMethod "$api`?access_token=$token").data | Format-Table object, callback_url, active
}

Write-Host "Ready: http://localhost:5080 (UI/API), http://localhost:3000 (Grafana). Stop: ./scripts/dev/stop-local.ps1" -ForegroundColor Green
# Sign-in works only here, not through the tunnel (the tunnel serves webhooks); see docs/getting-started.md "Set secrets".
Write-Host "Sign in at http://localhost:5080" -ForegroundColor Green
