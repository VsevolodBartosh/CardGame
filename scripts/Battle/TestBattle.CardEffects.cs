using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Часть TestBattle: эффекты отдельных карт, которые слишком длинные для лямбды в AbilitiesData
/// (выбор игрока, поиск подходящих карт). Способности вызывают эти методы через ctx.Battle.
/// </summary>
public partial class TestBattle
{
	public void Heal(Card card, int amount) => card.Heal(amount);

	public void Buff(Card card, int attack, int defense, int health) => card.AddBonus(attack, defense, health);

	/// <summary>Контроль до конца хода: существо слушается нового игрока, в StartNextTurn вернётся хозяину.</summary>
	public void TakeControlUntilEndOfTurn(Card card, PlayerState player)
	{
		card.Player = player;
		card.SetBaseBorder(ColorFor(player));
	}

	/// <summary>Легион: новая карта того же типа «с нуля» на той же линии.</summary>
	public void CreateCopy(Card source)
	{
		Card copy = CreateCard(source.Data.Id, source.Player, source.Player.Hand);
		copy.PlayedPhase = _phaseCounter;
		copy.MarkAsToken();
		PlaceOnLane(copy, LaneOf(source), source);
		copy.SetPreparing(source.Player);
	}

	/// <summary>Вернуть карту в руку хозяина: с поля или из сброса (Тень вечной ночи, Гадство).</summary>
	public void ReturnToHand(Card card)
	{
		PlayerState owner = card.OwnerPlayer ?? card.Player;
		string id = card.Data.DiscardAsId ?? card.Data.Id;
		Lane lane = LaneOf(card);
		Vector2? origin = EffectOrigin(card);
		Card host = card.HostCard;
		host?.Detach(card);

		// Здание вернулось в руку — существа из него остаются на линии.
		foreach (Card occupant in Occupants(card).ToList())
			occupant.SetInBuilding(null);

		if (lane != null)
		{
			// С поля: прикреплённое снаряжение выпадает на линию, чары уходят в сброс.
			foreach (Card attachment in card.Attachments.ToList())
			{
				card.Detach(attachment);
				if (attachment.Data.Is(CardType.Equipment))
					lane.Cards.AddChild(attachment);
				else
					SendToDiscard(attachment);
			}
		}

		if (card.IsInsideTree() || host != null)
		{
			card.GetParent()?.RemoveChild(card);
			card.QueueFree();
		}
		else
		{
			// Карта из сброса (временная копия): убираем запись из сброса или с кладбища.
			RemoveFromPile(card);
		}

		Card returned = CreateCard(id, owner, owner.Hand);
		if (origin is { } start) AnimateDraw(returned, start, returning: true);
	}

	/// <summary>Карта — временная копия из сброса или кладбища (она не стоит на поле, в дереве её нет).</summary>
	private static bool IsDiscardCopy(Card card) => IsInstanceValid(card) && !card.IsInsideTree();

	/// <summary>
	/// Убрать запись копии из сброса её хозяина или с кладбища. Используют эффекты, которые
	/// уводят карту из сброса насовсем: в руку, в колоду или в изгнание.
	/// </summary>
	private static void RemoveFromPile(Card card)
	{
		PlayerState owner = card.OwnerPlayer ?? card.Player;
		string id = card.Data.DiscardAsId ?? card.Data.Id;
		(card.SourceGraveyard?.StoredCards ?? owner.Discard).Remove(id);
		card.SourceGraveyard?.Heal(0); // Обновить число [N] на кладбище.
	}

	/// <summary>Воздушный Элементаль: повернуть ещё одно вражеское существо на линии цели.</summary>
	public async void TapAnotherEnemyOnLane(Card attacker, Card target)
	{
		List<Card> candidates = LaneOf(target).Creatures
			.Where(c => c != target && c.Player != attacker.Player && !c.IsTapped && CanBeTargetedBy(c, attacker.Player))
			.ToList();
		if (candidates.Count == 0)
			return;

		int index = candidates.Count == 1
			? 0
			: await ChooseAsync(attacker.Player, "«Вихрь»: какое существо повернуть?", Names(candidates));
		candidates[index].SetTapped(true);
		RefreshView();
	}

