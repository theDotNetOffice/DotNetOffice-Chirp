# Stop everything (data is kept). Use "docker compose down -v" to also delete the database.
Set-Location (Split-Path $PSScriptRoot -Parent)
docker compose down
