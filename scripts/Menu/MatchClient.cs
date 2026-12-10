using Godot;
using Matchmaking;

namespace CardGame;

/// <summary>
/// Связь игры с сервером матчмейкинга (поиск соперника и пересылка ходов).
///
/// Это автозагрузка (autoload, см. project.godot): Godot создаёт узел один раз при запуске
/// и не удаляет его при смене сцен. Поэтому соединение переживает переход из меню в бой.
/// Доступ из кода — MatchClient.Instance.
///
/// Меню и бой подписываются на сигналы этого узла. Подписки методами узлов ([Signal] + «+=»)
/// Godot снимает сам, когда подписчик удаляется, — как и в MainMenu.
/// </summary>
public partial class MatchClient : Node
{
	[Signal] public delegate void StatusChangedEventHandler(string text);
	[Signal] public delegate void MatchFoundEventHandler(int playerIndex, int seed);
	[Signal] public delegate void StartReceivedEventHandler();
	[Signal] public delegate void CommandReceivedEventHandler(string json);
	[Signal] public delegate void OpponentLeftEventHandler();
	[Signal] public delegate void OpponentHashEventHandler(int commandNumber, int hash);
	[Signal] public delegate void ConnectionLostEventHandler();

	public static MatchClient Instance { get; private set; }

	/// <summary>Сейчас подключены (или подключаемся) к серверу матчмейкинга. false — сеть не наша (прямой режим или оффлайн).</summary>
	public bool IsActive { get; private set; }

	private SceneMultiplayer SceneMultiplayer => (SceneMultiplayer)Multiplayer;

	public override void _Ready()
	{
		Instance = this;
		SceneMultiplayer.PeerPacket += OnPacket;
		Multiplayer.ConnectedToServer += OnConnected;
		Multiplayer.ConnectionFailed += OnConnectionFailed;
		Multiplayer.ServerDisconnected += OnServerDisconnected;
	}

	/// <summary>Подключиться к серверу и встать в очередь. address — «хост» или «хост:порт».</summary>
	public void FindMatch(string address)
	{
		Leave();

		(string host, int port) = ParseAddress(address);
		var peer = new ENetMultiplayerPeer();
		Error error = peer.CreateClient(host, port);
		if (error != Error.Ok)
		{
			EmitSignal(SignalName.StatusChanged, $"Не удалось подключиться к серверу: {error}.");
			return;
		}

		Multiplayer.MultiplayerPeer = peer;
		IsActive = true;
		EmitSignal(SignalName.StatusChanged, $"Подключаемся к серверу {host}:{port}…");
	}

	/// <summary>Отключиться от сервера: отмена поиска или выход из боя.</summary>
	public void Leave()
	{
		if (!IsActive)
			return;

		IsActive = false;
		Multiplayer.MultiplayerPeer?.Close();
		Multiplayer.MultiplayerPeer = null;
	}

	/// <summary>Бой загрузился: сервер начнёт, когда готовы оба.</summary>
	public void SendReady() => SendToServer(new MatchMessage(MessageType.Ready));

	/// <summary>Отправить команду боя. Сервер вернёт её обоим игрокам, и нам тоже.</summary>
	public void SendCommand(string json) => SendToServer(new MatchMessage(MessageType.Command, Data: json));

	/// <summary>Контрольная сумма боя после команды номер commandNumber — для проверки, что у соперника так же.</summary>
	public void SendHash(int commandNumber, int hash) =>
		SendToServer(new MatchMessage(MessageType.Hash, Seed: hash, Count: commandNumber));

	private void OnConnected()
	{
		if (!IsActive)
			return;

		SendToServer(new MatchMessage(MessageType.Queue, Version: GameSession.NetVersion));
		EmitSignal(SignalName.StatusChanged, "Ищем соперника…");
	}

	private void OnConnectionFailed()
	{
		if (!IsActive)
			return;

		IsActive = false;
		Multiplayer.MultiplayerPeer = null;
		EmitSignal(SignalName.StatusChanged, "Сервер не отвечает. Проверьте адрес сервера и интернет.");
	}

	private void OnServerDisconnected()
	{
		if (!IsActive)
			return;

		IsActive = false;
		Multiplayer.MultiplayerPeer = null;
		EmitSignal(SignalName.StatusChanged, "Связь с сервером потеряна.");
		EmitSignal(SignalName.ConnectionLost);
	}

	private void OnPacket(long sender, byte[] packet)
	{
		// Пакеты принимаем только от сервера (его номер всегда 1).
		if (!IsActive || sender != 1 || MatchMessage.FromBytes(packet) is not { } message)
			return;

		switch (message.Type)
		{
			case MessageType.Queued:
				EmitSignal(SignalName.StatusChanged, $"Ищем соперника… В очереди игроков: {message.Count}.");
				break;
			case MessageType.MatchFound:
				EmitSignal(SignalName.MatchFound, message.Player, message.Seed);
				break;
			case MessageType.Start:
				EmitSignal(SignalName.StartReceived);
				break;
			case MessageType.Command:
				EmitSignal(SignalName.CommandReceived, message.Data);
				break;
			case MessageType.Hash:
				EmitSignal(SignalName.OpponentHash, message.Count, message.Seed);
				break;
			case MessageType.OpponentLeft:
				EmitSignal(SignalName.OpponentLeft);
				break;
		}
	}

	private void SendToServer(MatchMessage message)
	{
		if (IsActive && Multiplayer.MultiplayerPeer?.GetConnectionStatus() == MultiplayerPeer.ConnectionStatus.Connected)
			SceneMultiplayer.SendBytes(message.ToBytes(), 1, MultiplayerPeer.TransferModeEnum.Reliable);
	}

	private static (string Host, int Port) ParseAddress(string address)
	{
		address = address.Trim();
		int colon = address.LastIndexOf(':');
		if (colon > 0 && int.TryParse(address[(colon + 1)..], out int port) && port is > 0 and < 65536)
			return (address[..colon], port);

		return (address, GameSession.DefaultServerPort);
	}
}
