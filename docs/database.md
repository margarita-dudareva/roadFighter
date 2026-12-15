# База данных RoadFighter

СУБД — **PostgreSQL** (локально Homebrew Postgres; на Windows — установщик с postgresql.org).
Строка подключения — `Database:ConnectionString` в [`server/server/appsettings.json`](../server/server/appsettings.json).

Схема лежит в [`server/server/Data/Schema.sql`](../server/server/Data/Schema.sql). Этот файл вшит в сборку
сервера и выполняется **при каждом старте** ([`DatabaseInitializer`](../server/server/Data/DatabaseInitializer.cs)).
Все команды идемпотентны (`CREATE TABLE IF NOT EXISTS`, `ALTER TABLE … ADD COLUMN IF NOT EXISTS`):
пустая база получает схему целиком, старая — недостающие столбцы. Отдельных миграций нет.

Работа с базой — чистый ADO.NET (`Npgsql`), без ORM: по репозиторию на таблицу в
[`server/server/Data/`](../server/server/Data).

## Схема

```
                         ┌──────────────────────────────┐
                         │ users                        │
                         │──────────────────────────────│
                         │ id               PK          │
                         │ login_hash       UNIQUE      │
                         │ login_encrypted              │
                         │ password_hash / salt / iter. │
                         │ created_at, last_login_at    │
                         └──────────────┬───────────────┘
            ┌──────────────┬────────────┼───────────────┬──────────────────┐
            │              │            │               │                  │
   ┌────────▼───────┐ ┌────▼─────────┐ ┌▼────────────┐ ┌▼───────────────┐ ┌▼───────────────┐
   │ friends        │ │friend_requests│ │ scores      │ │ achievements   │ │ inventory      │
   │────────────────│ │──────────────│ │─────────────│ │────────────────│ │────────────────│
   │ user_id   PK,FK│ │from_user_id PK│ │ id       PK │ │ user_id  PK,FK │ │ user_id  PK,FK │
   │ friend_id PK,FK│ │to_user_id  PK│ │ user_id  FK │ │ code     PK    │ │ item_type PK   │
   │ created_at     │ │created_at    │ │ score       │ │ unlocked_at    │ │ item_code PK   │
   └────────────────┘ └──────────────┘ │ place       │ └────────────────┘ │ quantity       │
                                       │ players     │                    │ equipped       │
                                       │ track       │                    │ acquired_at    │
                                       │ race_time_ms│                    └────────────────┘
                                       │ achieved_at │
                                       └─────────────┘
```

У всех внешних ключей `ON DELETE CASCADE`: удаление пользователя удаляет все его строки.

## Таблицы

### `users` — аккаунты

| Столбец | Тип | Что хранит |
|---------|-----|------------|
| `id` | `BIGINT IDENTITY` PK | Номер пользователя (`userId` в протоколе) |
| `login_hash` | `BYTEA UNIQUE` | HMAC-SHA256 нормализованного (обрезанного, в нижнем регистре) логина: по нему ищут при входе и проверяют уникальность |
| `login_encrypted` | `BYTEA` | Логин, зашифрованный AES-256-GCM: расшифровывается, чтобы показать имя в списках |
| `password_hash` | `BYTEA` | PBKDF2-SHA256 от пароля |
| `password_salt` | `BYTEA` | Индивидуальная соль |
| `password_iterations` | `INTEGER` | Число итераций PBKDF2 (по умолчанию 100 000); хранится, чтобы можно было поднять его для новых паролей |
| `created_at`, `last_login_at` | `TIMESTAMPTZ` | Регистрация и последний вход |

Открытых логинов и паролей в базе нет. Ключи HMAC и AES лежат **вне базы**, в `~/.roadfighter/keys.json`
([`ServerKeys`](../server/server/Security/ServerKeys.cs)). Файл создаётся при первом запуске. Если его удалить,
войти в существующие аккаунты станет невозможно: логины нельзя будет ни найти, ни расшифровать.

### `friends` — дружба

Дружба взаимная: на каждую пару хранятся обе строки, `(a, b)` и `(b, a)`, поэтому список друзей — простой
`WHERE user_id = @me`. `CHECK (user_id <> friend_id)` запрещает дружбу с собой.

### `friend_requests` — заявки в друзья

Одна строка на заявку «от кого → кому». При согласии заявка удаляется и создаются две строки в `friends`,
при отказе заявка просто удаляется. Индекс `ix_friend_requests_to` — для списка входящих.

