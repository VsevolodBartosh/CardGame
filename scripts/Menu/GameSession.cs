using System.Linq;

namespace CardGame;

/// <summary>
/// Настройки текущей партии, которые главное меню передаёт в бой.
/// static: сцена меню при переходе в бой удаляется, а эти значения должны дожить до боя.
/// </summary>
public static class GameSession
{
	/// <summary>Порт по умолчанию для онлайн-игры напрямую по IP.</summary>
	public const int DefaultPort = 24565;

	/// <summary>Порт сервера матчмейкинга по умолчанию (как MatchServer.DefaultPort).</summary>
	public const int DefaultServerPort = 24566;

	/// <summary>Адрес сервера матчмейкинга по умолчанию. Поменяй на адрес своего сервера (IP или домен).</summary>
	public const string DefaultServerAddress = "127.0.0.1";

	/// <summary>
	/// Номер сборки для онлайна. Сервер ставит в пару только игроков с одинаковым номером:
	/// при разном коде lockstep-бой разошёлся бы.
	/// Считается сам: при сборке в игру зашивается хэш всех скриптов (см. CardGame.csproj, EmbedSourceHash).
	/// Изменил хоть один .cs — номер другой. Debug-запуск на ПК и APK из того же кода дают один номер.
	/// </summary>
	public static int NetVersion { get; } = ComputeNetVersion();

	/// <summary>Номер сборки для показа игроку: 8 шестнадцатеричных цифр.</summary>
	public static string BuildId => NetVersion.ToString("X8");

	private static int ComputeNetVersion()
	{
		string source = typeof(GameSession).Assembly
			.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
			.OfType<System.Reflection.AssemblyMetadataAttribute>()
			.FirstOrDefault(a => a.Key == "SourceHash")?.Value ?? "";

		// FNV-1a: одинаковый результат на любом устройстве (в отличие от string.GetHashCode).
		unchecked
		{
			uint hash = 2166136261;
			foreach (char ch in source)
				hash = (hash ^ ch) * 16777619;
			return (int)(hash & 0x7FFFFFFF);
		}
	}

	/// <summary>false — тестовая битва за одним экраном, true — онлайн против другого компьютера.</summary>
	public static bool Online { get; set; }

	/// <summary>
	/// Только для онлайна: true — через сервер матчмейкинга (ходы пересылает сервер),
	/// false — напрямую по IP (ходы пересылает хост).
	/// </summary>
	public static bool ViaServer { get; set; }

	/// <summary>За кого играет этот компьютер: 0 — Игрок 1, 1 — Игрок 2.</summary>
	public static int LocalPlayerIndex { get; set; }

	/// <summary>
	/// Зерно генератора случайных чисел. Одинаковое у обоих игроков,
	/// поэтому «случайные» перемешивания и доборы у них совпадают.
	/// </summary>
	public static int Seed { get; set; }
}
