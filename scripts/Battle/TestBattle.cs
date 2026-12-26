using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Тестовый бой двух игроков за одним экраном (по очереди).
/// Игрок 1 внизу, Игрок 2 вверху. Корень сцены test_battle.tscn.
///
/// Класс большой, поэтому разбит на несколько файлов (partial class):
///   TestBattle.cs           — поле, розыгрыш, нападение, оплата, фазы, экран;
///   TestBattle.Draft.cs     — начало игры: драфт героев и карт;
///   TestBattle.Abilities.cs — действия для способностей, активация, победа.
/// </summary>
public partial class TestBattle : Control
{
	private const int StartingHandSize = 7;

	private static readonly Color AttackerColor = new(0.95f, 0.15f, 0.15f);
	private static readonly Color TargetColor = new(1f, 0.6f, 0.1f);
	private static readonly Color DefenderColor = new(0.3f, 0.6f, 1f);
	private static readonly Color BottomPlayerColor = new(0.3f, 0.85f, 0.4f);
	private static readonly Color TopPlayerColor = new(0.9f, 0.3f, 0.3f);
	private static readonly Color SelectedColor = new(1f, 0.85f, 0.2f);

	/// <summary>Сцена карты (test_card.tscn). Назначена в инспекторе.</summary>
	[Export]
	public PackedScene CardScene { get; set; }

	private PlayerState _bottomPlayer;
	private PlayerState _topPlayer;

	/// <summary>Чей сейчас ход (не фаза!). Меняется только после фазы трофеев.</summary>
	private PlayerState _currentPlayer;
	private BattlePhase _phase;

	private readonly List<Attack> _attacks = [];
	
	private readonly HashSet<Card> _avatarSyncInProgress = [];
	
	/// <summary>Идёт оплата (мана, труд). null — никто ничего не оплачивает.</summary>
	private PendingPayment _pending;

	/// <summary>Карта, которую сейчас тащат: её оригинал полупрозрачный.</summary>
	private Card _draggedCard;

	/// <summary>Какой сброс (или кладбище) открыт в окне. null — окно закрыто или в нём колода.</summary>
	private DiscardPile _viewedPile;

	/// <summary>Слой поверх линий, на котором рисуются стрелки нападения и защиты.</summary>
	private ArrowLayer _arrowLayer;

	/// <summary>Линии, где в этом ходу умирали существа (для Енота грабителя).</summary>
	private readonly HashSet<Lane> _deathLanesThisTurn = [];
	
	/// <summary>Сколько существ умерло в этом ходу (для «Печи пламенеющих сердец»).</summary>
	private int _creaturesDiedThisTurn;

	/// <summary>Игрок отвечает на вопрос в окне выбора (как оплатить, кого изгнать).</summary>
	private bool _waitingForChoice;

	/// <summary>Сквозной номер фазы с начала игры: так видно, какая фаза была «прошлой».</summary>
	private int _phaseCounter;

	private CardDetails _cardDetails;
	private DiscardView _discardView;
	private Label _turnLabel;
	private Label _hintLabel;
	private Button _nextPhaseButton;
	private Control _paymentPrompt;
	private Label _paymentText;
	private Container _paymentSlot;
	private Button _paymentCancelButton;
	private Button _paymentDoneButton;
	private ChoiceView _choiceView;
	private AdvantagesMenu _advantagesMenu;

	private PlayerState OtherPlayer => _currentPlayer == _bottomPlayer ? _topPlayer : _bottomPlayer;

	/// <summary>Кто действует в текущей фазе: в диверсии и защите это соперник.</summary>
	private PlayerState ActingPlayer =>
		_phase is BattlePhase.Diversion or BattlePhase.Defense ? OtherPlayer : _currentPlayer;

	private IEnumerable<PlayerState> Players => [_bottomPlayer, _topPlayer];
	private IEnumerable<Lane> AllLanes => Players.SelectMany(p => p.Lanes);
	private IEnumerable<Card> AllCreatures => AllLanes.SelectMany(l => l.Creatures);

	/// <summary>Пока идёт выбор цели, оплата или игра окончена, остальные действия заблокированы.</summary>
	private bool IsBusy => _pending != null || _targeting != null || _gameEnded || _waitingForChoice;

	public override void _Ready()
	{
		// _bottomPlayer и _topPlayer — это «Игрок 1» и «Игрок 2» по правилам (ряды 2–3 и 0–1).
		// На экране свой игрок всегда внизу: у Игрока 2 в онлайне узлы «Player…» и «Enemy…» меняются местами.
		bool flip = GameSession.Online && GameSession.LocalPlayerIndex == 1;
		string first = flip ? "Enemy" : "Player";
		string second = flip ? "Player" : "Enemy";

		// Окно преимуществ нужно до CreatePlayer: в нём лежат ряды карт преимуществ.
		_advantagesMenu = GetNode<AdvantagesMenu>("AdvantagesMenu");

		_bottomPlayer = CreatePlayer("Игрок 1", first);
		_topPlayer = CreatePlayer("Игрок 2", second);
		_localPlayer = GameSession.Online ? (flip ? _topPlayer : _bottomPlayer) : null;

		// Ряды по правилам сверху вниз (0..3). Соседние линии отличаются номером ряда на 1,
		// поэтому линии 1 и 2 (центр поля) — соседние линии разных игроков.
		_topPlayer.Lanes.Add(new Lane(_topPlayer, 1, GetNode<PanelContainer>($"Lanes/{second}Lane1")));
		_topPlayer.Lanes.Add(new Lane(_topPlayer, 0, GetNode<PanelContainer>($"Lanes/{second}Lane2")));
		_bottomPlayer.Lanes.Add(new Lane(_bottomPlayer, 2, GetNode<PanelContainer>($"Lanes/{first}Lane1")));
		_bottomPlayer.Lanes.Add(new Lane(_bottomPlayer, 3, GetNode<PanelContainer>($"Lanes/{first}Lane2")));

		// Drag and drop: линия сама по себе не умеет принимать карты,
		// поэтому «пересылаем» проверку и сброс карты в методы боя.
		foreach (Lane lane in AllLanes)
		{
			lane.Panel.SetDragForwarding(
				new Callable(),
				Callable.From((Vector2 _, Variant data) => CanDrop(data.Obj as Card, lane, null)),
				Callable.From((Vector2 _, Variant data) => UiDrop(data.Obj as Card, lane, null)));
			// Клик по пустому месту линии нужен, когда способность просит выбрать линию.
			lane.Panel.GuiInput += @event => UiLaneInput(lane, @event);
		}

		_cardDetails = GetNode<CardDetails>("CardDetails");
		_discardView = GetNode<DiscardView>("DiscardView");
		_turnLabel = GetNode<Label>("TurnLabel");
		_hintLabel = GetNode<Label>("HintLabel");
		_nextPhaseButton = GetNode<Button>("NextPhaseButton");
		_paymentPrompt = GetNode<Control>("PaymentPrompt");
		_paymentText = GetNode<Label>("PaymentPrompt/Row/Column/Text");
		_paymentSlot = GetNode<Container>("PaymentPrompt/Row/Slot");
		_paymentCancelButton = GetNode<Button>("PaymentPrompt/Row/Column/Buttons/CancelButton");
		_paymentDoneButton = GetNode<Button>("PaymentPrompt/Row/Column/Buttons/DoneButton");
		_choiceView = GetNode<ChoiceView>("ChoiceView");

		// Кнопки и клики игрока не меняют бой напрямую, а отправляют команду (Ui… → Send).
		// Так в онлайне одно и то же действие выполняется у обоих игроков. Подробнее в TestBattle.Network.cs.
		foreach (PlayerState player in Players)
		{
			player.Hand.SortChildren += () =>
			{
				foreach (Card card in player.Hand.GetChildren().OfType<Card>())
					card.LayoutMotion(true);
			};
			player.DeckButton.Pressed += () => UiDeckPressed(player);
			player.DeckButton.GuiInput += @event => OnDeckGuiInput(player, @event);
			player.DiscardButton.Pressed += () => OnDiscardPressed(player);
			player.ManaPool.ManaPressed += type => UiManaPressed(player, type);

			// Клик по надписи «Преимущества (N)» открывает окно преимуществ этого игрока.
			// Это только просмотр, бой не меняется — поэтому без команды.
			player.AdvantagesTitle.GuiInput += @event =>
			{
				if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
					_advantagesMenu.Open(player);
			};

			// Развёрнутая рука сворачивается от клика мимо неё, но не когда кликают по открытому окну.
			player.HandView.CanCollapseOnOutsideClick = () => !AnyWindowOpen();
		}

		// Нажали «Активировать» в подробностях карты: окно преимуществ закрываем, чтобы оно
		// не закрывало поле (способности часто просят выбрать цель на линии).
		_cardDetails.ActivateRequested += (_, _) => _advantagesMenu.Close();

		_nextPhaseButton.Pressed += UiNextPhase;
		_paymentCancelButton.Pressed += UiCancelPayment;
		_paymentDoneButton.Pressed += UiPaymentDone;
		_discardView.CardClicked += OnViewedCardClicked;
		_discardView.TakeRandomRequested += UiTakeRandom;
		_cardDetails.ActivateRequested += UiActivate;
		_cardDetails.UnequipRequested += UiUnequip;
		ReadyAbilitiesUi();
		ReadyArrows();

		_currentPlayer = _bottomPlayer;
		_phase = BattlePhase.Supply;
		RefreshView();

		// Сначала драфт, бой начнётся, когда он закончится. В онлайне — когда оба игрока загрузили бой.
		ReadyNetwork();
	}

	private PlayerState CreatePlayer(string name, string nodePrefix) => new(
		name,
		GetNode<HandView>($"{nodePrefix}Hand"),
		_advantagesMenu.CardsRow(nodePrefix),
		GetNode<Label>($"{nodePrefix}Advantages/Title"),
		GetNode<Button>($"{nodePrefix}Deck"),
		GetNode<Button>($"{nodePrefix}Discard"),
		GetNode<ManaPoolView>($"{nodePrefix}ManaPool"));

	/// <summary>Цвет рамки по стороне экрана: свои карты зелёные, чужие красные (в тестовой битве — Игрок 1 зелёный).</summary>
	private Color ColorFor(PlayerState player) =>
		player == (_localPlayer ?? _bottomPlayer) ? BottomPlayerColor : TopPlayerColor;

	// ───────────── Колоды и карты ─────────────

	/// <summary>
	/// Сколько карт оплаты нужно колоде: по каждому типу маны половина
	/// от суммарной стоимости, с округлением вверх. Труд в расчёт не входит.
	/// </summary>
	private static List<string> PaymentCardsFor(IEnumerable<string> deck)
	{
		List<ManaCost> costs = deck.SelectMany(id => CardsData.Get(id).Cost).ToList();

		// 1. Сначала части цены без выбора: «1 еда», «2 огня».
		var fixedNeed = new Dictionary<ManaType, int>();
		foreach (ManaCost cost in costs.Where(c => c.Types.Length == 1))
			fixedNeed[cost.Types[0]] = fixedNeed.GetValueOrDefault(cost.Types[0]) + cost.Amount;

		// 2. Части с выбором («еда или золото») считаем за тот тип,
		//    который нужнее всего колоде. При равенстве — первый в списке.
		var totalNeed = new Dictionary<ManaType, int>(fixedNeed);
		foreach (ManaCost cost in costs.Where(c => c.Types.Length > 1))
		{
			ManaType main = cost.Types.MaxBy(t => fixedNeed.GetValueOrDefault(t));
			totalNeed[main] = totalNeed.GetValueOrDefault(main) + cost.Amount;
		}

		// 3. Половина с округлением вверх: (need + 1) / 2 в целых числах.
		var result = new List<string>();
		foreach ((ManaType type, int need) in totalNeed)
		{
			CardData payment = CardsData.FindPayment(type);
			if (payment == null)
				continue;

			for (int i = 0; i < (need + 1) / 2; i++)
				result.Add(payment.Id);
		}

		return result;
	}

