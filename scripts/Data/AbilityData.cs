using System;

namespace CardGame;

/// <summary>
/// Что знает способность, когда срабатывает.
/// Battle даёт доступ к действиям боя: нанести урон, повернуть существо.
/// </summary>
public sealed class AbilityContext
{
	/// <summary>Игрок, который разыграл или активировал карту.</summary>
	public required PlayerState Player { get; init; }

	/// <summary>Карта, у которой эта способность.</summary>
	public required Card Source { get; init; }

	/// <summary>Цель: существо, на которое разыграли карту или к которому она прикреплена. Может быть null.</summary>
	public Card Target { get; init; }

	/// <summary>Цель-линия (например, куда переместиться). Может быть null.</summary>
	public Lane TargetLane { get; init; }

	/// <summary>Сколько заплачено за карту с ценой X («Выпить любой ценой»).</summary>
	public int X { get; init; }

	public required TestBattle Battle { get; init; }
}

/// <summary>
/// Параметры выстрела. Создаётся через AbilitiesData.Shot(...).
/// Выстрел наносит урон цели и не получает урона в ответ; блок цели урон уменьшает.
/// </summary>
public sealed class ShotInfo
{
	public required int Damage { get; init; }

	/// <summary>На сколько линий можно выстрелить. 0 — только в существо на своей линии.</summary>
	public required int Distance { get; init; }

	/// <summary>Сколько всего выстрелов у существа. null — бесконечно.</summary>
	public int? Ammo { get; init; }

	/// <summary>Сколько урона стрелок получает сам после выстрела (Огненный Элементаль).</summary>
	public int SelfDamage { get; init; }

	/// <summary>
	/// Доплата за каждую линию сверх дистанции (Серый провидец). Пусто — дальше дистанции стрелять нельзя.
	/// </summary>
	public ManaCost[] ExtraCostPerLine { get; init; } = [];
}

/// <summary>Прибавка к характеристикам, которая зависит от обстановки (Фанатики и вера).</summary>
public readonly record struct StatBonus(int Attack, int Defense, int Block);

/// <summary>Что нужно выбрать игроку перед активацией способности.</summary>
public enum ActivationTarget
{
	None,

	/// <summary>Любая линия.</summary>
	AnyLane,

	/// <summary>Любое существо на поле, кроме героев.</summary>
	AnyNonHeroCreature,

	/// <summary>Существо на линии, соседней с линией карты-источника.</summary>
	AdjacentCreature,

	/// <summary>Вражеское существо в пределах дистанции выстрела.</summary>
	ShotTarget,

	/// <summary>Любое существо на поле.</summary>
	AnyCreature,

	/// <summary>Существо под вашим контролем.</summary>
	FriendlyCreature,
	
	/// <summary>Человек под вашим контролем.</summary>
	FriendlyHumanCreature,

	/// <summary>Существо внутри этого здания (Баня умиротворения).</summary>
	CreatureInThisBuilding,
}

/// <summary>
/// Описание одной способности: данные и, если есть, что она делает.
/// Все поля, кроме Id, Name и Description, необязательные: заполняется только нужное.
/// </summary>
public sealed class AbilityData
{
	/// <summary>Уникальный ключ, по которому карта ссылается на способность.</summary>
	public required string Id { get; init; }

	/// <summary>Название, которое видит игрок.</summary>
	public required string Name { get; init; }

	/// <summary>Текст способности в подробном окне карты.</summary>
	public required string Description { get; init; }

	/// <summary>
	/// Слова из Glossary, которые встречаются в способности.
	/// Их пояснения показываются справа от карты в окне подробностей.
	/// </summary>
	public string[] GlossaryTerms { get; init; } = [];

	// ───────── Срабатывают сами ─────────

	/// <summary>Срабатывает, когда карту разыграли.</summary>
	public Action<AbilityContext> OnPlayed { get; init; }

	/// <summary>При надевании снаряжения из руки или с поля.</summary>
	public Action<AbilityContext> OnEquipped { get; init; }

	/// <summary>
	/// Срабатывает в начале фазы трофеев. У чар и снаряжения — в трофеи владельца существа,
	/// к которому они прикреплены; у преимущества — в трофеи его владельца.
	/// </summary>
	public Action<AbilityContext> OnTrophyPhase { get; init; }

	// ───────── Постоянные свойства существа ─────────

	/// <summary>Прибавка к атаке существа, к которому прикреплена карта (снаряжение, чары).</summary>
	public int AttackBonus { get; init; }
	
	/// <summary>Прибавка к защите существа, к которому прикреплена карта (снаряжение, чары).</summary>
	public int DefenseBonus { get; init; }
	
	/// <summary>Полёт: нападает на 1 линию дальше, заблокировать могут только с линии цели.</summary>
	public bool Flight { get; init; }

	/// <summary>Скорость: нападает на 1 линию дальше, могут заблокировать и с линии, через которую проходит.</summary>
	public bool Speed { get; init; }

	/// <summary>Может нападать на несколько существ сразу, урон делится поровну (с округлением вниз).</summary>
	public bool MultiTarget { get; init; }

