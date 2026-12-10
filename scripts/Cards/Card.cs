using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Одна карта на экране: в руке, на линии или в преимуществах. Корень сцены test_card.tscn.
/// Показывает только картинку и характеристики; подробности открывает CardDetails.
/// Перетаскивание (drag and drop) настраивает TestBattle, сама карта о нём не знает.
/// </summary>
public partial class Card : Control
{
	/// <summary>Обычный размер карты: в руке, в окнах драфта, сброса и преимуществ.</summary>
	public static readonly Vector2 NormalSize = new(70, 84);

	/// <summary>Повёрнутая карта шире: её высота по горизонтали плюс небольшой отступ.</summary>
	public const float TappedExtraWidth = 4f;

	/// <summary>
	/// Размер карты сейчас (неповёрнутой). На линии карта крупнее: её высота равна высоте линии
	/// (размер задаёт LaneCards), в остальных местах — NormalSize.
	/// </summary>
	public Vector2 BaseSize { get; private set; } = NormalSize;

	/// <summary>
	/// Поменять размер карты. Рамка Frame стоит по центру карты, поэтому меняем её отступы от центра
	/// (±половина ширины и высоты) и точку поворота (pivot) — центр рамки.
	/// Картинка внутри растягивается сама (size_flags_vertical = Expand), полоска характеристик остаётся той же высоты.
	/// </summary>
	public void SetBaseSize(Vector2 size)
	{
		if (BaseSize == size)
			return; // Ничего не изменилось: не трогаем узлы, иначе контейнер линии зря пересчитывался бы.

		BaseSize = size;
		ApplySize();
	}

	private void ApplySize()
	{
		CustomMinimumSize = IsTapped ? new Vector2(BaseSize.Y + TappedExtraWidth, BaseSize.Y) : BaseSize;
		if (_frame == null)
			return; // Карта ещё не в дереве сцены: _Ready вызовет ApplySize ещё раз.

		Vector2 half = BaseSize / 2;
		_frame.OffsetLeft = -half.X;
		_frame.OffsetTop = -half.Y;
		_frame.OffsetRight = half.X;
		_frame.OffsetBottom = half.Y;
		_frame.PivotOffset = half;
	}

	/// <summary>Срабатывает при клике левой кнопкой мыши по карте (без перетаскивания).</summary>
	[Signal]
	public delegate void ClickedEventHandler(Card card);

	/// <summary>Клик по значку прикреплённой карты (чары, снаряжение).</summary>
	[Signal]
	public delegate void AttachmentClickedEventHandler(Card attachment);

	/// <summary>Двойной клик: складывает или раскладывает стопку.</summary>
	[Signal]
	public delegate void DoubleClickedEventHandler(Card card);

	/// <summary>Клик правой кнопкой или зажатие (на телефоне): открыть подробности.</summary>
	[Signal]
	public delegate void RightClickedEventHandler(Card card);

	/// <summary>Клик по числу [N] на карте, на которой лежат карты (Кладбище): показать их.</summary>
	[Signal]
	public delegate void StoredCardsClickedEventHandler(Card card);

	public CardData Data { get; private set; }

	/// <summary>Номер карты в бою, одинаковый у обоих игроков в онлайне. 0 — карта не из боя (окна драфта, сброса).</summary>
	public int NetId { get; set; }

	/// <summary>Сколько держать палец (или кнопку мыши), чтобы это считалось зажатием.</summary>
	public const double LongPressSeconds = 0.5;
	public IReadOnlyList<AbilityData> Abilities { get; private set; } = [];
	public bool IsFaceDown { get; private set; }

	/// <summary>
	/// Чья это карта. Не Owner: это имя у Node уже занято (владелец в дереве сцены).
	/// Не путать и с хозяином линии: напавшее существо может перейти на вражескую линию и остаться своим.
	/// </summary>
	public PlayerState Player { get; set; }

	/// <summary>Здоровье в бою. В начале равно Data.Health, уменьшается от урона.</summary>
	public int CurrentHealth { get; private set; }

	public bool IsDead => CurrentHealth <= 0;

	public bool IsCreature => Data.Is(CardType.Creature);
	
	/// <summary>
	/// Карта — токен (не попадает в сброс, при смерти исчезает).
	/// Data.IsToken — токен по природе (крыса, из CardsData).
	/// _isTokenMarked — карта помечена как токен в рантайме (копии Легиона, элементали Элементалиста).
	/// </summary>
	public bool IsToken => Data.IsToken || _isTokenMarked;

