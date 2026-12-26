using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace CardGame;

/// <summary>
/// Часть TestBattle: действия, которые вызывают способности из AbilitiesData,
/// активация способностей (с выбором цели, из сброса) и условия победы.
/// </summary>
public partial class TestBattle
{
	/// <summary>Идёт выбор цели для способности. null — не идёт.</summary>
	private Targeting _targeting;

	private bool _gameEnded;
	private Control _gameOver;
	private Label _gameOverText;
	private Label _gameOverReason;

	private void ReadyAbilitiesUi()
	{
		_gameOver = GetNode<Control>("GameOver");
		_gameOverText = GetNode<Label>("GameOver/Center/Column/Text");
		_gameOverReason = GetNode<Label>("GameOver/Center/Column/Reason");
		var restart = GetNode<Button>("GameOver/Center/Column/RestartButton");
		restart.Text = GameSession.Online ? "В главное меню" : "Новая игра";
		restart.Pressed += OnRestartPressed;
		ReadyDraftUi();
	}

	// ───────────── Действия для способностей ─────────────
	// Способности из AbilitiesData получают TestBattle через AbilityContext и вызывают эти методы.

	public PlayerState OpponentOf(PlayerState player) => player == _bottomPlayer ? _topPlayer : _bottomPlayer;

	/// <summary>
	/// Нанести урон существу. source — кто нанёс (нужно для «когда убивает»), может быть null.
	/// Погибшие уходят в сброс после того, как эффект доиграет.
	/// </summary>
	public void DealDamage(Card target, int amount, Card source = null) => ApplyDamage(target, amount, source);

	/// <summary>Уничтожить существо: здоровье в ноль, уберётся вместе с остальными погибшими.</summary>
	public void Kill(Card target)
	{
		// Копия из сброса или кладбища погибает насовсем: запись изгоняется, как у «Остатков стихии».
		if (IsDiscardCopy(target))
		{
			RemoveFromPile(target);
			return;
		}

		target.LastDamageSource = null;
		target.TakeDamage(target.CurrentHealth);
	}

	/// <summary>Оглушить: повернуть и пропустить turns разворотов в снабжение владельца.</summary>
	public void Stun(Card target, int turns)
	{
		target.SetTapped(true);
		target.SetStunTurns(Math.Max(target.StunTurns, turns));
	}

	/// <summary>Выстрел возможен: фаза атаки своего хода, существо на поле, боезапас не кончился.</summary>
	public bool CanShoot(Card shooter, string abilityId) =>
		_phase == BattlePhase.Attack
		&& shooter.Player == _currentPlayer
		&& LaneOf(shooter) != null
		&& shooter.AmmoLeft(AbilitiesData.Get(abilityId)) is null or > 0;

	/// <summary>Выстрел: урон цели (минус её блок), в ответ урона нет. Поворот делает сама активация.</summary>
	public void Shoot(Card shooter, Card target, string abilityId)
	{
		ShotInfo shot = AbilitiesData.Get(abilityId).Shot;
		shooter.UseAmmo(abilityId);
		// Существо в здании: сначала урон принимает дверь, потом блок.
		ApplyDamage(target, AfterBlock(AfterDoor(shot.Damage, target), target), shooter);

		// Огненный Элементаль обжигается собственным выстрелом.
		if (shot.SelfDamage > 0)
			ApplyDamage(shooter, shot.SelfDamage, null);
	}


	/// <summary>
	/// Вызывать в конце эффекта, который ждал ответа игрока (await): эффект доиграл позже
	/// обычного, поэтому погибших и экран нужно обновить ещё раз.
	/// </summary>
	public void AfterAsyncEffect()
	{
		CleanupDead();
		ForgetDeadInAttacks();
		RefreshView();
	}

	/// <summary>Снять прикреплённую карту с существа и положить в сброс её владельца.</summary>
	public void DiscardAttachment(Card attachment)
	{
		Card host = AllCreatures.FirstOrDefault(c => c.Attachments.Contains(attachment));
		host?.Detach(attachment);
		SendToDiscard(attachment);
	}

	public void MoveCreature(Card creature, Lane lane)
	{
		PlaceOnLane(creature, lane);
		CancelInvalidAttacks(creature);
		RefreshView();
	}
	
	public void DiscardRandomFromHand(PlayerState player)
	{
		List<Card> hand = player.Hand.GetChildren().OfType<Card>().ToList();
		if (hand.Count > 0)
			SendToDiscard(hand[_rng.Next(hand.Count)]);
	}

