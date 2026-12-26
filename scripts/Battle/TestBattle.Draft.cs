using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace CardGame;

/// <summary>
/// Часть TestBattle: начало игры. Драфт героев, выбор героя на поле, восемь кругов драфта карт,
/// потом в колоды добавляются оплаты и игроки берут стартовую руку.
/// </summary>
public partial class TestBattle
{
	/// <summary>Сколько карт открывается в каждом круге драфта.</summary>
	private const int DraftRoundSize = 5;

	/// <summary>Сколько кругов драфта: 8 × 5 = 40 карт, по 20 каждому игроку.</summary>
	private const int DraftRounds = 8;

	private DraftView _draftView;

	/// <summary>Что каждый игрок уже набрал за драфт (для боковых панелей окна). null — драфт закончился.</summary>
	private Dictionary<PlayerState, DraftCollection> _draft;

	private void ReadyDraftUi()
	{
		_draftView = GetNode<DraftView>("DraftView");
		_draftView.CardDetailsRequested += card => _cardDetails.Open(card);

		// Кнопка «Колода» в драфте открывает то же окно, что и колода в партии.
		// В сцене DiscardView стоит после DraftView, поэтому рисуется поверх окна драфта.
		_draftView.DeckRequested += ids =>
		{
			_viewedPile = null; // Не сброс: клик по карте только покажет подробности.
			_discardView.Open($"Колода: взято карт {ids.Length}", SortForView(ids), CardScene);
		};
	}

	/// <summary>
	/// async void: метод запускается из _Ready и сам ждёт выборов игроков через await.
	/// Пока игрок думает, игра не «висит»: Godot продолжает рисовать кадры, а метод
	/// продолжится с того же места, когда игрок нажмёт «Готово».
	/// </summary>
	private async void StartGame()
	{
		PlayerState first = _bottomPlayer;
		PlayerState second = _topPlayer;
		_draft = new() { [first] = new DraftCollection(), [second] = new DraftCollection() };

		// 1. Герои: первый берёт 1 из 4, второй — 2 из 3 оставшихся, последний достаётся первому.
		List<string> heroes = CardsData.All.Where(c => c.IsHero).Select(c => c.Id).OrderBy(_ => _rng.Next()).Take(4).ToList();
		List<string> firstHeroes = await Pick(first, "выберите 1 героя", heroes, 1);
		List<string> rest = heroes.Except(firstHeroes).ToList();
		List<string> secondHeroes = await Pick(second, "выберите 2 героев", rest, 2);
		firstHeroes.AddRange(rest.Except(secondHeroes));
		_draft[first].Heroes.AddRange(firstHeroes);
		_draft[second].Heroes.AddRange(secondHeroes);

		// 2. Круги драфта. Сначала выбираются 4 случайных типа маны из 8:
		//    в пул попадают карты, в цене которых есть хотя бы один из этих типов.
		//    Если карт не хватает — добираем нейтральные/бесплатные/за труд.
		//    При выборе веры резервируем места для её источников.
		ManaType[] draftTypes = ManaTypeExtensions.AllTypes
			.OrderBy(_ => _rng.Next())
			.Take(4)
			.ToArray();
		bool faithChosen = draftTypes.Contains(ManaType.Faith);

		List<CardData> allDraftable = CardsData.All
			.Where(c => !c.IsPayment && !c.IsHero && c.InDraft)
			.ToList();

		var poolList = new List<CardData>();
		foreach (CardData c in allDraftable)
		{
			bool matchesType = c.Cost.Any(mc => mc.Types.Any(t => draftTypes.Contains(t)));
			bool mustInclude = faithChosen && c.GivesFaith;
			if (matchesType || mustInclude)
				poolList.Add(c);
		}

		// Карт для драфта нужно ровно 40. Добиваем недостающие нейтральными/бесплатными/за труд.
		int needed = DraftRoundSize * DraftRounds;
		if (poolList.Count < needed)
		{
			var fallback = allDraftable
				.Where(c => !poolList.Contains(c))
				.Where(IsNeutralOrLaborCard)
				.OrderBy(_ => _rng.Next())
				.ToList();
			poolList.AddRange(fallback.Take(needed - poolList.Count));
		}

		if (poolList.Count < needed)
			throw new InvalidOperationException($"Для драфта нужно минимум {needed} карт, сейчас {poolList.Count}.");

		var selected = poolList
			.OrderByDescending(c => faithChosen && c.GivesFaith)
			.ThenBy(_ => _rng.Next())
			.Take(needed)
			.OrderBy(_ => _rng.Next())
			.Select(c => c.Id);
		var pool = new Queue<string>(selected);

		// Первым выбирают по очереди: в нечётных кругах Игрок 2, в чётных Игрок 1.
		// Взятые карты копятся прямо в списках DraftCollection: так окно драфта сразу их видит.
		var picks = new Dictionary<PlayerState, List<string>> { [first] = _draft[first].Cards, [second] = _draft[second].Cards };
		for (int round = 1; round <= DraftRounds; round++)
		{
			PlayerState opener = round % 2 == 1 ? second : first;
			await DraftRound(pool, picks, opener, OpponentOf(opener), round);
		}
		
		// 3. Каждый выбирает, какого героя выставить на поле. Второй идёт в колоду.
		string firstOnField = (await Pick(first, "какого героя выставить на поле?", firstHeroes, 1))[0];
		_draft[first].StartHero = firstOnField;
		string secondOnField = (await Pick(second, "какого героя выставить на поле?", secondHeroes, 1))[0];
		_draft[second].StartHero = secondOnField;
		
		// 4. Колоды: выбранные карты + герой не на поле + оплаты.
		//    Цена героя на поле на оплаты не влияет: его нет в колоде.
		first.Deck.AddRange(picks[first]);
		first.Deck.AddRange(firstHeroes.Where(id => id != firstOnField));
		second.Deck.AddRange(picks[second]);
		second.Deck.AddRange(secondHeroes.Where(id => id != secondOnField));
		foreach (PlayerState player in Players)
			player.Deck.AddRange(PaymentCardsFor(player.Deck));

		Card firstHero = CreateCard(firstOnField, first, first.Hand);
		PlaceOnLane(firstHero, first.NearestLane);
		Card secondHero = CreateCard(secondOnField, second, second.Hand);
		PlaceOnLane(secondHero, second.NearestLane);
		_heroesPlaced = true; // С этого момента игрок без героя на поле проигрывает.

		// Способности стартового героя (Стражи Визиря).
		foreach (Card hero in new[] { firstHero, secondHero })
		{
			foreach (AbilityData ability in hero.Abilities)
				ability.OnStartingHero?.Invoke(Context(hero, hero.Player, null));
		}
		_draft = null;        // Драфт закончился: окно выбора больше не показывает боковые панели.

		// Кто ходит первым, не берёт карту в свой первый ход: считаем, что добор уже сделан.
		// Флаг сбросится сам в StartNextTurn, когда этот игрок начнёт следующий ход.
		// 5. Стартовая рука + пересдача (7 карт, 2 раунда).
		await ResolveStarterHandAsync();
		
		_currentPlayer.HasDrawnThisTurn = true;

		RefreshView();
	}