	private bool _isTokenMarked;

	/// <summary>Пометить карту токеном в рантайме. Обратной операции нет: токен-карта исчезает при смерти.</summary>
	public void MarkAsToken() => _isTokenMarked = true;
	
	public bool IsBuilding => Data.Is(CardType.Building);

	// ───────── Здание ─────────

	/// <summary>Сколько прочности осталось у двери здания. 0 — дверь больше не держит урон.</summary>
	public int DoorLeft { get; private set; }

	/// <summary>Дверь восстанавливается в начале каждой фазы трофеев.</summary>
	public void RestoreDoor()
	{
		DoorLeft = Data.Door;
		Refresh();
	}

	/// <summary>
	/// Дверь принимает урон на себя: возвращает, сколько урона прошло дальше, к существу внутри.
	/// Пример: дверь 6, урон 5 → прошло 0, дверь 1; потом урон 3 → прошло 2, дверь 0.
	/// </summary>
	public int AbsorbByDoor(int damage)
	{
		int absorbed = Math.Min(DoorLeft, damage);
		DoorLeft -= absorbed;
		Refresh();
		return damage - absorbed;
	}

	/// <summary>Здание, внутри которого стоит это существо. null — существо не в здании.</summary>
	public Card InBuilding { get; private set; }
	
	/// <summary>Существо, к которому прикреплена эта карта (чары/снаряжение). null — не прикреплена.</summary>
	public Card HostCard { get; private set; }
	
	/// <summary>Для чар «Ангел хранитель»: аватар, созданный этими чарами. null — не Ангел.</summary>
	public Card GuardianAvatar { get; set; }

	/// <summary>Для аватара: чары «Ангел хранитель», создавшие его. null — не аватар.</summary>
	public Card LinkedEnchantment { get; set; }
	
	/// <summary>Существо внутри здания обведено серым (поверх обычной рамки цвета стороны).</summary>
	public void SetInBuilding(Card building)
	{
		InBuilding = building;
		if (_frameStyle != null)
		{
			_frameStyle.ShadowColor = new Color(0.6f, 0.6f, 0.6f);
			_frameStyle.ShadowSize = building != null ? 5 : 0;
		}
	}

	/// <summary>Тип существ, выбранный для здания (Форпост). null — не выбран.</summary>
	public CardTag? ChosenTag { get; set; }

	/// <summary>
	/// Порядковый номер (слот) карты на линии: карта стоит в клетке с этим номером (см. LaneCards).
	/// Номера на одной линии не повторяются. 0 — номера нет (карта не на линии или спрятана в стопке);
	/// сам номер 0 занят невидимой картой линии.
	/// </summary>
	public int LaneSlot { get; set; }

	/// <summary>Номер до объявления нападения: при отмене нападения карта вернётся на него.</summary>
	public int SlotBeforeAttack { get; set; }

	/// <summary>Копия карты из окна кладбища: из какого кладбища она (null — из обычного сброса).</summary>
	public Card SourceGraveyard { get; set; }

	/// <summary>Повёрнута ли карта. Повёрнутую нельзя повернуть снова.</summary>
	public bool IsTapped { get; private set; }

	/// <summary>
	/// Сколько труда уже вложено в карту: в розыгрыш, пока она в руке,
	/// или в активацию, пока она на поле. Сохраняется между фазами и ходами.
	/// </summary>
	public int LaborPaid { get; private set; }

	/// <summary>Чары и снаряжение, прикреплённые к этому существу.</summary>
	public IReadOnlyList<Card> Attachments => _attachments;

	/// <summary>Атака с учётом прикреплённых карт, постоянных, временных и «живых» бонусов.</summary>
	public int Attack => IsBlinded ? RawAttack / 2 : RawAttack;

	private int RawAttack => Data.Attack + BonusAttack + TempAttack + Dynamic.Attack
		+ _attachments.SelectMany(a => a.Abilities).Sum(a => a.AttackBonus);
	
	public int Defense => IsBlinded ? RawDefense / 2 : RawDefense;
	
	private int RawDefense => Data.Defense + BonusDefense + TempDefense + Dynamic.Defense
		+ _attachments.SelectMany(a => a.Abilities).Sum(a => a.DefenseBonus);

	public int Block => Data.Block + Dynamic.Block;

