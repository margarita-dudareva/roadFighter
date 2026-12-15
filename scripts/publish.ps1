# Готовая сборка игры и сервера для Windows: самодостаточная (.NET на компьютере тестера не нужен), плюс zip-архив.
# Запуск в PowerShell из корня репозитория:  powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
# Сборки для Mac собирайте на Mac (scripts/publish.sh): без подписи, которую ставит только .NET на Mac, macOS их не запустит.
$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$name = 'RoadFighter-Windows'
$out = Join-Path $root "dist\$name"
$zip = "$out.zip"

function Publish-Project($project, $folder) {
    dotnet publish $project -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none -o $folder --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Сборка $project завершилась с ошибкой." }
}

Write-Host "== win-x64 -> $out"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

Publish-Project (Join-Path $root 'client\Client\Client.csproj') (Join-Path $out 'Client')
Publish-Project (Join-Path $root 'server\server\server.csproj') (Join-Path $out 'Server')
Copy-Item (Join-Path $root 'RUNNING.md') (Join-Path $out 'RUNNING.md')

Compress-Archive -Path $out -DestinationPath $zip
Write-Host "   готово: $zip"
