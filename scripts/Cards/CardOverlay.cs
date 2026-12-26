using Godot;
using System;
using System.Collections.Generic;

namespace CardGame;

/// <summary>Общий слой карты на поле и в окне подробностей.</summary>
internal static class CardOverlay
{
	private static readonly Dictionary<string, Texture2D> Symbols = new();
	private static readonly Vector2[] Circle = CreateCircle();

	private static Vector2[] CreateCircle()
	{
		var points = new Vector2[40];
		for (int i = 0; i < points.Length; i++)
			points[i] = Vector2.FromAngle(Mathf.Tau * i / points.Length);
		return points;
	}

	private static float Radius(Vector2 size) => size.X * 0.32f;
	private static float Step(Vector2 size) => (size.Y - 2 * Radius(size)) / 4;

	public static Rect2 AttachmentRect(Vector2 size, int index, int count)
	{
		float step = (size.Y - 2 * Radius(size)) / Math.Max(4, count);
		return new Rect2(0, Radius(size) + index * step, step, step);
	}

	public static void Draw(Control view, Card card)
	{
		if (!GodotObject.IsInstanceValid(card) || card.Data == null) return;
		Vector2 size = view.Size;
		float r = Radius(size);
		if (r <= 0 || Step(size) <= 0) return;

		void Number(int value, Vector2 center, float height, Color color, bool outline = false)
		{
			Font font = view.GetThemeDefaultFont();
			string text = value.ToString();
			int px = Math.Max(1, Mathf.RoundToInt(height * (text.Length > 1 ? 0.8f : 1)));
			float width = font.GetStringSize(text, fontSize: px).X;
			Vector2 pos = (center + new Vector2(-width, font.GetAscent(px) - font.GetDescent(px)) / 2).Round();
			if (outline) view.DrawStringOutline(font, pos, text, fontSize: px, size: 3, modulate: Colors.Black);
			view.DrawString(font, pos, text, fontSize: px, modulate: color);
		}

		void Corner(Vector2 origin, float x, float y, Color color, int value)
		{
			Vector2 inward = new(x, y);
			var points = new Vector2[12];
			points[0] = origin;
			for (int i = 0; i <= 10; i++)
				points[i + 1] = origin + Circle[i] * inward * r;
			view.DrawColoredPolygon(points, color);
			Number(value, origin + inward * (r * 0.42f), r * 0.58f, Colors.White);
		}

		if (card.IsCreature && !card.IsBuilding)
		{
			Corner(Vector2.Zero, 1, 1, new Color("cc3333"), card.DisplayStats?.Attack ?? card.Attack);
			Corner(new Vector2(size.X, 0), -1, 1, new Color("4073d9"), card.DisplayStats?.Defense ?? card.Defense);
		}
		if (card.IsCreature || card.IsBuilding)
		{
			Corner(new Vector2(0, size.Y), 1, -1, new Color("278940"), card.CurrentHealth);
			Corner(size, -1, -1, new Color("686879"), card.IsBuilding ? card.DoorLeft : card.DisplayStats?.Block ?? card.Block);
		}

		int count = card.DisplayStackCount ?? (card.StackMembers.Count + 1);
		if (count > 1)
		{
			Vector2 center = new(size.X / 2, r * 0.51f);
			view.DrawCircle(center, r * 0.48f, Colors.White, antialiased: true);
			Number(count, center, r * 0.65f, Colors.Black);
		}

		int attachmentCount = card.DisplayAttachments?.Length ?? card.Attachments.Count;
		for (int i = 0; i < attachmentCount; i++)
		{
			CardData data = card.DisplayAttachments?[i] ?? card.Attachments[i].Data;
			string icon = data.Is(CardType.Enchantment) ? "Chars" : data.Is(CardType.Equipment) ? "Weapons" : "Alls";
			Symbol(view, AttachmentRect(size, i, attachmentCount), icon);
		}

		var statuses = new List<string>();
		if (card.IsPreparing) statuses.Add("Podgotovka");
		if (card.IsStunned) statuses.Add("Stun");
		if (card.IsPoisoned) statuses.Add("Poison");
		if (card.IsImmobilized) statuses.Add("Alls");
		if (card.IsBlinded) statuses.Add("Alls");
		if (card.IsInvisible) statuses.Add("Alls");
		if (card.TurnsToDeath.HasValue) statuses.Add("Alls");
		float step = Step(size);
		for (int i = 0; i < Math.Min(4, statuses.Count); i++)
		{
			var rect = new Rect2(size.X - step, r + i * step, step, step);
			bool overflow = i == 3 && statuses.Count > 4;
			Symbol(view, rect, overflow ? "Alls" : statuses[i]);
			if (overflow)
				Number(statuses.Count - 3, rect.GetCenter() - Vector2.Right * step, step * 0.85f, Colors.White, true);
		}
	}

	private static void Symbol(Control view, Rect2 rect, string name)
	{
		if (!Symbols.TryGetValue(name, out Texture2D texture))
			Symbols[name] = texture = GD.Load<Texture2D>($"res://art/symbols/{name}.png");
		Vector2 center = rect.GetCenter();
		float radius = rect.Size.X * 0.46f;
		view.DrawCircle(center, radius, Colors.White, antialiased: true);
		var points = new Vector2[Circle.Length];
		var uv = new Vector2[Circle.Length];
		for (int i = 0; i < Circle.Length; i++)
		{
			points[i] = center + Circle[i] * radius * 0.94f;
			uv[i] = (Vector2.One + Circle[i]) / 2;
		}
		view.DrawColoredPolygon(points, Colors.White, uv, texture);
	}
}