	/// <summary>Бонусы, которые зависят от обстановки (Фанатики: вера в накопителе). Считаются заново при каждом обращении.</summary>
	private StatBonus Dynamic => Abilities
		.Where(a => a.DynamicBonus != null)
		.Select(a => a.DynamicBonus(this))
		.Aggregate(new StatBonus(0, 0, 0), (sum, b) => new StatBonus(sum.Attack + b.Attack, sum.Defense + b.Defense, sum.Block + b.Block));

	/// <summary>Прибавка к атаке до конца хода (Теневая тварь, Серый провидец).</summary>
	public int TempAttack { get; private set; }
	public int TempDefense { get; private set; }

	public void AddTempBonus(int attack, int defense)
	{
		TempAttack += attack;
		TempDefense += defense;
		Refresh();
	}
	
	public void AddTempAttack(int amount) => AddTempBonus(amount, 0);

	public void ClearTempBonuses()
	{
		TempAttack = 0;
		TempDefense = 0;
		if (IsBlinded)
		{
			IsBlinded = false;
			BlindedBy = null;
		}
		if (_tempAbilities.Count > 0)
		{
			_tempAbilities.Clear();
			RebuildAbilities();
		}
		Refresh();
	}

	// Свои способности карты (из CardsData) и выданные «до конца хода» (Элементаль душного ветра).
	private List<AbilityData> _baseAbilities = [];
	private readonly List<AbilityData> _tempAbilities = [];

	/// <summary>Выдать способность до конца хода. Пропадёт в ClearTempBonuses (начало следующего хода).</summary>
	public void GrantUntilEndOfTurn(string abilityId)
	{
		AbilityData ability = AbilitiesData.Get(abilityId);
		if (Abilities.Contains(ability))
			return; // Уже есть — второй раз не добавляем.

		_tempAbilities.Add(ability);
		RebuildAbilities();
		Refresh();
	}

	/// <summary>Есть ли выданная «до конца хода» способность.</summary>
	public bool HasTempAbility(string abilityId) => _tempAbilities.Any(a => a.Id == abilityId);

	private void RebuildAbilities() => Abilities = [.. _baseAbilities, .. _tempAbilities];
	
	/// <summary>Снять все способности (Размытие на не-герое).</summary>
	public void StripAllAbilities()
	{
		_baseAbilities.Clear();
		_tempAbilities.Clear();
		RebuildAbilities();
		Refresh();
	}

	/// <summary>Снять конкретную способность по Id (Размытие на герое).</summary>
	public void StripAbility(string abilityId)
	{
		_baseAbilities.RemoveAll(a => a.Id == abilityId);
		_tempAbilities.RemoveAll(a => a.Id == abilityId);
		RebuildAbilities();
		Refresh();
	}

	/// <summary>Отравление: в трофеи владельца получает 1 урон.</summary>
	public bool IsPoisoned { get; private set; }

	public void SetPoisoned(bool poisoned)
	{
		IsPoisoned = poisoned;
		Refresh();
	}
	/// <summary>Ослепление до конца хода: теряет половину атаки и защиты, цель атак/выстрелов перенаправляется.</summary>
	public bool IsBlinded { get; private set; }

	/// <summary>Кто наложил Ослепление. Нужно для проверки «цель под контролем наложившего».</summary>
	public PlayerState BlindedBy { get; private set; }

	public void SetBlinded(PlayerState by)
	{
		IsBlinded = true;
		BlindedBy = by;
		Refresh();
	}

	public void ClearBlinded()
	{
		if (!IsBlinded) return;
		IsBlinded = false;
		BlindedBy = null;
		Refresh();
	}
	/// <summary>Сколько раз существо поворачивали, чтобы оплатить труд.</summary>
	public int LaborCount { get; set; }

	/// <summary>Чем заплатили за карту при розыгрыше (Теневая тварь проверяет, была ли тьма).</summary>
	public IReadOnlyList<ManaType> LastPaidMana { get; set; } = [];

	/// <summary>Перерисовать карту: например, когда изменилась вера и у Фанатиков поменялись характеристики.</summary>
	public void Redraw() => Refresh();

	/// <summary>Наибольшее здоровье: начальное плюс постоянный бонус. Лечение выше не поднимает.</summary>
	public int MaxHealth => Data.Health + BonusHealth;

	/// <summary>Постоянные бонусы «до конца матча» (чары Легиона).</summary>
	public int BonusAttack { get; private set; }
	public int BonusDefense { get; private set; }
	public int BonusHealth { get; private set; }