	/// <summary>Необыкновенное животное: жертва, потом 1 золото или скидка Человеку в руке.</summary>
	public async void ResolveStrangeAnimal(Card source, PlayerState player)
	{
		Kill(source);

		List<Card> humans = player.Hand.GetChildren().OfType<Card>()
			.Where(c => c.Data.Has(CardTag.Human) && c.Data.Cost.Sum(m => m.Amount) > c.CostDiscount)
			.ToList();

		// Варианты собираем списком и сравниваем по тексту: «скидка Человеку» есть не всегда,
		// поэтому номер варианта не годится — у «Взять карту» он был бы то 1, то 2.
		const string gold = "Получить 1 золото";
		const string discount = "Оплатить 1 стоимости Человека в руке";
		const string draw = "Взять карту";

		var options = new List<string> { gold };
		if (humans.Count > 0)
			options.Add(discount);
		options.Add(draw);

		string picked = options[await ChooseAsync(player, "«Откупорить»: выберите эффект", options)];
		if (picked == gold)
		{
			GainMana(source, player, ManaType.Gold, 1);
		}
		else if (picked == discount)
		{
			int index = humans.Count == 1 ? 0 : await ChooseAsync(player, "Какому Человеку уменьшить цену?", Names(humans));
			humans[index].CostDiscount++;
		}
		else
		{
			// С Бароном Субботой игрок сам выберет: колода или подконтрольный сброс.
			await DrawCardsAsync(player, 1);
		}

		AfterAsyncEffect();
	}
	
	/// <summary>Сколько существ умерло в этом ходу. Использует способность Печи.</summary>
	public int CreaturesDiedThisTurn => _creaturesDiedThisTurn;
	
	/// <summary>Гадство: один из трёх эффектов на выбор.</summary>
	public async void ResolveNastiness(PlayerState player)
	{
		PlayerState opponent = OpponentOf(player);
		int effect = await ChooseAsync(player, "«Гадство»: выберите эффект",
		[
			"Противник сбрасывает 2 карты",
			"Противник жертвует карту выбранного типа",
			"Вернуть в руку оппонента карту, сыгранную в прошлую фазу",
		]);

		if (effect == 0)
		{
			DiscardRandomFromHand(opponent);
			DiscardRandomFromHand(opponent);
		}
		else if (effect == 1)
		{
			CardType[] types = [CardType.Creature, CardType.Enchantment, CardType.Equipment, CardType.Advantage, CardType.Building];
			CardType type = types[await ChooseAsync(player, "Тип карты для жертвы", types.Select(t => t.ToRussian()).ToList())];

			List<Card> controlled = CardsInPlay(opponent).Where(c => c.Data.Is(type)).ToList();
			if (controlled.Count > 1)
			{
				// Какую карту отдать, решает сам противник.
				int index = await ChooseAsync(opponent, $"Пожертвуйте карту типа «{type.ToRussian()}»", Names(controlled));
				Sacrifice(controlled[index]);
			}
			else
			{
				ShowHint($"У {opponent.Name} не больше 1 карты типа «{type.ToRussian()}» — жертвы нет.");
			}
		}
		else
		{
			// Порчеустойчивое существо целью «Гадства» не выбрать.
			List<Card> recent = CardsInPlay(opponent)
				.Where(c => c.PlayedPhase == _phaseCounter - 1 && CanBeTargetedBy(c, player))
				.ToList();
			if (recent.Count > 0)
			{
				int index = recent.Count == 1 ? 0 : await ChooseAsync(player, "Какую карту вернуть?", Names(recent));
				Card card = recent[index];
				ReturnToHand(card);
			}
			else
			{
				ShowHint($"{opponent.Name} не разыгрывал карт в прошлую фазу.");
			}
		}

		AfterAsyncEffect();
	}
	
