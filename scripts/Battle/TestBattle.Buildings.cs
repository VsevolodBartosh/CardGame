using System;
using System.Collections.Generic;
using System.Linq;

namespace CardGame;

/// <summary>
/// Часть TestBattle: здания.
///
/// Здание — обычная карта на линии (как существо), только с типом Building.
/// Прочность — это его Health, поэтому урон и гибель работают через те же методы, что у существ.
/// Существо «внутри» здания по-прежнему стоит на той же линии, просто у него Card.InBuilding = здание.
/// На экране существо, вошедшее в здание, встаёт на ближайший свободный номер правее здания (EnterBuilding).
/// </summary>
public partial class TestBattle
{
	private IEnumerable<Card> AllBuildings => AllLanes.SelectMany(l => l.AllCards).Where(c => c.IsBuilding);

	/// <summary>Существа внутри здания.</summary>
	private IEnumerable<Card> Occupants(Card building) => AllCreatures.Where(c => c.InBuilding == building);

	/// <summary>Первая линия игрока — ближняя к его руке (сюда разыгрываются существа).</summary>
	private bool IsFirstLine(Lane lane) => Players.Any(p => p.NearestLane == lane);

	/// <summary>
	/// Убежище: если внутри есть существо, ни здание, ни существ внутри нельзя атаковать и обстреливать.
	/// card — здание или существо (тогда смотрим на здание, в котором оно стоит).
	/// </summary>
	private bool IsProtected(Card card)
	{
		Card building = card.IsBuilding ? card : card.InBuilding;
		return building != null
			&& building.HasAny(a => a.ProtectsWhenOccupied)
			&& Occupants(building).Any();
	}

	/// <summary>Разрушать можно только чужое здание (здание принадлежит тому, чьи существа внутри).</summary>
	private bool CanAttackBuilding(Card attacker, Card building) =>
		building.Player != attacker.Player && !IsProtected(building);

	/// <summary>
	/// Войти можно, если внутри нет вражеских существ (в Баню — даже если есть).
	/// Из одного здания сразу в другое не переходят: выйти можно, только добив существо.
	/// Убежище с существом внутри закрыто для чужих.
	/// </summary>
	private bool CanEnter(Card creature, Card building)
	{
		if (creature.InBuilding != null || building.IsDead)
			return false;

		bool enemiesInside = Occupants(building).Any(c => c.Player != creature.Player);
		if (enemiesInside && IsProtected(building))
			return false;

		return !enemiesInside || building.HasAny(a => a.AnyoneMayEnter);
	}

	/// <summary>Существо встаёт внутрь здания (на его линию).</summary>
	private void EnterBuilding(Card creature, Card building)
	{
		Lane lane = LaneOf(building);
		PlaceOnLane(creature, lane);
		creature.SetInBuilding(building);

		// Внутри здания существо стоит сразу справа от него (остальные сдвигаются вправо).
		// Сначала убираем его номер, чтобы при вставке не считать его самого «справа от здания».
		creature.LaneSlot = 0;
		InsertAtSlot(lane, creature, building.LaneSlot + 1);
		UpdateBuildingOwners();
	}

	/// <summary>
	/// Здание принадлежит тому игроку, чьи существа в нём. Пустое здание остаётся за последним хозяином.
	/// Если внутри существа обоих игроков (Баня), хозяин не меняется.
	/// </summary>
	private void UpdateBuildingOwners()
	{
		foreach (Card building in AllBuildings)
		{
			List<PlayerState> inside = Occupants(building).Select(c => c.Player).Distinct().ToList();
			if (inside.Count != 1 || inside[0] == building.Player)
				continue;

			building.Player = inside[0];
			building.SetBaseBorder(ColorFor(inside[0]));
		}
	}

	/// <summary>
	/// Форпост: существо выбранного типа можно разыграть прямо внутрь здания.
	/// Здание должно быть вашим и без вражеских существ внутри.
	/// </summary>
	private bool CanPlayInto(Card creature, PlayerState player, Card building) =>
		creature.IsCreature
		&& building is { IsBuilding: true, ChosenTag: { } tag }
		&& building.HasAny(a => a.PlayIntoForChosenTag)
		&& creature.Data.Has(tag)
		&& building.Player == player
		&& !Occupants(building).Any(c => c.Player != player);

	/// <summary>Дистанция выстрела: своя плюс бонус здания, в котором стоит стрелок (Наблюдательный пост).</summary>
	private static int ShotDistance(Card shooter, ShotInfo shot) =>
		shot.Distance + (shooter.InBuilding?.Abilities.Sum(a => a.ShotDistanceBonusInside) ?? 0);

	// ───────────── Способности зданий ─────────────

	/// <summary>Форпост: после розыгрыша игрок выбирает тип существ.</summary>
	public async void ChooseOutpostTag(Card building, PlayerState player)
	{
		CardTag[] tags = Enum.GetValues<CardTag>();
		int choice = await ChooseAsync(player, $"«{building.Data.Name}»: выберите тип существ",
			tags.Select(t => t.ToRussian()).ToList());
		building.ChosenTag = tags[choice];
		AfterAsyncEffect();
	}

	/// <summary>
	/// Изба которой нет: здание переходит на другую линию, существа остаются на старой.
	/// Нападения на избу переносятся на случайное существо, которое было внутри.
	/// Если внутри никого не было, нападение становится нападением на линию, где стояла изба.
	/// </summary>
	public void VanishBuilding(Card building, Lane lane)
	{
		List<Card> inside = Occupants(building).ToList();
		foreach (Card creature in inside)
			creature.SetInBuilding(null);

		foreach (Attack attack in _attacks.Where(a => a.TargetCard == building))
			attack.TargetCard = inside.Count > 0 ? inside[_rng.Next(inside.Count)] : null;
		foreach (Attack attack in _attacks.Where(a => a.EnterTarget == building))
			attack.EnterTarget = null;

		PlaceOnLane(building, lane);
	}

	/// <summary>Баня, «Омовение»: снять все статусы (обездвиживание, подготовку, оглушение, отравление).</summary>
	public void ClearStatuses(Card creature)
	{
		creature.SetImmobilized(null);
		creature.SetPreparing(null);
		creature.SetStunTurns(0);
		creature.SetPoisoned(false);
	}

	/// <summary>Баня, «Очищение»: все чары с существа уходят в сброс (снаряжение остаётся).</summary>
	public void ClearEnchantments(Card creature)
	{
		foreach (Card enchantment in creature.Attachments.Where(a => a.Data.Is(CardType.Enchantment)).ToList())
			DiscardAttachment(enchantment);
	}
}