	/// <summary>Нападая, не получает урон от защиты цели.</summary>
	public bool IgnoresDefenseWhenAttacking { get; init; }

	/// <summary>Лень: чтобы напасть, нужно заплатить эту ману. Пусто — лени нет.</summary>
	public ManaCost[] LazinessCost { get; init; } = [];

	/// <summary>Можно взять случайную карту из подконтрольного сброса вместо добора из колоды.</summary>
	public bool DrawFromDiscard { get; init; }

	/// <summary>Первый удар: убил в схватке — не получил урона. Если первый удар у обоих, он не действует.</summary>
	public bool FirstStrike { get; init; }

	/// <summary>Миг: существо можно разыграть в любую фазу.</summary>
	public bool Flash { get; init; }

	/// <summary>После нанесения положительного урона в схватке, включая защиту.</summary>
	public Action<AbilityContext> OnDamageDealt { get; init; }
	
	/// <summary>Выстрел. null — у способности нет выстрела.</summary>
	public ShotInfo Shot { get; init; }

	/// <summary>Не может умереть: от смертельного урона остаётся с 1 здоровьем.</summary>
	public bool CantDie { get; init; }

	/// <summary>Нападение этого существа нельзя заблокировать.</summary>
	public bool Unblockable { get; init; }
	
	/// <summary>
	/// Проклятое снаряжение: пока надето, его нельзя снять с существа вручную.
	/// Смерть хоста, возврат в руку и другие внешние эффекты работают как обычно.
	/// </summary>
	public bool Cursed { get; init; }
	
	/// <summary>Порчеустойчивость: не может быть целью вражеских заклинаний, чар и способностей (кроме выстрела).</summary>
	public bool Hexproof { get; init; }

	/// <summary>Пробивной удар: если нападение заблокировали, излишек урона получает изначальная цель.</summary>
	public bool Piercing { get; init; }

	/// <summary>
	/// Условие розыгрыша карты из руки (Элементали из сброса: нужна хотя бы одна оплата нужной маны в сбросе).
	/// null — условия нет. Source — разыгрываемая карта, Player — кто разыгрывает.
	/// </summary>
	public Func<AbilityContext, bool> PlayCondition { get; init; }

	/// <summary>Кладбище: погибшие существа попадают на эту карту, а не в сброс.</summary>
	public bool CollectsDeadCreatures { get; init; }

	/// <summary>Голод: чтобы закончить фазу трофеев, нужно заплатить (здоровье, еда или изгнание из сброса).</summary>
	public bool Hunger { get; init; }

	/// <summary>Прибавка к характеристикам, пересчитывается каждый раз (Фанатики). null — нет.</summary>
	public Func<Card, StatBonus> DynamicBonus { get; init; }

	/// <summary>После стольких оплат трудом существо даёт 2 труда вместо 1 (Усердный). 0 — свойства нет.</summary>
	public int DoubleLaborAfter { get; init; }
	
	/// <summary>
	/// Существо всегда обездвижено.
	/// </summary>
	public bool AlwaysImmobilized { get; init; }
	
	/// <summary>
	/// Отступление: цель отходит на одну линию, затем проверяется дальность нападения.
	/// </summary>
	public bool Retreat { get; init; }
	
	/// <summary>
	/// Бессонница: в конце каждой фазы разворачивает существо, к которому прикреплена, если оно повёрнуто.
	/// Каждый такой разворот наносит существу урон (1, 2, 3…), счётчик сбрасывается в снабжение.
	/// </summary>
	public bool UntapsAtPhaseEnd { get; init; }

	/// <summary>
	/// Бдительность: существо не поворачивается, когда атакует существо или здание.
	/// </summary>
	public bool Vigilance { get; init; }
	/// <summary>
	/// В начале каждой фазы атаки существо автоматически атакует ближайшее существо
	/// в пределах дальности атаки (независимо от владельца), если может. Атаку нельзя отменить.
	/// </summary>
	public bool AutoAttacksNearestCreature { get; init; }
	
	/// <summary>
	/// Пока это существо под контролем игрока, его нейтральные заклинания и чары
	/// (стоимость только «любая» или бесплатные) считаются огненными.
	/// </summary>
	public bool NeutralSpellsAreFire { get; init; }
	
	/// <summary>
	/// Стоимость усиления при розыгрыше из руки. Пусто — усиления нет.
	/// Усиление — отдельный вариант оплаты поверх обычной цены.
	/// </summary>
	public ManaCost[] UpgradeCost { get; init; } = [];

	/// <summary>Если выбрано усиление — разыграть карту на вторую линию владельца.</summary>
	public bool UpgradePlaysOnSecondLine { get; init; }

	/// <summary>
	/// В кого трансформируется карта в начале соответствующей фазы. null — не трансформируется.
	/// </summary>
	public string TransformToId { get; init; }
	
	/// <summary>
	/// Способность создаёт новых существ (Легион, Крысиный выводок, Призыв стихии).
	/// «Хозяин кладбища» не позволяет активировать такие способности из чужого сброса и кладбища.
	/// </summary>
	public bool CreatesCreatures { get; init; }