	public async void WishGoldenFish(Card source, PlayerState player)
	{
		// Временная копия из сброса освобождается сразу после вызова способности, то есть ещё до конца await.
		// Поэтому всё нужное берём заранее; запись из сброса (кладбища) убираем сразу: оплата уже прошла.
		PlayerState deckOwner = source.OwnerPlayer ?? source.Player;
		string cardId = source.Data.DiscardAsId ?? source.Data.Id;
		bool fromPile = IsDiscardCopy(source);
		Vector2? pileOrigin = fromPile ? EffectOrigin(source) : null;
		if (fromPile)
			RemoveFromPile(source);

		int effect = await ChooseAsync(player, "«Желание»: выберите эффект",
		[
			"Возьмите 4 карты",
			"Выберите 1 тип карты. Вы получаете 2 карты выбранного типа из вашей колоды.",
			"Вы получаете 10 золота",
		]);
		if (effect == 0)
		{
			await DrawCardsAsync(player, 4);
		}
		else if (effect == 1)
		{
			CardType[] types = [CardType.Creature, CardType.Enchantment, CardType.Equipment, CardType.Advantage, CardType.Building, CardType.Payment, CardType.Spell];
			CardType type = types[await ChooseAsync(player, "Тип карты для желания", types.Select(t => t.ToRussian()).ToList())];
			TakeFromDeck(player, type, 2);
		}
		else if (effect == 2)
		{
			GainMana(source, player, ManaType.Gold, 10);
		}
		// Из сброса: в колоду своего хозяина, а не того, кто активировал. С поля: как раньше, в колоду активировавшего.
		if (fromPile)
		{
			AnimateTransfer(cardId, deckOwner, pileOrigin, deckOwner.DeckButton);
			ShuffleIntoDeck(deckOwner, cardId);
			RefreshView();
		}
		else
		{
			SendToDeckAndShuffle(source, player);
		}
		AfterAsyncEffect();
	}
	/// <summary>Постоянный дебафф до конца матча (Печь пламенеющих сердец).</summary>
	public void FadingAway(Card card, int attack, int defense, int health) =>
		card.AddBonus(-attack, -defense, -health);

	/// <summary>Пожертвовать существо по активируемой способности «Жертвоприношение».</summary>
	public void SacrificeForAbility(Card target)
	{
		if (!IsInstanceValid(target) || !AllCreatures.Contains(target))
			return;

		Sacrifice(target);
		AfterAsyncEffect(); // CleanupDead + RefreshView
	}
	/// <summary>Множественный взор: подсмотреть карты оппонента и сбросить из его руки карты выбранного типа.</summary>
	public async void ResolveMultiGaze(PlayerState player)
	{
		PlayerState opponent = OpponentOf(player);
		CardType[] types = Enum.GetValues<CardType>();
		CardType type = types[await ChooseAsync(player, "«Множественный взор»: выберите тип карты", types.Select(t => t.ToRussian()).ToList())];

		int toSee = player.Hand.GetChildCount();
		List<Card> hand = opponent.Hand.GetChildren().OfType<Card>().OrderBy(_ => _rng.Next()).ToList();
		List<Card> seenInHand = hand.Take(toSee).ToList();

		// У вас больше карт, чем у оппонента в руке — остаток досматриваем в его колоде.
		int fromDeck = Math.Max(0, toSee - hand.Count);
		List<string> seenInDeck = opponent.Deck.OrderBy(_ => _rng.Next()).Take(fromDeck).ToList();

		List<string> seenIds = seenInHand.Select(c => c.Data.Id).Concat(seenInDeck).ToList();
		List<Card> discarded = seenInHand.Where(c => c.Data.Is(type)).ToList();
		discarded.ForEach(SendToDiscard);

		// Увиденное показываем только тому, кто смотрел.
		if (IsLocal(player))
			ShowGazeResult(opponent, seenInHand.Count, seenInDeck.Count, type, discarded.Count, seenIds);

		AfterAsyncEffect();
	}

	private void ShowGazeResult(PlayerState opponent, int fromHand, int fromDeck, CardType type, int discardedCount, List<string> seenIds)
	{
		_viewedPile = null;
		_discardView.Open($"Увидено у {opponent.Name}: из руки {fromHand}, из колоды {fromDeck}. "
			+ $"Сброшено «{type.ToRussian()}»: {discardedCount}", seenIds, CardScene, opponent);
	}

	/// <summary>Кладбище: свет или тьма по числу существ на нём.</summary>
	public async void ResolveGraveyardHarvest(Card graveyard, PlayerState player)
	{
		int amount = graveyard.StoredCards.Count;
		int choice = await ChooseAsync(player, $"«Жатва»: получить {amount}", [$"{amount} света", $"{amount} тьмы"]);
		player.AddMana(choice == 0 ? ManaType.Light : ManaType.Darkness, amount);
		AfterAsyncEffect();
	}

	// ───────────── Набор 4 ─────────────

	public void AddTempAttack(Card card, int amount) => card.AddTempAttack(amount);

	public void Poison(Card card) => card.SetPoisoned(true);