	public void Immobilize(Card target, PlayerState by) => target.SetImmobilized(by);

	/// <summary>Существ в сбросе игрока. Для Барона кладбище — тоже сброс, поэтому его существа считаются.</summary>
	public int CreaturesInDiscard(PlayerState player) =>
		player.Discard.Count(id => CardsData.Get(id).Is(CardType.Creature))
		+ Graveyards(player).Sum(g => g.StoredCards.Count);

	// ───────────── Хозяин кладбища ─────────────

	/// <summary>
	/// Для каждого игрока: id карт, у которых за это действие «Хозяина кладбища» уже использовали
	/// способность с поворотом из сброса. Повторно их использовать нельзя. Очищается в снабжение.
	/// </summary>
	private readonly Dictionary<PlayerState, List<string>> _discardTapsUsed = new();

	/// <summary>«Хозяин кладбища»: контроль над всеми сбросами до конца хода, список использованных поворотов пуст.</summary>
	public void TakeControlOfDiscards(PlayerState player)
	{
		player.ControlsAllDiscards = true;
		_discardTapsUsed[player] = [];

		// Труд: по числу существ на кладбищах (игрок контролирует оба).
		int labor = Players.Select(FindGraveyard).Where(g => g != null).Sum(g => g.StoredCards.Count);
		if (labor > 0)
		{
			_bonusLabor[player] = _bonusLabor.GetValueOrDefault(player) + labor;
			ShowHint($"«Хозяин кладбища»: получено труда: {labor}.");
		}
	}

	/// <summary>
	/// Труд «Хозяина кладбища»: сколько ещё труда у игрока. Сам идёт на оплату трудом (способности, карты),
	/// как только она начинается. Сгорает в конце фазы трофеев.
	/// </summary>
	private readonly Dictionary<PlayerState, int> _bonusLabor = new();

	private void ApplyBonusLabor(PendingPayment pending)
	{
		if (pending.LaborRemaining <= 0 || !_bonusLabor.TryGetValue(pending.Player, out int pool) || pool <= 0)
			return;

		int used = Math.Min(pool, pending.LaborRemaining);
		pending.Card.AddLabor(used);
		_bonusLabor[pending.Player] = pool - used;
	}

	private bool DiscardTapUsed(PlayerState player, Card card) =>
		_discardTapsUsed.TryGetValue(player, out List<string> used) && used.Contains(card.Data.Id);

	private void RememberDiscardTap(PlayerState player, Card card)
	{
		if (!_discardTapsUsed.TryGetValue(player, out List<string> used))
			_discardTapsUsed[player] = used = [];
		used.Add(card.Data.Id);
	}

	// ───────────── Активация ─────────────

	/// <summary>Карта в игре: на линии или в преимуществах.</summary>
	private bool IsInPlay(Card card) => LaneOf(card) != null || card.GetParent() == card.Player?.Advantages;
	
	/// <summary>Можно ли сейчас снять это снаряжение с существа.</summary>
	private bool CanUnequip(Card card)
	{
		if (!IsLocal(ActingPlayer) || IsBusy) return false;
		if (!card.Data.Is(CardType.Equipment) || card.HostCard == null) return false;
		if (card.IsCursed) return false;
		PlayerState owner = card.OwnerPlayer ?? card.Player;
		return owner == ActingPlayer;
	}

	/// <summary>Снять снаряжение с существа: падает на линию, где стояло существо.</summary>
	private void OnUnequipRequested(Card attachment)
	{
		if (!CanUnequip(attachment)) return;

		Card host = attachment.HostCard;
		Lane hostLane = host != null ? LaneOf(host) : null;
		if (hostLane == null) return;

		host.Detach(attachment);              // HostCard = null
		hostLane.Cards.AddChild(attachment);  // падает на линию хоста

		AfterAsyncEffect();
	}
	
	private IEnumerable<AbilityData> ActivatableAbilities(Card card, bool fromDiscard = false) =>
		card.Abilities.Where(a => CanActivate(card, a, fromDiscard));

