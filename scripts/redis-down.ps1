# Step 11: simulate a Redis outage
Set-Location (Split-Path $PSScriptRoot -Parent)
docker compose stop redis
Write-Host "Redis is DOWN. Watch the dashboard: the app should stay up." -ForegroundColor Red
