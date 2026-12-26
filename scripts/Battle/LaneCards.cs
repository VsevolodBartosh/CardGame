using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Контейнер карт одной линии. Раньше это был HBoxContainer: он просто ставил карты подряд.
/// Теперь у каждой карты на линии есть порядковый номер — слот (Card.LaneSlot), и карта стоит
/// в своей «клетке»: x = начало ряда + номер × ширина клетки. Клеток столько, сколько карт,
/// плюс клетка 0, и весь ряд клеток стоит по центру линии. Например, 2 карты — 3 клетки (0, 1, 2)
/// посередине линии.
///
/// Клетка 0 занята невидимой картой (ZeroCard). Это не Card, а пустой Control: правила боя
/// работают только с Card, поэтому ни один игрок не может с ней ничего сделать.
/// На неё указывает стрелка нападения на линию.
///
/// Как устроен свой контейнер в Godot: наследуемся от Container и в уведомлении
/// NotificationSortChildren сами расставляем детей через FitChildInRect.
/// Godot присылает это уведомление, когда дети добавились, пропали, изменили размер
/// или когда мы сами вызвали QueueSort().
/// </summary>
public partial class LaneCards : Container
{
	/// <summary>
	/// Размер карты на линии: по высоте — вся высота линии, ширина — в тех же пропорциях,
	/// что у обычной карты (70 × 98). Высоту линии задаёт сцена (test_battle.tscn), поэтому
	/// стоит поменять высоту линии в редакторе — карты подстроятся сами.
	/// </summary>
	public Vector2 CardSize
	{
		get
		{
			float height = Size.Y;
			if (height < Card.NormalSize.Y)
				return Card.NormalSize; // Линия ещё не разложена (Size = 0) или слишком низкая.

			float width = Mathf.Round(height * Card.NormalSize.X / Card.NormalSize.Y);
			return new Vector2(width, height);
		}
	}

	/// <summary>Ширина клетки: по повёрнутой карте, чтобы поворот не сдвигал соседей.</summary>
	public float SlotWidth => CardSize.Y + Card.TappedExtraWidth;

	/// <summary>Промежуток между клетками и отступ от края линии.</summary>
	public const float Gap = 4f;
	public const float Padding = 4f;

	/// <summary>Невидимая карта под номером 0.</summary>
	public Control ZeroCard { get; private set; }

	public override void _Ready()
	{
		ZeroCard = new Control
		{
			Name = "Slot0",
			CustomMinimumSize = Card.NormalSize, // Потом станет размером карты на линии (CardSize).
			MouseFilter = MouseFilterEnum.Ignore,    // Клики и брошенные карты проходят сквозь неё к линии.
		};
		// InternalMode.Front: «внутренний» ребёнок. GetChildren() его не возвращает,
		// поэтому он не мешает коду, который перебирает карты линии или меняет их порядок (MoveChild).
		AddChild(ZeroCard, false, InternalMode.Front);
	}

	public override void _Notification(int what)
	{
		if (what != NotificationSortChildren || ZeroCard == null)
			return;

		// Все карты линии (и невидимая карта 0) — размера CardSize. Если размер поменялся,
		// карта сама попросит пересчитать линию ещё раз, и во второй раз ничего уже не изменится.
		Vector2 cardSize = CardSize;
		ZeroCard.CustomMinimumSize = cardSize;
		foreach (Card card in GetChildren().OfType<Card>())
			card.SetBaseSize(cardSize);

		// Локальная нумерация не меняет игровые слоты и порядок карт у другого игрока.
		var cards = GetChildren().OfType<Card>().Where(c => c.Visible && c.VisibleToViewer)
			.OrderBy(c => c.LaneSlot).ToList();
		int slotCount = cards.Count + 1;

		// Если клеток больше, чем влезает в линию, сужаем их (карты немного наедут друг на друга),
		// чтобы линия не вылезала за свои границы.
		float pitch = SlotWidth + Gap;
		float available = Size.X - Padding * 2;
		if (slotCount * pitch > available)
			pitch = available / slotCount;

		// Начало ряда: ряд шириной slotCount клеток ставим по центру линии.
		float start = Padding + (available - slotCount * pitch) / 2;

		Place(ZeroCard, 0, start, pitch);
		for (int i = 0; i < cards.Count; i++)
			Place(cards[i], i + 1, start, pitch);
	}

	/// <summary>Поставить элемент по центру его клетки.</summary>
	private void Place(Control child, int slot, float start, float pitch)
	{
		Vector2 size = child.GetCombinedMinimumSize();
		float x = start + slot * pitch + (pitch - size.X) / 2;
		float y = (Size.Y - size.Y) / 2;
		FitChildInRect(child, new Rect2(new Vector2(x, y), size));
		if (child is Card card) card.LayoutMotion(false);
	}

	// Ширину линии задаёт сцена; контейнер просит только высоту карты.
	public override Vector2 _GetMinimumSize() => new(0, Card.NormalSize.Y);
}
