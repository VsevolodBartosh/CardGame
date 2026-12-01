using System;
using System.Linq;
using Godot;

namespace CardGame;

/// <summary>
/// Главное меню (main.tscn): тестовая битва за одним экраном или онлайн-битва.
///
/// Онлайн двумя способами:
///   1. «Найти соперника» — через сервер матчмейкинга (MatchClient). Сервер сам подбирает пару
///      и пересылает ходы, поэтому работает через любой роутер и мобильный интернет.
///   2. Напрямую по IP через ENet: один игрок создаёт игру (хост), второй подключается к нему.
///      Работает в одной сети или через VPN (Radmin, ZeroTier, Tailscale).
/// </summary>
public partial class MainMenu : Control
{
	private const string BattleScene = "res://scenes/test_battle.tscn";
	private const string SettingsPath = "user://settings.cfg";

	private Control _mainButtons;
	private Control _onlinePanel;
	private LineEdit _portEdit;
	private LineEdit _addressEdit;
	private LineEdit _serverEdit;
	private Button _findButton;
	private Label _status;

	public override void _Ready()
	{
		_mainButtons = GetNode<Control>("Center/Column/MainButtons");
		_onlinePanel = GetNode<Control>("Center/Column/OnlinePanel");
		_portEdit = GetNode<LineEdit>("Center/Column/OnlinePanel/PortRow/Port");
		_addressEdit = GetNode<LineEdit>("Center/Column/OnlinePanel/JoinRow/Address");
		_serverEdit = GetNode<LineEdit>("Center/Column/OnlinePanel/ServerRow/ServerAddress");
		_findButton = GetNode<Button>("Center/Column/OnlinePanel/FindButton");
		_status = GetNode<Label>("Center/Column/OnlinePanel/Status");

		GetNode<Button>("Center/Column/MainButtons/TestBattleButton").Pressed += OnTestBattlePressed;
		GetNode<Button>("Center/Column/MainButtons/OnlineButton").Pressed += () => ShowOnlinePanel(true);
		GetNode<Button>("Center/Column/OnlinePanel/HostButton").Pressed += OnHostPressed;
		GetNode<Button>("Center/Column/OnlinePanel/JoinRow/JoinButton").Pressed += OnJoinPressed;
		GetNode<Button>("Center/Column/OnlinePanel/BackButton").Pressed += OnBackPressed;
		_findButton.Pressed += OnFindPressed;

		// Номер сборки: на обоих устройствах должен совпадать, иначе сервер не поставит их в пару.
		var build = new Label { Text = $"Сборка {GameSession.BuildId}", HorizontalAlignment = HorizontalAlignment.Center };
		build.AddThemeFontSizeOverride("font_size", 12);
		build.AddThemeColorOverride("font_color", new Color(0.6f, 0.6f, 0.65f));
		GetNode("Center/Column").AddChild(build);

		_portEdit.Text = GameSession.DefaultPort.ToString();
		_serverEdit.Text = LoadServerAddress();

		// Обработчики — методы, а не лямбды: тогда Godot сам отключит их, когда меню удалится.
		Multiplayer.PeerConnected += OnPeerConnected;
		Multiplayer.ConnectionFailed += OnConnectionFailed;

		MatchClient client = MatchClient.Instance;
		client.StatusChanged += OnMatchStatus;
		client.MatchFound += OnMatchFound;
		client.ConnectionLost += UpdateFindButton;

		ShowOnlinePanel(false);
	}

	private void OnTestBattlePressed()
	{
		GameSession.Online = false;
		GameSession.ViaServer = false;
		GameSession.LocalPlayerIndex = 0;
		GameSession.Seed = (int)GD.Randi();
		GetTree().ChangeSceneToFile(BattleScene);
	}

	private void ShowOnlinePanel(bool show)
	{
		_mainButtons.Visible = !show;
		_onlinePanel.Visible = show;
		_status.Text = "";
		UpdateFindButton();
	}

	// ───────────── Через сервер матчмейкинга ─────────────

	/// <summary>Одна кнопка на два действия: «Найти соперника» и, пока ищем, «Отменить поиск».</summary>
	private void OnFindPressed()
	{
		MatchClient client = MatchClient.Instance;
		if (client.IsActive)
		{
			client.Leave();
			_status.Text = "Поиск отменён.";
		}
		else
		{
			string address = _serverEdit.Text.Trim();
			if (address.Length == 0)
			{
				_status.Text = "Введите адрес сервера.";
				return;
			}

			Multiplayer.MultiplayerPeer = null; // Если до этого создавали игру по IP — закрываем.
			SaveServerAddress(address);
			client.FindMatch(address);
		}

		UpdateFindButton();
	}