	/// <summary>
	/// Можно ли сейчас активировать способность. Активирует всегда тот, кто действует в фазе:
	/// свою карту в игре или, при контроле над сбросами, карту из сброса (fromDiscard = true).
	/// Для карты из сброса card.Player — хозяин сброса.
	/// </summary>
	private bool CanActivate(Card card, AbilityData ability, bool fromDiscard = false)
	{
		if (ability.OnActivated == null || IsBusy || card.IsStunned)
			return false;

		PlayerState player = ActingPlayer;
		bool inPlay = IsInPlay(card);

		bool occupant = ability.UsableByOccupants && Occupants(card).Any(c => c.Player == player);
		if (inPlay && card.Player != player && !occupant)
			return false;

		bool activatedFromDiscard = false;
		if (!inPlay)
		{
			// Барон: любая способность из любого сброса, кроме создающих существ.
			// Способность с поворотом: не больше одного раза на карту за действие «Хозяина кладбища».
			bool fromAnyDiscard = fromDiscard && player.ControlsAllDiscards && !ability.CreatesCreatures
				&& !(ability.ActivationTapsSelf && DiscardTapUsed(player, card));
			// Тень вечной ночи: своя способность из своего сброса.
			bool fromOwnDiscard = fromDiscard && ability.UsableFromOwnDiscard
				&& card.Player == player && card.SourceGraveyard == null;
			if (!fromAnyDiscard && !fromOwnDiscard)
				return false;
			activatedFromDiscard = true;
		}

		// Порог поворота: применяется только к картам на поле.
		// Из сброса временная копия всё равно уничтожается после активации — «порот» теряется.
		if (!activatedFromDiscard && ability.ActivationTapsSelf && (!inPlay || card.IsTapped || card.IsPreparing))
			return false;

		// Таргет по позиции — карте самой нужно быть на поле.
		if (ability.ActivationTarget is ActivationTarget.AdjacentCreature or ActivationTarget.AnyLane
				or ActivationTarget.ShotTarget
			&& LaneOf(card) == null)
			return false;
		if (ability.ActivationTarget == ActivationTarget.CreatureInThisBuilding && !Occupants(card).Any())
			return false;

		// Сброс карт из руки (Месса): в руке должно хватать карт.
		if (ability.ActivationDiscardCost > 0 && HandCardCount(player) < ability.ActivationDiscardCost)
			return false;

		return ability.ActivationCondition?.Invoke(Context(card, player, null)) ?? true;
	}

	private static int HandCardCount(PlayerState player) => player.Hand.GetChildren().OfType<Card>().Count();

	/// <summary>
	/// Активировать способность (у обоих игроков, по команде).
	/// fromDiscard — card это отдельная копия карты из сброса (её создала команда), она живёт до конца оплаты.
	/// </summary>
	private void OnActivateRequested(Card card, string abilityId, bool fromDiscard)
	{
		AbilityData ability = AbilitiesData.Get(abilityId);
		if (!CanActivate(card, ability, fromDiscard))
		{
			if (fromDiscard)
				card.Free();
			return;
		}

		Card source = card;
		bool temp = fromDiscard;
		if (temp)
			_discardView.Close();

		// Стопка активирует способность всеми картами, которые могут.
		PlayerState player = ActingPlayer;
		List<Card> sources = temp ? [source] : StackOf(card).Where(c => CanActivate(c, ability)).ToList();

		if (ability.ActivationTarget == ActivationTarget.None)
		{
			PayForActivation(sources, ability, player, null, null, temp);
		}
		else
		{
			_targeting = new Targeting(source, sources, ability, player, temp);
			ShowHint($"«{ability.Name}»: {TargetPrompt(ability.ActivationTarget)}\nОтмена: клик по карте ещё раз или Esc.");
		}

		RefreshView();
	}

	private static string TargetPrompt(ActivationTarget target) => target switch
	{
		ActivationTarget.FriendlyHumanCreature => "кликните по человеку под вашим контролем.",
		ActivationTarget.AnyLane => "кликните по линии.",
		ActivationTarget.AnyNonHeroCreature => "кликните по существу (не герою).",
		ActivationTarget.AdjacentCreature => "кликните по существу на соседней линии.",
		ActivationTarget.ShotTarget => "кликните по вражескому существу в пределах дистанции.",
		ActivationTarget.AnyCreature => "кликните по существу.",
		ActivationTarget.FriendlyCreature => "кликните по своему существу.",
		ActivationTarget.CreatureInThisBuilding => "кликните по существу внутри этого здания.",
		_ => "",
	};

