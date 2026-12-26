using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace CardGame;

/// <summary>
/// Что игрок уже набрал за драфт: герои, герой для начала матча и взятые карты.
/// Бой обновляет эти списки после каждого выбора, окно драфта их только показывает.
/// </summary>
public sealed class DraftCollection
{
	public List<string> Heroes { get; } = [];

	/// <summary>Герой, которого игрок выставит на поле в начале матча. null — ещё не выбран.</summary>
	public string StartHero { get; set; }

	public List<string> Cards { get; } = [];
}

/// <summary>
/// Окно драфта: показывает карты на выбор, игрок кликами отмечает нужное количество и жмёт «Готово».
/// Слева — уже взятые герои: свои (герой для начала матча в золотой рамке) и соперника.
/// Справа — кнопка «Колода»: открывает взятые карты в том же окне, что и колода в бою.
/// Корень сцены draft_view.tscn.
/// </summary>
public partial class DraftView : Control
{
	/// <summary>Правый клик по карте: бой откроет её подробности.</summary>
	[Signal]
	public delegate void CardDetailsRequestedEventHandler(Card card);

	/// <summary>Нажата кнопка «Колода»: бой покажет эти карты в окне колоды (DiscardView).</summary>
	[Signal]
	public delegate void DeckRequestedEventHandler(string[] cardIds);

	private static readonly Color SelectedColor = new(1f, 0.85f, 0.2f);

	/// <summary>Золото рамки стартового героя — темнее жёлтой подсветки выбора, чтобы их не путать.</summary>
	private static readonly Color GoldColor = new(0.85f, 0.65f, 0.13f);

	private Label _title;
	private Label _hint;
	private string _pickHint; // Подсказка из сцены «Клик — выбрать карту…»: при просмотре её заменяем.
	private HBoxContainer _cards;
	private Button _confirmButton;
	private Control _heroesPanel;
	private HBoxContainer _heroList;
	private Label _noHeroes;
	private HBoxContainer _enemyHeroList;
	private Label _noEnemyHeroes;
	private Control _deckPanel;
	private Button _deckButton;

	// Взятые карты: их покажет кнопка «Колода».
	private string[] _deckIds = [];

	private readonly List<Card> _selected = [];
	private readonly List<Card> _options = [];
	private PackedScene _scene;
	private bool _mulligan, _draftPick, _down;

	private void DealOption(Card card, bool enter, string caption = null)
	{
		var column = Captioned(card, TextLimits.MaxCharsDraftCardName, caption);
		_cards.AddChild(column);
		_options.Add(card);
		if (!enter) return;
		double delay = _options.Count * 0.035;
		card.EnterFromLeft(delay);
		var text = column.GetChild<Label>(1);
		text.Modulate = Colors.Transparent;
		text.CreateTween().TweenProperty(text, "modulate", Colors.White, 0.15).SetDelay(delay + 0.2);
	}