	public void AddBonus(int attack, int defense, int health)
	{
		BonusAttack += attack;
		BonusDefense += defense;
		BonusHealth += health;
		CurrentHealth += health;
		Refresh();
	}

	public void Heal(int amount)
	{
		CurrentHealth = Math.Min(MaxHealth, CurrentHealth + amount);
		Refresh();
	}

	/// <summary>
	/// Хозяин карты: в чей сброс она уйдёт. Player — кто её сейчас контролирует;
	/// обычно это один и тот же игрок, но контроль можно временно отнять (чары Легиона).
	/// </summary>
	public PlayerState OwnerPlayer { get; set; }

	/// <summary>Номер фазы, в которую карта вышла на поле (для «Гадства»).</summary>
	public int PlayedPhase { get; set; } = -1;
	
	/// <summary>
	/// Карта получена в руку и ждёт авто-розыгрыша в следующую фазу трофеев владельца.
	/// true → при входе в трофеи владельца разыграется сама (Падающая звезда).
	/// </summary>
	public bool AutoPlayTrophyPending { get; set; }
	
	/// <summary>
	/// Тип фазы, в начале которой произойдёт следующая трансформация.
	/// null — трансформация не запланирована.
	/// Устанавливается при розыгрыше и НЕ сбрасывается при трансформации,
	/// чтобы цикл «Охотник → Вожак → Охотник → …» шёл в одну и ту же фазу.
	/// </summary>
	public BattlePhase? TransformPhaseType { get; set; }
	
	/// <summary>Карты, лежащие «на» этой карте (Кладбище).</summary>
	public List<string> StoredCards { get; } = [];

	/// <summary>Скидка на цену этой карты в руке (Необыкновенное животное).</summary>
	public int CostDiscount { get; set; }

	// ───────── Стопка ─────────

	/// <summary>
	/// Игрок разложил стопку двойным кликом: эта карта не складывается сама,
	/// пока снова не дважды кликнуть.
	/// </summary>
	public bool NoStack { get; set; }

	/// <summary>Верхняя карта стопки, если эта карта спрятана в стопке. null — карта сама по себе или верхняя.</summary>
	public Card StackLeader { get; private set; }

	/// <summary>Остальные карты стопки (у верхней карты). Пусто — стопки нет.</summary>
	public List<Card> StackMembers { get; } = [];

	/// <summary>Верхняя карта и все спрятанные под ней.</summary>
	public IEnumerable<Card> WholeStack => StackMembers.Prepend(this);

	public void ClearStack()
	{
		StackLeader = null;
		StackMembers.Clear();
		Visible = true;
		Refresh();
	}

	public void AddToStack(Card member)
	{
		StackMembers.Add(member);
		member.StackLeader = this;
		member.Visible = false;
		Refresh();
	}

	public bool IsHero => Data.IsHero;
	
	/// <summary>Снаряжение проклятое: снять вручную нельзя (Крылья Икара, Бритва Акаме).</summary>
	public bool IsCursed => HasAny(a => a.Cursed);
	
	/// <summary>
	/// Суммарная стоимость карты в мане: Cost + LaborCost/2 (2 труда = 1 мана, с округлением вниз).
	/// Alt-цены не учитываются: важна «базовая» стоимость на карте.
	/// Используется заклинаниями с CostFromTarget (Испепеление, Размытие).
	/// </summary>
	public int ManaValue()
	{
		int value = Data.Cost.Sum(c => c.Amount);
		value += Data.LaborCost / 2;
		return value;
	}

	/// <summary>Кто обездвижил это существо. null — не обездвижено.</summary>
	public PlayerState ImmobilizedBy { get; private set; }
	/// <summary>
	/// Полёт с учётом прикреплённых карт (Крылья Икара).
	/// Сам HasAny смотрит только на собственные способности существа.
	/// </summary>
	public bool HasFlight =>
		Abilities.Any(a => a.Flight)
		|| _attachments.SelectMany(a => a.Abilities).Any(a => a.Flight);
	public bool IsImmobilized => ImmobilizedBy != null || HasAny(a => a.AlwaysImmobilized);
	
	/// <summary>Есть ли у карты способность, подходящая под условие. Например: card.HasAny(a => a.Flight).</summary>
	public bool HasAny(Func<AbilityData, bool> predicate) => Abilities.Any(predicate);
	