	/// <summary>Чумной монах: отравить обе стороны только на атакованной линии.</summary>
	public void PoisonLane(Lane lane)
	{
		foreach (Card creature in lane.Creatures)
			creature.SetPoisoned(true);
	}

	/// <summary>Скавенский Ассасин: сейчас диверсия и он стоит на одной из линий оппонента.</summary>
	public bool IsOnEnemyLineInDiversion(Card card) =>
		_phase == BattlePhase.Diversion && LaneOf(card)?.Owner == OpponentOf(card.Player);

	/// <summary>Серый провидец: скавены и крысы под вашим контролем +1 к атаке до конца хода.</summary>
	public void RallySkavens(PlayerState player)
	{
		foreach (Card creature in AllCreatures.Where(c => c.Player == player && (c.Data.Has(CardTag.Skaven) || c.Data.Id == "rat")))
			creature.AddTempAttack(1);
	}

	/// <summary>Создать жетоны (крыс) на линии карты-источника.</summary>
	public void CreateTokens(string id, int count, PlayerState player, Card source)
	{
		Lane lane = LaneOf(source);
		for (int i = 0; i < count; i++)
		{
			Card token = CreateCard(id, player, player.Hand);
			token.PlayedPhase = _phaseCounter;
			PlaceOnLane(token, lane, source);
			token.SetPreparing(player);
		}
	}
	
	/// <summary>
	/// Создать на линии героя стартовых существ («Стражи») как жетоны без подготовки.
	/// </summary>
	public void CreateStartingCreatures(string id, int count, Card hero)
	{
		PlayerState player = hero.Player;
		Lane lane = LaneOf(hero) ?? player.NearestLane;
		for (int i = 0; i < count; i++)
		{
			Card creature = CreateCard(id, player, player.Hand);
			creature.MarkAsToken();
			PlaceOnLane(creature, lane, hero);
		}
	}

	/// <summary>Люди под контролем игрока, кроме героев. Используется для «Обращения».</summary>
	public int NonHeroHumansControlledBy(PlayerState player) =>
		AllCreatures.Count(c => c.Player == player && c.Data.Has(CardTag.Human) && !c.IsHero );
	
	public int HumansControlledBy(PlayerState player) => AllCreatures.Count(c => c.Player == player && c.Data.Has(CardTag.Human));
	
	public static bool CanBeTurnedIntoAssassin(Card card) =>
		card is { IsCreature: true }
		&& card.Data.Has(CardTag.Human)
		&& !card.IsHero
		&& card.Data.Id != "assassin";
		
	public int TurnableHumansControlledBy(PlayerState player) =>
		AllCreatures.Count(c => c.Player == player && CanBeTurnedIntoAssassin(c));
		
	/// <summary>Взять из колоды случайную карту нужного типа (Аскет — преимущество). Нет такой — ничего.</summary>
	public void TakeFromDeck(PlayerState player, CardType type, int count)
	{
		for (int i = 0; i < count; i++)
		{
			List<string> matching = player.Deck.Where(id => CardsData.Get(id).Is(type)).ToList();
			if (matching.Count == 0)
				return;

			string id = matching[_rng.Next(matching.Count)];
			player.Deck.Remove(id);
			AnimateDraw(CreateCard(id, player, player.Hand), Point(player.DeckButton));
		}
	}

	/// <summary>
	/// Визирь, «Обращение»: превратить не-геройского человека в Ассасина.
	/// Setup сохраняет Node, слот на линии, привязки и OwnerPlayer.
	/// </summary>
	public void TurnIntoAssassin(Card target)
	{
		if (!CanBeTurnedIntoAssassin(target)) return;
		
		target.Setup("assassin");
		if (target.BonusHealth > 0)
			target.Heal(target.BonusHealth);

		RefreshView();
	}
	/// <summary>Визирь, «Призыв»: случайный человек из колоды в руку.</summary>
	public void TakeRandomHumanFromDeck(PlayerState player)
	{
		List<string> humans = player.Deck.Where(id => CardsData.Get(id).Has(CardTag.Human)).ToList();
		if (humans.Count == 0) return;

		string picked = humans[_rng.Next(humans.Count)];
		player.Deck.Remove(picked);
		AnimateDraw(CreateCard(picked, player, player.Hand), Point(player.DeckButton));
	}
	/// <summary>Элементалист: игрок выбирает, какую элементальную ману получить.</summary>
	public async void GainChosenElementalMana(Card source, PlayerState player)
	{
		ManaType[] types = ManaTypeExtensions.ElementalTypes;
		int choice = await ChooseAsync(player, "Какую элементальную ману получить?", types.Select(t => t.ToRussian()).ToList());
		GainMana(source, player, types[choice], 1);
		AfterAsyncEffect();
	}

