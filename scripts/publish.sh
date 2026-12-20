#!/usr/bin/env bash
# Готовые сборки игры и сервера: самодостаточные (.NET на компьютере тестера не нужен), по одной папке на платформу,
# плюс zip-архив для отправки. Запуск на Mac:  ./scripts/publish.sh            — все платформы
#                                            ./scripts/publish.sh osx-arm64  — только указанные
# Платформы: win-x64 (Windows), osx-arm64 (Mac на Apple Silicon: M1/M2/M3…), osx-x64 (Mac на Intel).
# Сборки для Mac собирайте на Mac: только там .NET подписывает программу, без подписи macOS её не запустит.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
dist="$root/dist"
# Версия из Directory.Build.props попадает в имя папки и архива: RoadFighter-Windows-1.0.0.zip
version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/Directory.Build.props")"
[[ -n "$version" ]] || { printf 'Не найдена <Version> в Directory.Build.props\n' >&2; exit 1; }
rids=("$@")
[[ ${#rids[@]} -eq 0 ]] && rids=(win-x64 osx-arm64 osx-x64)

publish() { # publish <проект> <rid> <папка>
    dotnet publish "$1" -c Release -r "$2" --self-contained \
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
        -p:DebugType=none -o "$3" --nologo -v quiet
}

for rid in "${rids[@]}"; do
    case "$rid" in
        win-x64)   name="RoadFighter-Windows-$version" ;;
        osx-arm64) name="RoadFighter-macOS-AppleSilicon-$version" ;;
        osx-x64)   name="RoadFighter-macOS-Intel-$version" ;;
        *) printf 'Неизвестная платформа %s (нужно win-x64, osx-arm64 или osx-x64)\n' "$rid" >&2; exit 1 ;;
    esac

    out="$dist/$name"
    printf '== %s → %s\n' "$rid" "$out"
    rm -rf "$out" "$out.zip"
    publish "$root/client/Client/Client.csproj" "$rid" "$out/Client"
    publish "$root/server/server/server.csproj" "$rid" "$out/Server"

    if [[ "$rid" == osx-* ]]; then
        # Двойной клик по .command открывает Терминал и запускает программу из её папки.
        printf '#!/bin/bash\ncd "$(dirname "$0")" && exec ./RoadFighter.Client\n' > "$out/Client/Start game.command"
        # те же запуски с режимом сети заезда — для демонстрации TCP и UDP по отдельности
        printf '#!/bin/bash\ncd "$(dirname "$0")" && exec ./RoadFighter.Client --tcp\n' > "$out/Client/Start game (TCP only).command"
        printf '#!/bin/bash\ncd "$(dirname "$0")" && exec ./RoadFighter.Client --udp\n' > "$out/Client/Start game (UDP only).command"
        printf '#!/bin/bash\ncd "$(dirname "$0")" && exec ./RoadFighter.Server\n' > "$out/Server/Start server.command"
        chmod +x "$out/Client/"*.command "$out/Server/Start server.command" \
            "$out/Client/RoadFighter.Client" "$out/Server/RoadFighter.Server"
    else
        # Windows: ярлыки с режимом сети заезда — для демонстрации TCP и UDP по отдельности
        printf '@start "" "%%~dp0RoadFighter.Client.exe" --tcp\r\n' > "$out/Client/Start game (TCP only).bat"
        printf '@start "" "%%~dp0RoadFighter.Client.exe" --udp\r\n' > "$out/Client/Start game (UDP only).bat"
    fi

    cp "$root/RUNNING.md" "$out/RUNNING.md"
    printf 'RoadFighter %s (протокол v%s)\n' "$version" \
        "$(sed -n 's/.*const ushort Version = \([0-9]*\);.*/\1/p' "$root/server/Shared/Protocol/ProtocolConstants.cs")" > "$out/VERSION.txt"
    (cd "$dist" && zip -qry "$name.zip" "$name")
    printf '   готово: %s.zip\n' "$out"
done