	/// <summary>
	/// Проверить способность и у самой карты, и у прикреплённых (чары/снаряжение).
	/// </summary>
	public bool HasAnyIncludingAttachments(Func<AbilityData, bool> predicate) =>
	Abilities.Any(predicate) || _attachments.SelectMany(a => a.Abilities).Any(predicate);

	/// <summary>Отступление есть (своё или от чар).</summary>
	public bool HasRetreat => HasAnyIncludingAttachments(a => a.Retreat);

	/// <summary>Бдительность есть (своя или от чар).</summary>
	public bool HasVigilance => HasAnyIncludingAttachments(a => a.Vigilance);
	public void SetImmobilized(PlayerState by)
	
	{
		ImmobilizedBy = by;
		Refresh();
	}

	/// <summary>
	/// Подготовка: кто разыграл это существо. Пока статус есть, существо не может поворачиваться и нападать.
	/// Снимается, как и обездвиживание, в начале снабжения этого игрока. null — статуса нет.
	/// </summary>
	public PlayerState PreparingBy { get; private set; }

	public bool IsPreparing => PreparingBy != null;

	public void SetPreparing(PlayerState by)
	{
		PreparingBy = by;
		Refresh();
	}

	/// <summary>Сколько ещё своих снабжений оглушённое существо пропустит, не разворачиваясь. 0 — не оглушено.</summary>
	public int StunTurns { get; private set; }

	public bool IsStunned => StunTurns > 0;

	public void SetStunTurns(int turns)
	{
		StunTurns = turns;
		Refresh();
	}

	/// <summary>Тип маны, выбранный для этой карты («Зависимость»). null — не выбран.</summary>
	public ManaType? ChosenMana { get; set; }

	/// <summary>Кто последним нанёс урон: если существо от этого погибло, это его убийца.</summary>
	public Card LastDamageSource { get; set; }

	/// <summary>Линии, на которых существо уже побывало (для «Фонарщика»).</summary>
	public HashSet<Lane> VisitedLanes { get; } = [];

	// Сколько выстрелов уже сделано по каждой способности-выстрелу.
	private readonly Dictionary<string, int> _shotsFired = new();

	/// <summary>Сколько выстрелов осталось. null — боезапас бесконечный.</summary>
	public int? AmmoLeft(AbilityData shot) =>
		shot.Shot.Ammo is { } ammo ? ammo - _shotsFired.GetValueOrDefault(shot.Id) : null;

	public void UseAmmo(string abilityId) => _shotsFired[abilityId] = _shotsFired.GetValueOrDefault(abilityId) + 1;

	private readonly List<Card> _attachments = [];

	private Control _frame;
	private Control _front;
	private Control _back;
	private TextureRect _image;
	private ColorRect _manaMark;
	private HBoxContainer _chips;
	private Label _laborLabel;
	private Label _typeLabel;
	private Label _badge;
	private Control _stats;
	private Label _attack;
	private Label _defense;
	private Label _health;
	private Label _block;

	private StyleBoxFlat _frameStyle;
	private Color _normalBorder;

	// Нажали на карту и ещё не начали тащить. Клик засчитываем при отпускании кнопки.
	private bool _pressed;

	public override void _Ready()
	{
		_frame = GetNode<Control>("Frame");
		_front = GetNode<Control>("Frame/Front");
		_back = GetNode<Control>("Frame/Back");
		_image = GetNode<TextureRect>("Frame/Front/Image");
		_manaMark = GetNode<ColorRect>("Frame/Front/Image/ManaMark");
		_chips = GetNode<HBoxContainer>("Frame/Front/Image/Chips");
		_laborLabel = GetNode<Label>("Frame/Front/Image/LaborLabel");
		_typeLabel = GetNode<Label>("Frame/Front/TypeLabel");
		_badge = GetNode<Label>("Frame/Front/Image/Badge");
		_stats = GetNode<Control>("Frame/Front/Stats");
		_attack = GetNode<Label>("Frame/Front/Stats/Attack");
		_defense = GetNode<Label>("Frame/Front/Stats/Defense");
		_health = GetNode<Label>("Frame/Front/Stats/Health");
		_block = GetNode<Label>("Frame/Front/Stats/Block");

		// Копия стиля рамки, чтобы подсветка одной карты не красила все.
		_frameStyle = (StyleBoxFlat)_frame.GetThemeStylebox("panel").Duplicate();
		_frame.AddThemeStyleboxOverride("panel", _frameStyle);
		_normalBorder = _frameStyle.BorderColor;
		SetInBuilding(InBuilding); // Если карта попала в здание раньше, чем в дерево сцены.

		ApplySize(); // Размер могли задать до _Ready (например, превью перетаскивания).
		UpdateView();
	}

