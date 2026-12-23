Set-Location (Split-Path $PSScriptRoot -Parent)
docker compose start redis
Write-Host "Redis is back (empty)." -ForegroundColor Green
