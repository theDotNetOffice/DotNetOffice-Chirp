# Usage:  .\scripts\load-test.ps1 feed            (feed | trending | herd | avalanche | penetration | home | timeline | mixed | edge | likes | lru)
#         .\scripts\load-test.ps1 herd -Env RETRY=jitter
#         .\scripts\load-test.ps1 penetration -Env FAKE=repeat
param([Parameter(Mandatory = $true)][string]$Test, [string[]]$Env = @())
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root
$envArgs = @(); foreach ($e in $Env) { $envArgs += @('-e', $e) }
docker compose --profile tools run --rm k6 run @envArgs "/scripts/$Test.js"
