using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;

namespace CardGame;

/// <summary>
/// Часть TestBattle: проверка, что бой у двух игроков не разошёлся (рассинхронизация, desync).
///
/// После каждой команды игра считает контрольную сумму (hash) всего боя: руки, колоды, сбросы,
/// мана, карты на линиях с их здоровьем, поворотом и местом. Сумма — одно число: совпало
/// у обоих — бой одинаковый. Номер команды и сумма уходят сопернику через сервер, он сравнивает со своей.
///
/// Если суммы разошлись, сверху появляется красная надпись, а полное состояние печатается в лог
/// (в редакторе — панель «Вывод», на Android — adb logcat). Так сразу видно, ПОСЛЕ КАКОЙ команды
/// всё пошло не так, а не через десять ходов, когда что-то «странно» не сработало.
/// Работает в онлайне через сервер матчмейкинга.
/// </summary>
public partial class TestBattle
{
	private int _commandNumber;
	private readonly Dictionary<int, (int Hash, string Command)> _myHashes = new();
	private bool _desyncReported;
	private Label _desyncLabel;

	private void ReadySyncCheck()
	{
		MatchClient.Instance.OpponentHash += OnOpponentHash;

		_desyncLabel = new Label
		{
			Visible = false,
			MouseFilter = MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Center,
			AutowrapMode = TextServer.AutowrapMode.WordSmart,
		};
		_desyncLabel.AddThemeColorOverride("font_color", new Color(1, 0.3f, 0.3f));
		_desyncLabel.AddThemeFontSizeOverride("font_size", 20);
		_desyncLabel.SetAnchorsPreset(LayoutPreset.TopWide);
		_desyncLabel.OffsetTop = 4;
		AddChild(_desyncLabel);
	}

	/// <summary>Команда выполнена: посчитать сумму и отправить сопернику.</summary>
	private void AfterCommandExecuted(BattleCommand command)
	{
		if (!GameSession.Online || !GameSession.ViaServer)
			return;

		_commandNumber++;
		int hash = Fnv(StateFingerprint());
		_myHashes[_commandNumber] = (hash, $"{command.Type} [{string.Join(", ", command.Ints)}] [{string.Join(", ", command.Strings)}]");
		_myHashes.Remove(_commandNumber - 500); // Старые суммы не нужны: соперник отвечает почти сразу.

		MatchClient.Instance.SendHash(_commandNumber, hash);
	}

	private void OnOpponentHash(int commandNumber, int hash)
	{
		if (_desyncReported || !_myHashes.TryGetValue(commandNumber, out var mine) || mine.Hash == hash)
			return;

		_desyncReported = true;
		_desyncLabel.Text = $"Рассинхронизация! Бой у игроков разошёлся после команды №{commandNumber}: {mine.Command}";
		_desyncLabel.Show();
		GD.PrintErr($"DESYNC после команды №{commandNumber}: {mine.Command}\nМоё состояние: {StateFingerprint()}");
	}

	/// <summary>
	/// Всё состояние боя одной строкой. Сюда входит только то, что одинаково у обоих игроков:
	/// номера карт (NetId), а не что-то локальное вроде положения на экране.
	/// </summary>
	private string StateFingerprint()
	{
		var sb = new StringBuilder();
		sb.Append($"phase={_phase} n={_phaseCounter} cur={IndexOf(_currentPlayer)} net={_nextNetId} pay={_pending != null} target={_targeting != null} attacks={_attacks.Count} ask={_pendingAnswers.Count} end={_gameEnded}");
		foreach (PlayerState p in Players)
		{
			sb.Append($" || {p.Name} mana={string.Join(",", p.Mana.Where(kv => kv.Value != 0).OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}:{kv.Value}"))}");
			sb.Append($" deck={string.Join(",", p.Deck)} discard={string.Join(",", p.Discard)}");
			sb.Append($" hand={string.Join(",", p.Hand.GetChildren().OfType<Card>().Select(c => c.NetId))}");
			sb.Append($" adv={string.Join(",", p.Advantages.GetChildren().OfType<Card>().Select(c => c.NetId))}");
			foreach (Lane lane in p.Lanes)
			{
				sb.Append($" lane{lane.Row}=");
				sb.Append(string.Join(",", lane.AllCards.Select(c =>
					$"{c.NetId}:{c.Data.Id}:{c.CurrentHealth}:{(c.IsTapped ? "T" : "")}:{c.LaneSlot}:{IndexOf(c.Player)}:[{string.Join("/", c.Attachments.Select(a => a.NetId))}]")));
			}
		}
		return sb.ToString();
	}

	/// <summary>
	/// Хэш FNV-1a. string.GetHashCode не подходит: в .NET он нарочно разный при каждом запуске программы,
	/// и у двух игроков одна и та же строка дала бы разные числа.
	/// </summary>
	private static int Fnv(string text)
	{
		unchecked
		{
			uint hash = 2166136261;
			foreach (char ch in text)
				hash = (hash ^ ch) * 16777619;
			return (int)hash;
		}
	}
}