	/// <summary>
	/// Оплатить и выполнить способность. sources — все карты стопки, которые её активируют.
	/// Цена умножается на число карт; если маны хватает не на всех, способность активирует
	/// наибольшее число карт, на которое хватает.
	/// </summary>
	private void PayForActivation(List<Card> sources, AbilityData ability, PlayerState player, Card target, Lane lane, bool temp,
		ManaCost[] extraCost = null)
	{
		// extraCost — доплата сверх обычной цены (выстрел Серого провидца дальше дистанции).
		ManaCost[] cost = [.. ability.ActivationCost, .. extraCost ?? []];

		int count = sources.Count;
		while (count > 1 && (!ManaPayment.CanPay(ManaPayment.ToUnits(Repeat(cost, count)), player.Mana)
			|| HandCardCount(player) < ability.ActivationDiscardCost * count))
			count--;

		List<Card> active = sources.Take(count).ToList();
		StartPayment(active[0], player, Repeat(cost, count), ability.ActivationLaborCost * count,
			fromHand: false, tempSource: temp, discard: ability.ActivationDiscardCost * count,
			onComplete: () =>
			{
				foreach (Card source in active)
				{
					if (ability.ActivationTapsSelf)
					{
						source.SetTapped(true);
						if (temp)
							RememberDiscardTap(player, source); // Из сброса: эту карту больше не повернуть.
					}
					Card effectiveTarget = target;

					// Ослепление: только для выстрелов.
					if (ability.Shot != null && source.IsBlinded && source.BlindedBy != null
						&& effectiveTarget != null && effectiveTarget.Player == source.BlindedBy)
					{
						Card redirected = PickBlindRedirectTarget(
							source, effectiveTarget, source.BlindedBy,
							ShotDistance(source, ability.Shot));
						if (redirected != null)
							effectiveTarget = redirected;
					}

					// Redirect на Ангела хранителя.
					effectiveTarget = ResolveTargetRedirect(effectiveTarget, player);

					(source.HostCard ?? source.StackLeader ?? source).Shake();
					if (effectiveTarget is { IsCreature: true } && effectiveTarget != source)
						(effectiveTarget.StackLeader ?? effectiveTarget).Shake();
					ability.OnActivated(Context(source, player, effectiveTarget, lane));
				}
			});
	}

	private static ManaCost[] Repeat(ManaCost[] cost, int times) => Enumerable.Repeat(cost, times).SelectMany(c => c).ToArray();

	// ───────────── Выбор цели ─────────────

	private void OnTargetClicked(Card card)
	{
		if (card == _targeting.Source)
		{
			CancelTargeting();
			return;
		}

		TryChooseTarget(LaneOf(card), card.IsCreature || card.IsBuilding ? card : null);
	}


	private void TryChooseTarget(Lane lane, Card creature)
	{
		Targeting t = _targeting;
		// Redirect to avatar BEFORE validation.
		creature = ResolveTargetRedirect(creature, t.Player);
		if (creature != null)
			lane = LaneOf(creature);
			
		if (creature is { IsCreature: true } && t.Ability.ActivationTarget != ActivationTarget.ShotTarget
			&& !CanBeTargetedBy(creature, t.Player))
			Shield(creature);
		if (lane == null || !IsValidTarget(t, lane, creature))
			return;

		_targeting = null;
		ShowHint("");
		PayForActivation(t.Sources, t.Ability, t.Player, creature, lane, t.TempSource, ShotExtraCost(t, lane));
		RefreshView();
	}

	/// <summary>
	/// Подходит ли цель. target — существо или здание под курсором (null — клик по пустой линии).
	/// Здание бывает целью только выстрела; остальные способности целятся в существ.
	/// </summary>
	private bool IsValidTarget(Targeting t, Lane lane, Card target)
	{
		Card creature = target is { IsCreature: true } ? target : null;

		// Порчеустойчивость: врага с ней нельзя выбрать целью способности. Выстрел — исключение.
		if (t.Ability.ActivationTarget != ActivationTarget.ShotTarget && !CanBeTargetedBy(creature, t.Player))
			return false;
			

		return t.Ability.ActivationTarget switch
		{
			ActivationTarget.FriendlyHumanCreature => CanBeTurnedIntoAssassin(creature) && creature.Player == t.Player,
			ActivationTarget.AnyLane => lane != LaneOf(t.Source),
			ActivationTarget.AnyNonHeroCreature => creature is { IsHero: false },
			ActivationTarget.AdjacentCreature => creature != null && LaneOf(t.Source).IsAdjacentTo(lane),
			// Выстрел: вражеское существо или здание; Убежище с существом внутри не обстрелять.
			ActivationTarget.ShotTarget => target != null
				&& target.Player != t.Source.Player
				&& !IsProtected(target)
				&& (Math.Abs(LaneOf(t.Source).Row - lane.Row) <= ShotDistance(t.Source, t.Ability.Shot)
					|| t.Ability.Shot.ExtraCostPerLine.Length > 0),
			ActivationTarget.AnyCreature => creature != null,
			ActivationTarget.FriendlyCreature => creature != null && creature.Player == t.Player,
			ActivationTarget.CreatureInThisBuilding => creature != null && creature.InBuilding == t.Source,
			_ => false,
		};
	}

