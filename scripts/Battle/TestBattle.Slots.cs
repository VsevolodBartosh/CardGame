using System;
using System.Collections.Generic;
using System.Linq;

namespace CardGame;

/// <summary>
/// Часть TestBattle: порядковые номера (слоты) карт на линиях.
///
/// У каждой видимой карты на линии свой номер (Card.LaneSlot). Номера идут подряд без дыр:
/// если на линии N карт, у них номера 1..N, а всего слотов N + 1 (вместе с невидимой картой 0).
/// Контейнер LaneCards ставит этот ряд слотов по центру линии.
/// Номер 0 — невидимая карта линии (Lane.ZeroCard): на неё указывает стрелка нападения на линию.
///
/// Правило нападения (чтобы стрелки не перекрывались):
///   • Нападающий на карту другой линии пытается занять номер, ближайший к номеру цели
///     (но не больше числа карт на своей линии — других номеров на ней нет).
///   • Нельзя занять номер союзника, который нападает на ту же цель, и нельзя встать левее него
///     (номер не меньше, чем у такого союзника) — следующие нападающие встают правее.
///   • Нападение на саму линию = нападение на невидимую карту 0: ближайший номер — 1.
///
/// Номера — только про то, где карта стоит на экране; на правила боя они не влияют.
/// Но считаются они одинаково у обоих игроков (из одних и тех же команд), так что в онлайне всё совпадает.
/// </summary>
public partial class TestBattle
{
	/// <summary>Видимая карта линии с этим номером (кроме except). null — номер свободен.</summary>
	private static Card SlotHolder(Lane lane, int slot, Card except) =>
		lane.AllCards.FirstOrDefault(c => c != except && c.Visible && c.LaneSlot == slot);

	/// <summary>Сколько номеров есть на линии: по одному на каждую видимую карту (спрятанные в стопке не считаются).</summary>
	private static int SlotCount(Lane lane) => lane.AllCards.Count(c => c.Visible);

	/// <summary>Карта участвует в бою: нападает, защищает или на неё напали.</summary>
	private bool InCombat(Card card) => _attacks.Any(a =>
		a.Attacker == card || a.TargetCard == card || a.EnterTarget == card || a.Defenders.Contains(card));

	/// <summary>
	/// Ближайший к desired номер от min до max, который подходит (isFree).
	/// Проверяем по очереди desired, desired−1, desired+1, desired−2, desired+2…
	/// При равном расстоянии берём меньший номер. Ничего не подошло — null.
	/// </summary>
	private static int? NearestSlot(int desired, int min, int max, Func<int, bool> isFree)
	{
		min = Math.Max(1, min);
		for (int distance = 0; desired - distance >= min || desired + distance <= max; distance++)
		{
			int lower = desired - distance;
			if (lower >= min && lower <= max && isFree(lower))
				return lower;

			int upper = desired + distance;
			if (upper != lower && upper >= min && upper <= max && isFree(upper))
				return upper;
		}
		return null;
	}

	/// <summary>
	/// Поставить карту на номер. Если там стоит другая карта, они меняются местами:
	/// та встаёт на прежний номер этой карты.
	/// </summary>
	private static void MoveToSlot(Lane lane, Card card, int slot)
	{
		if (SlotHolder(lane, slot, card) is { } holder)
			holder.LaneSlot = card.LaneSlot;
		card.LaneSlot = slot;
	}

	/// <summary>
	/// Карта пришла на линию: встаёт на номер desired (в пределах линии), а все, кто стоял
	/// на этом номере и правее, сдвигаются на один вправо. Так номера остаются подряд, без дыр.
	/// Карта уже должна быть на линии (иначе она не посчитается в SlotCount).
	/// </summary>
	private static void InsertAtSlot(Lane lane, Card card, int desired)
	{
		int slot = Math.Clamp(desired, 1, Math.Max(1, SlotCount(lane)));
		foreach (Card other in lane.AllCards.Where(c => c != card && c.Visible && c.LaneSlot >= slot))
			other.LaneSlot++;
		card.LaneSlot = slot;
	}

	/// <summary>Нападения на одно и то же: та же карта-цель (или тот же вход в здание) и та же линия.</summary>
	private static bool SameTarget(Attack a, Attack b) =>
		(a.TargetCard ?? a.EnterTarget) == (b.TargetCard ?? b.EnterTarget) && a.TargetLane == b.TargetLane;

