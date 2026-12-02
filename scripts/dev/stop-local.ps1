# Stops the tunnel and the compose stack (data volumes are kept). Ollama keeps running.
Set-Location (Join-Path $PSScriptRoot '..\..')
Get-Process cloudflared -ErrorAction SilentlyContinue | Stop-Process -Force
docker compose stop