	// Какой элементаль за какую ману создаёт Элементалист.
	private static readonly (ManaType Mana, string ElementalId)[] BasicElementals =
	[
		(ManaType.Fire, "fire_elemental"),
		(ManaType.Water, "water_elemental"),
		(ManaType.Light, "air_elemental"),
		(ManaType.Grass, "earth_elemental"),
	];

	private const int ElementalSummonCost = 3;

	public bool CanSummonElemental(PlayerState player) =>
		BasicElementals.Any(e => player.Mana.GetValueOrDefault(e.Mana) >= ElementalSummonCost);

	/// <summary>Элементалист: 3 одинаковые элементальные маны → базовый элементаль на его линии.</summary>
	public async void SummonElemental(Card source, PlayerState player)
	{
		var options = BasicElementals.Where(e => player.Mana.GetValueOrDefault(e.Mana) >= ElementalSummonCost).ToList();
		var labels = options.Select(e => $"{CardsData.Get(e.ElementalId).Name} ({ElementalSummonCost} {e.Mana.ToRussian()})").ToList();
		labels.Add("Отмена");

		int choice = await ChooseAsync(player, "«Призыв стихии»: кого создать?", labels);
		if (choice < options.Count && LaneOf(source) is { } lane)
		{
			(ManaType mana, string elementalId) = options[choice];
			player.Mana[mana] -= ElementalSummonCost;
			Card elemental = CreateCard(elementalId, player, player.Hand);
			elemental.PlayedPhase = _phaseCounter;
			elemental.MarkAsToken();
			PlaceOnLane(elemental, lane, source);
			elemental.SetPreparing(player);
		}

		AfterAsyncEffect();
	}
	/// <summary>
	/// Удалить карту из игры: убрать с поля и НЕ положить в сброс.
	/// Если цель — привязка: открепить от хоста и Free().
	/// Если существо с привязками — снаряжение падает на линию, чары уходят в сброс (как при смерти).
	/// </summary>
	public void ExileTarget(Card target)
	{
		if (!IsInstanceValid(target)) return;

		// Привязка (чары/снаряжение)?
		Card host = AllCreatures.FirstOrDefault(c => c.Attachments.Contains(target));
		if (host != null)
		{
			host.Detach(target);
			target.Free();          // не в дереве, Free() сразу
			RefreshView();
			return;
		}

		// На линии: привязки существа обрабатываем как при смерти.
		Lane lane = LaneOf(target);
		if (lane != null)
		{
			foreach (Card attachment in target.Attachments.ToList())
			{
				target.Detach(attachment);
				if (attachment.Data.Is(CardType.Equipment))
					lane.Cards.AddChild(attachment);
				else
					SendToDiscard(attachment);
			}
		}

		target.GetParent()?.RemoveChild(target);
		target.QueueFree();
		RefreshView();
	}

	/// <summary>
	/// Снять свойства. Для героя — одно случайное активируемое (OnActivated != null).
	/// Для остальных — все способности.
	/// </summary>
	public void StripAbilities(Card target)
	{
		if (!IsInstanceValid(target)) return;

		if (target.IsHero)
		{
			var activatable = target.Abilities.Where(a => a.OnActivated != null).ToList();
			if (activatable.Count > 0)
				target.StripAbility(activatable[_rng.Next(activatable.Count)].Id);
		}
		else
		{
			target.StripAllAbilities();
		}

		RefreshView();
	}
	/// <summary>
	/// Голод: перед концом хода каждое голодное существо игрока требует плату.
	/// Не срабатывает, если в этом ходу умерло хоть одно существо.
	/// </summary>
	private async System.Threading.Tasks.Task PayHunger()
	{
		PlayerState player = _currentPlayer;

		foreach (Card creature in AllCreatures.Where(c => c.Player == player && c.HasAny(a => a.Hunger)).ToList())
		{
			// Подготовка отменяет голод (только голод: Водный Элементаль теряет здоровье как обычно).
			if (_deathLanesThisTurn.Count > 0 || creature.IsDead || creature.IsPreparing)
				continue;

			// Изгнать можно только из своего сброса.
			List<string> exilable = player.Discard
				.Where(id => CardsData.Get(id).Is(CardType.Creature))
				.Select(id => CardsData.Get(id).Name)
				.ToList();

			var options = new List<string> { $"1 здоровье «{creature.Data.Name}»" };
			bool canPayFood = player.Mana.GetValueOrDefault(ManaType.Food) > 0;
			if (canPayFood)
				options.Add("1 еда");
			if (exilable.Count > 0)
				options.Add("Изгнать существо из своего сброса");

			int choice = await ChooseAsync(player, $"Голод «{creature.Data.Name}»: чем заплатить?", options);
			string picked = options[choice];

			if (picked == "1 еда")
			{
				player.Mana[ManaType.Food]--;
			}
			else if (picked == "Изгнать существо из своего сброса")
			{
				int index = exilable.Count == 1 ? 0 : await ChooseAsync(player, "Какое существо изгнать?", exilable);
				ExileCreatureFromDiscard(player, index);
			}
			else
			{
				ApplyDamage(creature, 1, null);
				CleanupDead();
			}

			RefreshView();
		}
	}

