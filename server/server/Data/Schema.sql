-- Схема БД RoadFighter. Выполняется при каждом старте сервера и идемпотентна (IF NOT EXISTS).

-- Пользователи. Ни логин, ни пароль не хранятся в открытом виде:
--   login_hash      — HMAC-SHA256 нормализованного логина (поиск и уникальность);
--   login_encrypted — логин, зашифрованный AES-256-GCM (для отображения);
--   password_*      — PBKDF2-SHA256 с индивидуальной солью.
CREATE TABLE IF NOT EXISTS users (
    id                  BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    login_hash          BYTEA       NOT NULL UNIQUE,
    login_encrypted     BYTEA       NOT NULL,
    password_hash       BYTEA       NOT NULL,
    password_salt       BYTEA       NOT NULL,
    password_iterations INTEGER     NOT NULL CHECK (password_iterations > 0),
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_login_at       TIMESTAMPTZ
);

-- Дружба взаимная: на каждую пару хранятся обе строки (a, b) и (b, a).
CREATE TABLE IF NOT EXISTS friends (
    user_id    BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    friend_id  BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id, friend_id),
    CHECK (user_id <> friend_id)
);

-- Результаты гонок (только доехавшие до финиша).
CREATE TABLE IF NOT EXISTS scores (
    id          BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    user_id     BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    score       INTEGER     NOT NULL CHECK (score >= 0),
    place       SMALLINT    NOT NULL CHECK (place >= 1),
    players     SMALLINT    NOT NULL CHECK (players >= 1),
    achieved_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

-- Трасса (Track: 1 пригород … 6 сельская местность) и время заезда в мс, измеренное сервером.
-- ALTER — для баз, созданных до появления рекордов по времени (0 = трасса/время неизвестны).
ALTER TABLE scores ADD COLUMN IF NOT EXISTS track        SMALLINT NOT NULL DEFAULT 0;
ALTER TABLE scores ADD COLUMN IF NOT EXISTS race_time_ms INTEGER  NOT NULL DEFAULT 0 CHECK (race_time_ms >= 0);

CREATE INDEX IF NOT EXISTS ix_scores_track_time ON scores (track, race_time_ms) WHERE race_time_ms > 0;
CREATE INDEX IF NOT EXISTS ix_scores_score ON scores (score DESC);
CREATE INDEX IF NOT EXISTS ix_scores_user ON scores (user_id, score DESC);

-- Заявки в друзья: одна строка на заявку «от кого → кому», пока получатель не ответит.
-- После «да» создаётся дружба (friends), после «нет» заявка просто удаляется.
CREATE TABLE IF NOT EXISTS friend_requests (
    from_user_id BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    to_user_id   BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    created_at   TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (from_user_id, to_user_id),
    CHECK (from_user_id <> to_user_id)
);

CREATE INDEX IF NOT EXISTS ix_friend_requests_to ON friend_requests (to_user_id);

CREATE TABLE IF NOT EXISTS achievements (
    user_id     BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    code        TEXT        NOT NULL,
    unlocked_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id, code)
);

-- Инвентарь: item_type 1 — монеты, 2 — улучшение, 3 — скин, 4 — болид.
-- Для монет quantity — баланс, для улучшений — уровень.
CREATE TABLE IF NOT EXISTS inventory (
    user_id     BIGINT      NOT NULL REFERENCES users (id) ON DELETE CASCADE,
    item_type   SMALLINT    NOT NULL CHECK (item_type BETWEEN 1 AND 4),
    item_code   TEXT        NOT NULL,
    quantity    INTEGER     NOT NULL DEFAULT 1 CHECK (quantity >= 0),
    equipped    BOOLEAN     NOT NULL DEFAULT FALSE,
    acquired_at TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id, item_type, item_code)
);
