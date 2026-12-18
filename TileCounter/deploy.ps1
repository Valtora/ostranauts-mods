# Thin shim - all logic lives in ..\ModTools\deploy.ps1 (central deploy tool).
#   .\deploy.ps1 [-Workshop] [-Status] [-DryRun] [-Undeploy]
& (Join-Path $PSScriptRoot '..\ModTools\deploy.ps1') -Mod $PSScriptRoot @args
exit $LASTEXITCODE