	// Изгнать index-е по счёту существо из сброса игрока (в том же порядке, что в списке выбора).
	private void ExileCreatureFromDiscard(PlayerState player, int index)
	{
		for (int i = 0; i < player.Discard.Count; i++)
		{
			if (!CardsData.Get(player.Discard[i]).Is(CardType.Creature))
				continue;
			if (index-- == 0)
			{
				player.Discard.RemoveAt(i);
				return;
			}
		}
	}
	public void SpawnGuardianAngel(Card enchantment, Card host)
	{
		if (host is not { IsCreature: true } || !IsInstanceValid(host)) return;
		Lane lane = LaneOf(host);
		if (lane == null) return;

		Card avatar = CreateCard("angel_guardian_avatar", host.Player, host.Player.Hand);
		avatar.MarkAsToken();
		avatar.PlayedPhase = _phaseCounter;
		enchantment.GuardianAvatar = avatar;
		avatar.LinkedEnchantment = enchantment;

		PlaceOnLane(avatar, lane, host);
		avatar.SetPreparing(host.Player);
		RefreshView();
	}

	/// <summary>Живой аватар перехватывает только воздействия противника.</summary>
	private Card ResolveTargetRedirect(Card target, PlayerState sourcePlayer)
	{
		if (!IsInstanceValid(target) || !target.IsCreature || target.Player == sourcePlayer) return target;
		foreach (Card att in target.Attachments)
		{
			if (att.GuardianAvatar is { } av && IsInstanceValid(av) && !av.IsDead && av != target)
			{
				Shield(target);
				av.Shake();
				return av;
			}
		}
		return target;
	}

	/// <summary>Вернуть Ангела хранителя в колоду. Если жив аватар — убить и его.</summary>
	private void ReturnGuardianAngelToDeck(Card enchantment)
	{
		if (!IsInstanceValid(enchantment)) return;

		if (enchantment.HostCard is { } host && IsInstanceValid(host))
			host.Detach(enchantment);

		if (enchantment.GuardianAvatar is { } av && IsInstanceValid(av) && !av.IsDead)
		{
			av.LinkedEnchantment = null;
			av.TakeDamage(av.CurrentHealth);
			av.GetParent()?.RemoveChild(av);
			av.QueueFree();
		}
		enchantment.GuardianAvatar = null;
		enchantment.LinkedEnchantment = null;

		PlayerState owner = enchantment.OwnerPlayer ?? enchantment.Player;
		if (owner == null) { enchantment.QueueFree(); return; }

		AnimateTransfer(enchantment.Data.Id, owner, enchantment.Departure, owner.DeckButton);
		ShuffleIntoDeck(owner, enchantment.Data.Id);

		enchantment.GetParent()?.RemoveChild(enchantment);
		enchantment.QueueFree();
	}
	/// <summary>
	/// Убрать карту с поля и замешать её в колоду владельца (Золотая рыбка после «Желания»).
	/// Обрабатывает привязки как ReturnToHand: снаряжение падает на линию, чары в сброс.
	/// </summary>
	public void SendToDeckAndShuffle(Card card, PlayerState intoDeckOf = null)
	{
		if (!IsInstanceValid(card)) return;

		PlayerState owner = intoDeckOf ?? card.OwnerPlayer ?? card.Player;
		if (owner == null) return;

		string id = card.Data.DiscardAsId ?? card.Data.Id;
		Lane lane = LaneOf(card);
		AnimateTransfer(id, owner, EffectOrigin(card), owner.DeckButton);

		foreach (Card occupant in Occupants(card).ToList())
			occupant.SetInBuilding(null);

		if (lane != null)
		{
			foreach (Card attachment in card.Attachments.ToList())
			{
				card.Detach(attachment);
				if (attachment.Data.Is(CardType.Equipment))
					lane.Cards.AddChild(attachment);
				else
					SendToDiscard(attachment);
			}
		}

		if (card.IsInsideTree())
		{
			card.GetParent()?.RemoveChild(card);
			card.QueueFree();
		}
		else
		{
			// Копия из сброса: в колоду она уходит, а из сброса (кладбища) исчезает.
			RemoveFromPile(card);
		}

		ShuffleIntoDeck(owner, id);

		UpdateBuildingOwners();
		RefreshView();
	}