	private void UpdateFindButton() =>
		_findButton.Text = MatchClient.Instance.IsActive ? "Отменить поиск" : "Найти соперника";

	private void OnMatchStatus(string text)
	{
		_status.Text = text;
		UpdateFindButton();
	}

	private void OnMatchFound(int playerIndex, int seed)
	{
		GameSession.Online = true;
		GameSession.ViaServer = true;
		GameSession.LocalPlayerIndex = playerIndex;
		GameSession.Seed = seed;
		GetTree().ChangeSceneToFile(BattleScene);
	}

	// Адрес сервера запоминаем в файле настроек (user:// — папка данных игры, на телефоне тоже работает).
	private static string LoadServerAddress()
	{
		var config = new ConfigFile();
		return config.Load(SettingsPath) == Error.Ok
			? (string)config.GetValue("online", "server", GameSession.DefaultServerAddress)
			: GameSession.DefaultServerAddress;
	}

	private static void SaveServerAddress(string address)
	{
		var config = new ConfigFile();
		config.Load(SettingsPath); // Нет файла — не страшно, создадим.
		config.SetValue("online", "server", address);
		config.Save(SettingsPath);
	}

	// ───────────── Напрямую по IP ─────────────

	private void OnHostPressed()
	{
		MatchClient.Instance.Leave();
		UpdateFindButton();

		var peer = new ENetMultiplayerPeer();
		Error error = peer.CreateServer(Port(), 1);
		if (error != Error.Ok)
		{
			_status.Text = $"Не удалось создать игру: {error}. Возможно, порт занят.";
			return;
		}

		Multiplayer.MultiplayerPeer = peer;

		// Свои адреса в локальной сети: их нужно сообщить второму игроку.
		string addresses = string.Join(", ", IP.GetLocalAddresses()
			.Where(a => a.Contains('.') && !a.StartsWith("127.") && !a.StartsWith("169.254.")));
		_status.Text = $"Игра создана, ждём соперника.\nВаш адрес: {addresses}, порт {Port()}.";
	}

	private void OnJoinPressed()
	{
		string address = _addressEdit.Text.Trim();
		if (address.Length == 0)
		{
			_status.Text = "Введите адрес хоста.";
			return;
		}

		MatchClient.Instance.Leave();
		UpdateFindButton();

		var peer = new ENetMultiplayerPeer();
		Error error = peer.CreateClient(address, Port());
		if (error != Error.Ok)
		{
			_status.Text = $"Не удалось подключиться: {error}.";
			return;
		}

		Multiplayer.MultiplayerPeer = peer;
		_status.Text = $"Подключаемся к {address}:{Port()}…";
	}

	private void OnBackPressed()
	{
		MatchClient.Instance.Leave();
		Multiplayer.MultiplayerPeer = null;
		ShowOnlinePanel(false);
	}

	// Сработает у хоста, когда подключится второй игрок.
	private void OnPeerConnected(long id)
	{
		if (MatchClient.Instance.IsActive || !Multiplayer.IsServer())
			return;

		int seed = (int)GD.Randi();
		Rpc(MethodName.StartOnlineBattle, seed);
	}

	private void OnConnectionFailed()
	{
		// Ошибку подключения к серверу матчмейкинга показывает MatchClient — здесь только прямой режим.
		if (!MatchClient.Instance.IsActive)
			_status.Text = "Не удалось подключиться. Проверьте адрес, порт и сеть.";
	}

	/// <summary>
	/// Хост вызывает у обоих (CallLocal = true — и у себя тоже): начать бой с общим зерном.
	/// Authority — вызывать этот метод может только хост.
	/// </summary>
	[Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void StartOnlineBattle(int seed)
	{
		GameSession.Online = true;
		GameSession.ViaServer = false;
		GameSession.LocalPlayerIndex = Multiplayer.IsServer() ? 0 : 1;
		GameSession.Seed = seed;
		GetTree().ChangeSceneToFile(BattleScene);
	}

	private int Port() => int.TryParse(_portEdit.Text, out int port) && port is > 0 and < 65536 ? port : GameSession.DefaultPort;
}
