using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace CardGame;

/// <summary>
/// Окно подробностей карты (по макету): слева картинка и характеристики,
/// справа название, типы, цена и описание способностей.
/// Названия свойств, статусы и типы маны («Любая», «Элементальная») — ссылки: клик открывает окошко
/// с пояснением из Glossary.
/// Корень сцены card_details.tscn. Разыгрывают карты перетаскиванием, здесь просмотр и активация.
/// </summary>
public partial class CardDetails : Control
{
	/// <summary>Игрок нажал кнопку активации способности abilityId этой карты.</summary>
	[Signal]
	public delegate void ActivateRequestedEventHandler(Card card, string abilityId);
	/// <summary>Игрок нажал «Снять снаряжение» в подробностях надетой карты.</summary>
	[Signal]
	public delegate void UnequipRequestedEventHandler(Card attachment);
	private Card _card;
	private VBoxContainer _activations;
	private TextureRect _image;
	private ColorRect _manaMark;
	private Control _stats;
	private Label _attack;
	private Label _defense;
	private Label _health;
	private Label _block;
	private Label _name;
	private Label _types;
	private RichTextLabel _manaCost;
	private RichTextLabel _description;
	private ScrollContainer _descriptionScroll;

	// Окошко с пояснением, которое открывается кликом по ссылке.
	private Control _termPopup;
	private VBoxContainer _termColumn;

	/// <summary>Цели ссылок текущего окна: номер в списке — это meta ссылки [url=N]. Какие пояснения показать.</summary>
	private readonly List<string[]> _links = [];

	public override void _Ready()
	{
		const string left = "Center/Columns/LeftPanel/Left";
		const string right = "Center/Columns/RightPanel/Right";

		_image = GetNode<TextureRect>($"{left}/Image");
		_manaMark = GetNode<ColorRect>($"{left}/Image/ManaMark");
		_stats = GetNode<Control>($"{left}/Stats");
		_attack = GetNode<Label>($"{left}/Stats/Attack");
		_defense = GetNode<Label>($"{left}/Stats/Defense");
		_health = GetNode<Label>($"{left}/Stats/Health");
		_block = GetNode<Label>($"{left}/Stats/Block");
		_name = GetNode<Label>($"{right}/NameBox/Name");
		_types = GetNode<Label>($"{right}/TypeRow/TypesBox/Types");
		_manaCost = GetNode<RichTextLabel>($"{right}/TypeRow/ManaBox/ManaCost");
		_descriptionScroll = GetNode<ScrollContainer>($"{right}/DescriptionBox/DescriptionColumn/Scroll");
		_description = GetNode<RichTextLabel>($"{right}/DescriptionBox/DescriptionColumn/Scroll/Description");
		_activations = GetNode<VBoxContainer>($"{right}/Activations");

		_description.MetaClicked += OnMetaClicked;
		_manaCost.MetaClicked += OnMetaClicked;
		BuildTermPopup();

		GetNode<Button>($"{right}/Buttons/CloseButton").Pressed += Close;
		GetNode<Control>("Dimmer").GuiInput += OnDimmerGuiInput;

		Hide();
	}

	/// <summary>
	/// Показать окно для карты. activatable — способности, которые сейчас можно активировать:
	/// для каждой появится своя кнопка.
	/// </summary>
	public void Open(Card card, IEnumerable<AbilityData> activatable = null, bool canUnequip = false)
	{
		_card = card;
		CardData data = card.Data;

		_image.Texture = GD.Load<Texture2D>(data.ImagePath);
		_manaMark.Visible = data.IsPayment;
		if (data.PaymentManaType is { } manaType)
			_manaMark.Color = manaType.ToColor();

		_stats.Visible = card.IsCreature || card.IsBuilding;
		_attack.Visible = !card.IsBuilding;
		_defense.Visible = !card.IsBuilding;
		_attack.Text = card.Attack.ToString();
		_defense.Text = card.Defense.ToString();
		_health.Text = card.CurrentHealth.ToString();
		_block.Text = card.IsBuilding ? card.DoorLeft.ToString() : card.Block.ToString();

		_links.Clear();
		CloseTermPopup();

		// Длинные поля переносятся на следующую строку: лимиты символов — в TextLimits.
		_name.Text = TextWrap.Wrap(data.Name, TextLimits.MaxCharsDetailsName);
		_types.Text = TextWrap.Wrap(TypesText(data), TextLimits.MaxCharsDetailsTypes);
		_manaCost.Text = "[center]"
			+ LinkMana(Escape(TextWrap.Wrap($"Цена: {CostText(data)}", TextLimits.MaxCharsDetailsManaCost)), inCost: true)
			+ "[/center]";
		_description.Text = string.Join("\n", DescriptionLines(card).Select(FormatLine));
		FitScroll(_descriptionScroll, _description, TextLimits.MaxHeightDetailsDescription);

		FillActivations(activatable ?? []);
		FillUnequip(card, canUnequip);
		Show();
	}

