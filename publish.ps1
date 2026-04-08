# Build client into dist/ (requires .NET SDK)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root "dist"
dotnet publish (Join-Path $root "SimpleXrayClient\SimpleXrayClient.csproj") `
  -c Release -r win-x64 --self-contained false -o $out
Write-Host "Done: $out"
