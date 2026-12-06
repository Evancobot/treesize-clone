# 计划第 7 节：先有 bench，再写优化。
# 输出三行核心数字（耗时/峰值内存/节点数），每次提交记录，退步就查。
#
# 用法:
#   .\scan-bench.ps1 -Path D:\tz02
#   .\scan-bench.ps1 -Path D:\ -Threads 1
param(
    [Parameter(Mandatory = $true)]
    [string]$Path,
    [int]$Threads = 0,
    [switch]$FollowReparse,
    [switch]$Release
)

$ErrorActionPreference = 'Stop'
$benchDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$configuration = if ($Release) { 'Release' } else { 'Debug' }
$dll = Join-Path $benchDir "bin\$configuration\net8.0-windows\Bench.dll"

if (-not (Test-Path $dll)) {
    Write-Host "Bench 未构建，先执行 dotnet build ($configuration)…" -ForegroundColor Cyan
    dotnet build (Join-Path $benchDir 'Bench.csproj') -c $configuration
    if ($LASTEXITCODE -ne 0) { throw "构建失败" }
}

$args = @($dll, $Path)
if ($Threads -gt 0) { $args += @('--threads', $Threads) }
if ($FollowReparse) { $args += '--follow-reparse' }

dotnet $args
exit $LASTEXITCODE
