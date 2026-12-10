using System;
using System.Collections.Generic;
using System.Linq;

namespace CardGame;

/// <summary>
/// Часть TestBattle: схватки в конце фазы защиты.
///
/// Как считается урон, когда в схватке больше двух существ:
///   • Нападающего блокируют несколько защитников (по порядку объявления). Весь урон атаки получает
///     первый защитник; если атака больше, чем нужно, чтобы его убить, излишек переходит ко второму и т.д.
///   • Аналогично с защитой: если на одно существо (или защитника) идут несколько нападающих,
///     его защита бьёт первого нападающего, излишек — следующего.
///   • Существо, которое защитили, урона не получает вообще.
/// Все схватки считаются одновременно: сначала составляем «план урона», потом наносим его разом.
/// </summary>
public partial class TestBattle
{
	/// <summary>
	/// 1. Существа с «Отступлением», на которых напали без защитника, отходят назад.
	/// 2. Составляем план урона (с переносом излишка) и наносим его. Блок и дверь здания уменьшают урон.
	/// 3. Эффекты «после схватки» (Фари, Чумной монах).
	/// 4. Погибшие уходят в сброс, победившие нападающие переходят на линию цели или в здание.
	/// </summary>
	private void ResolveFights()
	{
		// Атаки могли стать невалидными (телепорт, обездвиживание) — отменяем до расчёта.
		foreach (Attack attack in _attacks.ToList())
		{
			if (IsAttackStillValid(attack)) continue;
			_attacks.Remove(attack);
			if (attack.TappedAttacker && IsInstanceValid(attack.Attacker) && !attack.Attacker.IsDead)
				attack.Attacker.SetTapped(false);
			if (!_attacks.Any(a => a.Attacker == attack.Attacker))
				ReturnToSlotBeforeAttack(attack.Attacker);
		}
		var retreated = new HashSet<Card>();
		foreach (Attack attack in _attacks.Where(a => !a.IsDefended && a.TargetCard is { IsCreature: true }))
		{
			Card target = attack.TargetCard;
			
			// Полёт и скорость аннулируют отступление: если цель без защитника атакует хоть один такой нападающий, она не отходит.
			if (_attacks.Any(a => a.TargetCard == target && !a.IsDefended && AttackRange(a.Attacker) > 1))
				continue;
				
			if (retreated.Contains(target) || (target.HasRetreat && TryRetreat(target)))
			{
				retreated.Add(target);
				attack.TargetRetreated = true;
			}
		}

		var plan = new FightPlan();

		// Кто с кем бьётся: у каждого нападения — список его жертв по порядку.
		var fights = new List<(Attack Attack, List<Card> Victims)>();
		foreach (Attack attack in _attacks.Where(a => !a.TargetRetreated && !a.Attacker.IsDead))
		{
			List<Card> victims = VictimsOf(attack);
			if (victims.Count > 0)
				fights.Add((attack, victims));
		}

		// Урон нападающих. «Много целей»: атака делится поровну между целями, с округлением вниз.
		foreach ((Attack attack, List<Card> victims) in fights)
		{
			Card attacker = attack.Attacker;
			int targets = _attacks.Count(a => a.Attacker == attacker);
			SpillDamage(attacker, attacker.Attack / targets, PiercingVictims(attack, victims), plan);
		}

		// Урон защитой: каждая жертва бьёт своих нападающих по порядку нападения.
		// Повёрнутое существо и здание защитой не бьют; «Неуязвимость в атаке» защиту не получает.
		foreach (Card victim in fights.SelectMany(f => f.Victims).Distinct().ToList())
		{
			if (victim.IsTapped || !victim.IsCreature)
				continue;

			List<Card> attackers = fights
				.Where(f => f.Victims.Contains(victim))
				.Select(f => f.Attack.Attacker)
				.Where(a => !a.HasAny(x => x.IgnoresDefenseWhenAttacking))
				.Distinct()
				.ToList();
			SpillDamage(victim, victim.Defense, attackers, plan);
		}

		plan.ApplyFirstStrike();
		foreach ((Card card, int amount, Card source) in plan.Totals())
			ApplyDamage(card, amount, source);

		// После схватки: Фари оглушает тех, с кем билась; Чумной монах отравляет всех.
		foreach ((Attack attack, List<Card> victims) in fights)
		{
			Card attacker = attack.Attacker;
			if (attack.TargetCard is not { IsCreature: true })
				continue;

			if (attacker.HasAny(a => a.StunsWhenAttacking))
			{
				foreach (Card victim in victims.Where(v => v.IsCreature && !v.IsDead))
					Stun(victim, 1);
			}

			foreach (AbilityData ability in attacker.Abilities)
				ability.OnAfterAttackFight?.Invoke(Context(attacker, attacker.Player, attack.TargetCard));
		}

		CleanupDead();

		var movedMulti = new HashSet<Card>();

		// Перемещаем после уборки погибших: только тогда видно, кто выжил.
		foreach (Attack attack in _attacks)
		{
			Card attacker = attack.Attacker;
			if (attacker.IsDead)
				continue;

			if (_attacks.Count(a => a.Attacker == attacker) > 1)
			{
				if (movedMulti.Add(attacker))
					MoveAfterMultiAttack(attacker);
				continue;
			}

			// Существо, напавшее из здания, автоматически из него выходит:
			// если нападение должно привести на линию цели (добило существо, атаковало линию) — идёт туда;
			// иначе (не добило, защитник выжил) остаётся на линии здания — соседней с целью.
			if (attacker.InBuilding != null)
			{
				attacker.SetInBuilding(null);
				PlaceOnLane(attacker, ShouldMoveToTarget(attack) ? attack.TargetLane : attack.OriginLane);
				UpdateBuildingOwners();
				continue;
			}

			if (ShouldMoveToTarget(attack))
			{
				// Вход в здание: если оно цело, стоит на той же линии и войти всё ещё можно.
				if (attack.EnterTarget is { IsDead: false } building && LaneOf(building) == attack.TargetLane
					&& CanEnter(attacker, building))
					EnterBuilding(attacker, building);
				else
					PlaceOnLane(attacker, attack.TargetLane);
			}
			else
			{
				ApproachTarget(attack);
			}
		}

		_attacks.Clear();
	}

