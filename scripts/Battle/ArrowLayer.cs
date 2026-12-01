using System;
using System.Collections.Generic;
using Godot;

namespace CardGame;

/// <summary>
/// Одна стрелка на поле: откуда, куда, каким цветом и какую команду отправить по клику на неё.
/// Command == null — стрелка только для вида.
/// </summary>
public readonly record struct Arrow(Vector2 From, Vector2 To, Color Color, BattleCommand Command);

/// <summary>
/// Прозрачный слой поверх линий: рисует стрелки нападения и защиты.
/// Сам клики не ловит (MouseFilter = Ignore), чтобы не мешать перетаскиванию карт:
/// попадание по стрелке проверяет бой в TestBattle._Input через HitTest.
/// </summary>
public partial class ArrowLayer : Control
{
	private const float Width = 3f;
	private const float HeadLength = 14f;
	private const float HeadHalfWidth = 7f;
	private const float Opacity = 0.55f;

	/// <summary>Откуда брать стрелки: бой отдаёт актуальный список при каждой перерисовке.</summary>
	public Func<IReadOnlyList<Arrow>> Source { get; set; }

	// Карты двигаются (выстраиваются, поворачиваются), поэтому перерисовываем каждый кадр. Стрелок мало — это дёшево.
	public override void _Process(double delta) => QueueRedraw();

	public override void _Draw()
	{
		if (Source == null)
			return;

		foreach (Arrow source in Source())
		{
			// Полупрозрачные: под стрелкой видно карты.
			Arrow arrow = source with { Color = source.Color with { A = Opacity } };
			Vector2 direction = (arrow.To - arrow.From).Normalized();
			Vector2 side = new(-direction.Y, direction.X); // Перпендикуляр: повернули направление на 90°.
			Vector2 headBase = arrow.To - direction * HeadLength;

			DrawLine(arrow.From, headBase, arrow.Color, Width, antialiased: true);
			DrawColoredPolygon(
				[arrow.To, headBase + side * HeadHalfWidth, headBase - side * HeadHalfWidth],
				arrow.Color);
		}
	}

	/// <summary>Ближайшая к точке стрелка в пределах maxDistance пикселей. null — мимо всех.</summary>
	public static Arrow? HitTest(IEnumerable<Arrow> arrows, Vector2 point, float maxDistance = 7f)
	{
		Arrow? best = null;
		float bestDistance = maxDistance;
		foreach (Arrow arrow in arrows)
		{
			// Geometry2D сам находит ближайшую к точке точку отрезка.
			Vector2 closest = Geometry2D.GetClosestPointToSegment(point, arrow.From, arrow.To);
			float distance = closest.DistanceTo(point);
			if (distance <= bestDistance)
			{
				bestDistance = distance;
				best = arrow;
			}
		}
		return best;
	}
}
