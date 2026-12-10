using System;
using Godot;

namespace CardGame;

/// <summary>
/// Рука игрока на экране. Корень — панель PlayerHand или EnemyHand в test_battle.tscn.
///
/// Обычно рука свёрнута: она в три раза ниже прежнего и видны только «кончики» карт.
/// Клик по кончикам разворачивает руку до прежней высоты — она наезжает на ближнюю линию.
/// Сворачивается рука сама: когда из неё начали тащить карту (розыгрыш) или кликнули мимо руки.
///
/// Как сделано «видны только кончики»:
///   PlayerHand (эта панель, высота меняется)
///   ├── Clip   — обычный Control с clip_contents: всё, что вылезает за него, не рисуется;
///   │   └── Cards — ряд карт. Он не может быть ниже карты (84), поэтому вылезает из Clip
///   │              вниз (у нижней руки) или вверх (у верхней) и обрезается.
///   └── Tips   — прозрачная кнопка поверх свёрнутой руки: ловит клик «развернуть».
/// Свёрнутая рука — просто для глаз. Карты, их порядок и все правила остаются прежними.
/// </summary>
public partial class HandView : PanelContainer
{
	/// <summary>
	/// true — рука стоит вверху экрана и разворачивается вниз (EnemyHand).
	/// false — внизу экрана и разворачивается вверх (PlayerHand). Задаётся в инспекторе.
	/// </summary>
	[Export]
	public bool ExpandsDown { get; set; }

	/// <summary>Высота свёрнутой руки: в три раза меньше развёрнутой.</summary>
	[Export]
	public float CollapsedHeight { get; set; } = 37f;

	/// <summary>Высота развёрнутой руки — прежняя высота руки.</summary>
	[Export]
	public float ExpandedHeight { get; set; } = 110f;

	/// <summary>
	/// Можно ли сейчас свернуть руку кликом мимо неё. TestBattle говорит «нельзя», пока открыто окно
	/// (подробности карты, выбор, оплата): клик по окну — не повод прятать руку.
	/// </summary>
	public Func<bool> CanCollapseOnOutsideClick { get; set; }

	private HBoxContainer _cards;
	private Control _clip;
	private Button _tips;

	/// <summary>Ряд карт руки. Сюда TestBattle кладёт и отсюда берёт карты.</summary>
	public HBoxContainer Cards => _cards ??= GetNode<HBoxContainer>("Clip/Cards");

	public bool Expanded { get; private set; }

	/// <summary>
	/// Где стоит развёрнутая рука (в координатах родителя). Окно оплаты встаёт сюда,
	/// поверх руки соперника, даже когда та свёрнута.
	/// </summary>
	public Rect2 ExpandedRect => ExpandsDown
		? new Rect2(OffsetLeft, OffsetTop, Size.X, ExpandedHeight)
		: new Rect2(OffsetLeft, OffsetBottom - ExpandedHeight, Size.X, ExpandedHeight);

	public override void _Ready()
	{
		_clip = GetNode<Control>("Clip");
		_tips = GetNode<Button>("Tips");
		_tips.Pressed += Expand;

		// Ряд карт прижат к той стороне руки, что ближе к краю экрана. Когда рука свёрнута,
		// ряд выше её и вылезает в сторону поля: Clip обрезает лишнее, остаются кончики карт.
		// GrowDirection — куда растёт элемент, если ему мало места: Begin — вверх, End — вниз.
		Cards.GrowVertical = ExpandsDown ? GrowDirection.Begin : GrowDirection.End;

		ApplyHeight();
	}

	public void Expand() => SetExpanded(true);

	public void Collapse() => SetExpanded(false);

	private void SetExpanded(bool expanded)
	{
		if (Expanded == expanded)
			return;

		Expanded = expanded;
		ApplyHeight();
	}

	/// <summary>
	/// Сторона руки у края экрана стоит на месте, двигается сторона, обращённая к полю.
	/// У узлов с layout_mode = 0 (позиция) отступы Offset… — это и есть координаты краёв.
	/// </summary>
	private void ApplyHeight()
	{
		float height = Expanded ? ExpandedHeight : CollapsedHeight;
		if (ExpandsDown)
			OffsetBottom = OffsetTop + height;
		else
			OffsetTop = OffsetBottom - height;

		_tips.Visible = !Expanded;
	}

	/// <summary>
	/// Клик мимо развёрнутой руки сворачивает её. _Input получает событие раньше всех элементов
	/// интерфейса, и мы его не «съедаем»: клик всё равно дойдёт до линии, карты или кнопки.
	/// </summary>
	public override void _Input(InputEvent @event)
	{
		if (!Expanded || @event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
			return;

		// GetGlobalMousePosition — в тех же координатах, что и GetGlobalRect (с учётом растяжения окна).
		if (GetGlobalRect().HasPoint(GetGlobalMousePosition()))
			return;

		if (CanCollapseOnOutsideClick?.Invoke() ?? true)
			Collapse();
	}
}