	/// <summary>Нападающий занимает номер на своей линии по правилу из описания класса.</summary>
	private void TakeAttackSlot(Attack attack)
	{
		Card attacker = attack.Attacker;
		// Скрытое перемещение не должно менять местами карты на глазах противника.
		if (attacker.IsInvisible && attack.TargetCard == null)
		{
			attacker.SlotBeforeAttack = 0;
			return;
		}
		attacker.SlotBeforeAttack = attacker.LaneSlot;

		// Спрятанная карта стопки своего места не имеет: номер берёт верхняя карта.
		if (attacker.StackLeader != null)
			return;

		Lane lane = LaneOf(attacker);
		Card target = attack.TargetCard ?? attack.EnterTarget;

		// Цель на той же линии: стрелка и так короткая, номер не меняем.
		if (target != null && attack.TargetLane == lane)
			return;

		// Номер цели. Нападение на линию — это нападение на невидимую карту с номером 0.
		int desired = target != null ? (target.StackLeader ?? target).LaneSlot : 0;

		// Союзники с этой же линии, которые уже напали на ту же цель: их номера заняты, и левее них вставать нельзя.
		int min = 1 + _attacks
			.Where(a => a != attack && a.Attacker != attacker && a.Attacker.Player == attacker.Player
				&& a.Attacker.StackLeader == null && LaneOf(a.Attacker) == lane && SameTarget(a, attack))
			.Select(a => a.Attacker.LaneSlot)
			.DefaultIfEmpty(0)
			.Max();

		// Подходит номер карты, которая не в бою (она поменяется с нападающим местами).
		// Карты в бою не трогаем, иначе «поедут» уже нарисованные стрелки.
		// Если подходящего номера нет (например, правее союзника уже некуда), карта остаётся на своём.
		int? slot = NearestSlot(desired, min, SlotCount(lane),
			s => SlotHolder(lane, s, attacker) is not { } holder || !InCombat(holder));
		if (slot is { } found)
			MoveToSlot(lane, attacker, found);
	}

	/// <summary>Нападение отменили: карта возвращается на прежний номер, если его не занял кто-то в бою.</summary>
	private void ReturnToSlotBeforeAttack(Card card)
	{
		Lane lane = LaneOf(card);
		int slot = card.SlotBeforeAttack;
		if (lane == null || card.StackLeader != null || slot < 1 || slot > SlotCount(lane))
			return;

		if (SlotHolder(lane, slot, card) is not { } holder || !InCombat(holder))
			MoveToSlot(lane, card, slot);
	}

	/// <summary>
	/// Привести номера в порядок и выстроить карты (вызывается в RefreshView после Restack):
	///   • спрятанные карты стопок номера не имеют (0);
	///   • видимые карты получают номера 1, 2, 3… подряд в прежнем порядке — дыры от ушедших карт
	///     закрываются; карты без номера встают в конец;
	///   • порядок детей узла линии — по номерам (спрятанные в конце).
	/// Порядок детей важен не только для вида: по нему перебираются карты линии,
	/// а верхней картой стопки становится первая по порядку.
	/// </summary>
	private void ArrangeLanes()
	{
		foreach (Lane lane in AllLanes)
		{
			List<Card> cards = lane.AllCards.ToList();

			// OrderBy устойчивый: при равных ключах сохраняет прежний порядок.
			List<Card> visible = cards.Where(c => c.Visible)
				.OrderBy(c => c.LaneSlot < 1 ? int.MaxValue : c.LaneSlot)
				.ToList();
			for (int i = 0; i < visible.Count; i++)
				visible[i].LaneSlot = i + 1;

			List<Card> order = visible.Concat(cards.Where(c => !c.Visible)).ToList();
			foreach (Card hidden in order.Skip(visible.Count))
				hidden.LaneSlot = 0;

			for (int i = 0; i < order.Count; i++)
			{
				if (order[i].GetIndex() != i)
					lane.Cards.MoveChild(order[i], i);
			}

			lane.Cards.QueueSort(); // Номера могли поменяться, а размеры карт — нет: попросим контейнер расставить заново.
		}
	}
}