	/// <summary>Добавить карту в колоду игрока и перемешать колоду.</summary>
	private void ShuffleIntoDeck(PlayerState owner, string id)
	{
		owner.Deck.Add(id);
		for (int i = owner.Deck.Count - 1; i > 0; i--)
		{
			int j = _rng.Next(i + 1);
			(owner.Deck[i], owner.Deck[j]) = (owner.Deck[j], owner.Deck[i]);
		}
	}
	
	/// <summary>Существо отступило: срабатывают OnRetreatTriggered у него и у его чар/снаряжения.</summary>
	public void FireRetreatTriggered(Card creature)
	{
		foreach (AbilityData ability in creature.Abilities)
			ability.OnRetreatTriggered?.Invoke(Context(creature, creature.Player, creature));
		foreach (Card attachment in creature.Attachments)
			foreach (AbilityData ability in attachment.Abilities)
				ability.OnRetreatTriggered?.Invoke(Context(attachment, attachment.Player, creature));
	}

	/// <summary>Существо атаковало, не повернувшись (Бдительность): срабатывают OnVigilanceTriggered.</summary>
	public void FireVigilanceTriggered(Card attacker)
	{
		foreach (AbilityData ability in attacker.Abilities)
			ability.OnVigilanceTriggered?.Invoke(Context(attacker, attacker.Player, attacker));
		foreach (Card attachment in attacker.Attachments)
			foreach (AbilityData ability in attachment.Abilities)
				ability.OnVigilanceTriggered?.Invoke(Context(attachment, attachment.Player, attacker));
	}
	/// <summary>+1/+1 до конца хода (Пламенная танцовщица).</summary>
	public void AddTempBonus(Card card, int attack, int defense) => card.AddTempBonus(attack, defense);

	/// <summary>
	/// Карта — огненное заклинание/чара. Огненное, если:
	///   • у карты в цене явно есть огонь, ИЛИ
	///   • карта нейтральная (все части цены — «любая», или цена пустая)
	///     и у игрока есть аура «нейтральные = огненные».
	/// </summary>
	public bool IsFireSpellOrEnchantment(Card card, PlayerState player)
	{
		if (!card.Data.Is(CardType.Spell) && !card.Data.Is(CardType.Enchantment))
			return false;

		if (card.Data.Cost.Any(c => c.Types.Contains(ManaType.Fire)))
			return true;

		bool neutral = card.Data.Cost.Length == 0
			|| card.Data.Cost.All(c => c.Types.SequenceEqual(ManaTypeExtensions.AllTypes));
		if (!neutral) return false;

		return AllCreatures.Any(c => c.Player == player && c.HasAny(a => a.NeutralSpellsAreFire));
	}
	/// <summary>Хоровод нериад: затасовать все водяные карты из сброса в колоду.</summary>
	public void ShuffleWaterFromDiscard(PlayerState player)
	{
		List<string> waterCards = player.Discard.Where(id => CardsData.Get(id).IsWaterCard).ToList();
		if (waterCards.Count == 0) return;

		for (int i = 0; i < waterCards.Count; i++)
		{
			string id = waterCards[i];
			player.Discard.Remove(id);
			AnimateTransfer(id, player, Point(player.DiscardButton), player.DeckButton,
				delay: i * Math.Min(0.07, 0.6 / waterCards.Count));
		}

		player.Deck.AddRange(waterCards);
		for (int i = player.Deck.Count - 1; i > 0; i--)
		{
			int j = _rng.Next(i + 1);
			(player.Deck[i], player.Deck[j]) = (player.Deck[j], player.Deck[i]);
		}

		RefreshView();
	}

