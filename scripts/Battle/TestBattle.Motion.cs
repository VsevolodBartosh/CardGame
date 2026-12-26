using Godot;

namespace CardGame;

public partial class TestBattle
{
	private static Vector2 Point(Control node) => node.GetGlobalRect().GetCenter();
	private bool BottomSeat(PlayerState p) => p == (_localPlayer ?? _bottomPlayer);

	private static void FlyAway(Card copy, Vector2 destination, Vector2? lift = null, Vector2? via = null, double delay = 0)
	{
		Tween tween = copy.CreateTween().SetTrans(Tween.TransitionType.Cubic);
		if (delay > 0) tween.TweenInterval(delay);
		if (lift is { } up)
			tween.TweenProperty(copy, "global_position", up - copy.PivotOffset, 0.17).SetEase(Tween.EaseType.Out);
		if (via is { } impact)
			tween.TweenProperty(copy, "global_position", impact - copy.PivotOffset, 0.26).SetEase(Tween.EaseType.InOut);
		tween.TweenProperty(copy, "global_position", destination - copy.PivotOffset, 0.32).SetEase(Tween.EaseType.InOut);
		tween.Parallel().TweenProperty(copy, "scale", Vector2.One * 0.32f, 0.32).SetEase(Tween.EaseType.In);
		tween.Parallel().TweenProperty(copy, "modulate:a", 0f, 0.14).SetDelay(0.18);
		tween.TweenCallback(Callable.From(copy.QueueFree));
	}

	// Координаты нужны до удаления карты. У карт из сброса нет узла на поле.
	private Vector2? EffectOrigin(Card card)
	{
		if (!card.VisibleToViewer) return null;
		if (card.Departure is { } start) return start;
		if (card.HostCard is { } host) return EffectOrigin(host);
		if (card.SourceGraveyard is { } pile) return EffectOrigin(pile);
		if (!card.IsInsideTree()) return Point((card.OwnerPlayer ?? card.Player).DiscardButton);
		if (card.GetParent() == card.Player.Advantages) return Point(card.Player.AdvantagesTitle);
		return (card.StackLeader ?? card).VisualCenter;
	}

	private void AnimateTransfer(string id, PlayerState owner, Vector2? from, Control destination,
		double delay = 0, bool back = false)
	{
		if (from is not { } start) return;
		var copy = CardScene.Instantiate<Card>();
		copy.Player = owner;
		copy.MouseFilter = MouseFilterEnum.Ignore;
		if (!back) copy.Setup(id);
		copy.SetFaceDown(back);
		AddChild(copy);
		copy.SetBaseBorder(ColorFor(owner));
		copy.ZIndex = 60;
		copy.PivotOffset = copy.Size / 2;
		copy.GlobalPosition = start - copy.PivotOffset;
		FlyAway(copy, Point(destination), delay: delay);
	}