	public void Close()
	{
		_card = null;
		CloseTermPopup();
		Hide();
	}

	/// <summary>Одна строка описания. Terms — какие пояснения открывает ссылка; LinkName — слово, которое станет ссылкой (null — вся строка).</summary>
	private sealed record DescLine(string Text, string[] Terms = null, string LinkName = null);

	// Способности и статусы карты. Каждая строка — отдельный абзац, поэтому переносим их по отдельности.
	private static List<DescLine> DescriptionLines(Card card)
	{
		CardData data = card.Data;
		var lines = new List<DescLine>();

		if (card.Abilities.Count == 0)
			lines.Add(new DescLine("Нет способностей."));
		foreach (AbilityData ability in card.Abilities)
			lines.Add(new DescLine(AbilityLine(card, ability), ability.GlossaryTerms, ability.Name));

		void Add(string text, params string[] terms) => lines.Add(new DescLine(text, terms));
		void Blank() => lines.Add(new DescLine(""));

		if (card.IsBuilding)
		{
			Blank();
			Add($"(Прочность {card.CurrentHealth} из {card.MaxHealth}, дверь {card.DoorLeft} из {data.Door}. "
				+ "Дверь восстанавливается в начале каждой фазы трофеев.)", Glossary.Building);
		}
		if (card.ChosenTag is { } tag)
			Add($"(Выбран тип существ: {tag.ToRussian()}.)");
		if (card.InBuilding != null)
			Add($"(Внутри здания «{card.InBuilding.Data.Name}».)", Glossary.Building);
		if (card.IsTapped)
		{
			Blank();
			Add("(Карта повёрнута.)");
		}
		if (card.IsImmobilized)
			Add("(Существо обездвижено.)", Glossary.Immobilize);
		if (card.IsPreparing)
			Add("(Подготовка: не может поворачиваться и нападать.)", Glossary.Preparation);
		if (card.IsPoisoned)
			Add("(Отравлено.)", Glossary.Poison);
		if (card.TempAttack > 0)
			Add($"(Атака +{card.TempAttack} до конца хода.)");
		if (card.LaborCount > 0)
			Add($"(Трудилось раз: {card.LaborCount}.)");
		if (card.IsStunned)
			Add($"(Оглушено: пропустит разворот ещё {card.StunTurns} раз.)", Glossary.Stun);
		if (card.StackMembers.Count > 0)
			Add($"(Стопка: {card.StackMembers.Count + 1} карт. Двойной клик — разложить.)");
		if (card.StoredCards.Count > 0)
			Add($"(На карте лежит существ: {card.StoredCards.Count}.)");
		if (card.CostDiscount > 0)
			Add($"(Цена уменьшена на {card.CostDiscount}.)");
		if (card.Player != null && card.OwnerPlayer != null && card.Player != card.OwnerPlayer)
			Add($"(До конца хода под контролем: {card.Player.Name}.)");
		if (card.ChosenMana is { } chosen)
			Add($"(Выбран тип маны: {chosen.ToRussian()}.)");

		return lines;
	}

	// Перенос по лимиту, затем разметка ссылок (после переноса: теги не должны считаться символами).
	private string FormatLine(DescLine line)
	{
		string text = Escape(TextWrap.Wrap(line.Text, TextLimits.MaxCharsDetailsDescription));
		bool hasTerms = line.Terms is { Length: > 0 };

		// Весь абзац — ссылка (статусы). Ссылки на ману внутри него не нужны.
		if (hasTerms && line.LinkName == null)
			return Link(text, line.Terms);

		// Только название способности — ссылка. Название могло перенестись на новую строку,
		// поэтому между его символами допускаем перенос.
		string head = "";
		if (hasTerms)
		{
			Match name = Regex.Match(text, "^" + FlexPattern(Escape(line.LinkName)));
			if (name.Success)
			{
				head = Link(name.Value, line.Terms);
				text = text[name.Length..];
			}
		}
		return head + LinkMana(text, inCost: false);
	}