	/// <summary>
	/// Один круг: открывается 5 карт. opener берёт 1, остальные 4 уходят other,
	/// тот берёт 2, последние 2 достаются opener.
	/// </summary>
	private async Task DraftRound(Queue<string> pool, Dictionary<PlayerState, List<string>> picks,
		PlayerState opener, PlayerState other, int round)
	{
		List<string> cards = Enumerable.Range(0, DraftRoundSize).Select(_ => pool.Dequeue()).ToList();

		List<string> openerPick = await Pick(opener, $"драфт, круг {round}: выберите 1 карту", cards, 1);
		cards = cards.Except(openerPick).ToList();

		List<string> otherPick = await Pick(other, $"драфт, круг {round}: выберите 2 карты", cards, 2);
		cards = cards.Except(otherPick).ToList();

		picks[opener].AddRange(openerPick);
		picks[opener].AddRange(cards);
		picks[other].AddRange(otherPick);
	}
	/// <summary>
	/// Карта подходит для fallback-пула драфта, если её цена нейтральна
	/// (бесплатная или вся из «любой») или у неё есть труд (основной или в альтернативе).
	/// </summary>
	private static bool IsNeutralOrLaborCard(CardData c)
	{
		static bool IsNeutralCost(ManaCost[] cost) =>
			cost.Length == 0
			|| cost.All(mc => mc.Types.SequenceEqual(ManaTypeExtensions.AllTypes));

		if (IsNeutralCost(c.Cost))
			return true;
		if (c.LaborCost > 0)
			return true;
		if (c.AlternativeCosts.Any(o => o.Labor > 0))
			return true;
		if (c.AlternativeCosts.Any(o => IsNeutralCost(o.Mana)))
			return true;

		return false;
	}
	private Task<List<string>> Pick(PlayerState player, string text, IEnumerable<string> ids, int count) =>
		PickAsync(player, text, ids, count, count);
}
