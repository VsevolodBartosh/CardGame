using System.Text;
using System.Text.Json;

namespace Matchmaking;

// ВНИМАНИЕ: этот файл одинаковый в двух проектах:
//   MatchServer/scripts/MatchMessage.cs  и  CardGame/scripts/Menu/MatchMessage.cs.
// Меняешь один — скопируй изменения во второй, иначе игра и сервер перестанут понимать друг друга.

/// <summary>
/// Одно сообщение между игрой и сервером матчмейкинга.
/// Передаётся как JSON в байтах через SceneMultiplayer.SendBytes (без RPC):
/// так серверу не нужны узлы и сцены игры, он просто читает и пересылает сообщения.
/// Неиспользуемые поля остаются со значениями по умолчанию (null / 0).
/// </summary>
public sealed record MatchMessage(string Type, string Data = null, int Player = 0, int Seed = 0, int Version = 0, int Count = 0)
{
	public byte[] ToBytes() => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(this));

	/// <summary>Прочитать сообщение. Мусор (не JSON) → null, чтобы сервер не падал от чужих пакетов.</summary>
	public static MatchMessage FromBytes(byte[] bytes)
	{
		try
		{
			return JsonSerializer.Deserialize<MatchMessage>(bytes);
		}
		catch (JsonException)
		{
			return null;
		}
	}
}

/// <summary>Типы сообщений (поле Type).</summary>
public static class MessageType
{
	// ── Игра → сервер ──

	/// <summary>Встать в очередь. Version — версия правил игры: в пару ставятся только одинаковые версии.</summary>
	public const string Queue = "queue";

	/// <summary>Выйти из очереди.</summary>
	public const string LeaveQueue = "leave_queue";

	/// <summary>Сцена боя загрузилась, можно начинать.</summary>
	public const string Ready = "ready";

	/// <summary>Команда боя (Data — JSON BattleCommand). Сервер рассылает её ОБОИМ игрокам пары.</summary>
	public const string Command = "cmd";

	/// <summary>
	/// Контрольная сумма боя после команды номер Count (Seed — сама сумма).
	/// Сервер передаёт её сопернику; не совпала — значит, бой у игроков разошёлся (рассинхронизация).
	/// Идёт в обе стороны: игра → сервер → игра соперника.
	/// </summary>
	public const string Hash = "hash";

	// ── Сервер → игра ──

	/// <summary>Ты в очереди. Count — сколько игроков сейчас ищут соперника.</summary>
	public const string Queued = "queued";

	/// <summary>Соперник найден. Player — твой номер (0 или 1), Seed — общее зерно случайности.</summary>
	public const string MatchFound = "match";

	/// <summary>Оба загрузили бой — начинаем.</summary>
	public const string Start = "start";

	/// <summary>Соперник отключился или вышел.</summary>
	public const string OpponentLeft = "opponent_left";
}
