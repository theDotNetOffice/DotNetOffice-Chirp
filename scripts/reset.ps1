# Empty every cache: flush Redis and restart both API servers (clears their memory caches)
Set-Location (Split-Path $PSScriptRoot -Parent)
docker compose exec -T redis redis-cli FLUSHALL | Out-Null
docker compose restart api1 api2
Write-Host "All caches are empty." -ForegroundColor Green
