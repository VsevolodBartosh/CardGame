using System.Collections.Generic;
using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Часть TestBattle: стрелки нападения и защиты.
///   • Красная — от нападающего к цели (существу, зданию или линии).
///   • Если нападение заблокировали, красная идёт от нападающего к каждому защитнику,
///     а голубая — от изначальной цели к защитнику.
/// Клик по стрелке отменяет: в фазу атаки — нападение, в фазу защиты — защиту.
/// </summary>
public partial class TestBattle
{
	// Стрелка начинается и кончается у края карты, а не в центре: иначе клик по самой карте попадал бы в стрелку.
	// Отступ — половина ширины карты на линии (там карты крупнее обычных, см. LaneCards.CardSize).
	private float ArrowCardMargin => _bottomPlayer.NearestLane.Cards.CardSize.X / 2 - 1;

	private void ReadyArrows()
	{
		_arrowLayer = new ArrowLayer
		{
			Name = "ArrowLayer",
			MouseFilter = MouseFilterEnum.Ignore,
			Source = BuildArrows,
		};
		// Сразу после узла линий: стрелки поверх карт на линиях, но под руками и окнами.
		GetNode("Lanes").AddSibling(_arrowLayer);
		_arrowLayer.SetAnchorsPreset(LayoutPreset.FullRect);
	}

	/// <summary>Скрытые действия не должны выдавать себя стрелками или подсветкой.</summary>
	private static bool AttackVisibleToViewer(Attack attack) =>
		attack.Attacker.VisibleToViewer && attack.TargetCard is not { VisibleToViewer: false }
		&& attack.EnterTarget is not { VisibleToViewer: false };

	/// <summary>Все стрелки по текущим нападениям. Координаты — в системе слоя стрелок.</summary>
	private IReadOnlyList<Arrow> BuildArrows()
	{
		var arrows = new List<Arrow>();
		foreach (Attack attack in _attacks)
		{
			if (!AttackVisibleToViewer(attack)) continue;
			// Из стопки видна только верхняя карта: стрелку рисуем от неё.
			Card from = attack.Attacker.StackLeader ?? attack.Attacker;
			if (!IsInstanceValid(from) || !from.IsVisibleInTree())
				continue;

			Card targetCard = attack.TargetCard ?? attack.EnterTarget;
			Vector2 start = CenterOf(from);
			Vector2 target = targetCard != null && IsInstanceValid(targetCard) && targetCard.IsVisibleInTree()
				? CenterOf(targetCard.StackLeader ?? targetCard)
				: LanePoint(attack.TargetLane);
			// Цель всегда «карта»: либо настоящая, либо невидимая карта линии. Стрелка останавливается у её края.
		const bool targetIsCard = true;

			if (!attack.IsDefended)
			{	
				BattleCommand cancelAttack = attack.FromAutoAttack
					? null
					: BattleCommand.Of("cancel_attack", attack.Attacker.NetId, targetCard?.NetId ?? -1, attack.TargetLane.Row);
				arrows.Add(Shortened(start, target, true, targetIsCard, AttackerColor, cancelAttack));
				continue;
			}

			foreach (Card defender in attack.Defenders.Where(IsInstanceValid))
			{
				if (!defender.VisibleToViewer) continue;
				var cancelDefense = BattleCommand.Of("cancel_defense", defender.NetId);
				Vector2 defenderPoint = CenterOf(defender);
				arrows.Add(Shortened(start, defenderPoint, true, true, AttackerColor, cancelDefense));
				arrows.Add(Shortened(target, defenderPoint, targetIsCard, true, DefenderColor, cancelDefense));
			}
		}
		return arrows;
	}

	private Vector2 CenterOf(Control control) => control.GetGlobalRect().GetCenter() - _arrowLayer.GlobalPosition;

	/// <summary>Точка линии, куда указывает стрелка нападения на линию: невидимая карта под номером 0.</summary>
	private Vector2 LanePoint(Lane lane) => CenterOf(lane.ZeroCard);

	/// <summary>Стрелка, укороченная у тех концов, где стоит карта (чтобы не закрывать её центр).</summary>
	private Arrow Shortened(Vector2 from, Vector2 to, bool fromCard, bool toCard, Color color, BattleCommand command)
	{
		Vector2 direction = (to - from).Normalized();
		float length = from.DistanceTo(to);
		float startCut = fromCard ? ArrowCardMargin : 0;
		float endCut = toCard ? ArrowCardMargin : 0;

		// Карты совсем рядом: укорачивать нечего, рисуем как есть.
		if (length <= startCut + endCut + 10)
			return new Arrow(from, to, color, command);

		return new Arrow(from + direction * startCut, to - direction * endCut, color, command);
	}

	/// <summary>Клик по стрелке: отменить нападение или защиту, если сейчас это можно этому игроку.</summary>
	public override void _Input(InputEvent @event)
	{
		if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }
			|| _attacks.Count == 0 || _arrowLayer == null || IsBusy || AnyWindowOpen())
			return;

		Arrow? hit = ArrowLayer.HitTest(BuildArrows().Where(a => CanUseArrow(a.Command)), _arrowLayer.GetLocalMousePosition());
		if (hit is not { } arrow)
			return;

		Send(arrow.Command);
		GetViewport().SetInputAsHandled();
	}

	/// <summary>Можно ли сейчас отправить команду стрелки: отменять своё и в свою фазу.</summary>
	private bool CanUseArrow(BattleCommand command)
	{
		if (command == null || !IsLocal(ActingPlayer) || CardByNetId(command.Ints[0]) is not { } card)
			return false;

		return command.Type switch
		{
			"cancel_attack" => _phase == BattlePhase.Attack && card.Player == ActingPlayer,
			"cancel_defense" => _phase == BattlePhase.Defense && card.Player == ActingPlayer,
			_ => false,
		};
	}

	private bool AnyWindowOpen() =>
		_cardDetails.Visible || _discardView.Visible || _choiceView.Visible || _draftView.Visible
		|| _gameOver.Visible || _paymentPrompt.Visible || _advantagesMenu.Visible;
}