	/// <summary>
	/// Снежная лавина: удалить все водяные карты из сброса и нанести X урона всем существам на линии.
	/// X = число удалённых карт. Если 0 — урона нет, но карта всё равно разыграна.
	/// </summary>
	public void ResolveSnowAvalanche(PlayerState player, Lane lane)
	{
		if (lane == null) return;

		// IsWaterCard учитывает и оплаты воды. Каждая копия даёт единицу урона.
		int x = player.Discard.RemoveAll(id => CardsData.Get(id).IsWaterCard);
		if (x > 0)
		{
			foreach (Card creature in lane.Creatures.ToList())
				ApplyDamage(creature, x, null);
		}

		AfterAsyncEffect();
	}
	/// <summary>
	/// Бритва Акаме: зафиксировать текущие атаку/защиту, обменять их как бонусы, затем снять свойства.
	/// Пара «атака↔защита» фиксируется до снятия способностей (Фанатики и т.п. уже учтены).
	/// </summary>
	public void EquipAkameBlade(Card target)
	{
		if (!IsInstanceValid(target) || !target.IsCreature) return;

		// 1. Снимок значений до снятия способностей.
		int atk = target.Attack;
		int def = target.Defense;

		// 2. Бонусы: к атаке — защита, к защите — атака.
		target.AddBonus(attack: def, defense: atk, health: 0);

		// Для Бритвы исключения для героев нет.
		target.StripAllAbilities();
		RefreshView();
	}
	// ───────────── Вспомогательное ─────────────

	/// <summary>Все карты игрока в игре: существа на линиях, преимущества, прикреплённые и выпавшие карты.</summary>
	private IEnumerable<Card> CardsInPlay(PlayerState player)
	{
		IEnumerable<Card> onLanes = AllLanes.SelectMany(l => l.AllCards);
		IEnumerable<Card> attached = AllCreatures.SelectMany(c => c.Attachments);
		IEnumerable<Card> advantages = player.Advantages.GetChildren().OfType<Card>();
		return onLanes.Concat(attached).Concat(advantages).Where(c => c.Player == player).Distinct();
	}

	/// <summary>Пожертвовать карту: существо погибает, остальное уходит в сброс.</summary>
	private void Sacrifice(Card card)
	{
		// Существо погибает, здание рушится (прочность 0) — оба уберёт CleanupDead.
		if ((card.IsCreature || card.IsBuilding) && LaneOf(card) != null)
		{
			Kill(card);
			return;
		}

		Card host = AllCreatures.FirstOrDefault(c => c.Attachments.Contains(card));
		host?.Detach(card);
		SendToDiscard(card);
	}
	/// <summary>
	/// Падающая звезда: наносит X повреждений всем существам и зданиям, где X — мана света
	/// в накопителе игрока (не тратится). Дверь здания принимает урон первой.
	/// </summary>
	public void ResolveFallingStar(PlayerState player)
	{
		int damage = player.Mana.GetValueOrDefault(ManaType.Light);
		if (damage <= 0) return;

		foreach (Card card in AllLanes.SelectMany(l => l.AllCards)
			.Where(c => c.IsCreature || c.IsBuilding)
			.ToList())
		{
			int actual = card.IsBuilding
				? AfterBlock(AfterDoor(damage, card), card)
				: AfterBlock(damage, card);
			ApplyDamage(card, actual, null);
		}

		AfterAsyncEffect();
	}
	/// <summary>Подменить карту другой (Легион ⇄ Легион-чары) на том же месте.</summary>
	private Card SwapCard(Card card, string newId)
	{
		var parent = card.GetParent();
		int index = card.GetIndex();
		Card swapped = CreateCard(newId, card.Player, parent);
		parent.MoveChild(swapped, index);
		parent.RemoveChild(card);
		card.QueueFree();
		return swapped;
	}

	/// <summary>Подписи для окна выбора: «Карта3 (Игрок 2, PlayerLane1)».</summary>
	private List<string> Names(IEnumerable<Card> cards) =>
		cards.Select((c, i) => $"{i + 1}. {c.Data.Name}" + (LaneOf(c) is { } lane ? $" ({lane.Panel.Name})" : "")).ToList();
}
