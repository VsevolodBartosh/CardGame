using Godot;
using System.Linq;

namespace CardGame;

public partial class Card
{
	// Layout and hit tests keep their real slots. Only the frame is displaced.
	private Vector2? _slotCenter;
	internal Vector2? Departure { get; private set; }
	private Vector2 _slide;
	private float _recoil, _peek;
	private Tween _slideTween, _shakeTween, _peekTween;
	internal Vector2 VisualCenter => GetGlobalRect().GetCenter() + _slide + Vector2.Down * _peek;
	internal Vector2? HandOrigin { get; set; }
	internal void SetArrivalHidden(bool hidden) => _frame.Modulate = new Color(1, 1, 1, hidden ? 0 : 1);
	internal void Depart(Vector2? point) => Departure = point;
	internal int? DisplayStackCount { get; private set; }
	internal CardData[] DisplayAttachments { get; private set; }

	private void PositionFrame()
	{
		if (_frame == null) return;
		_frame.Position = (Size - _frame.Size) / 2 + _slide + new Vector2(_recoil, _peek);
		_frame.ZIndex = _slide.IsZeroApprox() && Mathf.IsZeroApprox(_peek) ? 0 : 2;
	}

	internal void LayoutMotion(bool hand)
	{
		Vector2 center = GetGlobalRect().GetCenter();
		Vector2 start = Departure ?? (_slotCenter ?? center);
		bool arriving = Departure.HasValue;
		Departure = null;
		_slotCenter = center;
		if (hand) start.Y = center.Y;
		if (center.IsEqualApprox(start) && !arriving) return;
		_slideTween?.Kill();
		Vector2 delta = start - center + (arriving ? Vector2.Zero : _slide);
		_slide = VisibleToViewer ? delta : Vector2.Zero;
		PositionFrame();
		if (_slide.IsZeroApprox()) return;
		_slideTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
		_slideTween.TweenMethod(Callable.From<Vector2>(v => { _slide = v; PositionFrame(); }),
			_slide, Vector2.Zero, arriving ? 0.34 : 0.22);
	}

	internal void EnterFromLeft(double delay)
	{
		_slide = Vector2.Left * GetViewportRect().Size.X;
		PositionFrame();
		_slideTween = CreateTween().SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
		_slideTween.TweenMethod(Callable.From<Vector2>(v => { _slide = v; PositionFrame(); }),
			_slide, Vector2.Zero, 0.38).SetDelay(delay);
	}

	internal void Shake()
	{
		if (!IsInsideTree() || !VisibleToViewer) return;
		_shakeTween?.Kill();
		_shakeTween = CreateTween();
		_shakeTween.TweenMethod(Callable.From<float>(t =>
		{
			_recoil = 4f * (1 - t) * Mathf.Sin(6 * Mathf.Pi * t);
			PositionFrame();
		}), 0f, 1f, 0.26);
	}

	internal void Peek(float offset)
	{
		_peekTween?.Kill();
		_peekTween = CreateTween().SetTrans(Tween.TransitionType.Sine);
		_peekTween.TweenMethod(Callable.From<float>(v => { _peek = v; PositionFrame(); }), _peek, offset, 0.24);
	}

	// A temporary visual copy never owns attachments or participates in play.
	internal Card Snapshot(PackedScene scene, Control layer, bool back = false)
	{
		var copy = scene.Instantiate<Card>();
		copy.MouseFilter = MouseFilterEnum.Ignore;
		copy.Player = Player;
		if (Data != null)
		{
			copy.Setup(Data.Id);
			copy.CurrentHealth = CurrentHealth;
			copy.DoorLeft = DoorLeft;
			copy.IsTapped = IsTapped;
			copy.IsPoisoned = IsPoisoned;
			copy.StunTurns = StunTurns;
			copy.PreparingBy = PreparingBy;
			copy.IsBlinded = IsBlinded;
			copy.ImmobilizedBy = ImmobilizedBy;
			copy.TurnsToDeath = TurnsToDeath;
			copy.DisplayAttachments = Attachments.Select(a => a.Data).ToArray();
			copy.DisplayStackCount = StackMembers.Count + 1;
			copy.InvisibleTurnsLeft = InvisibleTurnsLeft;
			copy.DisplayStats = (Attack, Defense, Block);
		}
		copy.SetFaceDown(back);
		layer.AddChild(copy);
		copy.SetBaseSize(BaseSize);
		copy.Size = copy.CustomMinimumSize;
		copy.PivotOffset = copy.Size / 2;
		copy.SetBaseBorder(_normalBorder);
		copy.GlobalPosition = VisualCenter - copy.PivotOffset;
		copy.ZIndex = 60;
		return copy;
	}

	internal (int Attack, int Defense, int Block)? DisplayStats { get; private set; }
}