	// Шаблон слова, в котором на месте пробела может быть перенос, а внутри слова — вставленный перенос.
	private static string FlexPattern(string word) =>
		string.Join("\n?", word.Select(c => c == ' ' ? "[ \n]" : Regex.Escape(c.ToString())));

	// В BBCode скобки — служебные: заменяем на [lb] и [rb], чтобы «[N]» в тексте не ломало разметку.
	private static string Escape(string text) => text.Replace("[", "[lb]").Replace("]", "[rb]");

	private string Link(string text, string[] terms)
	{
		_links.Add(terms);
		return $"[url={_links.Count - 1}]{text}[/url]";
	}

	/// <summary>
	/// Слова «Любая» и «Элементальная» (типы маны) становятся ссылками. В цене это сами слова,
	/// в описании — «любая мана», «элементальные маны».
	/// </summary>
	private string LinkMana(string text, bool inCost)
	{
		string any = inCost
			? @"(?<!\p{L})(любая|любой|любую|любые|любых|любое)(?!\p{L})"
			: @"(?<!\p{L})(любая|любой|любую|любые)(?=\s+ман)";
		string elemental = @"(?<!\p{L})элементальн\p{L}*";

		text = Regex.Replace(text, any, m => Link(m.Value, [Glossary.AnyMana]), RegexOptions.IgnoreCase);
		return Regex.Replace(text, elemental, m => Link(m.Value, [Glossary.ElementalMana]), RegexOptions.IgnoreCase);
	}

	// ───────────── Окошко с пояснением ─────────────

	private void BuildTermPopup()
	{
		_termPopup = new Control { MouseFilter = MouseFilterEnum.Stop, Visible = false };
		_termPopup.SetAnchorsPreset(LayoutPreset.FullRect);
		_termPopup.GuiInput += OnTermPopupGuiInput;

		var dim = new ColorRect { Color = new Color(0, 0, 0, 0.5f), MouseFilter = MouseFilterEnum.Ignore };
		dim.SetAnchorsPreset(LayoutPreset.FullRect);
		_termPopup.AddChild(dim);

		var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
		center.SetAnchorsPreset(LayoutPreset.FullRect);
		_termPopup.AddChild(center);

		var style = new StyleBoxFlat
		{
			BgColor = new Color(0.13f, 0.13f, 0.16f),
			BorderColor = new Color(0.95f, 0.85f, 0.2f),
			ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 12, ContentMarginBottom = 12,
		};
		style.SetBorderWidthAll(3);
		var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
		panel.AddThemeStyleboxOverride("panel", style);
		center.AddChild(panel);

		var root = new VBoxContainer();
		root.AddThemeConstantOverride("separation", 10);
		panel.AddChild(root);

		_termColumn = new VBoxContainer();
		_termColumn.AddThemeConstantOverride("separation", 10);
		root.AddChild(_termColumn);

		var close = new Button { Text = "Закрыть", SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
		close.Pressed += CloseTermPopup;
		root.AddChild(close);

		AddChild(_termPopup); // Последним: поверх остального окна.
	}

	private void OnMetaClicked(Variant meta)
	{
		if (int.TryParse(meta.AsString(), out int index) && index >= 0 && index < _links.Count)
			ShowTerms(_links[index]);
	}

	private void ShowTerms(string[] terms)
	{
		foreach (Node child in _termColumn.GetChildren())
		{
			_termColumn.RemoveChild(child);
			child.QueueFree();
		}

		foreach (string term in terms.Distinct())
		{
			if (!Glossary.Terms.TryGetValue(term, out string explanation))
				continue;

			var title = new Label { Text = term };
			title.AddThemeColorOverride("font_color", new Color(0.95f, 0.85f, 0.2f));
			_termColumn.AddChild(title);

			_termColumn.AddChild(new Label
			{
				Text = explanation,
				AutowrapMode = TextServer.AutowrapMode.WordSmart,
				CustomMinimumSize = new Vector2(340, 0),
			});
		}

		_termPopup.Visible = _termColumn.GetChildCount() > 0;
	}

	private void CloseTermPopup()
	{
		if (_termPopup != null)
			_termPopup.Visible = false;
	}

	// Клик мимо окошка закрывает только его, а не всю карту.
	private void OnTermPopupGuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
			CloseTermPopup();
	}

