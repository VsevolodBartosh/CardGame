using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Окно «Преимущества» (узел AdvantagesMenu в test_battle.tscn). Открывается кликом по надписи
/// «Преимущества (N)» под накопителем.
///
/// В окне лежат НАСТОЯЩИЕ карты преимуществ, а не копии: ряды PlayerAdvantageCards и EnemyAdvantageCards —
/// это и есть PlayerState.Advantages. Поэтому клик по карте работает как везде: открывает подробности,
/// а там — кнопки активации. Кнопка активации отправляет команду "activate" (TestBattle.UiActivate → Send),
/// так что в онлайне способность срабатывает у обоих игроков одинаково.
///
/// Само окно ничего в бою не меняет — только показывает. Поэтому открывать его можно в любой момент,
/// и команды для этого не нужны: у соперника на экране ничего не происходит.
/// </summary>
public partial class AdvantagesMenu : Control
{
	private Label _title;
	private Label _empty;
	private Control _rows;
	private PlayerState _shown;

	public override void _Ready()
	{
		const string column = "Center/Panel/Column";
		_title = GetNode<Label>($"{column}/Title");
		_empty = GetNode<Label>($"{column}/Empty");
		_rows = GetNode<Control>($"{column}/Scroll/Rows");

		GetNode<Button>($"{column}/CloseButton").Pressed += Close;
		// Клик по затемнению вокруг окна тоже закрывает его.
		GetNode<Control>("Dimmer").GuiInput += @event =>
		{
			if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true })
				Close();
		};

		Hide();
	}

	/// <summary>Ряд карт преимуществ по префиксу узла: "Player" или "Enemy".</summary>
	public HBoxContainer CardsRow(string nodePrefix) => _rows.GetNode<HBoxContainer>($"{nodePrefix}AdvantageCards");

	/// <summary>Показать преимущества игрока. Ряд другого игрока прячем.</summary>
	public void Open(PlayerState player)
	{
		_shown = player;
		foreach (HBoxContainer row in _rows.GetChildren().OfType<HBoxContainer>())
			row.Visible = row == player.Advantages;

		Refresh();
		Show();
	}

	public void Close()
	{
		_shown = null;
		Hide();
	}

	/// <summary>Обновить заголовок (число карт могло измениться). Вызывается из TestBattle.RefreshView.</summary>
	public void Refresh()
	{
		if (_shown == null)
			return;

		int count = _shown.Advantages.GetChildCount();
		_title.Text = $"Преимущества: {_shown.Name} ({count})";
		_empty.Visible = count == 0;
	}
}
