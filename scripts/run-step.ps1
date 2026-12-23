# Usage:  .\scripts\run-step.ps1 3
# Switches DotNetOffice Chirp to a demo step (0..12), restarts the API servers and opens the app + dashboard.
param([Parameter(Mandatory = $true)][ValidateRange(0, 12)][int]$Step)
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$names = @('No cache','Memory cache (cache-aside)','Redis distributed cache','HybridCache (L1 memory + L2 Redis)','Eviction + cache warming',
  'Hot key, breakdown and stampede','Thundering herd: rate limit + backoff','Avalanche: TTL jitter','Penetration: null caching + Bloom filter',
  'Fan-in + fan-out','Fan-out on write vs read (timeline)','Production: Redis down + monitoring','Bonus: edge cache, write-behind, our own LRU')
(Get-Content .env) -replace '^CHIRP_STEP=.*', "CHIRP_STEP=$Step" | Set-Content .env
Write-Host "STEP $Step : $($names[$Step])" -ForegroundColor Yellow
docker compose up -d --build postgres redis web
docker compose up -d --force-recreate api1 api2
docker compose exec -T redis redis-cli FLUSHALL | Out-Null
Write-Host "Waiting for the API..." -NoNewline
for ($i = 0; $i -lt 90; $i++) {
  try { $r = Invoke-RestMethod http://localhost:8080/api/step -TimeoutSec 2; if ($r.step -eq $Step) { break } } catch {}
  Start-Sleep 2; Write-Host "." -NoNewline
}
Write-Host " ready." -ForegroundColor Green
Start-Process "http://localhost:8080/dashboard"
Start-Process "http://localhost:8080/"
