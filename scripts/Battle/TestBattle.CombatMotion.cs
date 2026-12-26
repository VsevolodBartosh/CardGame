using Godot;
using System.Collections.Generic;
using System.Linq;

namespace CardGame;

public partial class TestBattle
{
	// Replay the simultaneous calculation locally. Never await a visual timer in a network command.
	private sealed class CombatView
	{
		public readonly Dictionary<Card, Card> Copies = new();
		public readonly Dictionary<Card, Vector2?> Deaths = new();
		public readonly Dictionary<Card, Vector2> Retreats = new();
	}

	private CombatView _combat;

	private void CaptureCombat()
	{
		if (!_attacks.Any(a => a.IsDefended || a.TargetCard != null)) return;
		_combat = new();
		foreach (Card card in AllLanes.SelectMany(l => l.AllCards))
		{
			if (!card.VisibleToViewer || (!card.Visible && !_attacks.Any(a => a.Attacker == card))) continue;
			Card copy = card.Snapshot(CardScene, this);
			if (card.StackLeader is { } leader) copy.GlobalPosition = leader.VisualCenter - copy.PivotOffset;
			_combat.Copies[card] = copy;
		}
	}

	private void RecordRetreat(Card card, Lane destination)
	{
		if (_combat != null && _combat.Copies.TryGetValue(card, out Card copy))
			_combat.Retreats[card] = new Vector2(copy.GlobalPosition.X, Point(destination.Cards).Y - copy.PivotOffset.Y);
	}

	private void PlayCombat(List<(Attack Attack, List<Card> Victims)> fights)
	{
		CombatView view = _combat;
		_combat = null;
		if (view == null) return;
		var blocker = new Control { MouseFilter = MouseFilterEnum.Stop };
		AddChild(blocker);
		blocker.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		foreach (Lane lane in AllLanes) lane.Cards.Modulate = Colors.Transparent;

		Tween sequence = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
		if (view.Retreats.Count > 0)
		{
			sequence.TweenInterval(0.26);
			foreach (var (card, position) in view.Retreats)
				sequence.Parallel().TweenProperty(view.Copies[card], "global_position", position, 0.26);
		}

		// The endpoint follows the final slot, even if a death compressed the row.
		void Settle(Card original, Card copy, bool parallel)
		{
			Vector2 start = default;
			if (parallel) sequence.Parallel();
			bool first = true;
			sequence.TweenMethod(Callable.From<float>(t =>
			{
				if (first) { start = copy.GlobalPosition; first = false; }
				if (!IsInstanceValid(original) || !original.IsInsideTree()) return;
				Card destination = original.StackLeader ?? original;
				copy.GlobalPosition = start.Lerp(Point(destination) - copy.PivotOffset, t);
			}), 0f, 1f, 0.22);
		}

		var strikes = fights.SelectMany(f => f.Victims.Select(v => (Source: f.Attack.Attacker, Target: v)))
			.Where(s => view.Copies.ContainsKey(s.Source) && view.Copies.ContainsKey(s.Target)).ToList();
		var settled = new HashSet<Card>();
		for (int i = 0; i < strikes.Count; i++)
		{
			var (source, target) = strikes[i];
			Card attacker = view.Copies[source], victim = view.Copies[target];
			Vector2 hit = view.Retreats.GetValueOrDefault(target, victim.GlobalPosition) + victim.PivotOffset;
			sequence.TweenCallback(Callable.From(() => attacker.ZIndex = 66));
			sequence.TweenProperty(attacker, "global_position", hit - attacker.PivotOffset, 0.19)
				.SetEase(Tween.EaseType.In);
			sequence.TweenCallback(Callable.From(victim.Shake));
			sequence.TweenInterval(0.055);
			if (!strikes.Skip(i + 1).Any(s => s.Source == source) && !view.Deaths.ContainsKey(source))
			{
				Settle(source, attacker, false);
				settled.Add(source);
			}
			sequence.TweenCallback(Callable.From(() => attacker.ZIndex = 60));
		}

		sequence.TweenInterval(0.32);
		foreach (var (original, copy) in view.Copies)
		{
			if (view.Deaths.TryGetValue(original, out Vector2? end))
			{
				if (end.HasValue)
					sequence.Parallel().TweenProperty(copy, "global_position", end.Value - copy.PivotOffset, 0.32);
				sequence.Parallel().TweenProperty(copy, "scale", Vector2.One * 0.18f, 0.32);
				sequence.Parallel().TweenProperty(copy, "modulate:a", 0f, 0.16).SetDelay(0.16);
			}
			else if (!settled.Contains(original)) Settle(original, copy, true);
		}
		sequence.TweenCallback(Callable.From(() =>
		{
			foreach (Lane lane in AllLanes) lane.Cards.Modulate = Colors.White;
			foreach (Card copy in view.Copies.Values) copy.QueueFree();
			blocker.QueueFree();
		}));
	}
}