	/// <summary>Берёт случайную карту из колоды игрока и кладёт её в руку.</summary>
	private void DrawCard(PlayerState player, int replaceSlot = -1)
	{
		if (player.Deck.Count == 0)
			return;

		int index = PickIndexByPaymentStack(player);	
		string cardId = player.Deck[index];
		player.Deck.RemoveAt(index);
		
		// Обновляем счётчик по факту вытянутой карты.
		bool isPayment = CardsData.Get(cardId).IsPayment;
		player.PaymentStack += isPayment ? 1 : -1;
		
		Card created = CreateCard(cardId, player, player.Hand);
		if (replaceSlot >= 0)
			player.Hand.MoveChild(created, replaceSlot);
		AnimateDraw(created, replaceSlot >= 0 ? new Vector2(-60, player.HandView.GetGlobalRect().GetCenter().Y)
			: Point(player.DeckButton), replaceSlot >= 0 ? 0.1 : 0);
		if (created.Data.AutoPlayInNextTrophyPhase)
			created.AutoPlayTrophyPending = true;
	}
	
	/// <summary>
	/// Выбрать индекс карты по правилу СтекОплат:
	///  • PaymentStack ≤ 0  → обязательно оплата;
	///  • PaymentStack ≥ 4  → обязательно НЕ оплата;
	///  • иначе             → случайная карта.
	/// Если подходящих карт в колоде нет — fallback на любую случайную.
	/// Счётчик обновляется в DrawCard по факту того, что реально вытянули.
	/// </summary>
	private int PickIndexByPaymentStack(PlayerState player)
	{
		bool needPayment = player.PaymentStack <= 0;
		bool needNonPayment = player.PaymentStack >= 4;

		if (!needPayment && !needNonPayment)
			return _rng.Next(player.Deck.Count);

		var candidates = new List<int>();
		for (int i = 0; i < player.Deck.Count; i++)
		{
			bool isPayment = CardsData.Get(player.Deck[i]).IsPayment;
			if ((needPayment && isPayment) || (needNonPayment && !isPayment))
				candidates.Add(i);
		}

		// Нет подходящих — вынужденный fallback, но счётчик всё равно обновится в DrawCard.
		return candidates.Count > 0
			? candidates[_rng.Next(candidates.Count)]
			: _rng.Next(player.Deck.Count);
	}
	
	/// <summary>Создаёт карту боя: со всеми подписками на клики и перетаскивание.</summary>
	private Card CreateCard(string cardId, PlayerState player, Node parent)
	{
		var card = CardScene.Instantiate<Card>();
		card.Setup(cardId);
		RegisterCard(card); // Номер карты, одинаковый у обоих игроков (для команд по сети).
		card.Clicked += UiCardClicked;
		card.DoubleClicked += UiCardDoubleClicked;
		card.RightClicked += UiCardLongPressed;
		card.DelayClicks = true;
		card.AttachmentClicked += attachment => _cardDetails.Open(attachment, null, CanUnequip(attachment));
		card.StoredCardsClicked += ShowGraveyard;
		card.SetDragForwarding(
			Callable.From((Vector2 _) => StartDrag(card)),
			Callable.From((Vector2 _, Variant data) => CanDrop(data.Obj as Card, LaneOf(card), card)),
			Callable.From((Vector2 _, Variant data) => UiDrop(data.Obj as Card, LaneOf(card), card)));
		card.Player = player;
		card.OwnerPlayer = player;
		parent.AddChild(card);
		// Рамка цвета стороны: так видно, чья карта, даже на чужой линии.
		card.SetBaseBorder(ColorFor(player));
		return card;
	}

	private void OnDeckPressed(PlayerState player)
	{
		if (!CanDraw(player) || player.Deck.Count == 0)
			return;

		DrawCard(player);
		player.HasDrawnThisTurn = true;
		RefreshView();
	}

	/// <summary>Брать можно раз за свой ход, в любой из своих фаз.</summary>
	private bool CanDraw(PlayerState player) =>
		!IsBusy
		&& player == _currentPlayer
		&& player == ActingPlayer
		&& !player.HasDrawnThisTurn;