	/// <summary>С кем бьётся нападающий: живые защитники по порядку, а без защиты — сама цель (существо или здание).</summary>
	private static List<Card> VictimsOf(Attack attack)
	{
		if (attack.IsDefended)
			return attack.Defenders.Where(d => !d.IsDead).ToList();

		return attack.TargetCard is { IsDead: false } target ? [target] : [];
	}

	/// <summary>
	/// Пробивной удар: кого бьёт нападающий. Если его заблокировали, в конец очереди после защитников
	/// встаёт изначальная цель — ей достаётся урон, оставшийся после гибели всех защитников.
	/// Защиту цель в ответ не наносит: этот список нужен только для урона нападающего.
	/// Без пробивного удара (или при нападении на линию) список не меняется.
	/// </summary>
	private static List<Card> PiercingVictims(Attack attack, List<Card> victims)
	{
		if (!attack.IsDefended || !attack.Attacker.HasAny(a => a.Piercing)
			|| attack.TargetCard is not { IsDead: false } target || victims.Contains(target))
			return victims;

		return [.. victims, target];
	}
	/// <summary>
	/// Перемещение после нападения на несколько целей:
	///   • добил хотя бы одну (или цель отступила) — встаёт на линию самой дальней из таких целей;
	///   • никого не добил — подходит к самой дальней цели, как при скорости и полёте (ApproachTarget).
	/// Внутри здания остаётся, если никого не добил; добив, выходит на линию добитой цели.
	/// </summary>
	private void MoveAfterMultiAttack(Card attacker)
	{
		List<Attack> attacks = _attacks.Where(a => a.Attacker == attacker).ToList();
		int origin = attacks[0].OriginLane.Row;
		int Distance(Attack a) => Math.Abs(a.TargetLane.Row - origin);

		Attack farthestKill = attacks.Where(ShouldMoveToTarget).OrderByDescending(Distance).FirstOrDefault();
		if (attacker.InBuilding != null)
		{
			// Напало из здания — выходит. Добило кого-то — уже ушло на линию добитой цели выше.
			// Никого не добило — остаётся на линии здания, соседней с целями.
			attacker.SetInBuilding(null);
			PlaceOnLane(attacker, attacks[0].OriginLane);
			UpdateBuildingOwners();
			return;
		}
		if (farthestKill != null)
		{
			bool wasInBuilding = attacker.InBuilding != null;
			if (wasInBuilding)
				attacker.SetInBuilding(null);
			PlaceOnLane(attacker, farthestKill.TargetLane);
			if (wasInBuilding)
				UpdateBuildingOwners();
			return;
		}

		if (attacker.InBuilding != null)
			return;

		ApproachTarget(attacks.OrderByDescending(Distance).First());
	}
	/// <summary>
	/// Распределить урон amount от source по victims по порядку: каждому столько, сколько нужно, чтобы его убить,
	/// остаток — следующему. Последний получает всё, что осталось.
	/// «Сколько нужно» учитывает уже запланированный урон, блок и дверь здания.
	/// </summary>
	private static void SpillDamage(Card source, int amount, List<Card> victims, FightPlan plan)
	{
		for (int i = 0; i < victims.Count && amount > 0; i++)
		{
			Card victim = victims[i];
			bool last = i == victims.Count - 1;

			int healthLeft = Math.Max(0, victim.CurrentHealth - plan.DamageTo(victim));
			if (healthLeft == 0 && !last)
				continue; // Уже убит по плану — урон идёт дальше.

			int toKill = healthLeft + victim.Block + (victim.InBuilding?.DoorLeft ?? 0);
			int raw = last ? amount : Math.Min(amount, toKill);
			amount -= raw;

			plan.Add(source, victim, AfterBlock(AfterDoor(raw, victim), victim));
		}
	}

