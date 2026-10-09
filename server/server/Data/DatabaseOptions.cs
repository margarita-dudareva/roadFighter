namespace RoadFighter.Server.Data;

/// <summary>Настройки PostgreSQL (секция <c>Database</c>).</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>
    /// Строка подключения Npgsql. Если не указан Username, используется имя пользователя ОС
    /// (так работает Postgres из Homebrew без пароля).
    /// </summary>
    public string ConnectionString { get; set; } = "Host=localhost;Port=5432;Database=roadfighter";

    /// <summary>Создать базу при старте, если её нет (нужно право CREATEDB).</summary>
    public bool CreateDatabaseIfMissing { get; set; } = true;
}