	/// <summary>
	/// Заполняет карту по Id из CardsData, способности берутся из AbilitiesData.
	/// Можно вызывать и до, и после добавления карты в дерево сцены.
	/// </summary>
	public void Setup(string cardId)
	{
		Data = CardsData.Get(cardId);
		_baseAbilities = Data.AbilityIds.Select(AbilitiesData.Get).ToList();
		_tempAbilities.Clear();
		RebuildAbilities();
		CurrentHealth = Data.Health;
		DoorLeft = Data.Door;
		Refresh();
	}

	public bool HasAbility(string abilityId) => Data.AbilityIds.Contains(abilityId);

	/// <summary>true: видна только рубашка, false: лицевая сторона.</summary>
	public void SetFaceDown(bool faceDown)
	{
		IsFaceDown = faceDown;
		Refresh();
	}

	public void TakeDamage(int amount)
	{
		CurrentHealth = Math.Max(0, CurrentHealth - amount);
		Refresh();
	}

	/// <summary>
	/// Повернуть или развернуть карту.
	/// Контейнеры Godot (HBoxContainer и т.п.) сбрасывают поворот своих детей,
	/// поэтому поворачиваем не саму карту, а её внутреннюю рамку Frame.
	/// </summary>
	public void SetTapped(bool tapped)
	{
		IsTapped = tapped;
		ApplySize();
		Refresh();
	}

	public void AddLabor(int amount)
	{
		LaborPaid += amount;
		Refresh();
	}

	public void ResetLabor()
	{
		LaborPaid = 0;
		Refresh();
	}

	/// <summary>Прикрепить карту к этому существу. Узел прикреплённой карты убирается из дерева сцены.</summary>
	public void Attach(Card attachment)
	{
		attachment.GetParent()?.RemoveChild(attachment);
		_attachments.Add(attachment);
		attachment.HostCard = this;
		Refresh();
	}

	public void Detach(Card attachment)
	{
		_attachments.Remove(attachment);
		attachment.HostCard = null;
		Refresh();
	}

	/// <summary>Обычный цвет рамки. Им показываем, чьё существо, когда на линии стоят оба игрока.</summary>
	public void SetBaseBorder(Color color)
	{
		_normalBorder = color;
		_frameStyle.BorderColor = color;
	}

	/// <summary>Цвет рамки (нападает, атакован, защищает); null возвращает обычный.</summary>
	public void SetHighlight(Color? color)
	{
		_frameStyle.BorderColor = color ?? _normalBorder;
		_frameStyle.SetBorderWidthAll(color == null ? 2 : 4);
	}

	public override void _GuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
		{
			EmitSignal(SignalName.RightClicked, this);
			AcceptEvent();
			return;
		}

		if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
			return;

		// Клик по значку чар/снаряжения уже обработал сам значок (открыл прикреплённую карту).
		// Значок пропускает событие дальше (MouseFilter.Pass), поэтому здесь его нужно проигнорировать,
		// иначе следом откроется и подробное описание самого существа.
		if (IsOverChip())
		{
			_pressed = false;
			_longPressToken++;
			AcceptEvent();
			return;
		}

		// Клик по числу [N] (Кладбище): показать карты, которые лежат на этой карте.
		if (StoredCards.Count > 0 && IsOverBadge())
		{
			_pressed = false;
			_longPressToken++;
			if (mouse.Pressed)
				EmitSignal(SignalName.StoredCardsClicked, this);
			AcceptEvent();
			return;
		}

		if (mouse.Pressed && mouse.DoubleClick && DelayClicks)
		{
			// Второе нажатие двойного клика: отменяем отложенный одиночный клик.
			_clickToken++;
			_pressed = false;
			EmitSignal(SignalName.DoubleClicked, this);
		}
		else if (mouse.Pressed)
		{
			_pressed = true;
			WaitLongPress();
		}
		else if (_pressed && new Rect2(Vector2.Zero, Size).HasPoint(mouse.Position))
		{
			_pressed = false;
			_longPressToken++;
			if (DelayClicks)
				EmitClickLater();
			else
				EmitSignal(SignalName.Clicked, this);
		}

