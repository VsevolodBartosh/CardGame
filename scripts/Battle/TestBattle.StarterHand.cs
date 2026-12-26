using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace CardGame;

/// <summary>
/// Часть TestBattle: стартовая рука 7 карт и две пересдачи.
///
/// Игрок видит свои 7 карт, кликами отмечает карты для замены, жмёт «Готово».
/// Отмеченные уходят в отложенный список (замешиваются в колоду только после второй пересдачи,
/// поэтому в этой раздаче уже не вернутся), игроку достаётся столько же новых карт.
/// Таких раундов два.
///
/// В тестовой битве оба игрока за одним экраном — раунды идут поочерёдно (один _draftView).
/// В онлайне — каждый видит своё окно, синхронизация через команды "starter_pick".
/// </summary>
public partial class TestBattle
{
	/// <summary>Отложенные карты игрока (замешиваются в колоду после второй пересдачи).</summary>
	private readonly Dictionary<PlayerState, List<string>> _mulliganed = [];
	private readonly Dictionary<PlayerState, HashSet<int>> _replacementSlots = [];

	/// <summary>TCS на выбор текущего раунда: [0] — Игрок 1, [1] — Игрок 2.</summary>
	private TaskCompletionSource<List<string>>[] _starterPickTcs = [null, null];

	/// <summary>Текущий раунд пересдачи (-1 — неактивен). Устаревшие команды "starter_pick" игнорируются.</summary>
	private int _currentStarterRound = -1;

	private async Task ResolveStarterHandAsync()
	{
		_mulliganed.Clear();
		_mulliganed[_bottomPlayer] = [];
		_mulliganed[_topPlayer] = [];

		// Раздать 7 стартовых карт каждому.
		for (int i = 0; i < StartingHandSize; i++)
		{
			DrawCard(_bottomPlayer);
			DrawCard(_topPlayer);
		}
		RefreshView();

		await StarterHandRound(0);
		await StarterHandRound(1);

		// Все отложенные карты — обратно в колоду и замешать.
		foreach (var (player, ids) in _mulliganed)
		{
			player.Deck.AddRange(ids);
			for (int i = player.Deck.Count - 1; i > 0; i--)
			{
				int j = _rng.Next(i + 1);
				(player.Deck[i], player.Deck[j]) = (player.Deck[j], player.Deck[i]);
			}
		}
		_mulliganed.Clear();
		RefreshView();
	}

	private async Task StarterHandRound(int round)
	{
		if (_localPlayer == null)
			await StarterHandRoundLocal(round);
		else
			await StarterHandRoundOnline(round);
	}

	// ── Тестовая битва: поочерёдно, один _draftView ──

	private async Task StarterHandRoundLocal(int round)
	{
		List<string> p0 = await LocalPick(_bottomPlayer, round);
		List<string> p1 = await LocalPick(_topPlayer, round);
		ApplyMulligan(p0, p1);
	}

	private async Task<List<string>> LocalPick(PlayerState player, int round)
	{
		List<string> handIds = GetHandIds(player);
		return await _draftView.Pick(
			$"{player.Name}: пересдача {round + 1}/2",
			handIds, 0, handIds.Count, CardScene, mulligan: true,
			replacements: round == 1 ? _replacementSlots[player] : null);
	}

	// ── Онлайн: параллельно, каждый клиент открывает своё окно ──

	private async Task StarterHandRoundOnline(int round)
	{
		_currentStarterRound = round;
		_starterPickTcs[0] = new TaskCompletionSource<List<string>>();
		_starterPickTcs[1] = new TaskCompletionSource<List<string>>();

		if (IsLocal(_bottomPlayer)) OpenOwnWindowOnline(_bottomPlayer, round);
		if (IsLocal(_topPlayer)) OpenOwnWindowOnline(_topPlayer, round);

		List<string>[] results = await Task.WhenAll(_starterPickTcs[0].Task, _starterPickTcs[1].Task);
		_currentStarterRound = -1;
		ApplyMulligan(results[0], results[1]);
	}

	private async void OpenOwnWindowOnline(PlayerState player, int round)
	{
		List<string> handIds = GetHandIds(player);
		List<string> picked = await _draftView.Pick(
			$"{player.Name}: пересдача {round + 1}/2",
			handIds, 0, handIds.Count, CardScene, mulligan: true,
			replacements: round == 1 ? _replacementSlots[player] : null);
		Send(BattleCommand.WithStrings("starter_pick", [IndexOf(player), round], [.. picked]));
	}

	private void OnStarterPick(int playerIndex, int round, List<string> picked)
	{
		if (round != _currentStarterRound) return; // Устаревшая команда.
		var tcs = _starterPickTcs[playerIndex];
		if (tcs != null && !tcs.Task.IsCompleted)
		{
			_draftView.StopWatching();
			tcs.SetResult(picked);
		}
	}

	// ── Применение обоим игрокам ──

	private void ApplyMulligan(List<string> p0, List<string> p1)
	{
		ApplyMulliganFor(_bottomPlayer, p0);
		ApplyMulliganFor(_topPlayer, p1);
		RefreshView();
	}

	private void ApplyMulliganFor(PlayerState player, List<string> picked)
	{
		// Slots distinguish identical cards. Draw in hand order on both peers.
		var slots = new HashSet<int>();
		_replacementSlots[player] = slots;
		var hand = player.Hand.GetChildren().OfType<Card>().ToList();
		foreach (string value in picked)
			if (int.TryParse(value, out int index) && index >= 0 && index < hand.Count)
				slots.Add(index);
		foreach (int index in slots.OrderBy(i => i))
		{
			Card card = hand[index];
			player.Hand.RemoveChild(card);
			card.QueueFree();
			_mulliganed[player].Add(card.Data.Id);
			DrawCard(player, index);
		}
	}

	private List<string> GetHandIds(PlayerState player) =>
		player.Hand.GetChildren().OfType<Card>().Select(c => c.Data.Id).ToList();
}
