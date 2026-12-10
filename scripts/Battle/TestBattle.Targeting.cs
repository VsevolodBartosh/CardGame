using System.Linq;

namespace CardGame;

/// <summary>
/// Часть TestBattle: кто может выбрать существо целью (порчеустойчивость)
/// и элементали, которые растут за счёт карт оплаты в сбросе.
/// </summary>
public partial class TestBattle
{
	/// <summary>
	/// Может ли игрок by выбрать это существо целью заклинания, чар или способности.
	/// Порчеустойчивость запрещает это только врагам: свои заклинания на своё существо разыгрывать можно.
	/// Выстрел сюда не заходит — он проверяется отдельно (IsValidTarget, ShotTarget), поэтому стрелять можно.
	/// Эффекты без выбора цели (Мор, Пыльца) этот метод вообще не вызывают и действуют как обычно.
	/// </summary>
	public bool CanBeTargetedBy(Card target, PlayerState by) =>
		target == null || target.Player == by || !target.HasAny(a => a.Hexproof);

	/// <summary>Выполнены ли особые условия розыгрыша карты (PlayCondition её способностей).</summary>
	private bool MeetsPlayConditions(Card card, PlayerState player) =>
		card.Abilities.All(a => a.PlayCondition?.Invoke(Context(card, player, null)) ?? true);

	/// <summary>Сколько карт оплаты этой маны лежит в сбросе игрока.</summary>
	public int PaymentsInDiscard(PlayerState player, ManaType type)
	{
		string paymentId = CardsData.FindPayment(type)?.Id;
		return paymentId == null ? 0 : player.Discard.Count(id => id == paymentId);
	}

	/// <summary>
	/// Элементали из сброса: убрать из своего сброса все карты оплаты этой маны (они уходят из игры)
	/// и дать карте постоянный бонус за каждую убранную.
	/// </summary>
	public void DrainPaymentsFromDiscard(Card card, PlayerState player, ManaType type, int attack, int defense, int health)
	{
		// Сброс хозяина карты: «вашего сброса».
		PlayerState owner = card.OwnerPlayer ?? player;
		int count = PaymentsInDiscard(owner, type);
		if (count == 0)
			return;

		string paymentId = CardsData.FindPayment(type).Id;
		owner.Discard.RemoveAll(id => id == paymentId);
		card.AddBonus(attack * count, defense * count, health * count);
		ShowHint($"«{card.Data.Name}» поглотил карт оплаты «{type.ToRussian()}»: {count}.");
	}
}