	/// <summary>Доплата за выстрел дальше дистанции: цена за линию × сколько линий сверх дистанции.</summary>
	private ManaCost[] ShotExtraCost(Targeting t, Lane lane)
	{
		ShotInfo shot = t.Ability.Shot;
		if (shot == null || shot.ExtraCostPerLine.Length == 0)
			return [];

		int extraLines = Math.Max(0, Math.Abs(LaneOf(t.Source).Row - lane.Row) - ShotDistance(t.Source, shot));
		return Repeat(shot.ExtraCostPerLine, extraLines);
	}

	private void CancelTargeting()
	{
		if (_targeting.TempSource)
			_targeting.Source.Free();

		_targeting = null;
		ShowHint("");
		RefreshView();
	}

	// ───────────── Сброс ─────────────

	/// <summary>Клик по карте в окне сброса, кладбища или колоды.</summary>
	private void OnViewedCardClicked(Card card)
	{
		// Способности из сброса — только пока открыт сброс (или кладбище), не колода.
		bool canActivate = _viewedPile != null && IsLocal(ActingPlayer);
		card.SourceGraveyard = _viewedPile?.Graveyard;
		_cardDetails.Open(card, canActivate ? ActivatableAbilities(card, fromDiscard: true) : null);
	}

	// ───────────── Победа ─────────────

	/// <summary>Герои уже выставлены на поле (до этого, во время драфта, победу не проверяем).</summary>
	private bool _heroesPlaced;

	/// <summary>
	/// Поражение по героям: у игрока не осталось ни одного героя НА ПОЛЕ — он проиграл.
	/// Герои в руке и колоде не считаются. Проверяем обоих игроков после каждой уборки погибших.
	/// </summary>
	private void CheckHeroDefeat()
	{
		if (!_heroesPlaced)
			return;

		List<PlayerState> losers = Players.Where(p => !HasHeroOnField(p)).ToList();

		if (losers.Count == 2)
			EndGame(null, "У обоих игроков не осталось героев на поле.");
		else if (losers.Count == 1)
			EndGame(OpponentOf(losers[0]), $"У игрока «{losers[0].Name}» не осталось героев на поле.");
	}

	/// <summary>
	/// Есть ли у игрока живой герой на поле. Смотрим на хозяина (OwnerPlayer), а не на того,
	/// кто сейчас контролирует: если героя временно забрали под контроль, он всё равно «свой».
	/// </summary>
	private bool HasHeroOnField(PlayerState player) =>
		AllCreatures.Any(c => (c.OwnerPlayer ?? c.Player) == player && c.IsHero && !c.IsDead);

	/// <summary>
	/// Захват территории, в начале твоей фазы снабжения: на первой линии соперника твоих существ
	/// хотя бы одно и не меньше, чем вдвое больше, чем его существ там же.
	/// </summary>
	private void CheckTerritoryCapture()
	{
		PlayerState opponent = OtherPlayer;
		Lane lane = opponent.NearestLane;
		int mine = lane.Creatures.Count(c => c.Player == _currentPlayer);
		int theirs = lane.Creatures.Count(c => c.Player == opponent);

		if (mine > 0 && mine >= theirs * 2)
			EndGame(_currentPlayer, $"Захват территории: {mine} против {theirs} на первой линии соперника.");
	}

	private void EndGame(PlayerState winner, string reason)
	{
		if (_gameEnded)
			return;

		_gameEnded = true;
		_gameOverText.Text = winner == null ? "Ничья" : $"Победил {winner.Name}";
		_gameOverReason.Text = reason;
		_gameOver.Show();
	}

	/// <summary>Способность ждёт, пока игрок кликнет по цели.</summary>
	private sealed class Targeting(Card source, List<Card> sources, AbilityData ability, PlayerState player, bool tempSource)
	{
		public Card Source { get; } = source;

		/// <summary>Все карты стопки, которые активируют способность (Source среди них).</summary>
		public List<Card> Sources { get; } = sources;
		public AbilityData Ability { get; } = ability;
		public PlayerState Player { get; } = player;

		/// <summary>Source — копия карты из сброса, её нужно удалить при отмене.</summary>
		public bool TempSource { get; } = tempSource;
	}
}
