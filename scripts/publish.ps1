# Готовая сборка игры и сервера для Windows: самодостаточная (.NET на компьютере тестера не нужен), плюс zip-архив.
# Запуск в PowerShell из корня репозитория:  powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
# Сборки для Mac собирайте на Mac (scripts/publish.sh): без подписи, которую ставит только .NET на Mac, macOS их не запустит.
$ErrorActionPreference = 'Stop'

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
# Версия из Directory.Build.props попадает в имя папки и архива: RoadFighter-Windows-1.0.0.zip
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Encoding UTF8)).Project.PropertyGroup.Version
if (-not $version) { throw 'Не найдена <Version> в Directory.Build.props.' }
$protocol = (Select-String -Path (Join-Path $root 'server\Shared\Protocol\ProtocolConstants.cs') -Pattern 'const ushort Version = (\d+);').Matches[0].Groups[1].Value
$name = "RoadFighter-Windows-$version"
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
# ярлыки с режимом сети заезда — для демонстрации TCP и UDP по отдельности
Set-Content -Path (Join-Path $out 'Client\Start game (TCP only).bat') -Value '@start "" "%~dp0RoadFighter.Client.exe" --tcp' -Encoding ASCII
Set-Content -Path (Join-Path $out 'Client\Start game (UDP only).bat') -Value '@start "" "%~dp0RoadFighter.Client.exe" --udp' -Encoding ASCII
Copy-Item (Join-Path $root 'RUNNING.md') (Join-Path $out 'RUNNING.md')
Set-Content -Path (Join-Path $out 'VERSION.txt') -Value "RoadFighter $version (протокол v$protocol)" -Encoding UTF8

Compress-Archive -Path $out -DestinationPath $zip
Write-Host "   готово: $zip"