	/// <summary>
	/// Урон существу в здании сначала принимает дверь: урон уменьшается на её прочность,
	/// а дверь теряет столько, сколько заблокировала. Существо не в здании — урон без изменений.
	/// </summary>
	private static int AfterDoor(int damage, Card victim) =>
		victim.InBuilding is { } building ? building.AbsorbByDoor(damage) : damage;

	/// <summary>
	/// Нападение издалека (полёт/скорость), а цель выжила: нападающий не остаётся на месте,
	/// а подходит к цели — на соседнюю с ней линию со своей стороны.
	/// Пример: скорость, нападение с 1-й линии на 3-ю → переходит на 2-ю.
	/// Если его остановил выживший защитник, стоящий ближе (на линии, через которую он шёл), — дальше его линии не идёт.
	/// </summary>
	private void ApproachTarget(Attack attack)
	{
		int origin = attack.OriginLane.Row;
		int target = attack.TargetLane.Row;
		if (Math.Abs(target - origin) < 2)
			return; // Цель и так на соседней линии.

		int direction = Math.Sign(target - origin);
		int row = target - direction; // Линия рядом с целью, со стороны нападающего.

		// Выживший защитник между нападающим и этой линией — дальше него не пройти.
		foreach (Card defender in attack.Defenders.Where(d => !d.IsDead))
		{
			if (LaneOf(defender) is not { } defenderLane)
				continue;

			int stepsToDefender = (defenderLane.Row - origin) * direction;
			int stepsToRow = (row - origin) * direction;
			if (stepsToDefender >= 0 && stepsToDefender < stepsToRow)
				row = defenderLane.Row;
		}

		if (row != LaneOf(attack.Attacker).Row)
			PlaceOnLane(attack.Attacker, LaneByRow(row));
	}

	/// <summary>
	/// Напал на линию (или шёл в здание) и никто не защитил — переходит туда, даже если там стоят враги.
	/// Цель отступила — то же самое, как при нападении на линию без защиты.
	/// Напал на существо или здание и сам его уничтожил (без защитника) — переходит на его линию.
	/// Напал на линию, а всех защитников убил — тоже переходит: его больше никто не держит.
	/// Иначе остаётся на месте.
	/// </summary>
	private static bool ShouldMoveToTarget(Attack attack)
	{
		bool lineAttack = attack.TargetCard == null || attack.TargetRetreated;

		if (attack.IsDefended)
			return lineAttack && attack.Defenders.All(d => d.IsDead);

		return lineAttack || attack.TargetCard.IsDead;
	}

	/// <summary>
	/// План урона схваток: кто кому сколько нанесёт. Нужен, чтобы все схватки шли одновременно
	/// и чтобы при переносе излишка знать, сколько урона существо уже получит.
	/// </summary>
	private sealed class FightPlan
	{
		private readonly List<Hit> _hits = [];

		private sealed class Hit(Card from, Card to, int amount)
		{
			public Card From { get; } = from;
			public Card To { get; } = to;
			public int Amount { get; } = amount;
			public bool Cancelled { get; set; }
		}

		public void Add(Card from, Card to, int amount)
		{
			if (amount > 0)
				_hits.Add(new Hit(from, to, amount));
		}

		public int DamageTo(Card card) => _hits.Where(h => !h.Cancelled && h.To == card).Sum(h => h.Amount);

		/// <summary>
		/// Первый удар: если существо с ним своим уроном убивает того, кто бьёт его в ответ,
		/// ответный удар не наносится. Если первый удар у обоих — он ни на кого не действует.
		/// </summary>
		public void ApplyFirstStrike()
		{
			foreach (Hit hit in _hits)
			{
				Card from = hit.From;
				Card to = hit.To;
				if (!to.HasAny(a => a.FirstStrike) || from.HasAny(a => a.FirstStrike))
					continue;

				int back = _hits.Where(h => h.From == to && h.To == from).Sum(h => h.Amount);
				if (back >= from.CurrentHealth)
					hit.Cancelled = true;
			}
		}

		/// <summary>Итог по каждой карте: сколько урона и кто ударил последним (он и убийца).</summary>
		public IEnumerable<(Card Card, int Amount, Card Source)> Totals() =>
			_hits.Where(h => !h.Cancelled)
				.GroupBy(h => h.To)
				.Select(g => (g.Key, g.Sum(h => h.Amount), g.Last().From));
	}
}