	private void FlyPicks(IEnumerable<Card> picked, bool down, bool takeRest = false)
	{
		foreach (Card card in _options)
		{
			bool selected = picked.Contains(card);
			if (!selected && !takeRest) continue;
			Card copy = card.Snapshot(_scene, GetParent<Control>(), IsWatching);
			Vector2 destination = copy.GlobalPosition;
			if (_mulligan) destination.X = GetViewportRect().Size.X + copy.Size.X;
			else destination.Y = selected == down ? GetViewportRect().Size.Y + copy.Size.Y : -copy.Size.Y;
			var tween = copy.CreateTween().SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Quad);
			tween.TweenProperty(copy, "global_position", destination, 0.32);
			tween.TweenCallback(Callable.From(copy.QueueFree));
		}
	}
	private int _minCount;
	private int _count;
	private TaskCompletionSource<List<string>> _result;

	public override void _Ready()
	{
		const string center = "Center/Row/Panel/Column";
		_title = GetNode<Label>($"{center}/Title");
		_hint = GetNode<Label>($"{center}/Hint");
		_pickHint = _hint.Text;
		_cards = GetNode<HBoxContainer>($"{center}/Cards");
		_confirmButton = GetNode<Button>($"{center}/ConfirmButton");
		_confirmButton.Pressed += OnConfirmPressed;

		const string heroes = "Center/Row/HeroesPanel/Column";
		_heroesPanel = GetNode<Control>("Center/Row/HeroesPanel");
		_heroList = GetNode<HBoxContainer>($"{heroes}/List");
		_noHeroes = GetNode<Label>($"{heroes}/Empty");
		_enemyHeroList = GetNode<HBoxContainer>($"{heroes}/EnemyList");
		_noEnemyHeroes = GetNode<Label>($"{heroes}/EnemyEmpty");

		_deckPanel = GetNode<Control>("Center/Row/DeckPanel");
		_deckButton = GetNode<Button>("Center/Row/DeckPanel/DeckButton");
		_deckButton.Pressed += () => EmitSignal(SignalName.DeckRequested, _deckIds);
		Hide();
	}

	/// <summary>
	/// Показать карты и дождаться выбора ровно count штук.
	/// Возвращает Task: вызывающий код пишет await и продолжает, когда игрок нажмёт «Готово».
	/// </summary>
	public Task<List<string>> Pick(string title, IEnumerable<string> cardIds, int count, PackedScene cardScene) =>
		Pick(title, cardIds, count, count, cardScene);

	/// <summary>
	/// Выбрать от minCount до maxCount карт (например, «до 2 существ» — от 0 до 2).
	/// collection — что игрок уже набрал, opponent — что набрал соперник (из этого видны только его герои).
	/// null — боковых панелей нет (окно открыто не для драфта, а, например, для изгнания из сброса).
	/// </summary>
	public Task<List<string>> Pick(string title, IEnumerable<string> cardIds, int minCount, int maxCount, PackedScene cardScene,
		DraftCollection collection = null, DraftCollection opponent = null,
		bool down = true, bool mulligan = false, IReadOnlySet<int> replacements = null)
	{
		_scene = cardScene;
		_options.Clear();
		_mulligan = mulligan;
		_down = down;
		_draftPick = collection != null;
		_title.Text = title;
		_minCount = minCount;
		_count = maxCount;
		_selected.Clear();
		IsWatching = false;
		_confirmButton.Show();
		_hint.Text = _pickHint;

		Clear(_cards);
		foreach (string id in cardIds)
		{
			var card = cardScene.Instantiate<Card>();
			card.Setup(id);
			card.Clicked += ToggleSelection;
			card.RightClicked += c => EmitSignal(SignalName.CardDetailsRequested, c);
			DealOption(card, _draftPick || replacements?.Contains(_options.Count) == true);
		}

		ShowCollection(collection, opponent, cardScene);
		UpdateConfirmButton();
		Show();

		_result = new TaskCompletionSource<List<string>>();
		return _result.Task;
	}

	/// <summary>
	/// Окно открыто «для просмотра»: выбирает соперник, а этот игрок только ждёт.
	/// Карты соперника лежат рубашкой вверх, кнопки «Готово» нет.
	/// </summary>
	public bool IsWatching { get; private set; }

	/// <summary>
	/// Показать ожидающему игроку окно драфта, пока выбирает соперник (онлайн).
	/// count — сколько карт у соперника на выбор: видно только их количество, сами карты рубашкой.
	/// collection — что набрал этот игрок (его кнопка «Колода»), opponent — соперник (видны его герои).
	/// </summary>
	public void Watch(string title, string hint, int count, PackedScene cardScene, DraftCollection collection, DraftCollection opponent)
	{
		_title.Text = title;
		_hint.Text = hint;
		_selected.Clear();
		_result = null;
		_scene = cardScene;
		_options.Clear();
		_mulligan = false;
		IsWatching = true;
		_confirmButton.Hide();

		Clear(_cards);
		for (int i = 0; i < count; i++)
		{
			// Id карты не передаём вовсе: какую-то «пустую» карту рисуем просто рубашкой.
			var card = cardScene.Instantiate<Card>();
			DealOption(card, true, "?");
			card.SetFaceDown(true);
		}

		ShowCollection(collection, opponent, cardScene);
		Show();
	}

	/// <summary>Соперник выбрал — убрать окно просмотра. Если окно открыто для своего выбора, не трогаем.</summary>
	public void StopWatching(int taken = 0)
	{
		if (!IsWatching)
			return;

		if (taken > 0) FlyPicks(_options.Take(taken), false, taken == 2);
		IsWatching = false;
		Hide();
	}

	/// <summary>Карта с подписью-названием под ней: на самой карте пока только картинка. Длинное название переносится.</summary>
	private static VBoxContainer Captioned(Card card, int maxChars, string caption = null)
	{
		var column = new VBoxContainer();
		column.AddChild(card);

		var name = new Label
		{
			Text = caption ?? TextWrap.Wrap(card.Data.Name, maxChars),
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		name.AddThemeFontSizeOverride("font_size", 11);
		column.AddChild(name);
		return column;
	}

	// ───────── Боковые панели ─────────

	private void ShowCollection(DraftCollection collection, DraftCollection opponent, PackedScene cardScene)
	{
		_heroesPanel.Visible = collection != null;
		_deckPanel.Visible = collection != null;
		if (collection == null)
			return;

		// Слева сверху свои герои: стартовый — в золотой рамке с подписью «на поле».
		FillHeroes(_heroList, _noHeroes, collection.Heroes, collection.StartHero, cardScene);
		
		_enemyHeroList.Visible = false;
		_noEnemyHeroes.Visible = false;

		// Справа кнопка колоды: само окно с картами откроет бой (то же окно, что у колоды в партии).
		_deckIds = collection.Cards.ToArray();
		_deckButton.Text = $"Колода\n{_deckIds.Length}";
		_deckButton.Disabled = _deckIds.Length == 0;
	}

	private void FillHeroes(HBoxContainer list, Label empty, IReadOnlyList<string> heroIds, string startHero, PackedScene cardScene)
	{
		Clear(list);
		empty.Visible = heroIds.Count == 0;
		foreach (string id in heroIds)
		{
			var hero = cardScene.Instantiate<Card>();
			hero.Setup(id);
			hero.RightClicked += c => EmitSignal(SignalName.CardDetailsRequested, c);
			hero.Clicked += c => EmitSignal(SignalName.CardDetailsRequested, c); // Выбирать тут нечего — клик тоже открывает.
			VBoxContainer captioned = Captioned(hero, TextLimits.MaxCharsDraftHeroName);
			list.AddChild(id == startHero ? GoldFrame(captioned) : captioned);
		}
	}

	/// <summary>Золотая рамка вокруг героя, который начнёт матч на поле.</summary>
	private static PanelContainer GoldFrame(Control content)
	{
		var style = new StyleBoxFlat { BgColor = new Color(0, 0, 0, 0), BorderColor = GoldColor };
		style.SetBorderWidthAll(3);
		style.SetContentMarginAll(4);
		style.SetCornerRadiusAll(4);

		var frame = new PanelContainer { TooltipText = "Этот герой начнёт матч на поле" };
		frame.AddThemeStyleboxOverride("panel", style);
		frame.AddChild(content);

		var label = new Label { Text = "на поле", HorizontalAlignment = HorizontalAlignment.Center };
		label.AddThemeFontSizeOverride("font_size", 10);
		label.AddThemeColorOverride("font_color", GoldColor);
		content.AddChild(label);
		return frame;
	}

	private static void Clear(Node container)
	{
		// RemoveChild сразу, QueueFree удалит узел в конце кадра.
		foreach (Node child in container.GetChildren())
		{
			container.RemoveChild(child);
			child.QueueFree();
		}
	}

	// ───────── Выбор ─────────

	private void ToggleSelection(Card card)
	{
		if (_selected.Remove(card))
		{
			card.SetHighlight(null);
		}
		else
		{
			// Если нужна одна карта, новый клик просто меняет выбор.
			if (_count == 1 && _selected.Count == 1)
			{
				_selected[0].SetHighlight(null);
				_selected.Clear();
			}

			if (_selected.Count < _count)
			{
				_selected.Add(card);
				card.SetHighlight(SelectedColor);
			}
		}

		UpdateConfirmButton();
	}

	private void UpdateConfirmButton()
	{
		_confirmButton.Disabled = _selected.Count < _minCount || _selected.Count > _count;
		_confirmButton.Text = _minCount == _count
			? $"Готово ({_selected.Count} из {_count})"
			: $"Готово (выбрано {_selected.Count}, можно до {_count})";
	}

	private void OnConfirmPressed()
	{
		if (_mulligan || _draftPick) FlyPicks(_selected, _down, _draftPick && _count == 2);
		List<string> ids = _selected.Select(c => _mulligan ? _options.IndexOf(c).ToString() : c.Data.Id).ToList();
		Hide();
		TaskHelpers.CompleteInline(_result, ids);
	}
}
