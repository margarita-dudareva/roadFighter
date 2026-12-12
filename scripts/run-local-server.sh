#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
pg_bin="$(brew --prefix postgresql@18)/bin"
pg_dir="$(brew --prefix)/var/postgresql@18"
pg_host=127.0.0.1
pg_port=5433
pg_database=roadfighter

if [[ ! -f "$pg_dir/PG_VERSION" ]]; then
    printf 'Кластер Homebrew PostgreSQL не найден в %s.\n' "$pg_dir" >&2
    exit 1
fi
pg_dir="$(cd "$pg_dir" && pwd -P)"

if ! "$pg_bin/pg_isready" -q -h "$pg_host" -p "$pg_port"; then
    pg_log="$HOME/.roadfighter/postgres-homebrew.log"
    mkdir -p "$(dirname "$pg_log")"
    "$pg_bin/pg_ctl" -D "$pg_dir" -l "$pg_log" -o "-h $pg_host -p $pg_port" -t 15 start
fi

loaded_dir="$(PGCONNECT_TIMEOUT=3 "$pg_bin/psql" -X -w -h "$pg_host" -p "$pg_port" -d "$pg_database" \
    -v ON_ERROR_STOP=1 -Atc "SELECT current_setting('data_directory') WHERE to_regclass('public.users') IS NOT NULL;")"
if [[ "$loaded_dir" != "$pg_dir" ]]; then
    printf 'На порту %s не найдена таблица игроков в кластере %s.\n' "$pg_port" "$pg_dir" >&2
    exit 1
fi

export RF_Database__ConnectionString="Host=$pg_host;Port=$pg_port;Database=$pg_database"
export RF_Database__CreateDatabaseIfMissing=false
cd "$root"
exec dotnet run --project server/server --no-launch-profile -- "$@"