	// ───────── Свойства зданий ─────────

	/// <summary>Форпост: существ выбранного типа можно разыгрывать прямо внутрь, здание платит 1 ману их цены.</summary>
	public bool PlayIntoForChosenTag { get; init; }

	/// <summary>Убежище: если внутри есть существо, ни здание, ни существ внутри нельзя атаковать, обстреливать и в него входить.</summary>
	public bool ProtectsWhenOccupied { get; init; }

	/// <summary>Баня: существа внутри не могут нападать.</summary>
	public bool NoAttackFromInside { get; init; }

	/// <summary>Баня: существо оппонента может войти, даже если внутри ваше существо.</summary>
	public bool AnyoneMayEnter { get; init; }

	/// <summary>Баня: здание нельзя разыграть на первую линию (ближнюю к руке) любого из игроков.</summary>
	public bool NotOnFirstLine { get; init; }

	/// <summary>Наблюдательный пост: прибавка к дистанции выстрела существ внутри.</summary>
	public int ShotDistanceBonusInside { get; init; }

	/// <summary>
	/// Способность здания может активировать любой игрок, у которого есть существо внутри
	/// (Баня: оппонент, вошедший в неё, тоже пользуется её способностями).
	/// </summary>
	public bool UsableByOccupants { get; init; }

	// ───────── Срабатывают по событию ─────────

	/// <summary>Это существо убило другое (в схватке или выстрелом). Target — убитый.</summary>
	public Action<AbilityContext> OnKill { get; init; }

	/// <summary>Это существо получило урон (больше нуля).</summary>
	public Action<AbilityContext> OnDamaged { get; init; }

	/// <summary>Существо попало на линию, где ещё не было (в том числе при розыгрыше). TargetLane — эта линия.</summary>
	public Action<AbilityContext> OnEnterNewLane { get; init; }

	/// <summary>Для чар: существо, к которому они прикреплены, развернулось. Target — это существо.</summary>
	public Action<AbilityContext> OnHostUntapped { get; init; }

	/// <summary>Владелец этого существа разыграл другую карту. Target — разыгранная карта.</summary>
	public Action<AbilityContext> OnOwnerPlayedCard { get; init; }

	/// <summary>Это существо объявило нападение на существо. Target — атакованное существо, TargetLane — линия атаки после отступления.</summary>
	public Action<AbilityContext> OnAttackDeclared { get; init; }

	/// <summary>Это существо напало на существо и схватка состоялась (Чумной монах). Target — атакованное существо, TargetLane — линия атаки после отступления.</summary>
	public Action<AbilityContext> OnAfterAttackFight { get; init; }
	
	// <summary>
	/// Это существо отступило (сработало Отступление).
	/// Target — само существо (host, если способность с чар).
	/// </summary>
	public Action<AbilityContext> OnRetreatTriggered { get; init; }

	/// <summary>
	/// Это существо атаковало, не повернувшись благодаря Бдительности.
	/// Target — само существо (host, если способность с чар).
	/// </summary>
	public Action<AbilityContext> OnVigilanceTriggered { get; init; }

	// ───────── Активируемая способность ─────────

	/// <summary>
	/// Активируемая способность: игрок сам нажимает кнопку в окне карты.
	/// null — способность не активируется.
	/// </summary>
	public Action<AbilityContext> OnActivated { get; init; }

	/// <summary>Сколько маны стоит активация.</summary>
	public ManaCost[] ActivationCost { get; init; } = [];

	/// <summary>Сколько труда стоит активация.</summary>
	public int ActivationLaborCost { get; init; }

	/// <summary>Сколько карт из своей руки нужно сбросить, чтобы активировать способность (Месса). Игрок выбирает их кликом.</summary>
	public int ActivationDiscardCost { get; init; }

	/// <summary>
	/// Срабатывает один раз в начале игры, если карта выбрана стартовым героем и выставлена на поле (Стражи Визиря).
	/// Source — герой, Player — его хозяин.
	/// </summary>
	public Action<AbilityContext> OnStartingHero { get; init; }

	/// <summary>При активации карта поворачивается, поэтому повёрнутую активировать нельзя.</summary>
	public bool ActivationTapsSelf { get; init; }

	/// <summary>Что выбрать перед активацией.</summary>
	public ActivationTarget ActivationTarget { get; init; }

	/// <summary>Дополнительное условие активации. null — условия нет.</summary>
	public Func<AbilityContext, bool> ActivationCondition { get; init; }

	/// <summary>
	/// Можно активировать, пока карта лежит в сбросе (если игрок контролирует сброс).
	/// Способности с CreatesCreatures из сброса активировать нельзя. Способность с поворотом можно
	/// использовать из сброса один раз за действие «Хозяина кладбища» (см. TestBattle._discardTapsUsed).
	/// </summary>
	public bool UsableFromDiscard { get; init; }

	/// <summary>Можно активировать из своего сброса всегда, без контроля над сбросами (Тень вечной ночи).</summary>
	public bool UsableFromOwnDiscard { get; init; }
}