	// Посмотреть колоду: правый клик мышью или зажатие (на телефоне). Левый клик по-прежнему берёт карту.
	// GuiInput приходит и выключенной кнопке, поэтому смотреть можно, даже когда брать нельзя.
	private void OnDeckGuiInput(PlayerState player, InputEvent @event)
	{
		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true })
		{
			ShowDeck(player);
			return;
		}

		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse)
		{
			if (mouse.Pressed)
				WaitDeckLongPress(player);
			else
				_deckPressToken++; // Отпустили раньше — это обычный клик.
		}
	}

	// Номер нажатия на колоду: если кнопку отпустили, номер меняется и зажатие не срабатывает.
	private int _deckPressToken;

	// Зажали колоду на LongPressSeconds — показываем её, а сам клик (добор) отменяем.
	private async void WaitDeckLongPress(PlayerState player)
	{
		int token = ++_deckPressToken;
		await ToSignal(GetTree().CreateTimer(Card.LongPressSeconds), SceneTreeTimer.SignalName.Timeout);
		if (token != _deckPressToken)
			return;

		_suppressDeckPress = true;
		ShowDeck(player);
	}

	// Сработало зажатие: следующее «нажатие» кнопки колоды — это отпускание после зажатия, не добор.
	private bool _suppressDeckPress;

	private void ShowDeck(PlayerState player)
	{
		// Только владельцу, иначе соперник увидит чужую колоду. В тестовой битве — тому, кто сейчас действует.
		PlayerState viewer = _localPlayer ?? ActingPlayer;
		if (player != viewer || player.Deck.Count == 0)
			return;

		_viewedPile = null;
		_discardView.Open($"Колода: {player.Name}", SortForView(player.Deck), CardScene, player);
	}

	/// <summary>
	/// Порядок для просмотра: по типу карты (как в CardType), затем по id.
	/// Id сравниваются «по-человечески»: card_2 раньше card_10.
	/// </summary>
	private static IEnumerable<string> SortForView(IEnumerable<string> ids) =>
		ids.OrderBy(id => CardsData.Get(id).Types.FirstOrDefault())
			.ThenBy(id => id.TrimEnd("0123456789".ToCharArray()), StringComparer.Ordinal)
			.ThenBy(id => int.TryParse(id[id.TrimEnd("0123456789".ToCharArray()).Length..], out int n) ? n : 0);

	private void OnDiscardPressed(PlayerState player) => ShowPile(new DiscardPile(player, null));

	/// <summary>
	/// Клик по карте — действие в игре? (выбор цели, отмена активации, сброс или жертва в оплату, труд).
	/// Если нет, клик просто открывает подробности карты.
	/// </summary>
	private bool IsGameClick(Card card)
	{
		if (_targeting != null)
			return true;
		if (_pending == null)
			return false;

		return (!_pending.FromHand && card == _pending.Card)
			|| CanSelectForDiscard(card)
			|| CanSelectForSacrifice(card)
			|| CanPayLabor(card);
	}

	/// <summary>Кто сейчас «отвечает» кликами: выбирает цель или платит.</summary>
	private PlayerState ClickingPlayer => _targeting?.Player ?? _pending?.Player;

	/// <summary>Выполнить игровой клик по карте (у обоих игроков, по команде).</summary>
	private void ExecuteCardClick(Card card)
	{
		// Идёт выбор цели способности: клик выбирает цель или (по самой карте) отменяет.
		if (_targeting != null)
		{
			OnTargetClicked(card);
			return;
		}

		if (_pending == null)
			return;

		// Активацию отменяют повторным кликом по той же карте.
		if (!_pending.FromHand && card == _pending.Card)
			CancelPayment();
		// Клик по карте в руке выбирает её для сброса, по своему существу — жертва (цена X) или труд.
		else if (CanSelectForDiscard(card))
			ToggleDiscardSelection(card);
		else if (CanSelectForSacrifice(card))
			ToggleSacrificeSelection(card);
		else if (CanPayLabor(card))
			PayLabor(card);
	}

	/// <summary>Подробности карты. Кнопки способностей — только тому, кто сейчас может их нажать.</summary>
	private void ShowDetails(Card card)
	{
		// Рубашку соперника открыть нельзя, иначе он увидит чужие карты.
		if (card.IsFaceDown)
			return;
		// Невидимое чужое существо нельзя рассмотреть.
		PlayerState viewer = _localPlayer ?? ActingPlayer;
		if (card.IsInvisible && card.Player != viewer)
			return;

		_cardDetails.Open(card, IsLocal(ActingPlayer) ? ActivatableAbilities(card) : null, CanUnequip(card));
		
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// Esc отменяет выбор цели или оплату способности.
		if (!@event.IsActionPressed("ui_cancel"))
			return;

		bool canCancel = _targeting != null || _pending is { FromHand: false };
		if (!canCancel || !IsLocal(ClickingPlayer))
			return;

		Send(BattleCommand.Of("cancel"));
		GetViewport().SetInputAsHandled();
	}

	/// <summary>Отмена выбора цели или оплаты способности (у обоих игроков, по команде).</summary>
	private void ExecuteCancel()
	{
		if (_targeting != null)
			CancelTargeting();
		else if (_pending is { FromHand: false })
			CancelPayment();
	}

	// ───────────── Drag and drop ─────────────

	// Вызывается Godot, когда игрок начал тащить карту.
	// Вернуть пустой Variant значит «эту карту тащить нельзя».
	private Variant StartDrag(Card card)
	{
		// Тащить может только тот, кто сидит за этим экраном и сейчас действует.
		if (!IsLocal(ActingPlayer) || !CanDrag(card))
			return default;

		// Превью рисуется от курсора вправо-вниз. Сдвигаем его,
		// чтобы курсор оказался в центре карты.
		// Превью того же размера, что и карта (на линии карты крупнее, в руке — обычные).
		var preview = CardScene.Instantiate<Card>();
		preview.Setup(card.Data.Id);
		preview.Modulate = new Color(1, 1, 1, 0.85f);
		preview.Position = -card.BaseSize / 2;
		var holder = new Control();
		holder.AddChild(preview);
		// Размер — после AddChild: попав к новому родителю, карта сама сбрасывает размер на обычный.
		preview.SetBaseSize(card.BaseSize);
		card.SetDragPreview(holder);

		_draggedCard = card;
		card.Modulate = new Color(1, 1, 1, 0.4f);

		// Карту начали разыгрывать из руки — рука сворачивается, чтобы не закрывать линии.
		if (card.GetParent() == ActingPlayer.Hand)
			ActingPlayer.HandView.Collapse();
		return Variant.From(card);
	}

	public override void _Notification(int what)
	{
		// Перетаскивание закончилось (картой куда-то попали или отпустили мимо).
		if (what == NotificationDragEnd && _draggedCard != null)
		{
			DragFeedback(null, null, null);
			if (IsInstanceValid(_draggedCard))
				_draggedCard.Modulate = Colors.White;
			_draggedCard = null;
		}
	}

	// Сам корень сцены — это «поле»: сюда падает карта, брошенная мимо линий и рук.
	public override bool _CanDropData(Vector2 atPosition, Variant data) => CanDrop(data.Obj as Card, null, null);

	public override void _DropData(Vector2 atPosition, Variant data) => Drop(data.Obj as Card, null, null);

	private bool CanDrag(Card card)
	{
		if (IsBusy)
			return false;

		PlayerState acting = ActingPlayer;
		// Существ и здания — только в снабжение, если у них нет «Мига».
		if (card.GetParent() == acting.Hand)
			return !(card.IsCreature || card.IsBuilding) || _phase == BattlePhase.Supply || card.HasAny(a => a.Flash);

		Lane lane = LaneOf(card);
		if (lane == null)
			return false;

		// Выпавшее снаряжение берёт любое существо действующего игрока на этой линии.
		if (card.Data.Is(CardType.Equipment))
			return lane.Creatures.Any(c => c.Player == acting);

		// Своё существо может стоять и на чужой линии, поэтому смотрим на хозяина карты.
		if (!card.IsCreature || card.Player != acting)
			return false;

		return _phase switch
		{
			BattlePhase.Attack => CanStartAttack(card),
			// Защищать может только существо, на которое не напали и которое ещё не защищает.
			BattlePhase.Defense => !_attacks.Any(a => a.TargetCard == card || a.Defenders.Contains(card)),
			_ => false,
		};
	}

	/// <summary>
	/// Обездвиженное и повёрнутое не нападают. Каждое существо нападает один раз,
	/// кроме существ с «Много целей»: они добавляют цели, пока нападают только на существ.
	/// </summary>
	private bool CanStartAttack(Card card)
	{
		// Обездвиженное и готовящееся (только что разыгранное) не нападают.
		if (card.IsImmobilized || card.IsPreparing)
			return false;

		List<Attack> own = _attacks.Where(a => a.Attacker == card).ToList();
		if (own.Count == 0)
			return !card.IsTapped;

		return card.HasAny(a => a.MultiTarget) && own.All(a => a.TargetCard != null);
	}

	/// <summary>
	/// Можно ли бросить карту сюда. lane — линия под курсором (null — пустое поле),
	/// target — карта под курсором (null — не на карту).
	/// </summary>
	private bool CanDrop(Card dragged, Lane lane, Card target)
	{
		if (_draggedCard != null && dragged == _draggedCard) DragFeedback(dragged, lane, target);
		if (dragged == null || dragged == target)
			return false;

		// Карты в руках и преимуществах не цели.
		if (target != null && lane == null)
			return false;

		// Целью бывает существо или здание. Бросок на выпавшее снаряжение считаем броском на линию.
		if (target is { IsCreature: false, IsBuilding: false })
			target = null;

		if (dragged.GetParent() == ActingPlayer.Hand)
			return CanPlayFromHand(dragged, lane, target);

		if (dragged.Data.Is(CardType.Equipment))
			return target is { IsCreature: true } && target.Player == ActingPlayer && LaneOf(target) == LaneOf(dragged);

		return _phase switch
		{
			BattlePhase.Attack => CanAttack(dragged, lane, target),
			BattlePhase.Defense => target is { IsCreature: true } && FindDefendableAttack(dragged, target) != null,
			_ => false,
		};
	}

	/// <summary>Куда можно разыграть карту — зависит от её типа.</summary>
	private bool CanPlayFromHand(Card card, Lane lane, Card target)
	{
		CardData data = card.Data;
		PlayerState player = ActingPlayer;
		Card creature = target is { IsCreature: true } ? target : null;

		// Особые условия (элементали из сброса: нужна карта оплаты своей стихии в сбросе).
		if (!MeetsPlayConditions(card, player))
			return false;

		// Порчеустойчивое вражеское существо нельзя выбрать целью заклинания или чар.
		// Тогда считаем, что под курсором его нет, и проверяем бросок дальше.
		if (!CanBeTargetedBy(creature, player))
			creature = null;

		if (data.Is(CardType.Creature))
		{
			// Легион можно бросить на любое существо: тогда он разыгрывается как чары.
			if (data.EnchantmentFormId != null && creature != null)
				return true;

			return lane == player.NearestLane
				|| (player.CanPlayOnSecondLine && lane == player.SecondLane)
				|| (data.UpgradeCost.Length > 0 && data.UpgradePlaysOnSecondLine && lane == player.SecondLane)
				|| (data.FreeAfterDeathThisTurn && lane != null && _deathLanesThisTurn.Contains(lane))
				|| CanPlayInto(card, player, target); // Форпост: прямо внутрь здания на любой линии.
		}
		if (data.Is(CardType.Building))
			return lane != null && !(data.AbilityIds.Any(id => AbilitiesData.Get(id).NotOnFirstLine) && IsFirstLine(lane));
		if (data.Is(CardType.Enchantment))
			return creature != null;
		if (data.Is(CardType.Equipment))
			return lane == player.NearestLane; // На пустое место линии или на существо на ней.
		if (data.Is(CardType.Spell) && (data.TargetsCreature || data.TargetsBuilding || data.TargetsLane))
		{
			if (data.TargetsCreature && creature != null) return true;
			if (data.TargetsBuilding && target is { IsBuilding: true }) return true;
			if (data.TargetsLane && lane != null) return true;
			return false;
		}

		// Оплата, преимущество, заклинание без цели — в любое место поля.
		return true;
	}

	private void Drop(Card dragged, Lane lane, Card target)
	{
		ShowHint("");
		if (target is { IsCreature: false, IsBuilding: false })
			target = null;

		if (dragged.GetParent() == ActingPlayer.Hand)
			StartPlay(dragged, lane, target);
		else if (dragged.Data.Is(CardType.Equipment))
			Equip(dragged, target);
		else if (_phase == BattlePhase.Attack)
			StartAttack(dragged, lane, target);
		else if (_phase == BattlePhase.Defense)
			DeclareDefense(dragged, target);

		RefreshView();
	}

	// ───────────── Нападение и защита ─────────────

	/// <summary>
	/// Нападать можно на соседнюю линию (даже свою: так существо выходит вперёд)
	/// или на вражеское существо на своей или соседней линии.
	/// С полётом или скоростью — на 1 линию дальше, с обоими сразу — на 2 линии дальше.
	/// </summary>
	private bool CanAttack(Card attacker, Lane lane, Card target)
	{
		if (lane == null)
			return false;

		int range = AttackRange(attacker);
		int distance = Math.Abs(LaneOf(attacker).Row - lane.Row);

		// Существо с «Много целей» добирает цели: только существа, каждое один раз.
		bool alreadyAttacking = _attacks.Any(a => a.Attacker == attacker);
		if (alreadyAttacking && (target is not { IsCreature: true } || _attacks.Any(a => a.Attacker == attacker && a.TargetCard == target)))
			return false;

		// Бросили существо на его же здание — это тоже выход на эту линию.
		if (target != null && target == attacker.InBuilding)
			target = null;

		// Нападение на линию — это перемещение. Из здания так выходят: на свою линию (ту, где стоит здание)
		// или в пределах дальности атаки. Выйти можно и из Бани, хотя нападать из неё нельзя.
		if (target == null)
			return distance <= range && (distance > 0 || attacker.InBuilding != null);

		// Из Бани нападать на существ и здания нельзя.
		if (distance > range || attacker.InBuilding?.HasAny(a => a.NoAttackFromInside) == true)
			return false;

		// Здание: разрушить (атака) или войти (перемещение).
		if (target.IsBuilding)
			return CanAttackBuilding(attacker, target) || CanEnter(attacker, target);

		return target.Player == OtherPlayer && !IsProtected(target);
	}

	/// <summary>Дальность нападения: 1, +1 за полёт, +1 за скорость. bool в int: true → 1, false → 0.</summary>
	private static int AttackRange(Card attacker) =>
		1 + (attacker.HasFlight ? 1 : 0) + (attacker.HasAny(a => a.Speed) ? 1 : 0);

	/// <summary>
	/// Объявить нападение. Стопка нападает целиком: каждая её карта, которая может, нападает на ту же цель.
	/// Если у существа «Лень», сначала нужно заплатить (за каждую карту стопки).
	/// </summary>
	/// <summary>
	/// async: если существо бросили на здание, которое можно и разрушить, и занять, игрок выбирает.
	/// </summary>
	private async void StartAttack(Card attacker, Lane lane, Card target)
	{
		// Существо бросили на здание, в котором оно стоит: выход из здания на эту линию.
		if (target != null && target == attacker.InBuilding)
			target = null;

		Card enterTarget = null;
		if (target is { IsBuilding: true })
		{
			bool canDestroy = CanAttackBuilding(attacker, target);
			bool canEnter = CanEnter(attacker, target);
			bool enter = canEnter;
			if (canDestroy && canEnter)
			{
				_waitingForChoice = true;
				try
				{
					enter = await ChooseAsync(attacker.Player, $"«{target.Data.Name}»: что сделать?",
						["Разрушить (атака)", "Войти (перемещение)"]) == 1;
				}
				finally
				{
					_waitingForChoice = false;
				}
			}

			if (enter)
			{
				// Вход — перемещение, а не атака: цель-существа нет, как у нападения на линию.
				enterTarget = target;
				target = null;
			}
		}

		Card checkTarget = enterTarget ?? target;
		List<Card> attackers = StackOf(attacker)
			.Where(c => CanStartAttack(c) && CanAttack(c, lane, checkTarget) && (enterTarget == null || CanEnter(c, enterTarget)))
			.ToList();

		ManaCost[] laziness = attacker.Abilities.SelectMany(a => a.LazinessCost).ToArray();
		bool firstAttack = !_attacks.Any(a => a.Attacker == attacker);

		if (laziness.Length > 0 && firstAttack)
		{
			ManaCost[] total = attackers.SelectMany(_ => laziness).ToArray();
			StartPayment(attacker, attacker.Player, total, 0, fromHand: false,
				onComplete: () => attackers.ForEach(c => DeclareAttack(c, lane, target, enterTarget)));
			RefreshView();
			return;
		}

		attackers.ForEach(c => DeclareAttack(c, lane, target, enterTarget));
		RefreshView();
	}

	private void DeclareAttack(Card attacker, Lane lane, Card target, Card enterTarget = null, bool fromAutoAttack = false	)
	{
		bool blindRedirected = false;
		
		// Ослепление: цель под контролем наложившего → на случайную другую.
		if (attacker.IsBlinded && attacker.BlindedBy != null
			&& target != null && target.Player == attacker.BlindedBy)
		{
			Card redirected = PickBlindRedirectTarget(attacker, target, attacker.BlindedBy, AttackRange(attacker));
			if (redirected != null)
			{
				target = redirected;
				lane = LaneOf(target);
				blindRedirected = true;
			}
		}
		target = ResolveTargetRedirect(target, attacker.Player);
		bool firstAttack = !_attacks.Any(a => a.Attacker == attacker);
		var attack = new Attack(attacker, target, lane, LaneOf(attacker))
		{
			EnterTarget = enterTarget,
			FromAutoAttack = fromAutoAttack,
			CannotCancel = blindRedirected,
		};
		_attacks.Add(attack);

		// Нападающий занимает на своей линии номер поближе к цели, чтобы стрелки не перекрывались.
		if (firstAttack)
			TakeAttackSlot(attack);

		// Нападение на существо или здание поворачивает нападающего.
		if (target == null)
			return;
		
		attacker.ClearInvisibility();
		
		if (attacker.HasVigilance && !attacker.IsTapped)
		{
			attack.TappedAttacker = false;
			FireVigilanceTriggered(attacker);
		}
		else
		{
			attack.TappedAttacker = !attacker.IsTapped;
			attacker.SetTapped(true);
		}
			
		if (!target.IsCreature)
			return;

		foreach (AbilityData ability in attacker.Abilities)
			ability.OnAttackDeclared?.Invoke(Context(attacker, attacker.Player, target));
	}

	/// <summary>
	/// Защита. Блокировать одно нападение могут несколько существ: они встают в очередь (Defenders).
	/// Стопка защитников раздаётся по нападениям стопки нападающих: каждый берёт то нападение,
	/// у которого сейчас меньше всего защитников.
	/// </summary>
	private void DeclareDefense(Card defender, Card attackerCard)
	{
		foreach (Card member in StackOf(defender).ToList())
		{
			Attack attack = FindDefendableAttack(member, attackerCard);
			if (attack == null)
				break;
			attack.Defenders.Add(member);
			member.ClearInvisibility();
		}
	}

	/// <summary>Отменить нападение (клик по красной стрелке). Вся стопка отменяет нападение на ту же цель.</summary>
	private void CancelAttack(Card attacker, int targetNetId, int laneRow)
	{
		if (_phase != BattlePhase.Attack || IsBusy || attacker.Player != ActingPlayer)
			return;

		foreach (Card member in StackOf(attacker).ToList())
		{
			foreach (Attack attack in _attacks.Where(a => !a.FromAutoAttack && !a.CannotCancel
				&& a.Attacker == member && a.TargetLane.Row == laneRow
				&& ((a.TargetCard ?? a.EnterTarget)?.NetId ?? -1) == targetNetId).ToList())
			{
				_attacks.Remove(attack);
				if (attack.TappedAttacker)
					member.SetTapped(false);
			}

			if (!_attacks.Any(a => a.Attacker == member))
				ReturnToSlotBeforeAttack(member);
		}
	}

	/// <summary>Отменить защиту (клик по стрелке к защитнику).</summary>
	private void CancelDefense(Card defender)
	{
		if (_phase != BattlePhase.Defense || IsBusy || defender.Player != ActingPlayer)
			return;

		foreach (Attack attack in _attacks)
			attack.Defenders.Remove(defender);
	}

	/// <summary>
	/// Какое нападение этого нападающего может перехватить защитник. null — никакое.
	/// Обычно защищать можно, если цель нападения или сам нападающий стоят на линии защитника.
	/// Полёт: только с линии цели. Скорость: ещё и с линии, через которую нападающий проходит.
	/// Из подходящих берём нападение, у которого меньше всего защитников.
	/// </summary>
	private Attack FindDefendableAttack(Card defender, Card attackerCard)
	{
		Lane defenderLane = LaneOf(defender);

		return _attacks.Where(attack =>
		{
			if (!StackOf(attackerCard).Contains(attack.Attacker) || attack.Defenders.Contains(defender))
				return false;

			if (attack.Attacker.HasAny(a => a.Unblockable))
				return false;

			if (attack.Attacker.HasFlight)
				return defenderLane == attack.TargetLane;

			bool canBlock = defenderLane == attack.TargetLane || defenderLane == attack.OriginLane;

			// Скорость: ещё и с любой линии строго между линией нападающего и линией цели.
			int low = Math.Min(attack.OriginLane.Row, attack.TargetLane.Row);
			int high = Math.Max(attack.OriginLane.Row, attack.TargetLane.Row);
			if (attack.Attacker.HasAny(a => a.Speed))
				canBlock |= defenderLane.Row > low && defenderLane.Row < high;

			return canBlock;
		})
		.OrderBy(a => a.Defenders.Count) // OrderBy устойчивый: при равенстве остаётся порядок объявления.
		.FirstOrDefault();
	}

	/// <summary>
	/// Весь урон существам идёт через этот метод: здесь запоминается, кто ударил
	/// (чтобы знать убийцу), и срабатывают свойства «когда получает урон».
	/// </summary>
	private void ApplyDamage(Card target, int amount, Card source)
	{
		if (amount <= 0)
			return;

		target.LastDamageSource = source;
		target.TakeDamage(amount);

		foreach (AbilityData ability in target.Abilities)
			ability.OnDamaged?.Invoke(Context(target, target.Player, source));
	}

	/// <summary>
	/// Поставить карту на линию: при розыгрыше, перемещении, отступлении.
	/// Если существо здесь ещё не было, срабатывают свойства «новая линия» (Фонарщик).
	/// </summary>
	private void PlaceOnLane(Card card, Lane lane, Card creator = null)
	{
		// Ушло на другую линию — значит, вышло из здания.
		if (card.InBuilding != null && LaneOf(card) != lane)
		{
			card.SetInBuilding(null);
			UpdateBuildingOwners();
		}

		Lane oldLane = LaneOf(card);
		if (oldLane != lane && _combat == null)
		{
			if (creator != null && creator.IsInsideTree() && creator.VisibleToViewer)
				card.Depart((creator.StackLeader ?? creator).VisualCenter);
			else if (oldLane != null)
				card.Depart((card.StackLeader ?? card).VisualCenter);
			else if (card.HandOrigin is { } origin)
				card.Depart(origin);
		}
		card.HandOrigin = null;
		if (card.GetParent() == null)
			lane.Cards.AddChild(card);
		else if (oldLane != lane)
			card.Reparent(lane.Cards, keepGlobalTransform: false);

		// Перешла на другую линию: встаёт на свой прежний номер, остальные сдвигаются вправо
		// (карта как бы «спускается» прямо вниз). Пришла не с линии (из руки) — встаёт в конец.
		if (oldLane != lane)
			InsertAtSlot(lane, card, oldLane != null ? card.LaneSlot : int.MaxValue);

		if (!card.IsCreature) return;
		if (card.VisitedLanes.Add(lane))
		{
			foreach (AbilityData ability in card.Abilities)
				ability.OnEnterNewLane?.Invoke(Context(card, card.Player, null, lane));
		}
		// Ангел хранитель: аватар и хост всегда на одной линии.
		if (_avatarSyncInProgress.Add(card))
		{
			try
			{
				if (card.IsCreature)
				{
					foreach (Card att in card.Attachments)
					{
						if (att.GuardianAvatar is { } av && IsInstanceValid(av) && !av.IsDead && LaneOf(av) != lane)
							PlaceOnLane(av, lane);
					}
				}
				if (card.LinkedEnchantment is { } ench && IsInstanceValid(ench)
					&& ench.HostCard is { } h && IsInstanceValid(h) && !h.IsDead && LaneOf(h) != lane)
				{
					PlaceOnLane(h, lane);
				}
			}
			finally
			{
				_avatarSyncInProgress.Remove(card);
			}
		}
	}

	/// <summary>Блок уменьшает урон, но не ниже нуля.</summary>
	private static int AfterBlock(int damage, Card card) => Math.Max(0, damage - card.Block);

	/// <summary>Отойти на 1 линию назад, к своей руке. Если сзади линии нет — не выходит.</summary>
	private bool TryRetreat(Card creature)
	{
		int backRow = LaneOf(creature).Row + (creature.Player == _bottomPlayer ? 1 : -1);
		Lane back = AllLanes.FirstOrDefault(l => l.Row == backRow);
		if (back == null)
			return false;

		RecordRetreat(creature, back);
		PlaceOnLane(creature, back);
		return true;
	}

	/// <summary>
	/// Убирает погибших существ. Чары с них уходят в сброс,
	/// снаряжение выпадает на линию, где стояло существо.
	/// Разрушенные здания (прочность 0) уходят в сброс, существа из них остаются на линии.
	/// В конце проверяем, остались ли у игроков герои на поле.
	/// </summary>
	private void CleanupDead()
	{
		
		foreach (Card building in AllBuildings.Where(b => b.IsDead).ToList())
		{
			foreach (Card occupant in Occupants(building).ToList())
				occupant.SetInBuilding(null);
			SendToDiscard(building);
		}

		// «Не может умереть»: от смертельного урона остаётся с 1 здоровьем.
		foreach (Card undying in AllCreatures.Where(c => c.IsDead && c.HasAny(a => a.CantDie)))
			undying.Heal(1);

		// ToList: снимаем копию, потому что в цикле убираем карты с линий.
		foreach (Card creature in AllCreatures.Where(c => c.IsDead).ToList())
		{
			// Аватар умер — вернуть Ангела хранителя в колоду.
			if (creature.LinkedEnchantment is { } ench && IsInstanceValid(ench))
			{
				creature.LinkedEnchantment = null;
				ReturnGuardianAngelToDeck(ench);
			}
			Lane lane = LaneOf(creature);
			foreach (Card attachment in creature.Attachments.ToList())
			{
				creature.Detach(attachment);
				if (attachment.Data.Is(CardType.Equipment))
					lane.Cards.AddChild(attachment);
				else
					SendToDiscard(attachment);
			}

			// Кто нанёс последний урон, тот и убил: срабатывает его «когда убивает».
			if (creature.LastDamageSource is { IsCreature: true } killer && killer != creature)
			{
				foreach (AbilityData ability in killer.Abilities)
					ability.OnKill?.Invoke(Context(killer, killer.Player, creature));
			}

			_deathLanesThisTurn.Add(lane);
			_creaturesDiedThisTurn++;
			
			// Кладбище хозяина существа забирает его себе вместо сброса. Чужое кладбище не трогает.
			Card graveyard = FindGraveyard(creature.OwnerPlayer ?? creature.Player);
			if (graveyard != null && !creature.IsToken)
			{
				AnimateDeath(creature, graveyard);
				graveyard.StoredCards.Add(creature.Data.DiscardAsId ?? creature.Data.Id);
				creature.GetParent()?.RemoveChild(creature);
				creature.QueueFree();
				graveyard.Heal(0); // Обновить отметку [N] на карте.
			}
			else
			{
				SendToDiscard(creature);
			}
		}

		UpdateBuildingOwners();
		CheckHeroDefeat();
	}

	/// <summary>
	/// Заклинание может убить существо посреди атаки или защиты.
	/// Нападения погибших и на погибших отменяются, погибший защитник просто перестаёт защищать.
	/// </summary>
	private void ForgetDeadInAttacks()
	{
		_attacks.RemoveAll(a => a.Attacker.IsDead || a.TargetCard is { IsDead: true });
		foreach (Attack attack in _attacks)
		{
			attack.Defenders.RemoveAll(d => d.IsDead);
			// Здание, в которое шли, разрушено — остаётся обычное нападение на линию.
			if (attack.EnterTarget is { IsDead: true })
				attack.EnterTarget = null;
		}
	}
	/// <summary>
	/// Атака ещё имеет смысл: нападающий жив, не обездвижен, цель в радиусе.
	/// Auto-атаки (вожак) пропускают проверку.
	/// </summary>
	private bool IsAttackStillValid(Attack attack)
	{
		Card attacker = attack.Attacker;
		if (!IsInstanceValid(attacker) || attacker.IsDead) return false;
		if (attack.FromAutoAttack) return true;
		if (attacker.IsImmobilized || attacker.IsPreparing) return false;

		Lane attackerLane = LaneOf(attacker);
		if (attackerLane == null) return false;

		if (attack.TargetCard is { IsCreature: true } target)
		{
			if (!IsInstanceValid(target) || target.IsDead) return false;
			Lane targetLane = LaneOf(target);
			if (targetLane == null) return false;
			if (Math.Abs(attackerLane.Row - targetLane.Row) > AttackRange(attacker)) return false;
		}
		else if (attack.TargetCard == null && attack.EnterTarget == null)
		{
			int d = Math.Abs(attackerLane.Row - attack.TargetLane.Row);
			if (d > AttackRange(attacker) || (d == 0 && attacker.InBuilding == null)) return false;
		}

		return true;
	}

	/// <summary>Убрать атаки карты, которые больше не валидны (телепорт, обездвиживание и т.п.).</summary>
	private void CancelInvalidAttacks(Card movedCard)
	{
		List<Attack> toRemove = _attacks
			.Where(a => a.Attacker == movedCard && !IsAttackStillValid(a))
			.ToList();
		if (toRemove.Count == 0) return;

		foreach (Attack attack in toRemove)
			_attacks.Remove(attack);

		if (!_attacks.Any(a => a.Attacker == movedCard))
		{
			if (IsInstanceValid(movedCard) && !movedCard.IsDead
				&& movedCard.IsTapped && toRemove.Any(a => a.TappedAttacker))
				movedCard.SetTapped(false);
			ReturnToSlotBeforeAttack(movedCard);
		}
	}
	// ───────────── Розыгрыш ─────────────

	/// <summary>
	/// Розыгрыш из руки. async: иногда нужно спросить игрока (кого изгнать для скидки Зомби,
	/// каким способом платить), и метод ждёт ответа через await.
	/// </summary>
	private async void StartPlay(Card card, Lane lane, Card target)
	{
		PlayerState player = ActingPlayer;
		CardData data = card.Data;

		// Цена X: отдельный режим оплаты с кнопкой «Готово».
		if (data.XCost)
		{
			StartXPayment(card, player, x => ResolvePlay(card, player, lane, target, x));
			return;
		}

		_waitingForChoice = true;
		try
		{
			// Легион: брошен на существо — можно разыграть как чары (отдельная карта «Легион (чары)»).
			// Порчеустойчивое вражеское существо чарами не выбрать — тогда только как существо.
			if (data.EnchantmentFormId != null && target is { IsCreature: true } && CanBeTargetedBy(target, player))
			{
				bool asCreature = lane == player.NearestLane || (player.CanPlayOnSecondLine && lane == player.SecondLane);
				bool asEnchantment = !asCreature
					|| await ChooseAsync(player, $"Как разыграть «{data.Name}»?", ["Как существо", "Как чары"]) == 1;
				if (asEnchantment)
				{
					card = SwapCard(card, data.EnchantmentFormId);
					data = card.Data;
				}
			}

			// Скидка Зомби: изгнать до N существ из своего сброса, каждое −1 к цене.
			List<string> exiled = [];
			List<string> creaturesInDiscard = player.Discard.Where(id => CardsData.Get(id).Is(CardType.Creature)).ToList();
			if (data.ExileDiscountMax > 0 && creaturesInDiscard.Count > 0)
			{
				int max = Math.Min(data.ExileDiscountMax, creaturesInDiscard.Count);
				exiled = await PickAsync(player, $"изгнать до {max} существ из сброса (−1 к цене за каждое)",
					creaturesInDiscard, 0, max);
			}

			// Форпост: существо разыгрывают прямо внутрь — здание платит 1 ману его цены.
			int buildingDiscount = CanPlayInto(card, player, target) ? 1 : 0;
			
			// CostFromTarget: цена считается из цели. Если у существа есть привязки — спросить, что затронуть.
			Card effectiveTarget = target;
			if (data.CostFromTarget != null && target != null && target.Attachments.Count > 0)
			{
				var labels = new List<string> { $"Само: {target.Data.Name}" };
				labels.AddRange(target.Attachments.Select(a => $"Привязка: {a.Data.Name}"));

				int pick = await ChooseAsync(player,
					$"«{data.Name}»: что затронуть? (стоимость привязки даст другую цену)", labels);
				if (pick > 0)
					effectiveTarget = target.Attachments[pick - 1];
			}

			ManaCost[] costOverride = data.CostFromTarget?.Invoke(effectiveTarget);
			
			// Игрок бросил на вторую линию, но права играть туда у него нет (Изнанка не активна) —
			// значит, это возможно только через усиление, и платить нужно усиленную цену.
			bool needsUpgrade = lane == player.SecondLane
				&& !player.CanPlayOnSecondLine
				&& data.UpgradeCost.Length > 0
				&& data.UpgradePlaysOnSecondLine;
			
			// Скидка от Пламенной танцовщицы: только для заклинаний и чар.
			int fireDiscount = 0;
			bool isSpellOrEnch = data.Is(CardType.Spell) || data.Is(CardType.Enchantment);
			if (isSpellOrEnch && player.NextSpellFireDiscount > 0)
			{
				fireDiscount = player.NextSpellFireDiscount;
				player.NextSpellFireDiscount = 0;   // «следующее» — потрачено
			}
			
			List<CostOption> options = CostOptionsFor(
					card,
					exiled.Count + card.CostDiscount + buildingDiscount,
					fireDiscount,       // ← передаём скидку Пламенной танцовщицы
					costOverride)       // ← и цену из цели
				.Where(o => needsUpgrade ? o.Upgraded : !o.Upgraded)
				.Where(o => CanAfford(player, card, o))
				.ToList();

			if (options.Count == 0)
			{
				ShowHint(needsUpgrade
					? $"Не хватает маны на усиленную «{data.Name}»."
					: $"Не хватает маны на «{data.Name}».");
				return;
			}

			CostOption chosen = options.Count == 1
				? options[0]
				: options[await ChooseAsync(player, $"Как оплатить «{data.Name}»?", options.Select(o => o.ToString()).ToList())];
			
			bool upgraded = chosen.Upgraded;
			
			StartPayment(card, player, chosen.Mana, chosen.Labor, fromHand: true, discard: chosen.Discard,
				onComplete: () =>
				{
					foreach (string id in exiled)
						player.Discard.Remove(id); // Изгнанные исчезают из игры совсем.
					ResolvePlay(card, player, lane, effectiveTarget, 0, chosen.Upgraded);
				});
		}
		finally
		{
			_waitingForChoice = false;
			RefreshView();
		}
	}

	/// <summary>
	/// Все способы оплатить карту: основной (Cost + LaborCost) и альтернативные.
	/// Сброс карт из DiscardCost добавляется к каждому способу.
	/// Енот грабитель после смерти существа в этом ходу — бесплатно.
	/// </summary>
	
	private List<CostOption> CostOptionsFor(Card card, int exileDiscount, int fireDiscount = 0, ManaCost[] costOverride = null)
	{
		CardData data = card.Data;
		if (data.FreeAfterDeathThisTurn && _deathLanesThisTurn.Count > 0)
			return [new CostOption { Discard = data.DiscardCost }];
			
		ManaCost[] baseCost = costOverride ?? data.Cost;
		
		var options = new List<CostOption>
		{
			new() { Mana = ApplyFireDiscount(Discounted(baseCost, exileDiscount), fireDiscount), Labor = data.LaborCost, Discard = data.DiscardCost },
		};
		if (data.UpgradeCost.Length > 0)
		{
			options.Add(new CostOption
			{
				Mana = [.. ApplyFireDiscount(Discounted(baseCost, exileDiscount), fireDiscount), .. data.UpgradeCost],
				Labor = data.LaborCost,
				Discard = data.DiscardCost,
				Upgraded = true,
			});
		}
		options.AddRange(data.AlternativeCosts.Select(o =>
			new CostOption { Mana = ApplyFireDiscount(Discounted(o.Mana, exileDiscount), fireDiscount), Labor = o.Labor, Discard = o.Discard + data.DiscardCost }));
		return options;
	}

	/// <summary>Уменьшить первую часть цены на discount (не ниже нуля).</summary>
	private static ManaCost[] Discounted(ManaCost[] cost, int discount)
	{
		if (discount == 0 || cost.Length == 0)
			return cost;

		ManaCost first = cost[0];
		int amount = Math.Max(0, first.Amount - discount);
		return [new ManaCost(amount, first.Types), .. cost.Skip(1)];
	}
	/// <summary>
	/// Скинуть N единиц огня с цены. «Любая» считается огнём (через ауру Пламенной танцовщицы).
	/// Если огня не хватает — скидывается сколько есть, остаток скидки пропадает.
	/// </summary>
	private static ManaCost[] ApplyFireDiscount(ManaCost[] cost, int fireDiscount)
	{
		if (fireDiscount <= 0 || cost.Length == 0) return cost;

		var result = new List<ManaCost>();
		int remaining = fireDiscount;
		foreach (ManaCost mc in cost)
		{
			bool reducible = mc.Types.Contains(ManaType.Fire)
				|| mc.Types.SequenceEqual(ManaTypeExtensions.AllTypes);

			if (remaining > 0 && reducible)
			{
				int reduction = Math.Min(remaining, mc.Amount);
				int newAmount = mc.Amount - reduction;
				remaining -= reduction;
				if (newAmount > 0)
					result.Add(new ManaCost(newAmount, mc.Types));
			}
			else
			{
				result.Add(mc);
			}
		}
		return result.ToArray();
	}
	/// <summary>Хватит ли маны и карт в руке. Труд можно доплачивать позже, поэтому его не проверяем.</summary>
	private static bool CanAfford(PlayerState player, Card card, CostOption option)
	{
		int otherCardsInHand = player.Hand.GetChildren().OfType<Card>().Count(c => c != card);
		return ManaPayment.CanPay(ManaPayment.ToUnits(option.Mana), player.Mana) && otherCardsInHand >= option.Discard;
	}

	/// <summary>Карта оплачена: кладём её туда, куда положено её типу, и запускаем способности.</summary>
	private void ResolvePlay(Card card, PlayerState player, Lane lane, Card target, int x, bool upgraded = false)
	{
		CardData data = card.Data;
		card.SetArrivalHidden(false);
		card.HandOrigin ??= card.VisualCenter;
		card.PlayedPhase = _phaseCounter;
		card.CostDiscount = 0;
		// Редирект цели через Ангела хранителя (только если цель — существо).
		if (target is { IsCreature: true })
			target = ResolveTargetRedirect(target, player);
		AnimateCast(card, player, target, lane);
		// «Каждый раз, когда вы разыгрываете карту» (Водный Элементаль). Сама карта себя не считает.
		foreach (Card watcher in AllCreatures.Where(c => c.Player == player && c != card).ToList())
		{
			foreach (AbilityData ability in watcher.Abilities)
				ability.OnOwnerPlayedCard?.Invoke(Context(watcher, player, card));
		}

		if (data.IsPayment || data.Is(CardType.Spell))
		{
			RunOnPlayed(card, player, target, x, lane);
			if (data.ReturnsToDeck)
			{
				// Трюк пиромана: вместо сброса обратно в колоду (добор случайный, так что это и есть «замешать»).
				player.Deck.Add(data.Id);
				card.GetParent()?.RemoveChild(card);
				card.QueueFree();
			}
			else
			{
				SendToDiscard(card);
			}
			return;
		}

		if (data.Is(CardType.Enchantment))
			target.Attach(card);
		else if (data.Is(CardType.Equipment) && target is { IsCreature: true })
			Equip(card, target);
		else if (data.Is(CardType.Advantage))
			card.Reparent(player.Advantages, keepGlobalTransform: false);
		else
		{
			bool intoBuilding = CanPlayInto(card, player, target);
			PlaceOnLane(card, lane);
			if (intoBuilding)
				EnterBuilding(card, target);
			// Каждое разыгранное существо выходит с «Подготовкой».
			if (card.IsCreature)
				card.SetPreparing(player);
			if (card.IsBuilding)
				card.RestoreDoor();
		}
		// Запомнить фазу для трансформации: в начале следующей такой же фазы — превратимся.
		if (card.IsCreature && data.TransformToId != null)
			card.TransformPhaseType = _phase;
		
		RunOnPlayed(card, player, target, x, lane);
	}

	private void Equip(Card equipment, Card target)
	{
		target.Attach(equipment);
		foreach (AbilityData ability in equipment.Abilities)
			ability.OnEquipped?.Invoke(Context(equipment, equipment.Player, target, LaneOf(target)));
	}

	private void RunOnPlayed(Card card, PlayerState player, Card target, int x = 0, Lane targetLane = null)
	{
		foreach (AbilityData ability in card.Abilities)
			ability.OnPlayed?.Invoke(Context(card, player, target, targetLane, x: x));
	}

	private AbilityContext Context(Card source, PlayerState player, Card target, Lane targetLane = null, int x = 0) =>
		new() { Player = player, Source = source, Target = target, TargetLane = targetLane, X = x, Battle = this };

	/// <summary>
	/// Карта уходит в сброс своего хозяина (не того, кто её сейчас контролирует).
	/// Чары Легиона уходят в сброс как обычный Легион (DiscardAsId).
	/// </summary>
	private void SendToDiscard(Card card)
	{
		// Ангел хранитель вместо сброса замешивается в колоду.
		if (card.Data.Is(CardType.Enchantment) && card.GuardianAvatar != null)
		{
			ReturnGuardianAngelToDeck(card);
			return;
		}
		// Жетоны (Крысы) в сброс не попадают — просто исчезают.
		if (card.IsToken)
		{
			if (card.IsCreature && LaneOf(card) != null) AnimateDeath(card, null);
			card.GetParent()?.RemoveChild(card);
			card.QueueFree();
			return;
		}

		PlayerState owner = card.OwnerPlayer ?? card.Player;
		if (LaneOf(card) != null)
			AnimateDeath(card, owner.DiscardButton);
		else if (card.Departure.HasValue || card.GetParent() == card.Player.Advantages
			|| (card.GetParent() == card.Player.Hand && card.HandOrigin == null))
			AnimateTransfer(card.Data.Id, owner, EffectOrigin(card), owner.DiscardButton, back: card.IsFaceDown);
		owner.Discard.Add(card.Data.DiscardAsId ?? card.Data.Id);
		card.GetParent()?.RemoveChild(card);
		card.QueueFree();
	}

	/// <summary>Кладбище этого игрока: оно забирает только его собственных существ. null — кладбища нет.</summary>
	private static Card FindGraveyard(PlayerState owner) =>
		owner.Advantages.GetChildren().OfType<Card>()
			.FirstOrDefault(c => c.HasAny(a => a.CollectsDeadCreatures));

	// ───────────── Оплата: мана, труд, сброс карт, цена X ─────────────

	/// <summary>
	/// Начать оплату. Где выбора нет, мана списывается сама. Если всё оплачено сразу,
	/// эффект срабатывает тут же; иначе карта ждёт в окне оплаты (из руки) или
	/// подсказка пишется справа (способность, нападение с «Ленью»).
	/// discard — сколько карт из руки нужно сбросить (игрок кликает по ним).
	/// tempSource — карта создана только для этой оплаты (способность из сброса), её удалим в конце.
	/// </summary>
	private void StartPayment(Card card, PlayerState player, IEnumerable<ManaCost> cost, int laborCost,
		bool fromHand, Action onComplete, bool tempSource = false, int discard = 0)
	{
		var pending = new PendingPayment(card, player, ManaPayment.ToUnits(cost), laborCost, fromHand, _ => onComplete(), tempSource)
		{
			DiscardNeeded = discard,
		};

		if (!ManaPayment.CanPay(pending.Units, player.Mana))
		{
			// Карту так и не забрали из руки, поэтому она просто остаётся там.
			ShowHint($"Не хватает маны на «{card.Data.Name}».");
			if (tempSource)
				card.Free();
			return;
		}

		_pending = pending;
		ApplyBonusLabor(pending); // Труд «Хозяина кладбища» тратится сам.
		AutoPay(pending);

		if (pending.IsDone)
		{
			CompletePayment();
			return;
		}

		// Нужно сбросить карты из руки — разворачиваем свою руку, чтобы по картам было удобно кликать.
		if (discard > 0 && IsLocal(player))
			player.HandView.Expand();

		ShowPaymentPrompt(pending);
	}

	/// <summary>
	/// Цена X («Выпить любой ценой»): каждый клик по мане, по карте в руке (сброс)
	/// или по своему существу (жертва) добавляет 1 к X. Закончить — кнопка «Готово».
	/// </summary>
	private void StartXPayment(Card card, PlayerState player, Action<int> onComplete)
	{
		_pending = new PendingPayment(card, player, [], 0, fromHand: true, onComplete, tempSource: false) { XMode = true };
		ShowPaymentPrompt(_pending);
		RefreshView();
	}

	// Из руки карта «зависает» в окне оплаты. Окно встаёт поверх руки соперника
	// (там всё равно рубашки), чтобы не закрывать линии: по существам кликают за труд.
	// При активации окна нет: подсказка пишется справа, отмена — клик по карте.
	private void ShowPaymentPrompt(PendingPayment pending)
	{
		if (!pending.FromHand)
			return;

		// Рука соперника обычно свёрнута, а окну нужна её полная высота — берём место развёрнутой руки.
		Rect2 opponentHand = OpponentOf(pending.Player).HandView.ExpandedRect;
		_paymentPrompt.Position = opponentHand.Position;
		_paymentPrompt.Size = opponentHand.Size;
		pending.Card.HandOrigin = pending.Card.VisualCenter;
		pending.Card.Reparent(_paymentSlot, keepGlobalTransform: false);

		// Окно с кнопками — только тому, кто платит. У соперника карта просто ждёт (подсказка справа).
		if (IsLocal(pending.Player))
			_paymentPrompt.Show();
	}

	/// <summary>Платит сам за те единицы маны, где выбора на самом деле нет.</summary>
	private static void AutoPay(PendingPayment pending)
	{
		bool paidSomething;
		do
		{
			paidSomething = false;
			for (int i = 0; i < pending.Units.Count; i++)
			{
				List<ManaType> choices = ManaPayment.ValidChoices(pending.Units, i, pending.Player.Mana);
				if (choices.Count == 1)
				{
					pending.Pay(i, choices[0]);
					paidSomething = true;
					break;
				}
			}
		}
		while (paidSomething);
	}

	private void OnManaPressed(PlayerState player, ManaType type)
	{
		if (_pending == null || _pending.Player != player)
			return;

		if (_pending.XMode)
		{
			// В цене X подходит любая мана: просто списываем ещё одну единицу.
			if (player.Mana.GetValueOrDefault(type) > 0)
				_pending.PayAny(type);
			RefreshView();
			return;
		}

		for (int i = 0; i < _pending.Units.Count; i++)
		{
			if (ManaPayment.ValidChoices(_pending.Units, i, player.Mana).Contains(type))
			{
				_pending.Pay(i, type);
				AutoPay(_pending);
				break;
			}
		}

		if (_pending.IsDone)
			CompletePayment();

		RefreshView();
	}

	/// <summary>Труд платят своими неповёрнутыми существами на поле.</summary>
	private bool CanPayLabor(Card worker) =>
		_pending.LaborRemaining > 0
		&& worker.IsCreature
		&& LaneOf(worker) != null
		&& worker.Player == _pending.Player
		&& !worker.IsTapped
		&& !worker.IsPreparing; // Подготовка: поворачиваться (и трудиться) нельзя.

	private void PayLabor(Card worker)
	{
		// Усердный после нескольких оплат трудом даёт 2 труда за раз.
		int doubleAfter = worker.Abilities.Select(a => a.DoubleLaborAfter).FirstOrDefault(n => n > 0);
		int amount = doubleAfter > 0 && worker.LaborCount >= doubleAfter ? 2 : 1;

		worker.SetTapped(true);
		worker.LaborCount++;
		_pending.Card.AddLabor(amount);

		if (_pending.IsDone)
			CompletePayment();

		RefreshView();
	}

	/// <summary>Карта в руке плательщика, которую можно выбрать для сброса в оплату.</summary>
	private bool CanSelectForDiscard(Card card) =>
		card.GetParent() == _pending.Player.Hand
		&& (_pending.XMode || _pending.SelectedDiscards.Contains(card) || _pending.SelectedDiscards.Count < _pending.DiscardNeeded);

	private void ToggleDiscardSelection(Card card)
	{
		if (!_pending.SelectedDiscards.Remove(card))
			_pending.SelectedDiscards.Add(card);

		if (_pending.IsDone)
			CompletePayment();

		RefreshView();
	}

	/// <summary>Цена X: своё существо на поле можно пожертвовать вместо единицы маны.</summary>
	private bool CanSelectForSacrifice(Card card) =>
		_pending.XMode && card.IsCreature && LaneOf(card) != null && card.Player == _pending.Player;

	private void ToggleSacrificeSelection(Card card)
	{
		if (!_pending.SelectedSacrifices.Remove(card))
			_pending.SelectedSacrifices.Add(card);
		RefreshView();
	}

	private void OnPaymentDonePressed()
	{
		if (_pending is { XMode: true } && _pending.X >= 1)
			CompletePayment();
	}

	private void CompletePayment()
	{
		PendingPayment payment = _pending;
		_pending = null;
		_paymentPrompt.Hide();

		if (!payment.FromHand)
			ShowHint("");

		// Сброшенные карты уходят в сброс, пожертвованные существа погибают (уберутся в CleanupDead).
		int x = payment.X;
		foreach (Card discarded in payment.SelectedDiscards)
			SendToDiscard(discarded);
		foreach (Card sacrificed in payment.SelectedSacrifices)
			Kill(sacrificed);

		payment.Card.ResetLabor();
		payment.Card.LastPaidMana = payment.PaidMana;
		payment.OnComplete(x);
		if (payment.TempSource)
			payment.Card.Free();

		CleanupDead();
		ForgetDeadInAttacks();
		RefreshView();
	}

	/// <summary>
	/// Отменить оплату: мана возвращается в накопитель, карта — в руку, выбранные для сброса
	/// карты остаются в руке. Вложенный труд остаётся на карте: существа уже повёрнуты, доплатить можно позже.
	/// </summary>
	private void CancelPayment()
	{
		if (_pending == null)
			return;

		PendingPayment payment = _pending;
		_pending = null;
		_paymentPrompt.Hide();

		payment.Refund();
		if (payment.FromHand)
		{
			payment.Card.HandOrigin = null;
			payment.Card.Reparent(payment.Player.Hand, keepGlobalTransform: false);
			// «Легион (чары)» вернулся в руку — снова становится обычным Легионом.
			if (payment.Card.Data.DiscardAsId != null)
				SwapCard(payment.Card, payment.Card.Data.DiscardAsId);
		}

		ShowHint("");
		if (payment.Card.LaborPaid > 0)
			ShowHint($"Труд на «{payment.Card.Data.Name}» сохранён: {payment.Card.LaborPaid} из {payment.LaborCost}.");

		if (payment.TempSource)
			payment.Card.Free();

		RefreshView();
	}

	// ───────────── Фазы ─────────────

	// async: в конце хода может понадобиться заплатить «Голод», и игра ждёт выбора игрока.
	private async void OnNextPhasePressed()
	{
		if (IsBusy)
			return;

		_cardDetails.Close();
		ShowHint("");
		_phaseCounter++;

		if (_phase != BattlePhase.Defense)
			RunPhaseEndEffects(); // У защиты эффекты конца фазы идут после схваток (см. ниже).

		switch (_phase)
		{
			case BattlePhase.Defense:
				ResolveFights();
				RunPhaseEndEffects(); // Бессонница: после схваток, иначе разворот изменил бы их исход.
				_phase = BattlePhase.Trophy;
				// Двери всех зданий восстанавливаются в начале каждой фазы трофеев.
				foreach (Card building in AllBuildings)
					building.RestoreDoor();
				BeginPhase(); 
				RunTrophyEffects();
				break;
			case BattlePhase.Trophy:
				_waitingForChoice = true;
				try
				{
					await PayHunger();
				}
				finally
				{
					_waitingForChoice = false;
				}

				_bonusLabor.Clear(); // Неиспользованный труд сгорает.

				if (!_gameEnded)
					StartNextTurn();
				break;
			default:
				_phase++;
				BeginPhase();
				break;
		}

		RefreshView();
	}

	/// <summary>Ход переходит к сопернику, он начинает со снабжения.</summary>
	private void StartNextTurn()
	{
		_currentPlayer = OtherPlayer;
		_currentPlayer.HasDrawnThisTurn = false;
		_phase = BattlePhase.Supply;
		
		BeginPhase();
		
		// Эффекты «до конца хода» заканчиваются.
		foreach (PlayerState player in Players)
		{
			player.CanPlayOnSecondLine = false;
			player.ControlsAllDiscards = false;
		}
		_discardTapsUsed.Clear(); // Список «Хозяина кладбища» самоочищается в снабжение.
		_untapDamage.Clear();     // Бессонница: урон снова 1.
		
		_deathLanesThisTurn.Clear();
		_creaturesDiedThisTurn = 0;
		// Крылья Икара: тик счётчика смерти в начале хода владельца.
		bool anyDied = false;
		foreach (Card creature in AllCreatures
			.Where(c => c.Player == _currentPlayer && c.TurnsToDeath.HasValue)
			.ToList())
		{
			if (creature.TickTurnsToDeath())
			{
				Kill(creature);
				anyDied = true;
			}
		}
		if (anyDied)
			CleanupDead();
			
		// Невидимость: −1 ход у существ текущего игрока (5 ходов считаются в его снабжения).
		foreach (Card creature in AllCreatures.Where(c => c.Player == _currentPlayer && c.IsInvisible).ToList())
 		   creature.DecrementInvisibleTurns();
		
		// Бонусы «до конца хода» пропадают.
		foreach (Card creature in AllCreatures)
			creature.ClearTempBonuses();

		// Контроль «до конца хода» возвращается хозяину.
		foreach (Card creature in AllCreatures.Where(c => c.OwnerPlayer != null && c.Player != c.OwnerPlayer))
		{
			creature.Player = creature.OwnerPlayer;
			creature.SetBaseBorder(ColorFor(creature.Player));
		}

		UntapAll(_currentPlayer);

		// Обездвиживание длится до снабжения того, кто его наложил.
		foreach (Card creature in AllCreatures.Where(c => c.ImmobilizedBy == _currentPlayer))
			creature.SetImmobilized(null);

		// Подготовка длится так же: до снабжения того, кто разыграл существо.
		foreach (Card creature in AllCreatures.Where(c => c.PreparingBy == _currentPlayer))
			creature.SetPreparing(null);

		// Карта в начале хода берётся сама. С Бароном Субботой под контролем — по-старому:
		// игрок сам берёт её из колоды или из подконтрольного сброса (кладбища).
		if (!HasBaron(_currentPlayer))
		{
			DrawCard(_currentPlayer);
			_currentPlayer.HasDrawnThisTurn = true;
		}

		// Захват проверяется в снабжение захватчика: у соперника был целый ход, чтобы ответить.
		CheckTerritoryCapture();
	}
	/// <summary>
	/// Начало новой фазы: карты, у которых запланирована трансформация в этот тип фазы
	/// меняют форму в ход любого игрока.
	/// </summary>
	private void BeginPhase()
	{
		if (_gameEnded) return;

		// Трансформации обеих сторон.
		foreach (Card card in AllCreatures
			.Where(c => c.TransformPhaseType == _phase
				&& c.HasAny(a => a.TransformToId != null))
			.ToList())
		{
			TransformCard(card);
		}

		// Автоатаки обеих сторон.
		AutoAttackWithWolves();
	}
	/// <summary>
	/// Ослепление: выбрать «другую случайную цель под контролем <paramref name="controller"/>
	/// в радиусе поражения» от линии атакующего.
	/// Возвращает null, если такой цели нет.
	/// </summary>
	private Card PickBlindRedirectTarget(Card attacker, Card originalTarget, PlayerState controller, int range)
	{
		Lane attackerLane = LaneOf(attacker);
		if (attackerLane == null) return null;

		var candidates = new List<Card>();
		foreach (Lane lane in AllLanes)
		{
			if (Math.Abs(lane.Row - attackerLane.Row) > range) continue;
			foreach (Card card in lane.AllCards)
			{
				if (card == originalTarget || card == attacker) continue;
				if (card.IsDead) continue;
				if (card.Player != controller) continue;
				if (!card.IsCreature && !card.IsBuilding) continue;
				candidates.Add(card);
			}
		}

		return candidates.Count == 0 ? null : candidates[_rng.Next(candidates.Count)];
	}
	private void TransformCard(Card card)
	{
		string newId = card.Data.TransformToId;
		if (newId == null) return;

		card.Setup(newId);

		// Setup сбросил CurrentHealth на базовое значение новой формы.
		// Возвращаем постоянные бонусы здоровья (чары +1/+1/+1), чтобы при полном HP они не пропадали.
		if (card.BonusHealth > 0)
			card.Heal(card.BonusHealth);

		RefreshView();
	}
	/// <summary>
	/// В каждую фазу атаки вожак выбирает ближайшее существо любой стороны.
	/// </summary>
	private void AutoAttackWithWolves()
	{
		if (_phase != BattlePhase.Attack) return;

		foreach (Card wolf in AllCreatures.Where(c =>
			!c.IsDead && c.HasAny(a => a.AutoAttacksNearestCreature)
			&& !c.IsTapped
			&& !c.IsPreparing
			&& !c.IsImmobilized
			&& c.InBuilding?.HasAny(a => a.NoAttackFromInside) != true
			&& !_attacks.Any(a => a.Attacker == c)).ToList())
		{
			Lane wolfLane = LaneOf(wolf);
			if (wolfLane == null) continue;

			int range = AttackRange(wolf);
			var nearest = AllCreatures.Where(c => c != wolf && !c.IsDead)
				.GroupBy(c => Math.Abs(LaneOf(c).Row - wolfLane.Row))
				.Where(group => group.Key <= range)
				.OrderBy(group => group.Key)
				.FirstOrDefault();
			if (nearest == null) continue;
			var candidates = nearest.ToList();
			Card target = candidates[_rng.Next(candidates.Count)];
			DeclareAttack(wolf, LaneOf(target), target, fromAutoAttack: true);
		}
	}
	/// <summary>
	/// В снабжение игрок разворачивает все свои карты. Оглушённое существо вместо этого
	/// пропускает один разворот. Развернувшееся существо будит чары «когда развернётся».
	/// </summary>
	private void UntapAll(PlayerState player)
	{
		foreach (Card advantage in player.Advantages.GetChildren().OfType<Card>())
			advantage.SetTapped(false);
		foreach (Card building in AllBuildings.Where(b => b.Player == player))
			building.SetTapped(false);

		foreach (Card creature in AllCreatures.Where(c => c.Player == player).ToList())
		{
			if (creature.IsStunned)
			{
				creature.SetStunTurns(creature.StunTurns - 1);
				continue;
			}

			if (!creature.IsTapped)
				continue;

			UntapWithTriggers(creature);
		}
	}

	/// <summary>Развернуть существо; чары «когда развернётся» срабатывают.</summary>
	private void UntapWithTriggers(Card creature)
	{
		creature.SetTapped(false);
		foreach (Card attachment in creature.Attachments.ToList())
		{
			foreach (AbilityData ability in attachment.Abilities)
				ability.OnHostUntapped?.Invoke(Context(attachment, attachment.Player, creature));
		}
	}

	/// <summary>Урон следующего разворота Бессонницы. Нет записи — 1. Очищается в начале снабжения.</summary>
	private readonly Dictionary<Card, int> _untapDamage = new();

	/// <summary>
	/// Эффекты «в конце фазы» (Бессонница): повёрнутое существо с такими чарами разворачивается и получает урон
	/// 1, 2, 3… (отдельный счётчик у каждых чар). Затронуты существа обоих игроков.
	/// </summary>
	private void RunPhaseEndEffects()
	{
		bool any = false;
		foreach (Card creature in AllCreatures.Where(c => c.IsTapped && !c.IsDead).ToList())
		{
			Card insomnia = creature.Attachments.FirstOrDefault(a => a.HasAny(x => x.UntapsAtPhaseEnd));
			if (insomnia == null)
				continue;

			int damage = _untapDamage.GetValueOrDefault(insomnia, 1);
			_untapDamage[insomnia] = damage + 1;
			UntapWithTriggers(creature);
			ApplyDamage(creature, damage, null);
			any = true;
		}

		if (any)
			AfterAsyncEffect(); // CleanupDead + ForgetDeadInAttacks + RefreshView
	}

	/// <summary>
	/// Эффекты «в фазу трофеев». Чары и снаряжение срабатывают в трофеи владельца существа,
	/// к которому прикреплены (а не владельца самих чар). Преимущества — в трофеи своего владельца.
	/// </summary>
	private void RunTrophyEffects()
	{
		foreach (Card creature in AllCreatures.Where(c => c.Player == _currentPlayer).ToList())
		{
			// Свои эффекты существа (Водный Элементаль теряет здоровье).
			foreach (AbilityData ability in creature.Abilities)
				ability.OnTrophyPhase?.Invoke(Context(creature, creature.Player, null));

			if (creature.IsPoisoned)
				ApplyDamage(creature, 1, null);

			foreach (Card attachment in creature.Attachments)
			{
				// Player в контексте — хозяин чар: он их разыграл, даже если сработали они в чужой ход.
				foreach (AbilityData ability in attachment.Abilities)
					ability.OnTrophyPhase?.Invoke(Context(attachment, attachment.Player, creature));
			}
		}

		foreach (Card advantage in _currentPlayer.Advantages.GetChildren().OfType<Card>())
		{
			foreach (AbilityData ability in advantage.Abilities)
				ability.OnTrophyPhase?.Invoke(Context(advantage, _currentPlayer, null));
		}
		// Падающая звезда и подобные: авто-розыгрыш в трофеях владельца.
		AutoPlayPendingTrophyCards();
		
		CleanupDead();
	}
	/// <summary>
	/// Разыграть все карты в руке текущего игрока, ожидающие авто-розыгрыша в трофеях.
	/// Карты разыгрываются по порядку, каждая — с нулевой оплатой.
	/// </summary>
	private void AutoPlayPendingTrophyCards()
	{
		PlayerState player = _currentPlayer;
		List<Card> pending = player.Hand.GetChildren().OfType<Card>()
			.Where(c => c.AutoPlayTrophyPending)
			.ToList();

		foreach (Card card in pending)
		{
			if (!IsInstanceValid(card)) continue;
			if (card.GetParent() != player.Hand) continue;

			card.AutoPlayTrophyPending = false;
			ResolvePlay(card, player, player.NearestLane, null, 0);
		}
	}
	// ───────────── Экран ─────────────

	private Lane LaneOf(Card card) => AllLanes.FirstOrDefault(l => card.GetParent() == l.Cards);

	private void ShowHint(string text) => _hintLabel.Text = text;

	/// <summary>Приводит экран в соответствие с текущим состоянием боя.</summary>
	private void RefreshView()
	{
		PlayerState acting = ActingPlayer;
		Restack();
		ArrangeLanes();

		foreach (PlayerState player in Players)
		{
			// В онлайне свою руку видит только её хозяин. В тестовой битве — тот, кто сейчас действует.
			bool handVisible = _localPlayer != null ? player == _localPlayer : player == acting;
			foreach (Card card in player.Hand.GetChildren().OfType<Card>())
				card.SetFaceDown(!handVisible);
		}
		// Видит ли существо оппонент
		PlayerState viewer = _localPlayer ?? acting;
		foreach (Card card in AllCreatures)
		{
			card.SetVisibilityForViewer(!card.IsInvisible || card.Player == viewer);
			AnimateStackEntry(card);
		}

		// Рубашка — только в руке. Карта ушла из руки (разыграна, лежит в окне оплаты) — её видят оба.
		// Без этого карта соперника так и оставалась рубашкой вверх и на поле.
		foreach (Card card in _cardsByNetId.Values)
		{
			if (IsInstanceValid(card) && card.IsFaceDown && !Players.Any(p => card.GetParent() == p.Hand))
				card.SetFaceDown(false);
		}

		foreach (PlayerState player in Players)
		{

			player.DeckButton.Text = $"Колода\n{player.Deck.Count}";
			player.DeckButton.Disabled = !CanDraw(player) || player.Deck.Count == 0 || !IsLocal(player);
			player.DiscardButton.Text = $"Сброс\n{player.Discard.Count}";
			player.DiscardButton.Disabled = player.Discard.Count == 0;
			player.AdvantagesTitle.Text = $"Преимущества\n({player.Advantages.GetChildCount()})";

			player.ManaPool.Refresh(player.Mana);
			player.ManaPool.SetSelecting(_pending?.Player == player && (_pending.Units.Count > 0 || _pending.XMode));

			// Карты в руке, выбранные для сброса в оплату, подсвечены.
			foreach (Card card in player.Hand.GetChildren().OfType<Card>())
				card.SetHighlight(_pending != null && _pending.SelectedDiscards.Contains(card) ? SelectedColor : null);
		}

		foreach (Lane lane in AllLanes)
		{
			lane.SetHighlight(null);
			foreach (Card card in lane.AllCards)
			{
				card.SetHighlight(null);
				card.Redraw(); // Характеристики могли измениться от маны (Фанатики).
			}
		}

		foreach (Attack attack in _attacks)
		{
			if (!AttackVisibleToViewer(attack)) continue;
			attack.Attacker.SetHighlight(AttackerColor);
			if (attack.TargetCard != null)
				attack.TargetCard.SetHighlight(TargetColor);
			else
				attack.TargetLane.SetHighlight(TargetColor);
			attack.EnterTarget?.SetHighlight(TargetColor);
			foreach (Card defender in attack.Defenders)
				defender.SetHighlight(DefenderColor);
		}

		if (_pending != null)
		{
			foreach (Card sacrificed in _pending.SelectedSacrifices)
				sacrificed.SetHighlight(SelectedColor);

			if (IsLocal(_pending.Player))
				UpdatePaymentPrompt();
			else
				ShowRemotePaymentHint();
		}

		_advantagesMenu.Refresh();

		string you = _localPlayer != null ? $"\nВы: {_localPlayer.Name}" : "";
		_turnLabel.Text = $"Ход: {_currentPlayer.Name}\nФаза: {_phase.ToRussian()}\nДействует: {acting.Name}{you}";
		_nextPhaseButton.Text = _phase == BattlePhase.Trophy ? "Конец хода" : "Далее";
		_nextPhaseButton.Disabled = IsBusy || !IsLocal(acting);
	}

	private void UpdatePaymentPrompt()
	{
		var lines = new List<string> { $"{_pending.Player.Name}: оплата «{_pending.Card.Data.Name}»." };
		if (_pending.Units.Count > 0)
			lines.Add($"Мана: осталось {_pending.Units.Count}, выберите в накопителе.");
		if (_pending.LaborRemaining > 0)
			lines.Add($"Труд: осталось {_pending.LaborRemaining}, кликайте по своим неповёрнутым существам.");
		if (_pending.DiscardNeeded > _pending.SelectedDiscards.Count)
			lines.Add($"Сброс: выберите в руке ещё {_pending.DiscardNeeded - _pending.SelectedDiscards.Count} карт(у).");
		if (_pending.XMode)
			lines.Add($"X = {_pending.X}. +1: мана, карта из руки или своё существо.");

		_paymentDoneButton.Visible = _pending.XMode;
		_paymentDoneButton.Disabled = _pending.X < 1;

		if (_pending.FromHand)
		{
			_paymentText.Text = string.Join("\n", lines);
			return;
		}

		lines.Add("Отмена: клик по карте ещё раз или Esc.");
		ShowHint(string.Join("\n", lines));
	}

	/// <summary>У соперника идёт оплата: показываем только короткую подсказку.</summary>
	private void ShowRemotePaymentHint() =>
		ShowHint($"{_pending.Player.Name} оплачивает «{_pending.Card.Data.Name}»…");

	// ───────────── Вспомогательные классы ─────────────

	/// <summary>Одно нападение: кто, откуда, на кого (существо, здание или линия) и кто защищает.</summary>
	private sealed class Attack(Card attacker, Card targetCard, Lane targetLane, Lane originLane)
	{
		public Card Attacker { get; } = attacker;
		
		public bool CannotCancel { get; init; }
		
		public bool FromAutoAttack { get; init; }
		/// <summary>
		/// Существо или здание, на которое напали; null — напали на линию (или идут в здание).
		/// set: «Изба которой нет» исчезает, и атака переносится на существо, что было внутри.
		/// </summary>
		public Card TargetCard { get; set; } = targetCard;

		/// <summary>Линия цели: линия существа или сама атакованная линия.</summary>
		public Lane TargetLane { get; set; } = targetLane;

		/// <summary>Линия, с которой напали. Нужна для правил блока (полёт, скорость).</summary>
		public Lane OriginLane { get; } = originLane;

		/// <summary>
		/// Здание, в которое существо входит. Вход — перемещение: правила как у нападения на линию,
		/// только в конце существо встаёт внутрь здания. null — это не вход.
		/// </summary>
		public Card EnterTarget { get; set; }

		/// <summary>Защитники по порядку объявления. Урон нападающего достаётся сначала первому, излишек — следующему.</summary>
		public List<Card> Defenders { get; } = [];

		public bool IsDefended => Defenders.Count > 0;

		/// <summary>Цель ушла «Отступлением»: схватки не было.</summary>
		public bool TargetRetreated { get; set; }

		/// <summary>Нападающий был развёрнут и повернулся из-за этого нападения (при отмене развернём обратно).</summary>
		public bool TappedAttacker { get; set; }
	}

	/// <summary>
	/// Идёт оплата карты или способности. Мана списывается сразу, но при отмене возвращается.
	/// Труд копится на самой карте (Card.LaborPaid) и при отмене не пропадает.
	/// </summary>
	private sealed class PendingPayment(Card card, PlayerState player, List<ManaType[]> units, int laborCost,
		bool fromHand, Action<int> onComplete, bool tempSource)
	{
		private readonly List<ManaType> _paid = [];

		/// <summary>Карта, которую разыгрывают или чью способность активируют.</summary>
		public Card Card { get; } = card;

		public PlayerState Player { get; } = player;

		/// <summary>Неоплаченные единицы маны.</summary>
		public List<ManaType[]> Units { get; } = units;

		public int LaborCost { get; } = laborCost;

		public int LaborRemaining => Math.Max(0, LaborCost - Card.LaborPaid);

		/// <summary>true — разыгрываем из руки; false — способность или нападение карты в игре.</summary>
		public bool FromHand { get; } = fromHand;

		/// <summary>Что сделать, когда всё оплачено. Получает X (для обычной цены — 0).</summary>
		public Action<int> OnComplete { get; } = onComplete;

		/// <summary>Карта создана только для оплаты (способность из сброса) и удаляется в конце.</summary>
		public bool TempSource { get; } = tempSource;

		/// <summary>Сколько карт из руки нужно сбросить.</summary>
		public int DiscardNeeded { get; init; }

		/// <summary>Карты в руке, выбранные для сброса. Сбрасываются только при завершении оплаты.</summary>
		public List<Card> SelectedDiscards { get; } = [];

		/// <summary>Цена X: свои существа, выбранные в жертву.</summary>
		public List<Card> SelectedSacrifices { get; } = [];

		/// <summary>Цена X: игрок сам решает, когда хватит, и жмёт «Готово».</summary>
		public bool XMode { get; init; }

		/// <summary>Сколько всего заплачено единиц для цены X.</summary>
		public int X => _paid.Count + SelectedDiscards.Count + SelectedSacrifices.Count;

		public bool IsDone =>
			!XMode && Units.Count == 0 && LaborRemaining == 0 && SelectedDiscards.Count >= DiscardNeeded;

		public void Pay(int unitIndex, ManaType type)
		{
			Player.Mana[type]--;
			_paid.Add(type);
			Units.RemoveAt(unitIndex);
		}

		/// <summary>Какой маной уже заплачено.</summary>
		public IReadOnlyList<ManaType> PaidMana => _paid.ToList();

		/// <summary>Цена X: списать одну единицу маны любого типа.</summary>
		public void PayAny(ManaType type)
		{
			Player.Mana[type]--;
			_paid.Add(type);
		}

		/// <summary>Вернуть в накопитель всё, что уже списали.</summary>
		public void Refund()
		{
			foreach (ManaType type in _paid)
				Player.AddMana(type, 1);
			_paid.Clear();
		}
	}
}
