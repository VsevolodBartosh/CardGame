using System.Collections.Generic;
using System.Linq;

namespace CardGame;

/// <summary>
/// Справочник всех карт в игре.
/// Чтобы добавить карту, допиши новый блок в список All.
/// </summary>
public static class CardsData
{
	// Временная картинка для всех карт, пока нет настоящих рисунков.
	private const string YellowSquare = "res://art/cards/yellow_square.png";

	public static readonly IReadOnlyList<CardData> All =
	[
		new CardData
		{
			Id = "prizuvnic",
			Name = "Призывник",
			ImagePath = "res://art/cards/Prisuvnic.png",
			Health = 3,
			Attack = 2,
			Defense = 2,
			Block = 1,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior, CardTag.Soldier],
		},
		new CardData
		{
			Id = "golem",
			Name = "Голем",
			ImagePath = "res://art/cards/Golem.png",
			Health = 14,
			Attack = 4,
			Defense = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Golem],
			Cost = [new ManaCost(2, ManaType.Grass, ManaType.Light)],
		},
		new CardData
		{
			Id = "lightning_strike",
			Name = "Удар молнии",
			ImagePath = "res://art/cards/Molnia.png",
			Types = [CardType.Spell],
			Cost = [new ManaCost(1, ManaType.Fire)],
			TargetsCreature = true,
			AbilityIds = ["ability_lightning"],
		},
		new CardData
		{
			Id = "club",
			Name = "Дубина",
			ImagePath = "res://art/cards/Club.png",
			Types = [CardType.Equipment],
			LaborCost = 1,
			AbilityIds = ["ability_club"],
		},
		new CardData
		{
			Id = "strangle",
			Name = "Удушение",
			ImagePath = "res://art/cards/Udushenie.png",
			Types = [CardType.Enchantment],
			Cost = [new ManaCost(3, ManaType.Darkness)],
			AbilityIds = ["ability_strangle"],
		},
		new CardData
		{
			Id = "manuscripts",
			Name = "Проповедь слова",
			ImagePath = "res://art/cards/Propoved.png",
			Types = [CardType.Advantage],
			GivesFaith = true,
			AbilityIds = ["ability_manuscripts"],
		},
		// ───────── Существа (набор 2) ─────────
		// Характеристики в порядке, как на карте: атака, защита, здоровье, блок.
		new CardData
		{
			Id = "zombie",
			Name = "Зомби",
			ImagePath = "res://art/cards/Zombie.png",
			Attack = 5,
			Defense = 3,
			Health = 9,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Squad, CardTag.Undead],
			Cost = [new ManaCost(3, ManaType.Darkness)],
			ExileDiscountMax = 2,
			AbilityIds = ["ability_zombie_exile"],
		},
		new CardData
		{
			Id = "huntress",
			Name = "Охотница",
			ImagePath = "res://art/cards/Hunteres.png",
			Attack = 2,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			Cost = [new ManaCost(2, ManaType.Food, ManaType.Grass)],
			AbilityIds = ["ability_shot_huntress", "ability_huntress_meat"],
		},
		new CardData
		{
			Id = "archer",
			Name = "Лучник",
			ImagePath = "res://art/cards/Archer.png",
			Attack = 1,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior, CardTag.Soldier],
			Cost = [new ManaCost(2, ManaType.Gold)],
			AbilityIds = ["ability_shot_archer"],
		},
		new CardData
		{
			Id = "raccoon",
			Name = "Енот грабитель",
			ImagePath = "res://art/cards/EnotGrabitel.png",
			Attack = 3,
			Defense = 0,
			Health = 3,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast],
			Cost = [new ManaCost(1, ManaType.Gold)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(2, ManaType.Food)] }],
			FreeAfterDeathThisTurn = true,
			AbilityIds = ["ability_first_strike", "ability_flash", "ability_raccoon_free"],
		},
		new CardData
		{
			Id = "bandit",
			Name = "Бандит",
			ImagePath = "res://art/cards/Bandit.png",
			Attack = 3,
			Defense = 2,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior],
			Cost = [new ManaCost(1, ManaType.Gold)],
			AbilityIds = [AbilitiesData.RetreatId],
		},
		new CardData
		{
			Id = "assassin",
			Name = "Ассасин",
			ImagePath = "res://art/cards/Assasin.png",
			Attack = 4,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior, CardTag.Soldier],
			Cost = [new ManaCost(2, ManaType.Gold)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(1, ManaType.Faith)] }],
			AbilityIds = [AbilitiesData.RetreatId, "ability_first_strike"],
		},
		new CardData
		{
			Id = "fari",
			Name = "Фари",
			ImagePath = "res://art/cards/Fari.png",
			Attack = 1,
			Defense = 1,
			Health = 2,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Fairy],
			Cost = [new ManaCost(1, ManaType.Gold, ManaType.Darkness)],
			AlternativeCosts = [new CostOption { Discard = 1 }],
			AbilityIds = ["ability_fari_discard", "ability_fari_stun"],
		},
		new CardData
		{
			Id = "hiva",
			Name = "Хива",
			ImagePath = "res://art/cards/Hiva.png",
			Attack = 0,
			Defense = 0,
			Health = 3,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Fairy],
			Cost = [new ManaCost(1, ManaType.Light)],
			AbilityIds = ["ability_hiva"],
		},
		new CardData
		{
			Id = "lamplighter",
			Name = "Фонарщик",
			ImagePath = "res://art/cards/Fonarshic.png",
			Attack = 1,
			Defense = 1,
			Health = 5,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Fairy],
			Cost = [new ManaCost(1, ManaType.Light)],
			AbilityIds = ["ability_lamplighter"],
		},

		// ───────── Заклинания и чары (набор 2) ─────────
		new CardData
		{
			Id = "falling_star",
			Name = "Падающая звезда",
			Cost = [new ManaCost(0, ManaType.Light)],
			ImagePath = "res://art/cards/StarFall.png",
			Types = [CardType.Spell],
			AutoPlayInNextTrophyPhase = true,
			AbilityIds = ["ability_falling_star"],
		},
		new CardData
		{
			Id = "blind",
			Name = "Ослепление",
			ImagePath = "res://art/cards/Blind.png",
			Types = [CardType.Spell],
			Cost = [new ManaCost(1, ManaType.Light)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(2, ManaTypeExtensions.AllTypes)] }],
			TargetsCreature = true,
			AbilityIds = ["ability_blind"],
		},
		new CardData
		{
			Id = "drink_any_cost",
			Name = "Выпить любой ценой",
			ImagePath = "res://art/cards/DrinksALL.png",
			Types = [CardType.Spell],
			XCost = true,
			AbilityIds = ["ability_drink"],
		},
		new CardData
		{
			Id = "pyro_trick",
			Name = "Трюк пиромана",
			ImagePath = "res://art/cards/TrucPiromanta.png",
			Types = [CardType.Spell],
			TargetsCreature = true,
			DiscardCost = 1,
			ReturnsToDeck = true,
			AbilityIds = ["ability_pyro"],
		},
		new CardData
		{
			Id = "serene_vision",
			Name = "Безмятежное видение",
			ImagePath = "res://art/cards/Videnie.png",
			Types = [CardType.Enchantment],
			AbilityIds = ["ability_serene_vision"],
		},
		new CardData
		{
			Id = "addiction",
			Name = "Зависимость",
			ImagePath = "res://art/cards/Drunk.png",
			Types = [CardType.Enchantment],
			Cost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			AlternativeCosts = [new CostOption { Labor = 2 }],
			AbilityIds = ["ability_addiction"],
		},

		// ───────── Набор 3: элементали ─────────
		new CardData
		{
			Id = "fire_elemental",
			Name = "Огненный Элементаль",
			ImagePath = "res://art/cards/ElementalFire.png",
			Attack = 5,
			Defense = 5,
			Health = 8,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(3, ManaType.Fire)],
			AbilityIds = ["ability_shot_fire_elemental", "ability_piercing"],
		},
		new CardData
		{
			Id = "water_elemental",
			Name = "Водный Элементаль",
			ImagePath = "res://art/cards/ElementalWater.png",
			Attack = 5,
			Defense = 2,
			Health = 16,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(3, ManaType.Water)],
			AbilityIds=[AbilitiesData.RetreatId ,"ability_water_elemental"],
		},
		new CardData
		{
			Id = "earth_elemental",
			Name = "Земляной Элементаль",
			ImagePath = "res://art/cards/ElementalEartch.png",
			Attack = 3,
			Defense = 5,
			Health = 12,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(3, ManaType.Grass)],
			AbilityIds = ["ability_earth_elemental"],
		},
		new CardData
		{
			Id = "air_elemental",
			Name = "Воздушный Элементаль",
			ImagePath = "res://art/cards/ElementalWing.png",
			Attack = 4,
			Defense = 3,
			Health = 10,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(3, ManaType.Light)],
			AbilityIds = ["ability_air_elemental", "ability_flight"],
		},

		// ───────── Набор 3: остальные ─────────
		new CardData
		{
			Id = "legion",
			Name = "Легион",
			ImagePath = "res://art/cards/Legion.png",
			Attack = 2,
			Defense = 2,
			Health = 2,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Spirit, CardTag.Demon, CardTag.Unclean],
			Cost = [new ManaCost(1, ManaType.Darkness)],
			EnchantmentFormId = "legion_enchantment",
			AbilityIds = ["ability_legion_copy", "ability_legion_as_enchantment"],
		},
		new CardData
		{
			// Легион, разыгранный как чары. В колоды не попадает (InDraft = false), в сброс уходит как «legion».
			Id = "legion_enchantment",
			Name = "Легион (чары)",
			ImagePath = "res://art/cards/Legion.png",
			Types = [CardType.Enchantment],
			Tags = [CardTag.Spirit, CardTag.Demon, CardTag.Unclean],
			Cost = [new ManaCost(2, ManaType.Darkness)],
			DiscardAsId = "legion",
			InDraft = false,
			AbilityIds = ["ability_legion_enchantment"],
		},
		new CardData
		{
			Id = "eternal_night_shadow",
			Name = "Тень вечной ночи",
			ImagePath = "res://art/cards/TenVechnoiNight.png",
			Attack = 0,
			Defense = 0,
			Health = 1,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Spirit],
			Cost = [new ManaCost(1, ManaType.Darkness)],
			AbilityIds = ["ability_shadow_undying", "ability_shadow_return"],
		},
		new CardData
		{
			Id = "strange_animal",
			Name = "Необыкновенное животное",
			ImagePath = "res://art/cards/Beasttt.png",
			Attack = 0,
			Defense = 0,
			Health = 1,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast, CardTag.Artifact],
			AbilityIds = ["ability_strange_animal"],
		},
		new CardData
		{
			Id = "nastiness",
			Name = "Гадство",
			ImagePath = "res://art/cards/Gadstvo.png",
			Types = [CardType.Spell],
			Cost = [new ManaCost(2, ManaType.Darkness)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(3, ManaTypeExtensions.AllTypes)] }],
			AbilityIds = ["ability_nastiness"],
		},
		new CardData
		{
			Id = "multi_gaze",
			Name = "Множественный взор",
			ImagePath = "res://art/cards/Vzor.png",
			Types = [CardType.Advantage],
			Cost = [new ManaCost(2, ManaType.Darkness)],
			AbilityIds = ["ability_multi_gaze"],
		},
		new CardData
		{
			Id = "graveyard",
			Name = "Кладбище",
			ImagePath = "res://art/cards/Kladbishe.png",
			Types = [CardType.Advantage],
			LaborCost = 3,
			AbilityIds = ["ability_graveyard_collect", "ability_graveyard_harvest"],
		},

		// ───────── Набор 4: тьма и скавены ─────────
		new CardData
		{
			Id = "shadow_beast",
			Name = "Теневая тварь",
			ImagePath = "res://art/cards/ShadowDog.png",
			Attack = 3,
			Defense = 3,
			Health = 5,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast, CardTag.Demon, CardTag.Unclean],
			Cost = [new ManaCost(2, ManaType.Darkness)],
			AbilityIds = ["ability_shadow_beast_feed", "ability_shadow_beast_grow"],
		},
		new CardData
		{
			Id = "skaven_slave",
			Name = "Скавенский раб",
			ImagePath = "res://art/cards/ScavenRab.png",
			Attack = 4,
			Defense = 0,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Skaven],
			Cost = [new ManaCost(1, ManaType.Food)],
			AbilityIds = [AbilitiesData.RetreatId, "ability_hunger"],
		},
		new CardData
		{
			Id = "plague_monk",
			Name = "Чумной монах",
			ImagePath = "res://art/cards/PlagueMonah.png",
			Attack = 5,
			Defense = 1,
			Health = 6,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Skaven],
			Cost = [new ManaCost(2, ManaType.Food)],
			AbilityIds = [AbilitiesData.RetreatId, "ability_plague_monk", "ability_hunger"],
		},
		new CardData
		{
			Id = "skaven_assassin",
			Name = "Скавенский Ассасин",
			ImagePath = "res://art/cards/ScavenAssasin.png",
			Attack = 5,
			Defense = 0,
			Health = 5,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Skaven],
			Cost = [new ManaCost(2, ManaType.Food)],
			AbilityIds = [AbilitiesData.RetreatId, "ability_first_strike", "ability_skaven_assassin_raid", "ability_hunger", "ability_speed"],
		},
		new CardData
		{
			Id = "grey_seer",
			Name = "Серый провидец",
			ImagePath = "res://art/cards/GreyProvidec.png",
			Attack = 2,
			Defense = 0,
			Health = 5,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Skaven],
			Cost = [new ManaCost(4, ManaType.Grass, ManaType.Darkness)],
			AbilityIds = ["ability_seer_rally", "ability_seer_rats", "ability_shot_seer", "ability_seer_poison"],
		},
		new CardData
		{
			// Жетон: создаёт Серый провидец. В драфт не попадает, при смерти исчезает.
			Id = "rat",
			Name = "Крыса",
			ImagePath = "res://art/cards/Rat.png",
			Attack = 1,
			Defense = 1,
			Health = 1,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast],
			InDraft = false,
			IsToken = true,
		},

		// ───────── Набор 4: люди веры ─────────
		new CardData
		{
			Id = "preacher",
			Name = "Проповедник",
			ImagePath = "res://art/cards/Propovednic.png",
			Attack = 1,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Priest],
			Cost = [new ManaCost(1, ManaType.Faith, ManaType.Gold)],
			GivesFaith = true,
			AbilityIds = ["ability_preacher"],
		},
		new CardData
		{
			Id = "enlightened",
			Name = "Просветлённый",
			ImagePath = "res://art/cards/Prosvet.png",
			Attack = 1,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			Cost = [new ManaCost(1, ManaType.Faith, ManaType.Food)],
			GivesFaith = true,
			AbilityIds = ["ability_enlightened","ability_otcrovenie"],
		},
		new CardData
		{
			Id = "diligent",
			Name = "Усердный",
			ImagePath = "res://art/cards/Userdnui.png",
			Attack = 1,
			Defense = 1,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			AbilityIds = ["ability_diligent"],
		},
		new CardData
		{
			Id = "miracle_worker",
			Name = "Чудотворка",
			ImagePath = "res://art/cards/Chudotforka.png",
			Attack = 0,
			Defense = 0,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Priest],
			Cost = [new ManaCost(1, ManaType.Faith)],
			AbilityIds = ["ability_miracle"],
		},
		new CardData
		{
			Id = "fanatics",
			Name = "Фанатики",
			ImagePath = "res://art/cards/Fanatiki.png",
			Attack = 5,
			Defense = 4,
			Health = 10,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior],
			Cost = [new ManaCost(2, ManaType.Faith)],
			AbilityIds = ["ability_fanatics"],
		},
		new CardData
		{
			Id = "ascetic",
			Name = "Аскет",
			ImagePath = "res://art/cards/Asket.png",
			Attack = 0,
			Defense = 0,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			AbilityIds = ["ability_ascetic"],
		},
		new CardData
		{
			Id = "elementalist",
			Name = "Элементалист",
			ImagePath = "res://art/cards/Elemantalist.png",
			Attack = 1,
			Defense = 2,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Priest],
			Cost = [new ManaCost(2, ManaTypeExtensions.AllTypes)],
			AbilityIds = ["ability_elementalist_burn", "ability_elementalist_summon"],
		},

		// ───────── Набор 5: элементали из сброса ─────────
		// 0/0/0/0 и бесплатные: растут за счёт карт оплаты своей стихии, которые лежат в сбросе.
		new CardData
		{
			Id = "dead_water_elemental",
			Name = "Элементаль мёртвой воды",
			ImagePath = "res://art/cards/ElementalDW.png",
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(0, ManaType.Water)],
			AbilityIds = ["ability_drain_water", AbilitiesData.RetreatId, "ability_dead_water_decay"],
		},
		new CardData
		{
			Id = "stuffy_wind_elemental",
			Name = "Элементаль душного ветра",
			ImagePath = "res://art/cards/ElementalDV.png",
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(0, ManaType.Light)],
			AbilityIds = ["ability_drain_light", "ability_stuffy_wind"],
		},
		new CardData
		{
			Id = "lifeless_soil_elemental",
			Name = "Элементаль безжизненной почвы",
			ImagePath = "res://art/cards/ElementalAE.png",
			Block = 1,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(0, ManaType.Grass)],
			AbilityIds = ["ability_drain_grass", "ability_lifeless_soil"],
		},
		new CardData
		{
			Id = "extinguished_fire_elemental",
			Name = "Элементаль погасшего огня",
			ImagePath = "res://art/cards/ElementalPF.png",
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			Cost = [new ManaCost(0, ManaType.Fire)],
			AbilityIds = ["ability_drain_fire", "ability_shot_extinguished_fire", "ability_piercing"],
		},
		// ───────── Существа (Животные) ─────────
		new CardData
		{
			Id = "golden_fish",
			Name = "Золотая рыбка",
			ImagePath = "res://art/cards/GoldenFish.png",
			Attack = 0,
			Defense = 0,
			Health = 1,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast],
			Cost = [new ManaCost(4, ManaTypeExtensions.AllTypes)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(3, ManaType.Water)] }],
			AbilityIds = ["golden_fish_wish", "ability_always_immobilized"],
		},
		// ───────── Существа (Големы) ─────────
		new CardData
		{
			Id = "furnace_of_flaming_hearts",
			Name = "Печь пламенеющих сердец",
			ImagePath = "res://art/cards/Pech.png",
			Attack = 8,
			Defense = 6,
			Health = 12,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Golem],
			Cost = [new ManaCost(4, ManaType.Fire)],
			AbilityIds = ["ability_sacrifice", "ability_furnace_grave_fire", "ability_furnace_decay"],
		},
		// ───────── Чары ─────────
		new CardData
		{
			Id = "invisibility_enchantment",
			Name = "Невидимость",
			ImagePath = "res://art/cards/Invizibl.png",
			Types = [CardType.Enchantment],
			Cost = [new ManaCost(3, ManaType.Darkness)],
			AbilityIds = ["ability_invisibility_enchantment"],
		},
		new CardData
		{
			Id = "knife_dance",
			Name = "Танец на ножах",
			ImagePath = "res://art/cards/DanceOfShard.png",
			Types = [CardType.Enchantment],
			AbilityIds = ["ability_knife_dance"],
		},
		new CardData
		{
			Id = "insomnia",
			Name = "Бессоница",
			ImagePath = "res://art/cards/Bessonica.png",
			Types = [CardType.Enchantment],
			Cost = [new ManaCost(1, ManaType.Light, ManaType.Darkness)],
			AbilityIds = ["ability_insomnia"],
		},
		new CardData
		{
			Id = "incineration",
			Name = "Испепеление",
			ImagePath = "res://art/cards/Ispepelenie.png",
			Types = [CardType.Spell],
			TargetsCreature = true,
			TargetsBuilding = true,
			Cost = [new ManaCost(0, ManaType.Fire, ManaType.Light)],
			CostFromTarget = t =>
			{
				int x = t.ManaValue();
				return x == 0 ? [] : [new ManaCost(2 * x, ManaType.Fire, ManaType.Light)];
			},
			AbilityIds = ["ability_incineration"],
		},
		new CardData
		{
			Id = "guardian_angel",
			Name = "Ангел хранитель",
			ImagePath = "res://art/cards/AngelGuard.png",
			Types = [CardType.Enchantment],
			Cost = [new ManaCost(2, ManaType.Light)],
			AbilityIds = ["ability_guardian_angel"],
		},
		new CardData
		{
			Id = "angel_guardian_avatar",
			Name = "Аватар ангела хранителя",
			ImagePath = "res://art/cards/AngelGuard.png",
			Attack = 0,
			Defense = 0,
			Health = 6,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Spirit, CardTag.Deity],
			Cost = [new ManaCost(2, ManaType.Light)],
			IsToken = true,
			InDraft = false,
			AbilityIds = ["ability_always_immobilized"],   // «Неподвижность» = не может нападать
		},
		new CardData
		{
			Id = "blur",
			Name = "Размытие",
			ImagePath = "res://art/cards/Razmitie.png",
			Types = [CardType.Spell],
			TargetsCreature = true,
			TargetsBuilding = true,
			Cost = [new ManaCost(0, ManaType.Water, ManaType.Darkness)],
			CostFromTarget = t =>
			{
				int x = t.ManaValue();
				return x == 0 ? [] : [new ManaCost(x, ManaType.Water, ManaType.Darkness)];
			},
			AbilityIds = ["ability_blur"],
		},
		new CardData
		{
			Id = "water_chorus",
			Name = "Хоровод нериад",
			ImagePath = "res://art/cards/Neriads.png",
			Attack = 0,
			Defense = 2,
			Health = 8,
			Block = 0,
			Types = [CardType.Creature],
			Cost = [new ManaCost(2, ManaType.Water)],
			Tags = [CardTag.Spirit, CardTag.Deity],
			AbilityIds = ["ability_water_chorus_bonus", "ability_water_chorus_shuffle"],
		},
		new CardData
		{
			Id = "snow_avalanche",
			Name = "Снежная лавина",
			ImagePath = "res://art/cards/Lavina.png",
			Types = [CardType.Spell],
			Cost = [new ManaCost(3, ManaType.Water)],
			TargetsLane = true,
			AbilityIds = ["ability_snow_avalanche"],
		},
		new CardData
		{
			Id = "icarus_wings",
			Name = "Крылья Икара",
			ImagePath = "res://art/cards/IkarWings.png",
			Types = [CardType.Equipment],
			LaborCost = 2,
			AbilityIds = ["ability_icarus_wings"],
		},
		new CardData
		{
			Id = "akame_blade",
			Name = "Бритва Оккаме",
			ImagePath = "res://art/cards/Britfa.png",
			Types = [CardType.Equipment],
			LaborCost = 2,
			AbilityIds = ["ability_akame_blade"],
		},
		// ───────── Люди ─────────
		new CardData
		{
			Id = "slaahin_punisher",
			Name = "Слаахин Непревзойдённый каратель",
			ImagePath = "res://art/cards/Slaahin.png",
			Attack = 6,
			Defense = 2,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior, CardTag.Soldier],
			Cost = [new ManaCost(4, ManaType.Gold)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(3, ManaType.Faith)] }],
			AbilityIds = ["ability_first_strike", AbilitiesData.RetreatId, "ability_invisibility"],
		},
		new CardData
		{
			Id = "cursed_hunter",
			Name = "Проклятый охотник",
			ImagePath = "res://art/cards/Izgoi.png",
			Attack = 1,
			Defense = 2,
			Health = 5,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			Cost = [new ManaCost(1, ManaType.Food)],
			AbilityIds = ["ability_flash", "ability_cursed_hunter_upgrade","ability_cursed_hunter_transform"],
		},
		new CardData
		{
			Id = "white_wolf_curse",
			Name = "Проклятие белого вожака",
			ImagePath = "res://art/cards/Proklyatie.png",
			Attack = 7,
			Defense = 4,
			Health = 10,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Beast],            
			InDraft = false,                              
			AbilityIds = ["ability_wolf_rampage", "ability_wolf_curse_transform"],
		},
		new CardData
		{
			Id = "flame_dancer",
			Name = "Пламенная танцовщица",
			ImagePath = "res://art/cards/Tancovshiza.png",
			Attack = 2,
			Defense = 2,
			Health = 4,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human],
			Cost = [new ManaCost(1, ManaTypeExtensions.AllTypes)],
			AbilityIds =
			[
				"ability_flame_dancer_aura",
				"ability_flame_dancer_discount",
				"ability_flame_dancer_buff",
			],
		},
		// ───────── Здания ─────────
		// Прочность здания — это Health (урон и гибель работают как у существ), дверь — Door.
		new CardData
		{
			Id = "outpost",
			Name = "Форпост",
			ImagePath = "res://art/cards/Stronghold.png",
			Health = 15,
			Door = 5,
			Types = [CardType.Building],
			LaborCost = 5,
			AbilityIds = ["ability_outpost"],
		},
		new CardData
		{
			Id = "shelter",
			Name = "Убежище",
			ImagePath = "res://art/cards/Haven.png",
			Health = 4,
			Door = 1,
			Types = [CardType.Building],
			LaborCost = 2,
			AbilityIds = ["ability_shelter"],
		},
		new CardData
		{
			Id = "vanishing_hut",
			Name = "Изба которой нет",
			ImagePath = "res://art/cards/Izba.png",
			Health = 10,
			Door = 3,
			Types = [CardType.Building],
			Cost = [new ManaCost(2, ManaType.Darkness)],
			AbilityIds = ["ability_hut_vanish"],
		},
		new CardData
		{
			Id = "peace_bath",
			Name = "Баня умиротворения",
			ImagePath = "res://art/cards/Banya.png",
			Health = 10,
			Door = 2,
			Types = [CardType.Building],
			Cost = [new ManaCost(2, ManaType.Grass)],
			AbilityIds = ["ability_bath_rules", "ability_bath_wash", "ability_bath_cleanse"],
		},
		new CardData
		{
			Id = "watch_post",
			Name = "Наблюдательный пост",
			ImagePath = "res://art/cards/Post.png",
			Health = 8,
			Door = 0,
			Types = [CardType.Building],
			LaborCost = 2,
			AbilityIds = ["ability_watch_post"],
		},

		// ───────── Герои ─────────
		// Характеристики в порядке, как на карте: атака, защита, здоровье, блок.
		new CardData
		{
			Id = "hero_vizier",
			Name = "Визирь",
			ImagePath = "res://art/cards/Vizir.png",
			Attack = 2,
			Defense = 3,
			Health = 6,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Priest],
			IsHero = true,
			Cost = [new ManaCost(6, ManaType.Gold)],
			AlternativeCosts = [new CostOption { Mana = [new ManaCost(4, ManaType.Faith)] }],
			AbilityIds = ["ability_vizier_guards", "ability_vizier_mass", "ability_vizier_turn_assassin", "ability_vizier_recruit"],
		},
		new CardData
		{
			Id = "hero_ramor",
			Name = "Рэмор",
			ImagePath = "res://art/cards/Remor.png",
			Attack = 5,
			Defense = 4,
			Health = 9,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Demon],
			IsHero = true,
			Cost = [new ManaCost(6, ManaType.Darkness)],
			AbilityIds = ["ability_ramor_dark", "ability_ramor_discard", "ability_ramor_move", "ability_flight"],
		},
		new CardData
		{
			Id = "hero_iznanka",
			Name = "Изнанка",
			ImagePath = "res://art/cards/Iznanka.png",
			Attack = 8,
			Defense = 4,
			Health = 8,
			Block = 0,
			Types = [CardType.Creature],
			Tags = [CardTag.Elemental],
			IsHero = true,
			Cost = [new ManaCost(6, ManaTypeExtensions.ElementalTypes)],
			AbilityIds = ["ability_iznanka_second_line", "ability_iznanka_no_defense", "ability_multi_target", "ability_speed"],
		},
		new CardData
		{
			Id = "hero_shikimaru",
			Name = "Шикимару",
			ImagePath = "res://art/cards/Shikamaru.png",
			Attack = 3,
			Defense = 3,
			Health = 8,
			Block = 2,
			Types = [CardType.Creature],
			Tags = [CardTag.Human, CardTag.Warrior],
			IsHero = true,
			Cost = [new ManaCost(3, ManaTypeExtensions.AllTypes)],
			AbilityIds = ["ability_shikimaru_draw", "ability_shikimaru_immobilize", "ability_laziness_1_any"],
		},
		new CardData
		{
			Id = "hero_baron",
			Name = "Барон Суббота",
			ImagePath = "res://art/cards/Baron.png",
			Attack = 0,
			Defense = 7,
			Health = 16,
			Block = 1,
			Types = [CardType.Creature],
			Tags = [CardTag.Loa],
			IsHero = true,
			Cost = [new ManaCost(6, ManaType.Darkness)],
			AbilityIds = ["ability_baron_draw", "ability_baron_destroy", "ability_baron_control", "ability_hexproof", "ability_sacrifice"],
		},
		// Карты оплаты: по одной на каждый основной тип маны (payment_fire и т.д.).
		// У них задан PaymentManaType, поэтому BuildDecks не берёт их в общий пул.
		.. ManaTypeExtensions.MainTypes.Select(PaymentCard),
	];

	// Словарь для быстрого поиска по Id. Строится один раз из списка All.
	private static readonly Dictionary<string, CardData> ById = All.ToDictionary(c => c.Id);

	public static CardData Get(string id) => ById[id];

	/// <summary>Карта оплаты для типа маны или null, если её нет (например, для веры).</summary>
	public static CardData FindPayment(ManaType type) => All.FirstOrDefault(c => c.PaymentManaType == type);
	
		
	private static CardData PaymentCard(ManaType type) => new()
	{
		Id = $"payment_{type.ToString().ToLowerInvariant()}",
		Name = $"Оплата: {type.ToRussian()}",
		ImagePath = YellowSquare,
		Types = [CardType.Payment],
		PaymentManaType = type,
		AbilityIds = [AbilitiesData.GainManaId(type)],
	};
}
