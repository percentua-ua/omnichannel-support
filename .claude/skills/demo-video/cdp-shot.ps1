# Captures pages from an Edge started with --remote-debugging-port=9333 (signed-in scratch profile).
# Usage: .\cdp-shot.ps1 -OutDir <dir> -Width 1920 -Height 1080 -Jobs @{ name = 'url'; ... } [-Scroll @{ name = 600 }]
param([string]$OutDir, [int]$Width = 1920, [int]$Height = 1080, [System.Collections.Specialized.OrderedDictionary]$Jobs, [hashtable]$Scroll = @{})

$page = (Invoke-RestMethod http://127.0.0.1:9333/json/list) | Where-Object { $_.type -eq 'page' } | Select-Object -First 1
$ws = New-Object System.Net.WebSockets.ClientWebSocket
$ws.ConnectAsync([Uri]$page.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
$script:id = 0

function Send-Cdp([string]$method, $params = @{}) {
    $script:id++
    $json = @{ id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 10 -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $ws.SendAsync([ArraySegment[byte]]$bytes, 'Text', $true, [Threading.CancellationToken]::None).Wait()
    while ($true) {
        $ms = New-Object IO.MemoryStream
        do {
            $buf = New-Object byte[] 1048576
            $r = $ws.ReceiveAsync([ArraySegment[byte]]$buf, [Threading.CancellationToken]::None).Result
            $ms.Write($buf, 0, $r.Count)
        } until ($r.EndOfMessage)
        $msg = [Text.Encoding]::UTF8.GetString($ms.ToArray()) | ConvertFrom-Json
        if ($msg.id -eq $script:id) { return $msg }
    }
}

Send-Cdp 'Page.enable' | Out-Null
Send-Cdp 'Emulation.setDeviceMetricsOverride' @{ width = $Width; height = $Height; deviceScaleFactor = 1; mobile = $false } | Out-Null
foreach ($name in $Jobs.Keys) {
    Send-Cdp 'Page.navigate' @{ url = $Jobs[$name] } | Out-Null
    Start-Sleep 7
    if ($Scroll.ContainsKey($name)) { Send-Cdp 'Runtime.evaluate' @{ expression = "window.scrollTo(0, $($Scroll[$name]))" } | Out-Null; Start-Sleep 1 }
    $login = (Send-Cdp 'Runtime.evaluate' @{ expression = "document.querySelector('meta[name=user-login]')?.content || ''"; returnByValue = $true }).result.result.value
    $shot = Send-Cdp 'Page.captureScreenshot' @{ format = 'png' }
    [IO.File]::WriteAllBytes((Join-Path $OutDir "$name.png"), [Convert]::FromBase64String($shot.result.data))
    "$name signedIn=$([bool]$login)"
}
Send-Cdp 'Emulation.clearDeviceMetricsOverride' | Out-Null
$ws.Dispose()