### `scores` — результаты заездов

Только доехавшие до финиша, без бота.

| Столбец | Что хранит |
|---------|------------|
| `user_id` | Кто ехал |
| `score` | Очки за заезд |
| `place`, `players` | Место и число участников |
| `track` | Трасса: 1 Пригород, 2 Лес, 3 Мост, 4 Пляж, 5 Горная дорога, 6 Сельская местность (0 — старые записи без трассы) |
| `race_time_ms` | Время заезда, измеренное сервером (0 — неизвестно) |
| `achieved_at` | Когда |

Индексы и что из них строится:

| Индекс | Для чего |
|--------|----------|
| `ix_scores_score (score DESC)` | Общий рейтинг (`TopScores`) |
| `ix_scores_track_time (track, race_time_ms) WHERE race_time_ms > 0` | Рекорд трассы (`TrackRecords`) и топ-10 трассы (`TrackTop`) |
| `ix_scores_user (user_id, score DESC)` | Лучший результат игрока в профиле |

Из `scores` же считаются «пройденные трассы» (`Profile.finishedTracks`): от них зависят замок
«Сельской местности» (финиш на 5 других трассах) и ачивка «Гонщик-путешественник».

### `achievements` — полученные достижения

`PRIMARY KEY (user_id, code)`: одно достижение выдаётся один раз. При выдаче в той же транзакции на счёт
начисляются 3000 монет ([`AchievementRepository`](../server/server/Data/AchievementRepository.cs)).

| Код | Название в клиенте | Условие |
|-----|--------------------|---------|
| `first_race` | — | Первый финиш |
| `first_win` | — | Первое место в заезде на двоих и больше (не в погоне) |
| `score_1000` | — | Финиш с 1000 очков и больше |
| `first_friend` | — | Первый друг |
| `no_traffic_hits` | Аккуратист | Финиш без касаний машин потока |
| `no_skids` | Без заноса | Финиш без заносов |
| `clean_driving_10/30/60/90` | Чистая езда | 10 / 30 / 60 / 90 с подряд без касаний и заносов |
| `all_race_coins` | Скупой рыцарь | Все монеты трассы за заезд, без штрафа |
| `all_tracks_finished` | Гонщик-путешественник | Финиш на каждой из 6 трасс |
| `all_bolides` | Охотник за болидами | Поймать болид на всех 5 трассах с финишем |

### `inventory` — монеты, машина, скины, улучшения, болиды

`PRIMARY KEY (user_id, item_type, item_code)`.

| `item_type` | Что | `item_code` | `quantity` | `equipped` |
|-------------|-----|-------------|------------|------------|
| 1 | Монеты | `coins` | Баланс | — |
| 2 | Улучшение | `upgrade_speed`, `upgrade_acceleration`, `upgrade_handling` | Уровень 1–3 | — |
| 3 | Скин | `default` (стартовый), `skin2` … `skin15` | 1 | Выбранный скин |
| 4 | Машина / болид | `classic` (стартовая), `bolide_1` … `bolide_5` (номер трассы) | 1 | `classic` — выбрана |

При регистрации игрок получает 500 монет (`Game:StarterCoins`), машину `classic` и скин `default`
([`AuthService`](../server/server/Services/AuthService.cs)).

Покупки (скины по 1000 монет, улучшения по 800 / 1600 / 3200) идут одной транзакцией: списание монет с
проверкой `quantity >= цена` и выдача предмета ([`InventoryRepository`](../server/server/Data/InventoryRepository.cs)).
Если монет не хватает, ничего не меняется.

## Что пишется после заезда

[`RaceResultsService`](../server/server/Services/RaceResultsService.cs) после `RaceResults` для каждого игрока
(не бота):

1. Строка в `scores`, если игрок доехал до финиша.
2. Монеты на счёт (`inventory`, `coins`), в той же транзакции:
   - всегда — довезённые монеты трассы × 5 (`RaceRules.CoinValue`) и 200 за пойманный болид;
   - только доехавшим и только если не победил бот — очки / 10 (`Game:ScorePerCoin`) и 50 за победу (`Game:WinBonusCoins`).
3. Пойманный болид — `bolide_<трасса>` в `inventory`.
4. Новые достижения в `achievements` (+3000 монет каждое) и `AchievementUnlocked` клиенту.