	private void AnimateDraw(Card card, Vector2 from, double delay = 0, bool returning = false)
	{
		// The hand clips its contents. A separate copy can cross its edge.
		Card copy = card.Snapshot(CardScene, this, !returning);
		copy.GlobalPosition = from - copy.PivotOffset;
		if (_mulliganed.Count != 0)
		{
			// Раздача на поле не перекрывает отдельное окно пересдачи.
			copy.ZIndex = 0;
			MoveChild(copy, _draftView.GetIndex());
		}
		card.SetArrivalHidden(true);
		Tween tween = copy.CreateTween();
		if (delay > 0) tween.TweenInterval(delay);
		tween.TweenMethod(Callable.From<float>(t =>
		{
			if (!IsInstanceValid(card) || card.GetParent() != card.Player.Hand)
			{
				copy.Hide();
				if (IsInstanceValid(card)) card.SetArrivalHidden(false);
				return;
			}
			bool back = returning ? t > 0.55f && (card.IsFaceDown || !IsLocal(card.Player))
				: t < 0.44f || card.IsFaceDown || !IsLocal(card.Player);
			if (copy.IsFaceDown != back) copy.SetFaceDown(back);
			copy.GlobalPosition = from.Lerp(Point(card), Mathf.SmoothStep(0, 1, t)) - copy.PivotOffset;
		}), 0f, 1f, 0.34);
		tween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(card)) card.SetArrivalHidden(false);
			copy.QueueFree();
		}));
	}

	// Stacked members skip LaneCards.LayoutMotion, so fly a copy to their leader.
	private void AnimateStackEntry(Card card)
	{
		if (card.Departure is not { } start || card.StackLeader is not { } leader) return;
		card.Depart(null);
		if (!card.VisibleToViewer) return;
		Card copy = card.Snapshot(CardScene, this);
		copy.GlobalPosition = start - copy.PivotOffset;
		Tween tween = copy.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		tween.TweenMethod(Callable.From<float>(t =>
		{
			if (IsInstanceValid(leader) && leader.IsInsideTree())
				copy.GlobalPosition = start.Lerp(Point(leader), t) - copy.PivotOffset;
		}), 0f, 1f, 0.34);
		tween.TweenCallback(Callable.From(copy.QueueFree));
	}

	private void AnimateCast(Card card, PlayerState player, Card target, Lane lane)
	{
		if (!card.Data.IsPayment && !card.Data.Is(CardType.Spell) && !card.Data.Is(CardType.Enchantment))
			return;
		Vector2 from = card.HandOrigin ?? card.VisualCenter;
		Vector2 up = new(from.X, BottomSeat(player) ? Size.Y - 130 : 130);
		Control destination = card.Data.IsPayment ? player.ManaPool
			: target?.HostCard ?? target ?? (Control)lane?.Panel;
		Card copy = card.Snapshot(CardScene, this);
		copy.GlobalPosition = from - copy.PivotOffset;
		Vector2 impact = destination != null ? Point(destination) : Point(this);
		if (card.Data.ReturnsToDeck)
			FlyAway(copy, Point(player.DeckButton), up, impact);
		else
			FlyAway(copy, impact, up);
	}

	private void AnimateDeath(Card card, Control destination)
	{
		if (!card.VisibleToViewer) return;
		if (_combat != null)
		{
			_combat.Deaths[card] = destination == null ? null : Point(destination);
			return;
		}
		if (!card.IsVisibleInTree()) return;
		FlyAway(card.Snapshot(CardScene, this), destination == null ? card.VisualCenter : Point(destination));
	}

	public void GainMana(Card source, PlayerState player, ManaType type, int amount)
	{
		player.AddMana(type, amount);
		if (amount <= 0 || !IsInstanceValid(source) || !source.IsCreature || !source.VisibleToViewer || !source.IsInsideTree())
			return;
		var square = new ColorRect
		{
			Size = new Vector2(14, 14), Color = type.ToColor(), MouseFilter = MouseFilterEnum.Ignore, ZIndex = 85
		};
		AddChild(square);
		// Только что разыгранная карта ещё не получила координаты от контейнера.
		bool arriving = source.Departure.HasValue;
		Vector2 origin = source.Departure ?? (source.StackLeader ?? source).VisualCenter;
		square.Hide();
		Tween tween = square.CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
		if (arriving) tween.TweenInterval(0.31);
		tween.TweenCallback(Callable.From(() =>
		{
			if (IsInstanceValid(source) && source.IsInsideTree())
			{
				if (!source.VisibleToViewer) return;
				origin = (source.StackLeader ?? source).VisualCenter;
			}
			square.GlobalPosition = origin - square.Size / 2;
			square.Show();
		}));
		tween.TweenProperty(square, "global_position", Point(player.ManaPool) - square.Size / 2, 0.45);
		tween.TweenCallback(Callable.From(square.QueueFree));
	}

	private void Shield(Card card)
	{
		if (!card.VisibleToViewer || !card.IsInsideTree()) return;
		float width = card.BaseSize.X * 0.78f;
		var icon = new TextureRect
		{
			Texture = GD.Load<Texture2D>("res://art/symbols/Shield.png"),
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
			Size = Vector2.One * width, PivotOffset = Vector2.One * width / 2,
			Scale = Vector2.One * 0.5f, ZIndex = 80, MouseFilter = MouseFilterEnum.Ignore
		};
		AddChild(icon);
		icon.GlobalPosition = (card.StackLeader ?? card).VisualCenter - icon.PivotOffset;
		Tween tween = icon.CreateTween();
		tween.TweenProperty(icon, "scale", Vector2.One, 0.18).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
		tween.TweenProperty(icon, "modulate:a", 0f, 0.25).SetDelay(0.24);
		tween.TweenCallback(Callable.From(icon.QueueFree));
	}

	private Card _peekTarget, _shieldTarget;
	private ulong _nextShieldTime;
	private void DragFeedback(Card dragged, Lane lane, Card target)
	{
		Card blocked = null, retreat = null;
		if (dragged != null && target is { IsCreature: true } && lane != null)
		{
			if (dragged.GetParent() == ActingPlayer.Hand)
			{
				if ((dragged.Data.Is(CardType.Spell) || dragged.Data.Is(CardType.Enchantment))
					&& !CanBeTargetedBy(target, dragged.Player)) blocked = target;
			}
			else if (_phase == BattlePhase.Attack && target.HasRetreat && dragged.IsCreature
				&& CanAttack(dragged, lane, target) && lane != target.Player.NearestLane)
				retreat = target;
		}
		if (blocked != null && (blocked != _shieldTarget || Time.GetTicksMsec() >= _nextShieldTime))
		{
			Shield(blocked);
			_shieldTarget = blocked;
			_nextShieldTime = Time.GetTicksMsec() + 750;
		}
		if (dragged == null) _shieldTarget = null;
		if (_peekTarget == retreat) return;
		if (IsInstanceValid(_peekTarget)) _peekTarget.Peek(0);
		_peekTarget = retreat;
		if (retreat != null) retreat.Peek(retreat.BaseSize.Y * (BottomSeat(retreat.Player) ? 0.5f : -0.5f));
	}
}