	// «Существо, Герой — Демон»: тип карты, отметка героя, затем тэги.
	private static string TypesText(CardData data)
	{
		var kinds = data.Types.Select(t => t.ToRussian()).ToList();
		if (data.IsHero)
			kinds.Add("Герой");

		string text = kinds.Count == 0 ? "—" : string.Join(", ", kinds);
		if (data.Tags.Length > 0)
			text += " — " + string.Join(", ", data.Tags.Select(t => t.ToRussian()));
		return text;
	}

	// У выстрела с боезапасом показываем, сколько выстрелов осталось.
	private static string AbilityLine(Card card, AbilityData ability)
	{
		string line = $"{ability.Name}: {ability.Description}";
		if (ability.Shot != null && card.AmmoLeft(ability) is { } left)
			line += $" Осталось выстрелов: {left}.";
		return line;
	}

	// «2 Золото или 1 Вера»: основная цена и альтернативные через «или».
	private static string CostText(CardData data)
	{
		if (data.XCost)
			return "X";

		var main = new CostOption { Mana = data.Cost, Labor = data.LaborCost, Discard = data.DiscardCost };
		string text = data.Cost.Length == 0 && data.LaborCost == 0 && data.DiscardCost == 0 ? "0" : main.ToString();
		foreach (CostOption alt in data.AlternativeCosts)
			text += $" или {alt}";
		return text;
	}
	private void FillUnequip(Card card, bool canUnequip)
	{
		if (!card.Data.Is(CardType.Equipment) || card.HostCard == null)
			return;

		if (card.IsCursed)
		{
			var label = new Label { Text = "Проклято: снять нельзя." };
			label.AddThemeColorOverride("font_color", new Color(0.75f, 0.55f, 0.55f));
			_activations.AddChild(label);
			return;
		}

		if (!canUnequip) return;

		var button = new Button { Text = "Снять снаряжение" };
		button.Pressed += () => OnUnequipPressed(card);
		_activations.AddChild(button);
	}

	private void OnUnequipPressed(Card attachment)
	{
		Close();
		EmitSignal(SignalName.UnequipRequested, attachment);
	}
	
	private void FillActivations(IEnumerable<AbilityData> abilities)
	{
		foreach (Node child in _activations.GetChildren())
		{
			_activations.RemoveChild(child);
			child.QueueFree();
		}

		foreach (AbilityData ability in abilities)
		{
			var button = new Button { Text = $"Активировать: {ability.Name}" };
			button.Pressed += () => OnActivatePressed(ability.Id);
			_activations.AddChild(button);
		}
	}

	/// <summary>
	/// Высота окна прокрутки: по тексту, но не больше maxHeight. Короткий текст — окно маленькое
	/// и без полосы прокрутки, длинный — окно maxHeight, а остальное прокручивается.
	/// Перенос строк делаем сами (TextWrap), поэтому нужная высота текста известна сразу.
	/// </summary>
	private const float ScrollBarSpace = 16f;

	private static void FitScroll(ScrollContainer scroll, Control text, float maxHeight)
	{
		// Ширина — по тексту плюс место под полосу прокрутки, чтобы она не наезжала на буквы.
		Vector2 textSize = text.GetCombinedMinimumSize();
		scroll.CustomMinimumSize = new Vector2(textSize.X + ScrollBarSpace, Mathf.Min(textSize.Y, maxHeight));
		scroll.ScrollVertical = 0; // Новое описание — с начала.
	}

	private void OnActivatePressed(string abilityId)
	{
		Card card = _card;
		Close();
		EmitSignal(SignalName.ActivateRequested, card, abilityId);
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (Visible && @event.IsActionPressed("ui_cancel"))
		{
			if (_termPopup.Visible)
				CloseTermPopup(); // Esc закрывает сначала пояснение.
			else
				Close();
			GetViewport().SetInputAsHandled();
		}
	}

	// Клик по затемнённому фону вокруг окна закрывает его.
	private void OnDimmerGuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
			Close();
	}
}