		AcceptEvent();
	}

	/// <summary>
	/// Курсор над одним из значков прикреплённых карт? Переводим позицию мыши в локальные
	/// координаты значка через его трансформацию: так проверка верна и у повёрнутой карты.
	/// </summary>
	private bool IsOverChip()
	{
		Vector2 mouse = GetGlobalMousePosition();
		return _chips.GetChildren().OfType<Control>().Any(chip =>
			chip.IsVisibleInTree()
			&& new Rect2(Vector2.Zero, chip.Size).HasPoint(chip.GetGlobalTransform().AffineInverse() * mouse));
	}

	/// <summary>Курсор над строкой значков внизу картинки (там число [N] у Кладбища)?</summary>
	private bool IsOverBadge() =>
		_badge.IsVisibleInTree()
		&& new Rect2(Vector2.Zero, _badge.Size).HasPoint(_badge.GetGlobalTransform().AffineInverse() * GetGlobalMousePosition());

	/// <summary>
	/// true — одиночный клик срабатывает с задержкой, чтобы успел прийти двойной (карты на поле).
	/// В окнах драфта и сброса двойной клик не нужен, там клик мгновенный.
	/// </summary>
	public bool DelayClicks { get; set; }

	// Номер последнего клика: если пришёл двойной клик, номер меняется и отложенный клик не срабатывает.
	private int _clickToken;

	private async void EmitClickLater()
	{
		int token = ++_clickToken;
		await ToSignal(GetTree().CreateTimer(DoubleClickSeconds), SceneTreeTimer.SignalName.Timeout);
		if (token == _clickToken && IsInstanceValid(this))
			EmitSignal(SignalName.Clicked, this);
	}

	private const double DoubleClickSeconds = 0.3;

	// Номер нажатия: отпустили или начали тащить — номер меняется, и зажатие не срабатывает.
	private int _longPressToken;

	// Палец держат на карте LongPressSeconds и не тащат — это зажатие (замена правой кнопки на телефоне).
	private async void WaitLongPress()
	{
		int token = ++_longPressToken;
		await ToSignal(GetTree().CreateTimer(LongPressSeconds), SceneTreeTimer.SignalName.Timeout);
		if (token != _longPressToken || !_pressed || !IsInstanceValid(this))
			return;

		_pressed = false; // Отпускание после зажатия — уже не клик.
		EmitSignal(SignalName.RightClicked, this);
	}

	public override void _Notification(int what)
	{
		// Карта ушла с линии (в руку, преимущества, окно оплаты) — снова обычного размера.
		// На линию она тоже попадает через это уведомление, но там размер сразу же задаст LaneCards.
		if (what == NotificationParented && GetParent() is not LaneCards)
			SetBaseSize(NormalSize);

		// Godot сообщает всем узлам о начале перетаскивания: это уже не клик.
		if (what == NotificationDragBegin)
		{
			_pressed = false;
			_longPressToken++;
		}

		// Карту удаляют. Прикреплённые карты не в дереве сцены, Godot сам их не удалит.
		if (what == NotificationPredelete)
		{
			foreach (Card attachment in _attachments)
			{
				if (IsInstanceValid(attachment) && !attachment.IsInsideTree())
					attachment.Free();
			}
		}
	}

	private void Refresh()
	{
		if (IsNodeReady())
			UpdateView();
	}

	private void UpdateView()
	{
		_front.Visible = !IsFaceDown;
		_back.Visible = IsFaceDown;
		_frame.RotationDegrees = IsTapped ? 90 : 0;

		if (Data == null)
			return;
		if (_frame != null)
			_frame.Visible = _visibilityForViewer;

		_image.Texture = GD.Load<Texture2D>(Data.ImagePath);

		// Характеристики есть только у существ. У карты оплаты в центре квадрат цвета маны,
		// у остальных внизу подписан тип.
		// У здания вместо четырёх характеристик две: прочность (зелёная, как здоровье) и дверь (серая, как блок).
		_stats.Visible = IsCreature || IsBuilding;
		_attack.Visible = !IsBuilding;
		_defense.Visible = !IsBuilding;
		_manaMark.Visible = Data.IsPayment;
		if (Data.PaymentManaType is { } manaType)
			_manaMark.Color = manaType.ToColor();
		_typeLabel.Visible = !IsCreature && !IsBuilding && !Data.IsPayment;
		_typeLabel.Text = string.Join(", ", Data.Types.Select(t => t.ToRussian()));

		_laborLabel.Visible = LaborPaid > 0;
		_laborLabel.Text = $"Труд {LaborPaid}";

		// Значок внизу картинки: герой и/или обездвиженное существо.
		var badges = new List<string>();
		if (IsBuilding)
			badges.Add("Здание");
		if (IsHero)
			badges.Add("Герой");
		if (IsImmobilized)
			badges.Add("Обезд.");
		if (IsPreparing)
			badges.Add("Подг.");
		if (IsStunned)
			badges.Add("Оглуш.");
		if (IsPoisoned)
			badges.Add("Отрав.");
		if (StackMembers.Count > 0)
			badges.Add($"×{StackMembers.Count + 1}");
		if (StoredCards.Count > 0)
			badges.Add($"[{StoredCards.Count}]");
		if (IsInvisible)
			badges.Add($"Невид.({InvisibleTurnsLeft})");
		_badge.Visible = badges.Count > 0;
		_badge.Text = string.Join(" ", badges);

		_attack.Text = Attack.ToString();
		_defense.Text = Defense.ToString();
		_health.Text = CurrentHealth.ToString();
		_block.Text = IsBuilding ? DoorLeft.ToString() : Block.ToString();

		UpdateChips();
	}
	// ───────── Невидимость ─────────

	public int InvisibleTurnsLeft { get; private set; }
	public bool IsInvisible => InvisibleTurnsLeft > 0;

	// Флаг видимости для текущего наблюдателя. По умолчанию карта видна всем.
	private bool _visibilityForViewer = true;

	public void SetInvisible(int turns)
	{
		InvisibleTurnsLeft = Math.Max(InvisibleTurnsLeft, turns);
		Refresh();
	}

	public void ClearInvisibility()
	{
		if (InvisibleTurnsLeft == 0) return;
		InvisibleTurnsLeft = 0;
		Refresh();
	}
	/// <summary>
	/// Счётчик смерти от эффектов (Крылья Икара): сколько ходов владельца осталось.
	/// null — счётчик неактивен.
	/// </summary>
	public int? TurnsToDeath { get; private set; }

	public void SetTurnsToDeath(int turns)
	{
		int current = TurnsToDeath ?? int.MaxValue;
		TurnsToDeath = Math.Min(current, turns);
		Refresh();
	}

	/// <summary>Уменьшить счётчик на 1. true — счётчик дошёл до 0, существо должно умереть.</summary>
	public bool TickTurnsToDeath()
	{
		if (TurnsToDeath is not { } t || t <= 0) return false;
		int next = t - 1;
		TurnsToDeath = next;
		Refresh();
		return next == 0;
	}
	public void DecrementInvisibleTurns()
	{
		if (InvisibleTurnsLeft <= 0) return;
		InvisibleTurnsLeft--;
		Refresh();
	}

	/// <summary>
	/// Показать или скрыть карту для наблюдателя.
	/// Скрываем через _frame.Visible, а не SelfModulate — так карта не рисуется совсем
	/// (как ZeroCard в LaneCards), но продолжает занимать слот в LaneCards.
	/// MouseFilter.Ignore — чтобы оппонент не мог ни кликнуть по ней, ни случайно перетащить.
	/// </summary>
	public void SetVisibilityForViewer(bool visible)
	{
		if (_visibilityForViewer == visible) return;
		_visibilityForViewer = visible;

		if (IsNodeReady() && _frame != null)
			_frame.Visible = visible;

		MouseFilter = visible ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
	}

	// Значки прикреплённых карт в углу картинки: первая буква типа, подсказка — название.
	private void UpdateChips()
	{
		foreach (Node chip in _chips.GetChildren())
		{
			_chips.RemoveChild(chip);
			chip.QueueFree();
		}

		foreach (Card attachment in _attachments)
		{
			var chip = new Button
			{
				Text = attachment.Data.Types.FirstOrDefault().ToRussian()[..1],
				TooltipText = attachment.Data.Name,
				CustomMinimumSize = new Vector2(16, 16),
				FocusMode = FocusModeEnum.None,
				// Pass: клик достаётся значку, а брошенная на значок карта «проваливается» к самой карте.
				MouseFilter = MouseFilterEnum.Pass,
			};
			chip.AddThemeFontSizeOverride("font_size", 9);
			chip.Pressed += () => EmitSignal(SignalName.AttachmentClicked, attachment);
			_chips.AddChild(chip);
		}
	}
}
