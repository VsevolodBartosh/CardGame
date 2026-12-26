using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CardGame;

/// <summary>
/// Часть TestBattle: добор карт, сбросы и кладбища.
///
/// Обычно карта в начале хода берётся сама (StartNextTurn). Пока у игрока под контролем Барон Суббота,
/// добор в начале хода ручной (колода или «Взять случайную карту» в окне сброса), а любой другой эффект
/// «возьмите карту» спрашивает, откуда брать: из колоды или из подконтрольного сброса.
/// Для Барона кладбище — тоже сброс: из него можно брать карты и активировать способности существ.
/// </summary>
public partial class TestBattle
{
	/// <summary>
	/// Стопка сброшенных карт: обычный сброс игрока (Graveyard == null) или карты, лежащие на его Кладбище.
	/// record — компилятор сам сделал конструктор, свойства и сравнение по значениям.
	/// </summary>
	private sealed record DiscardPile(PlayerState Owner, Card Graveyard)
	{
		public List<string> Cards => Graveyard?.StoredCards ?? Owner.Discard;

		public string Title => Graveyard == null ? $"Сброс: {Owner.Name}" : $"Кладбище: {Owner.Name}";
	}

	/// <summary>Все кладбища игрока (лежат у него в преимуществах).</summary>
	private static IEnumerable<Card> Graveyards(PlayerState owner) =>
		owner.Advantages.GetChildren().OfType<Card>().Where(c => c.HasAny(a => a.CollectsDeadCreatures));

	/// <summary>Есть ли у игрока под контролем существо с «Могильщиком» (Барон Суббота).</summary>
	private bool HasBaron(PlayerState player) =>
		AllCreatures.Any(c => c.Player == player && c.HasAny(a => a.DrawFromDiscard));

	/// <summary>Сброс под контролем игрока: свой всегда, чужой — пока действует «Хозяин кладбища».</summary>
	private static bool Controls(PlayerState player, PlayerState discardOwner) =>
		player == discardOwner || player.ControlsAllDiscards;

	/// <summary>Сбросы и кладбища, откуда Барон может брать карты.</summary>
	private IEnumerable<DiscardPile> PilesControlledBy(PlayerState player)
	{
		foreach (PlayerState owner in Players.Where(p => Controls(player, p)))
		{
			yield return new DiscardPile(owner, null);
			foreach (Card graveyard in Graveyards(owner))
				yield return new DiscardPile(owner, graveyard);
		}
	}

	/// <summary>
	/// Взять count карт эффектом (Шикимару, «Выпить любой ценой», Трюк пиромана). Добор хода не тратится.
	/// Без Барона — просто из колоды. С Бароном — перед каждой картой игрок выбирает: колода или сброс/кладбище.
	/// </summary>
	public async Task DrawCardsAsync(PlayerState player, int count)
	{
		for (int i = 0; i < count; i++)
		{
			if (!HasBaron(player))
			{
				DrawCard(player);
				continue;
			}

			var labels = new List<string>();
			var sources = new List<DiscardPile>(); // null — колода.
			if (player.Deck.Count > 0)
			{
				labels.Add($"Колода ({player.Deck.Count})");
				sources.Add(null);
			}
			foreach (DiscardPile pile in PilesControlledBy(player).Where(p => p.Cards.Count > 0))
			{
				labels.Add($"{pile.Title} ({pile.Cards.Count}), случайная карта");
				sources.Add(pile);
			}

			if (sources.Count == 0)
				return;

			int choice = sources.Count == 1
				? 0
				: await ChooseAsync(player, $"Откуда взять карту ({i + 1} из {count})?", labels);

			if (sources[choice] == null)
				DrawCard(player);
			else
				TakeRandomFrom(sources[choice], player);
			RefreshView();
		}
	}

	/// <summary>Взять случайную карту из сброса или с кладбища в руку игрока.</summary>
	private void TakeRandomFrom(DiscardPile pile, PlayerState player)
	{
		int index = _rng.Next(pile.Cards.Count);
		string id = pile.Cards[index];
		pile.Cards.RemoveAt(index);
		pile.Graveyard?.Heal(0); // Обновить число [N] на кладбище.

		AnimateDraw(CreateCard(id, player, player.Hand), Point((Godot.Control)pile.Graveyard ?? pile.Owner.DiscardButton));
		ShowHint($"{player.Name} взял ({pile.Title}) «{CardsData.Get(id).Name}».");
	}

	// ───────────── Окно сброса / кладбища ─────────────

	/// <summary>Открыть окно со сбросом или кладбищем. Кнопка «Взять случайную карту» — если Барон может.</summary>
	private void ShowPile(DiscardPile pile)
	{
		if (pile.Cards.Count == 0)
			return;

		_viewedPile = pile;
		bool canTake = IsLocal(ActingPlayer) && CanTakeRandomFrom(pile);
		_discardView.Open(pile.Title, pile.Cards, CardScene, pile.Owner, canTake);
	}

	/// <summary>Клик по числу [N] на Кладбище: показать существ на нём (как окно сброса).</summary>
	private void ShowGraveyard(Card graveyard)
	{
		PlayerState owner = graveyard.OwnerPlayer ?? graveyard.Player;
		ShowPile(new DiscardPile(owner, graveyard));
	}

	/// <summary>Барон Суббота: вместо добора хода можно взять случайную карту из подконтрольного сброса или кладбища.</summary>
	private bool CanTakeRandomFrom(DiscardPile pile)
	{
		PlayerState player = ActingPlayer;
		return CanDraw(player)
			&& Controls(player, pile.Owner)
			&& pile.Cards.Count > 0
			&& HasBaron(player);
	}

	/// <summary>Взять случайную карту из сброса (или кладбища) вместо добора хода (у обоих игроков, по команде).</summary>
	private void OnTakeRandomFromPile(DiscardPile pile)
	{
		if (pile == null || !CanTakeRandomFrom(pile))
			return;

		PlayerState player = ActingPlayer;
		TakeRandomFrom(pile, player);
		player.HasDrawnThisTurn = true;
		RefreshView();
	}
}
