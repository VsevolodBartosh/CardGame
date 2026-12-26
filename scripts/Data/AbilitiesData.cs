using System.Collections.Generic;
using System.Linq;

namespace CardGame;

/// <summary>
/// Справочник всех способностей в игре.
/// Чтобы добавить способность, допиши новый блок в список All.
/// </summary>
public static class AbilitiesData
{
	/// <summary>Сколько маны даёт одна карта оплаты.</summary>
	private const int PaymentManaAmount = 2;

	// Id, которые бой проверяет напрямую. Константа вместо строки в двух местах:
	// опечатку в имени константы найдёт компилятор.
	public const string RetreatId = "ability_retreat";

	public static readonly IReadOnlyList<AbilityData> All =
	[
		new AbilityData
		{
			Id = RetreatId,
			Name = "Отступление",
			Description = "В начале схватки без защитника отходит на одну линию назад. "
				+ "Если нападающий всё ещё достаёт до цели, схватка происходит.",
			// Логика в TestBattle.ResolveFights: срабатывает в бою, а не при розыгрыше.
			Retreat = true,
		},
		new AbilityData
		{
			Id = "ability_lightning",
			Name = "Удар молнии",
			Description = "Нанесите 3 единицы урона любому существу и поверните его.",
			OnPlayed = ctx =>
			{
				ctx.Battle.DealDamage(ctx.Target, 3);
				ctx.Target.SetTapped(true);
			},
		},
		new AbilityData
		{
			Id = "ability_club",
			Name = "Дубина",
			Description = "Атака и защита снаряжённого существа +1.",
			AttackBonus = 1,
			DefenseBonus = 1,
		},
		new AbilityData
		{
			Id = "ability_strangle",
			Name = "Удушение",
			Description = "В фазу трофеев уменьшите здоровье прикреплённого существа на 1.",
			OnTrophyPhase = ctx => ctx.Battle.DealDamage(ctx.Target, 1),
		},
		new AbilityData
		{
			Id = "ability_manuscripts",
			Name = "Манускрипты",
			Description = "2 труда: получите 1 веру.",
			ActivationLaborCost = 2,
			OnActivated = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Faith, 1),
		},
		// ───────── Свойства из одного слова (общие для разных карт) ─────────
		new AbilityData
		{
			Id = "ability_flight",
			Name = Glossary.Flight,
			Description = "Может нападать на 1 линию дальше.",
			GlossaryTerms = [Glossary.Flight],
			Flight = true,
		},
		new AbilityData
		{
			Id = "ability_speed",
			Name = Glossary.Speed,
			Description = "Может нападать на 1 линию дальше.",
			GlossaryTerms = [Glossary.Speed],
			Speed = true,
		},
		new AbilityData
		{
			Id = "ability_laziness_1_any",
			Name = $"{Glossary.Laziness} (1 любая)",
			Description = "Чтобы напасть, заплатите 1 ману любого типа.",
			GlossaryTerms = [Glossary.Laziness],
			LazinessCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
		},
		// ───────── Визирь ─────────
		new AbilityData
		{
			Id = "ability_vizier_mass",
			Name = "Месса",
			Description = "Сбросьте карту из руки: получите 2 веры.",
			ActivationDiscardCost = 1,
			OnActivated = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Faith, 2),
		},
		new AbilityData
		{
			Id = "ability_vizier_guards",
			Name = "Стражи",
			Description = "Если этот герой выбран стартовым, создайте 2 ассасинов на своей первой линии.",
			OnStartingHero = ctx => ctx.Battle.CreateStartingCreatures("assassin", 2, ctx.Source),
		},
		new AbilityData
		{
			Id = "ability_vizier_turn_assassin",
			Name = "Таинство",
			Description = "1 вера: обратите человека под вашим контролем в ассасина.",
			ActivationCost = [new ManaCost(1, ManaType.Faith)],
			ActivationTarget = ActivationTarget.FriendlyHumanCreature,
			ActivationCondition = ctx => ctx.Battle.TurnableHumansControlledBy(ctx.Player) > 0,
			OnActivated = ctx => ctx.Battle.TurnIntoAssassin(ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_vizier_recruit",
			Name = "Призыв к службе",
			Description = "1 вера и поворот: возьмите случайного человека из вашей колоды.",
			ActivationTapsSelf = true,
			ActivationCost = [new ManaCost(1, ManaType.Faith)],
			ActivationCondition = ctx => ctx.Player.Deck.Any(id => CardsData.Get(id).Has(CardTag.Human)),
			OnActivated = ctx => ctx.Battle.TakeRandomHumanFromDeck(ctx.Player),
		},
		// ───────── Рэмор ─────────
		new AbilityData
		{
			Id = "ability_ramor_dark",
			Name = "Тёмный дар",
			Description = "Поворот: получите 2 маны тьмы.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Darkness, 2),
		},
		new AbilityData
		{
			Id = "ability_ramor_discard",
			Name = "Искушение",
			Description = "1 любая мана и порот: противник сбрасывает случайную карту из руки.",
			ActivationCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			ActivationTapsSelf = true,
			UsableFromDiscard = true,
			OnActivated = ctx => ctx.Battle.DiscardRandomFromHand(ctx.Battle.OpponentOf(ctx.Player)),
		},
		new AbilityData
		{
			Id = "ability_ramor_move",
			Name = "Тень",
			Description = "2 тьмы: переместите Рэмора на любую линию.",
			ActivationCost = [new ManaCost(2, ManaType.Darkness)],
			ActivationTarget = ActivationTarget.AnyLane,
			OnActivated = ctx => ctx.Battle.MoveCreature(ctx.Source, ctx.TargetLane),
		},

		// ───────── Изнанка ─────────
		new AbilityData
		{
			Id = "ability_iznanka_second_line",
			Name = "Разлом",
			Description = "Поворот: до конца хода вы можете разыгрывать существ на второй линии.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Player.CanPlayOnSecondLine = true,
		},
		new AbilityData
		{
			Id = "ability_iznanka_no_defense",
			Name = "Неуязвимость в атаке",
			Description = "Когда это существо нападает, оно не получает урона от защиты цели.",
			IgnoresDefenseWhenAttacking = true,
		},
		new AbilityData
		{
			Id = "ability_multi_target",
			Name = "Много целей",
			Description = "Может выбрать несколько существ целями нападения. Урон делится между ними поровну, с округлением вниз.",
			MultiTarget = true,
		},

		// ───────── Шикимару ─────────
		new AbilityData
		{
			Id = "ability_shikimaru_draw",
			Name = "Разведка",
			Description = "Поворот: возьмите карту из колоды.",
			ActivationTapsSelf = true,
			// async: с Бароном Субботой игрок выбирает, откуда взять карту, и эффект ждёт ответа.
			OnActivated = async ctx =>
			{
				await ctx.Battle.DrawCardsAsync(ctx.Player, 1);
				ctx.Battle.AfterAsyncEffect();
			},
		},
		new AbilityData
		{
			Id = "ability_shikimaru_immobilize",
			Name = "Теневая техника",
			Description = "1 любая мана: обездвижьте существо на соседней линии.",
			GlossaryTerms = [Glossary.Immobilize],
			ActivationCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			ActivationTarget = ActivationTarget.AdjacentCreature,
			OnActivated = ctx => ctx.Battle.Immobilize(ctx.Target, ctx.Player),
		},

		// ───────── Барон Суббота ─────────
		new AbilityData
		{
			Id = "ability_baron_draw",
			Name = "Могильщик",
			Description = "Пока Барон под вашим контролем, карта в начале хода не берётся сама: возьмите её из колоды "
				+ "или случайную карту из подконтрольного сброса (кнопка в окне сброса). Любой другой эффект, "
				+ "дающий взять карту, тоже позволяет выбрать: колода или подконтрольный сброс. "
				+ "Кладбище для способностей Барона считается сбросом.",
			DrawFromDiscard = true,
		},
		new AbilityData
		{
			Id = "ability_baron_destroy",
			Name = "Последний суд",
			Description = "2 тьмы и порот: уничтожьте любое существо, кроме героя, если у вас в сбросе больше существ, чем у противника.",
			ActivationCost = [new ManaCost(2, ManaType.Darkness)],
			ActivationTapsSelf = true,
			ActivationTarget = ActivationTarget.AnyNonHeroCreature,
			ActivationCondition = ctx =>
				ctx.Battle.CreaturesInDiscard(ctx.Player) > ctx.Battle.CreaturesInDiscard(ctx.Battle.OpponentOf(ctx.Player)),
			UsableFromDiscard = true,
			OnActivated = ctx => ctx.Battle.Kill(ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_baron_control",
			Name = "Хозяин кладбища",
			Description = "поворот: до конца хода вы контролируете сброс (и кладбище) противника и можете "
				+ "активировать свойства существ из любого сброса или кладбища, если это возможно. "
				+ "Способности, создающие существ, так активировать нельзя. Способность с поворотом "
				+ "можно использовать из сбросов только один раз для каждой карты за ход. "
				+ "Получите X труда, где X — число существ на кладбищах. Этот труд автоматически идёт "
				+ "на оплату способностей и карт; неиспользованный сгорает в конце фазы трофеев.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.TakeControlOfDiscards(ctx.Player),
		},

		// ───────── Общие ключевые слова ─────────
		new AbilityData
		{
			Id = "ability_first_strike",
			Name = Glossary.FirstStrike,
			Description = "Убил в схватке — не получил урона.",
			GlossaryTerms = [Glossary.FirstStrike],
			FirstStrike = true,
		},
		new AbilityData
		{
			Id = "ability_flash",
			Name = Glossary.Flash,
			Description = "Можно разыграть в любую фазу.",
			GlossaryTerms = [Glossary.Flash],
			Flash = true,
		},

		// ───────── Выстрелы (через конструктор Shot) ─────────
		Shot("ability_shot_huntress", damage: 4, distance: 1, ammo: 3),
		Shot("ability_shot_archer", damage: 3, distance: 2, ammo: 10),

		// ───────── Существа ─────────
		new AbilityData
		{
			Id = "ability_zombie_exile",
			Name = "Восставший",
			Description = "При розыгрыше можете изгнать до 2 существ из своего сброса: каждое уменьшает цену на 1 тьму.",
			// Логика в TestBattle (CardData.ExileDiscountMax): срабатывает до оплаты.
		},
		new AbilityData
		{
			Id = "ability_huntress_meat",
			Name = "Разделка",
			Description = "Когда это существо убивает другое существо, вы получаете 1 еду.",
			OnKill = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Food, 1),
		},
		new AbilityData
		{
			Id = "ability_raccoon_free",
			Name = "Мародёр",
			Description = "Если в этом ходу умерло любое существо, эта карта бесплатна "
				+ "и её можно разыграть на линию, где умерло существо.",
			// Логика в TestBattle (CardData.FreeAfterDeathThisTurn).
		},
		new AbilityData
		{
			Id = "ability_fari_discard",
			Name = "Подменыш",
			Description = "Вместо оплаты маны можете сбросить карту из руки (на ваш выбор).",
			// Это альтернативная цена: CardData.AlternativeCosts.
		},
		new AbilityData
		{
			Id = "ability_fari_stun",
			Name = "Пыльца",
			Description = "Когда Фари наносит урон существу в атаке или защите, оглушите это существо, "
				+ "заставьте оппонента сбросить случайную карту и возьмите карту.",
			GlossaryTerms = [Glossary.Stun],
			OnDamageDealt = async ctx =>
			{
				if (!ctx.Target.IsCreature) return;
				if (!ctx.Target.IsDead) ctx.Battle.Stun(ctx.Target, 1);
				ctx.Battle.DiscardRandomFromHand(ctx.Battle.OpponentOf(ctx.Player));
				var draw = ctx.Battle.DrawCardsAsync(ctx.Player, 1);
				// При обычном доборе уборку погибших выполнит сама схватка.
				if (!draw.IsCompletedSuccessfully)
				{
					await draw;
					ctx.Battle.AfterAsyncEffect();
				}
			},
		},
		new AbilityData
		{
			Id = "ability_hiva",
			Name = "Обида",
			Description = "Каждый раз, когда эта карта получает урон, противник сбрасывает 2 случайные карты.",
			OnDamaged = ctx =>
			{
				PlayerState opponent = ctx.Battle.OpponentOf(ctx.Source.Player);
				ctx.Battle.DiscardRandomFromHand(opponent);
			},
		},
		new AbilityData
		{
			Id = "ability_lamplighter",
			Name = "Фонарь",
			Description = "Каждый раз, когда это существо попадает на линию, где ещё не было (и при розыгрыше), получите 1 свет.",
			OnEnterNewLane = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Source.Player, ManaType.Light, 1),
		},

		// ───────── Заклинания ─────────
		new AbilityData
		{
			Id = "ability_drink",
			Name = "Выпить любой ценой",
			Description = "Цена X любой маны (X ≥ 1). Любую единицу можно оплатить сбросом карты из руки "
				+ "или жертвой своего существа. Возьмите X карт.",
			OnPlayed = async ctx =>
			{
				await ctx.Battle.DrawCardsAsync(ctx.Player, ctx.X);
				ctx.Battle.AfterAsyncEffect();
			},
		},
		new AbilityData
		{
			Id = "ability_pyro",
			Name = "Трюк пиромана",
			Description = "Чтобы разыграть, сбросьте другую карту из руки. Нанесите 2 урона существу и возьмите карту. "
				+ "Вместо сброса эта карта замешивается обратно в колоду.",
			OnPlayed = async ctx =>
			{
				ctx.Battle.DealDamage(ctx.Target, 2, ctx.Source);
				await ctx.Battle.DrawCardsAsync(ctx.Player, 1);
				ctx.Battle.AfterAsyncEffect();
			},
		},

		// ───────── Чары ─────────
		new AbilityData
		{
			Id = "ability_guardian_angel",
			Name = "Ангел хранитель",
			Description = "Создаёт Аватара ангела хранителя на той же линии. "
				+ "Перенаправляет заклинания, чары, атаки и направленные эффекты противника "
				+ "с прикреплённого существа на аватара. "
				+ "После смерти аватара эти чары замешиваются в колоду.",
			OnPlayed = ctx => ctx.Battle.SpawnGuardianAngel(ctx.Source, ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_blind",
			Name = "Ослепление",
			Description = "До конца хода целевое существо теряет половину своей атаки и защиты "
				+ "(округлённую в большую сторону). Если оно атакует или стреляет в цель под контролем "
				+ "наложившего, эта цель заменяется на другую случайную цель под контролем наложившего "
				+ "в радиусе поражения. Такую атаку нельзя отменить.",
			OnPlayed = ctx => ctx.Target.SetBlinded(ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_serene_vision",
			Name = "Безмятежное видение",
			Description = "При розыгрыше получите 1 свет. Оглушите прикреплённое существо. Когда оно развернётся, "
				+ "его владелец получает на выбор 2 тьмы или 2 света, а эти чары уходят в сброс.",
			GlossaryTerms = [Glossary.Stun],
			OnPlayed = ctx =>
			{
				ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Light, 1);
				ctx.Battle.Stun(ctx.Target, 1);
			},
			OnHostUntapped = async ctx =>
			{
				PlayerState owner = ctx.Target.Player;
				int choice = await ctx.Battle.ChooseAsync(owner, "«Безмятежное видение»: что получить?", ["2 тьмы", "2 света"]);
				owner.AddMana(choice == 0 ? ManaType.Darkness : ManaType.Light, 2);
				ctx.Battle.DiscardAttachment(ctx.Source);
				ctx.Battle.AfterAsyncEffect();
			},
		},
		new AbilityData
		{
			Id = "ability_addiction",
			Name = "Зависимость",
			Description = "Владелец прикреплённого существа выбирает тип маны. В фазу трофеев: здоровье существа −1 "
				+ "или он платит 1 ману выбранного типа.",
			OnPlayed = async ctx =>
			{
				PlayerState owner = ctx.Target.Player;
				ManaType[] types = ManaTypeExtensions.AllTypes;
				int choice = await ctx.Battle.ChooseAsync(owner, "«Зависимость»: выберите тип маны", types.Select(t => t.ToRussian()).ToList());
				ctx.Source.ChosenMana = types[choice];
				ctx.Battle.AfterAsyncEffect();
			},
			OnTrophyPhase = async ctx =>
			{
				PlayerState owner = ctx.Target.Player;
				ManaType type = ctx.Source.ChosenMana ?? ManaType.Grass;
				bool canPay = owner.Mana.GetValueOrDefault(type) > 0;

				int choice = canPay
					? await ctx.Battle.ChooseAsync(owner, $"«Зависимость» на «{ctx.Target.Data.Name}»",
						[$"Заплатить 1 {type.ToRussian()}", "Здоровье −1"])
					: 1;

				if (choice == 0)
					owner.Mana[type]--;
				else
					ctx.Battle.DealDamage(ctx.Target, 1, ctx.Source);

				ctx.Battle.AfterAsyncEffect();
			},
		},
		
		new AbilityData
		{
			Id = "ability_knife_dance",
			Name = "Танец на ножах",
			Description = "Прикреплённое существо получает «Отступление». "
				+ "Каждый раз, когда это существо отступает, нанесите ему 1 урона.",
			Retreat = true,
			OnRetreatTriggered = ctx => ctx.Battle.DealDamage(ctx.Target, 1),
		},

		new AbilityData
		{
			Id = "ability_insomnia",
			Name = "Бессоница",
			Description = "В конце каждой фазы разверните это существо, если оно повёрнуто. "
				+ "Каждый раз, когда это свойство разворачивает существо, нанесите ему 1 урона и увеличьте урон на 1. "
				+ "В начале фазы снабжения урон сбрасывается обратно до 1.",
			UntapsAtPhaseEnd = true,
		},

		// ───────── Элементали ─────────
		Shot("ability_shot_fire_elemental", damage: 4, distance: 1, selfDamage: 2),
		new AbilityData
		{
			Id = "ability_water_elemental",
			Name = "Течение",
			Description = "В фазу трофеев теряет 1 здоровье. Каждый раз, когда вы разыгрываете карту с водой в цене, "
				+ "восстановите этой карте 3 здоровья.",
			OnTrophyPhase = ctx => ctx.Battle.DealDamage(ctx.Source, 1),
			OnOwnerPlayedCard = ctx =>
			{
				if (ctx.Target.Data.Cost.Any(c => c.Types.Contains(ManaType.Water)))
					ctx.Battle.Heal(ctx.Source, 3);
			},
		},
		new AbilityData
		{
			Id = "ability_earth_elemental",
			Name = "Плодородие",
			Description = "поворот: получите 1 траву.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Grass, 1),
		},
		new AbilityData
		{
			Id = "ability_air_elemental",
			Name = "Вихрь",
			Description = "Когда эта карта нападает на существо, поверните ещё одно вражеское существо на той же линии.",
			OnAttackDeclared = ctx => ctx.Battle.TapAnotherEnemyOnLane(ctx.Source, ctx.Target),
		},

		// ───────── Легион, Тень, Животное ─────────
		new AbilityData
		{
			Id = "ability_legion_copy",
			Name = "Нас много",
			Description = "1 тьма: создайте на той же линии полную изначальную копию этой карты.",
			ActivationCost = [new ManaCost(1, ManaType.Darkness)],
			OnActivated = ctx => ctx.Battle.CreateCopy(ctx.Source),
			CreatesCreatures = true,
		},
		new AbilityData
		{
			Id = "ability_legion_as_enchantment",
			Name = "Одержимость",
			Description = "Можно разыграть как чары за 2 тьмы: бросьте карту на существо. Прикреплённое существо получает +1/+1/+1 до конца матча. Если вы его не контролируете, "
				+ "получите над ним контроль до конца хода.",
		},
		// ───────── Проклятый охотник / Проклятие белого вожака ─────────
		new AbilityData
		{
			Id = "ability_cursed_hunter_upgrade",
			Name = "Усиление",
			Description = "Можно доплатить 1 ману любого типа, чтобы разыграть эту карту на вторую линию.",
			UpgradeCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			UpgradePlaysOnSecondLine = true,
		},
		new AbilityData
		{
			Id = "ability_cursed_hunter_transform",
			Name = "Проклятие",
			Description = "В начале следующей такой же фазы любого игрока "
				+ "превращается в «Проклятие белого вожака». Обратно — так же, в начале следующей такой же фазы.",
			TransformToId = "white_wolf_curse",
		},
		new AbilityData
		{
			Id = "ability_wolf_curse_transform",
			Name = "Обратное проклятие",
			Description = "В начале следующей такой же фазы любого игрока "
				+ "превращается обратно в «Проклятого охотника».",
			TransformToId = "cursed_hunter",
		},
		new AbilityData
		{
			Id = "ability_wolf_rampage",
			Name = "Бешенство",
			Description = "В начале фазы атаки любого игрока атакует ближайшее существо в пределах дальности. При равной дистанции выбирает случайно "
				+ "(если может, независимо от того, кому оно принадлежит).",
			AutoAttacksNearestCreature = true,
		},
		new AbilityData
		{
			Id = "ability_legion_enchantment",
			Name = "Одержимость",
			Description = "Прикреплённое существо получает +1/+1/+1 до конца матча. Если вы его не контролируете, "
				+ "получите над ним контроль до конца хода.",
			OnPlayed = ctx =>
			{
				ctx.Battle.Buff(ctx.Target, attack: 1, defense: 1, health: 1);
				if (ctx.Target.Player != ctx.Player)
					ctx.Battle.TakeControlUntilEndOfTurn(ctx.Target, ctx.Player);
			},
		},
		new AbilityData
		{
			Id = "ability_shadow_undying",
			Name = "Вечная ночь",
			Description = "Эта карта не может умереть. Эту карту нельзя заблокировать.",
			CantDie = true,
			Unblockable = true,
		},
		new AbilityData
		{
			Id = "ability_shadow_return",
			Name = "Возвращение",
			Description = "Верните эту карту в руку (работает и из сброса).",
			UsableFromOwnDiscard = true,
			OnActivated = ctx => ctx.Battle.ReturnToHand(ctx.Source),
		},
		new AbilityData
		{
			Id = "ability_strange_animal",
			Name = "Откупорить",
			Description = "Пожертвуйте эту карту, затем выберите: получите 1 золото, оплатите 1 стоимости Человека в вашей руке "
				+ "или возьмите карту.",
			OnActivated = ctx => ctx.Battle.ResolveStrangeAnimal(ctx.Source, ctx.Player),
		},
		new AbilityData
		{
			Id = "golden_fish_wish",
			Name = "Желание",
			Description = "Поверните карту и выберите одно: возьмите 4 карты, возьмите 2 карты выбранного типа или получите 10 золота. Затем замешайте эту карту в колоду.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.WishGoldenFish(ctx.Source, ctx.Player),
		},
		// ───────── Печь пламенеющих сердец ─────────
		new AbilityData
		{
			Id = "ability_sacrifice",
			Name = "Жертвоприношение",
			Description = "Пожертвуйте любое существо под вашим контролем.",
			ActivationTarget = ActivationTarget.FriendlyCreature,
			OnActivated = ctx => ctx.Battle.SacrificeForAbility(ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_furnace_grave_fire",
			Name = "Пламя сердец",
			Description = "В вашу фазу трофеев это существо получает +1/+1/+2 за каждое существо, "
				+ "умершее в этом ходу.",
			OnTrophyPhase = ctx =>
			{
				int dead = ctx.Battle.CreaturesDiedThisTurn;
				if (dead > 0)
					ctx.Battle.Buff(ctx.Source, dead, dead, 2 * dead);
			},
		},
		new AbilityData
		{
			Id = "ability_furnace_decay",
			Name = "Угасание",
			Description = "В конце каждой вашей фазы трофеев это существо получает -1/-1/-2.",
			OnTrophyPhase = ctx => ctx.Battle.FadingAway(ctx.Source, 1, 1, 2),
		},
		new AbilityData
		{
			Id = "ability_invisibility_enchantment",
			Name = "Невидимость",
			Description = "Прикреплённое существо не отображается у оппонента. "
				+ "Снимается при атаке, блокировании или через 5 ходов.",
			OnPlayed = ctx => ctx.Target.SetInvisible(5),
		},
		new AbilityData
		{
			Id = "ability_invisibility",
			Name = "Невидимость",
			Description = "Это существо не отображается у оппонента. "
				+ "Снимается при атаке, блокировании или через 5 ходов.",
			// Срабатывает при выходе на поле: Source — сама карта, Target для существ null.
			OnPlayed = ctx => ctx.Source.SetInvisible(5),
		},
		new AbilityData
		{
			Id = "ability_flame_dancer_aura",
			Name = "Огненная суть",
			Description = "Ваши нейтральные заклинания и чары (стоимость «любая» или бесплатные) считаются огненными.",
			NeutralSpellsAreFire = true,
		},
		new AbilityData
		{
			Id = "ability_flame_dancer_discount",
			Name = "Танец пламени",
			Description = "1 любая мана: стоимость вашего следующего заклинания или чар снижается на 1 огня.",
			ActivationCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			OnActivated = ctx => ctx.Player.NextSpellFireDiscount++,
		},
		new AbilityData
		{
			Id = "ability_flame_dancer_buff",
			Name = "Вдохновение",
			Description = "Каждый раз, когда вы разыгрываете огненное заклинание или чару, "
				+ "эта карта получает +1/+1 до конца хода.",
			OnOwnerPlayedCard = ctx =>
			{
				if (ctx.Battle.IsFireSpellOrEnchantment(ctx.Target, ctx.Player))
					ctx.Battle.AddTempBonus(ctx.Source, 1, 1);
			},
		},
		// ───────── Заклинания и преимущества (набор 3) ─────────
		new AbilityData
		{
			Id = "ability_falling_star",
			Name = "Падающая звезда",
			Description = "Играется автоматически в вашу следующую фазу трофеев после получения в руку. "
				+ "Наносит повреждения, равные количеству маны света в вашем накопителе, "
				+ "всем существам и зданиям на поле. Мана не тратится.",
			OnPlayed = ctx => ctx.Battle.ResolveFallingStar(ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_nastiness",
			Name = "Гадство",
			Description = "Выберите один эффект: противник сбрасывает 2 карты; противник жертвует карту выбранного вами типа, "
				+ "если контролирует больше 1 карты этого типа; верните в руку оппонента карту, сыгранную в прошлую фазу.",
			OnPlayed = ctx => ctx.Battle.ResolveNastiness(ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_multi_gaze",
			Name = "Множественный взор",
			Description = "2 тьмы и поворот: выберите тип карты. Посмотрите столько случайных карт из руки оппонента, сколько карт "
				+ "у вас в руке; если у вас больше, досмотрите остальное из его колоды. Увиденные карты из руки выбранного типа сбросьте.",
			ActivationCost = [new ManaCost(2, ManaType.Darkness)],
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.ResolveMultiGaze(ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_graveyard_collect",
			Name = "Кладбище",
			Description = "Погибшие существа попадают на эту карту, а не в сброс.",
			CollectsDeadCreatures = true,
		},
		new AbilityData
		{
			Id = "ability_graveyard_harvest",
			Name = "Жатва",
			Description = "1 любая мана и поворот: получите свет или тьму в количестве, равном числу существ на кладбище.",
			ActivationCost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.ResolveGraveyardHarvest(ctx.Source, ctx.Player),
		},

		// ───────── Набор 4: общие ─────────
		new AbilityData
		{
			Id = "ability_hunger",
			Name = Glossary.Hunger,
			Description = "Чтобы закончить фазу трофеев: 1 здоровье этой карты, 1 еда или изгнать 1 существо из своего сброса. "
				+ "Не срабатывает, если в этом ходу умерло существо.",
			GlossaryTerms = [Glossary.Hunger],
			Hunger = true,
		},

		// ───────── Теневая тварь ─────────
		new AbilityData
		{
			Id = "ability_shadow_beast_feed",
			Name = "Голод тьмы",
			Description = "Каждый раз, когда вы разыгрываете карту, заплатив тьмой, эта карта получает +1 к атаке до конца хода.",
			OnOwnerPlayedCard = ctx =>
			{
				if (ctx.Target.LastPaidMana.Contains(ManaType.Darkness))
					ctx.Battle.AddTempAttack(ctx.Source, 1);
			},
		},
		new AbilityData
		{
			Id = "ability_shadow_beast_grow",
			Name = "Рост",
			Description = "1 тьма: эта карта получает +1/+1/+2 до конца матча.",
			ActivationCost = [new ManaCost(1, ManaType.Darkness)],
			OnActivated = ctx => ctx.Battle.Buff(ctx.Source, attack: 1, defense: 1, health: 1),
		},

		// ───────── Скавены ─────────
		new AbilityData
		{
			Id = "ability_plague_monk",
			Name = "Мор",
			Description = "После схватки при нападении на существо отравляет всех существ обоих игроков на атакованной линии.",
			GlossaryTerms = [Glossary.Poison],
			OnAfterAttackFight = ctx => ctx.Battle.PoisonLane(ctx.TargetLane),
		},
		new AbilityData
		{
			Id = "ability_skaven_assassin_raid",
			Name = "Набег",
			Description = "Поворот, если эта карта на первой или второй линии оппонента в фазу диверсии: "
				+ "противник сбрасывает карту, вы получаете 1 золото.",
			ActivationTapsSelf = true,
			ActivationCondition = ctx => ctx.Battle.IsOnEnemyLineInDiversion(ctx.Source),
			OnActivated = ctx =>
			{
				ctx.Battle.DiscardRandomFromHand(ctx.Battle.OpponentOf(ctx.Player));
				ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Gold, 1);
			},
		},
		new AbilityData
		{
			Id = "ability_seer_rally",
			Name = "Знамение",
			Description = "Поворот: скавены и крысы под вашим контролем получают +1 к атаке до конца хода.",
			ActivationTapsSelf = true,
			OnActivated = ctx => ctx.Battle.RallySkavens(ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_seer_rats",
			Name = "Крысиный выводок",
			Description = "1 тьма: создайте 1 крысу (1/1/1/0, Зверь) на линии этой карты.",
			ActivationCost = [new ManaCost(1, ManaType.Darkness)],
			OnActivated = ctx => ctx.Battle.CreateTokens("rat", 1, ctx.Player, ctx.Source),
			CreatesCreatures = true,
		},
		Shot("ability_shot_seer", damage: 4, distance: 1, cost: [new ManaCost(2, ManaType.Darkness)],
			extraCostPerLine: [new ManaCost(1, ManaType.Darkness)]),
		new AbilityData
		{
			Id = "ability_seer_poison",
			Name = "Варп-яд",
			Description = "2 тьмы: отравите выбранное существо.",
			GlossaryTerms = [Glossary.Poison],
			ActivationCost = [new ManaCost(2, ManaType.Darkness)],
			ActivationTarget = ActivationTarget.AnyCreature,
			OnActivated = ctx => ctx.Battle.Poison(ctx.Target),
		},

		// ───────── Люди веры ─────────
		new AbilityData
		{
			Id = "ability_preacher",
			Name = "Проповедь",
			Description = "При розыгрыше получите 1 веру за каждого человека под вашим контролем. "
				+ "Каждый раз, когда вы разыгрываете человека, получите 1 веру.",
			OnPlayed = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Faith, ctx.Battle.HumansControlledBy(ctx.Player)),
			OnOwnerPlayedCard = ctx =>
			{
				if (ctx.Target.Data.Has(CardTag.Human))
					ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Faith, 1);
			},
		},
		new AbilityData
		{
			Id = "ability_enlightened",
			Name = "Прозрение",
			Description = "Когда эта карта потрудится 2 раза: поворот — получите 1 веру.",
			ActivationTapsSelf = true,
			ActivationCondition = ctx => ctx.Source.LaborCount >= 2,
			OnActivated = ctx => ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Faith, 1),
		},
		new AbilityData
		{
			Id = "ability_otcrovenie",
			Name = "Откровение",
			Description = "за 2 веры: возьмите карту из колоды.",
			ActivationCost = [new ManaCost(2, ManaType.Faith)],
			OnActivated = async ctx =>
			{
				await ctx.Battle.DrawCardsAsync(ctx.Player, 1);
				ctx.Battle.AfterAsyncEffect();
			},
		},
		new AbilityData
		{
			Id = "ability_diligent",
			Name = "Усердие",
			Description = "Эта карта даёт 2 труда вместо 1.",
			DoubleLaborAfter = 0,
		},
		new AbilityData
		{
			Id = "ability_miracle",
			Name = "Чудо",
			Description = "1 вера: исцелите существо на 2.",
			ActivationCost = [new ManaCost(1, ManaType.Faith)],
			ActivationTarget = ActivationTarget.AnyCreature,
			OnActivated = ctx => ctx.Battle.Heal(ctx.Target, 2),
		},
		new AbilityData
		{
			Id = "ability_fanatics",
			Name = "Рвение",
			Description = "Если у вас 2 веры в накопителе: +2 к атаке и защите. Если 4 веры: ещё +2 к блоку.",
			DynamicBonus = card =>
			{
				int faith = card.Player?.Mana.GetValueOrDefault(ManaType.Faith) ?? 0;
				int attackAndDefense = faith >= 2 ? 2 : 0;
				return new StatBonus(attackAndDefense, attackAndDefense, faith >= 4 ? 2 : 0);
			},
		},
		new AbilityData
		{
			Id = "ability_ascetic",
			Name = "Аскеза",
			Description = "В фазу трофеев нанесите этой карте 1 урон. Если она от этого погибла, возьмите преимущество из своей колоды.",
			OnTrophyPhase = ctx =>
			{
				ctx.Battle.DealDamage(ctx.Source, 1);
				if (ctx.Source.IsDead)
					ctx.Battle.TakeFromDeck(ctx.Player, CardType.Advantage, 1);
			},
		},
		new AbilityData
		{
			Id = "ability_elementalist_burn",
			Name = "Жертвенный огонь",
			Description = "Поворот: нанесите 2 урона своему существу, затем получите любую элементальную ману.",
			ActivationTapsSelf = true,
			ActivationTarget = ActivationTarget.FriendlyCreature,
			OnActivated = ctx =>
			{
				ctx.Battle.DealDamage(ctx.Target, 2, ctx.Source);
				ctx.Battle.GainChosenElementalMana(ctx.Source, ctx.Player);
			},
		},
		new AbilityData
		{
			Id = "ability_elementalist_summon",
			Name = "Призыв стихии",
			Description = "Поворот и 3 одинаковые элементальные маны: создайте базового элементаля этого типа "
				+ "(огонь — Огненный, вода — Водный, свет — Воздушный, трава — Земляной).",
			ActivationTapsSelf = true,
			ActivationCondition = ctx => ctx.Battle.CanSummonElemental(ctx.Player),
			OnActivated = ctx => ctx.Battle.SummonElemental(ctx.Source, ctx.Player),
			CreatesCreatures = true,
		},
		
		// ───────── Испепеление ─────────
		new AbilityData
		{
			Id = "ability_incineration",
			Name = "Испепеление",
			Description = "Удалите из игры целевой объект. Цена: 2×X огня или света, "
				+ "где X — суммарная стоимость в мане (2 труда = 1 мана).",
			OnPlayed = ctx => ctx.Battle.ExileTarget(ctx.Target),
		},
		// ───────── Размытие ─────────
		new AbilityData
		{
			Id = "ability_blur",
			Name = "Размытие",
			Description = "Цель теряет все свойства. Цена: X воды или тьмы. "
				+ "Если цель — герой, теряет одно случайное активируемое свойство.",
			OnPlayed = ctx => ctx.Battle.StripAbilities(ctx.Target),
		},
		// ───────── Хоровод нериад ─────────
		new AbilityData
		{
			Id = "ability_water_chorus_bonus",
			Name = "Прилив",
			Description = "Каждый раз, когда вы разыгрываете водяную карту, получите 1 воду.",
			OnOwnerPlayedCard = ctx =>
			{
				if (ctx.Target.Data.IsWaterCard)
					ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Water, 1);
			},
		},
		new AbilityData
		{
			Id = "ability_water_chorus_shuffle",
			Name = "Новый виток",
			Description = "1 вода: затасуйте все водяные карты из вашего сброса обратно в колоду.",
			ActivationCost = [new ManaCost(1, ManaType.Water)],
			ActivationCondition = ctx => ctx.Player.Discard.Any(id => CardsData.Get(id).IsWaterCard),
			OnActivated = ctx => ctx.Battle.ShuffleWaterFromDiscard(ctx.Player),
		},

		// ───────── Снежная лавина ─────────
		new AbilityData
		{
			Id = "ability_snow_avalanche",
			Name = "Снежная лавина",
			Description = "Удалите из своего сброса все водяные карты, включая оплаты воды. "
				+ "Нанесите X повреждений всем существам на выбранной линии, где X — число удалённых карт.",
			OnPlayed = ctx => ctx.Battle.ResolveSnowAvalanche(ctx.Player, ctx.TargetLane),
		},
		new AbilityData
		{
			Id = "ability_icarus_wings",
			Name = "Крылья Икара",
			Description = "Прикреплённое существо получает «Полёт». "
				+ "Через 3 хода после надевания существо умирает.",
			GlossaryTerms = [Glossary.Flight],
			Flight = true,
			Cursed = true, 
			OnEquipped = ctx => ctx.Target.SetTurnsToDeath(3),
		},
		new AbilityData
		{
			Id = "ability_akame_blade",
			Name = "Бритва Оккаме",
			Description = "Прикреплённое существо получает бонус к атаке, равный его защите, "
				+ "и бонус к защите, равный его атаке (значения фиксируются в момент надевания). "
				+ "Существо теряет все собственные свойства, даже если это герой.",
			Cursed = true, 
			OnEquipped = ctx => ctx.Battle.EquipAkameBlade(ctx.Target),
		},
		// ───────── Здания ─────────
		new AbilityData
		{
			Id = "ability_outpost",
			Name = "Гарнизон",
			Description = "После розыгрыша выберите тип существа. Существ этого типа можно разыгрывать прямо внутрь "
				+ "этого здания (бросьте карту на здание), и здание оплачивает 1 ману их цены.",
			PlayIntoForChosenTag = true,
			OnPlayed = ctx => ctx.Battle.ChooseOutpostTag(ctx.Source, ctx.Player),
		},
		new AbilityData
		{
			Id = "ability_shelter",
			Name = "Укрытие",
			Description = "Если внутри есть существо, ни это здание, ни существа внутри нельзя атаковать или обстрелять "
				+ "(и войти в него тоже нельзя).",
			ProtectsWhenOccupied = true,
		},
		new AbilityData
		{
			Id = "ability_hut_vanish",
			Name = "Исчезновение",
			Description = "Поворот: переместите это здание на любую линию. Существа внутри остаются на прежней линии. "
				+ "Если здание было атаковано, атака переносится на случайное существо, которое было внутри.",
			ActivationTapsSelf = true,
			ActivationTarget = ActivationTarget.AnyLane,
			OnActivated = ctx => ctx.Battle.VanishBuilding(ctx.Source, ctx.TargetLane),
		},
		new AbilityData
		{
			Id = "ability_bath_rules",
			Name = "Умиротворение",
			Description = "Нельзя разыграть на первую линию любого из игроков. Существа внутри не могут нападать. "
				+ "Существо оппонента может войти, даже если внутри ваше существо, и тогда он тоже пользуется способностями бани.",
			NotOnFirstLine = true,
			NoAttackFromInside = true,
			AnyoneMayEnter = true,
		},
		new AbilityData
		{
			Id = "ability_bath_wash",
			Name = "Омовение",
			Description = "1 вода: снимите все статусы с существа внутри этого здания.",
			ActivationCost = [new ManaCost(1, ManaType.Water)],
			ActivationTarget = ActivationTarget.CreatureInThisBuilding,
			UsableByOccupants = true,
			OnActivated = ctx => ctx.Battle.ClearStatuses(ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_bath_cleanse",
			Name = "Очищение",
			Description = "2 воды: снимите все чары с существа внутри этого здания.",
			ActivationCost = [new ManaCost(2, ManaType.Water)],
			ActivationTarget = ActivationTarget.CreatureInThisBuilding,
			UsableByOccupants = true,
			OnActivated = ctx => ctx.Battle.ClearEnchantments(ctx.Target),
		},
		new AbilityData
		{
			Id = "ability_watch_post",
			Name = "Обзор",
			Description = "Дистанция выстрела существ внутри этого здания +1.",
			ShotDistanceBonusInside = 1,
		},

		// ───────── Набор 5: новые ключевые слова ─────────
		new AbilityData
		{
			Id = "ability_hexproof",
			Name = Glossary.Hexproof,
			Description = "Не может быть целью вражеских заклинаний, чар и способностей, кроме выстрела.",
			GlossaryTerms = [Glossary.Hexproof],
			Hexproof = true,
			// Проверка в TestBattle.Targeting.cs (CanBeTargetedBy).
		},
		new AbilityData
		{
			Id = "ability_piercing",
			Name = Glossary.Piercing,
			Description = "Если это существо заблокировали, излишек урона получает изначальная цель.",
			GlossaryTerms = [Glossary.Piercing],
			Piercing = true,
			// Логика в TestBattle.ResolveFights.
		},
		new AbilityData
		{
			Id = "ability_always_immobilized",
			Name = "Скованность",
			Description = "Это существо всегда обездвижено и не может нападать.",
			AlwaysImmobilized = true,
		},
		

		// ───────── Набор 5: элементали из сброса ─────────
		// Все четыре: 0/0/0/0, при розыгрыше «съедают» карты оплаты своей стихии из сброса и растут за каждую.
		DrainDiscardMana("ability_drain_water", ManaType.Water, attack: 1, defense: 1, health: 2),
		DrainDiscardMana("ability_drain_light", ManaType.Light, attack: 1, defense: 1, health: 1),
		DrainDiscardMana("ability_drain_grass", ManaType.Grass, attack: 1, defense: 2, health: 1),
		DrainDiscardMana("ability_drain_fire", ManaType.Fire, attack: 1, defense: 1, health: 1),
		new AbilityData
		{
			Id = "ability_dead_water_decay",
			Name = "Застой",
			Description = "В фазу трофеев теряет 1 здоровье.",
			OnTrophyPhase = ctx => ctx.Battle.DealDamage(ctx.Source, 1),
		},
		new AbilityData
		{
			Id = "ability_stuffy_wind",
			Name = "Порыв",
			Description = "1 здоровье этой карты: до конца хода она получает «Полёт» и «Вихрь» (когда нападает на существо, "
				+ "поверните ещё одно вражеское существо на той же линии).",
			GlossaryTerms = [Glossary.Flight],
			// Второй раз за ход незачем: способности уже выданы.
			ActivationCondition = ctx => !ctx.Source.HasTempAbility("ability_flight"),
			OnActivated = ctx =>
			{
				ctx.Battle.DealDamage(ctx.Source, 1);
				ctx.Source.GrantUntilEndOfTurn("ability_flight");
				ctx.Source.GrantUntilEndOfTurn("ability_air_elemental");
			},
		},
		new AbilityData
		{
			Id = "ability_lifeless_soil",
			Name = "Скудость",
			Description = "1 здоровье этой карты, поворот: получите 1 траву.",
			ActivationTapsSelf = true,
			OnActivated = ctx =>
			{
				ctx.Battle.DealDamage(ctx.Source, 1);
				ctx.Battle.GainMana(ctx.Source, ctx.Player, ManaType.Grass, 1);
			},
		},
		Shot("ability_shot_extinguished_fire", damage: 2, distance: 1),

		// По одной способности «дать ману» на каждый основной тип: ability_mana_fire и т.д.
		.. ManaTypeExtensions.MainTypes.Select(GainMana),
	];

	// Словарь для быстрого поиска по Id. Строится один раз из списка All.
	private static readonly Dictionary<string, AbilityData> ById = All.ToDictionary(a => a.Id);

	public static AbilityData Get(string id) => ById[id];

	public static string GainManaId(ManaType type) => $"ability_mana_{type.ToString().ToLowerInvariant()}";

	/// <summary>
	/// Конструктор выстрела: одна строка вместо целого блока.
	/// Пример: Shot("ability_shot_archer", damage: 3, distance: 2, ammo: 10).
	/// cost не указан — выстрел бесплатный; ammo не указан — боезапас бесконечный.
	/// </summary>
	public static AbilityData Shot(string id, int damage, int distance, ManaCost[] cost = null, int? ammo = null,
		int selfDamage = 0, ManaCost[] extraCostPerLine = null)
	{
		var parts = new List<string> { $"урон {damage}", $"дистанция {distance}" };
		if (cost is { Length: > 0 })
			parts.Add("цена " + string.Join(" + ", cost.Select(c => c.ToString())));
		if (ammo != null)
			parts.Add($"боезапас {ammo}");
		if (extraCostPerLine is { Length: > 0 })
			parts.Add($"дальше — +{string.Join(" + ", extraCostPerLine.Select(c => c.ToString()))} за линию");

		string description = "Нанесите урон вражескому существу в пределах дистанции, не получив урона в ответ.";
		if (selfDamage > 0)
			description += $" После выстрела нанесите {selfDamage} урона этой карте.";

		return new AbilityData
		{
			Id = id,
			Name = $"{Glossary.Shot} ({string.Join(", ", parts)})",
			Description = description,
			GlossaryTerms = [Glossary.Shot],
			Shot = new ShotInfo
			{
				Damage = damage,
				Distance = distance,
				Ammo = ammo,
				SelfDamage = selfDamage,
				ExtraCostPerLine = extraCostPerLine ?? [],
			},
			ActivationCost = cost ?? [],
			ActivationTapsSelf = true,
			ActivationTarget = ActivationTarget.ShotTarget,
			ActivationCondition = ctx => ctx.Battle.CanShoot(ctx.Source, id),
			OnActivated = ctx => ctx.Battle.Shoot(ctx.Source, ctx.Target, id),
		};
	}

	/// <summary>
	/// Конструктор «элементаля из сброса»: при розыгрыше уберите из своего сброса все карты оплаты этой маны,
	/// за каждую карта получает +attack/+defense/+health. Без таких карт в сбросе карту нельзя разыграть.
	/// </summary>
	private static AbilityData DrainDiscardMana(string id, ManaType type, int attack, int defense, int health) => new()
	{
		Id = id,
		Name = $"Остатки стихии ({type.ToRussian()})",
		Description = $"Когда эта карта разыгрывается, удалите все карты оплаты «{type.ToRussian()}» из вашего сброса. "
			+ $"Эта карта получает +{attack}/+{defense}/+{health}/+0 за каждую из них. "
			+ $"Нельзя разыграть, если в вашем сбросе нет таких карт.",
		PlayCondition = ctx => ctx.Battle.PaymentsInDiscard(ctx.Player, type) > 0,
		OnPlayed = ctx => ctx.Battle.DrainPaymentsFromDiscard(ctx.Source, ctx.Player, type, attack, defense, health),
	};

	private static AbilityData GainMana(ManaType type) => new()
	{
		Id = GainManaId(type),
		Name = $"Оплата: {type.ToRussian()}",
		Description = $"При розыгрыше добавляет в накопитель {PaymentManaAmount} маны «{type.ToRussian()}».",
		OnPlayed = ctx => ctx.Player.AddMana(type, PaymentManaAmount),
	};
}
