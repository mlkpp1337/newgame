using System;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using UnityEngine;

namespace Net
{
    // Host / join flow, command line, status and pause menu.
    // Command line: -host | -join <address>, -port <n>, -name <text>, -bind <ipv4>, -smoketest host|client.
    // Prologue: -prologue off, -prologue-speed <n>, -prologue-jump <beat>, -prologue-debug.
    public sealed class NetSession : MonoBehaviour
    {
        public NetworkManager manager;
        public Camera lobbyCamera;
        public ushort port = 7770;
        [Tooltip("Off when a scene brings its own menu (Game.UI.GameMenu).")]
        public bool builtInMenu = true;

        public static string PlayerName = "";
        public static bool MenuOpen {get; private set;}
        public string Status => status;
        public string Address => address;
        public bool Online => manager.ClientManager.Started || manager.ServerManager.Started;
        public bool Connected => manager.ClientManager.Started && PlayerNet.Local;

        static GUIStyle centeredLabel, centeredBox;
        public static GUIStyle CenteredLabel => centeredLabel ??= new GUIStyle(GUI.skin.label) {alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold};
        public static GUIStyle CenteredBox => centeredBox ??= new GUIStyle(GUI.skin.box) {alignment = TextAnchor.MiddleCenter};

        Tugboat tugboat;
        string address = "127.0.0.1", portText, status = "";
        bool clientWasConnected;

        void Awake()
        {
            Application.runInBackground = true;
            if (Application.isBatchMode) Application.targetFrameRate = 60;
            tugboat = manager.GetComponent<Tugboat>();
            portText = port.ToString();
            manager.ClientManager.OnClientConnectionState += OnClientState;
            manager.ServerManager.OnServerConnectionState += OnServerState;
        }

        void OnDestroy()
        {
            if (!manager) return;
            manager.ClientManager.OnClientConnectionState -= OnClientState;
            manager.ServerManager.OnServerConnectionState -= OnServerState;
        }

        public static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1] : "";
            return null;
        }

        void Start()
        {
            PlayerName = Arg("-name") ?? PlayerName;
            if (ushort.TryParse(Arg("-port"), out var p) && p > 0) port = p;
            portText = port.ToString();
            var bind = Arg("-bind");
            if (!string.IsNullOrEmpty(bind))
            {
                tugboat.SetServerBindAddress(bind, IPAddressType.IPv4);
                if (bind == "127.0.0.1") tugboat.SetServerBindAddress("::1", IPAddressType.IPv6);
            }
            var role = Arg("-smoketest");
            if (role == "host" || role == "client") gameObject.AddComponent<NetSmokeTest>().Begin(this, role);
            var join = Arg("-join");
            if (Arg("-host") != null) Host();
            else if (!string.IsNullOrEmpty(join)) Join(join);
        }

        public void Host()
        {
            status = "Запуск хоста…";
            tugboat.SetPort(port);
            if (!manager.ServerManager.StartConnection(port)) {status = "Не удалось запустить сервер"; return;}
            manager.ClientManager.StartConnection("127.0.0.1", port);
        }

        public void Join(string host, ushort onPort)
        {
            port = onPort;
            portText = port.ToString();
            Join(host);
        }

        public void Join(string host)
        {
            address = host.Trim();
            status = "Подключение к " + address + ":" + port + "…";
            tugboat.SetPort(port);
            if (!manager.ClientManager.StartConnection(address, port)) status = "Неверный адрес";
        }

        public void Leave()
        {
            manager.ClientManager.StopConnection();
            if (manager.ServerManager.Started) manager.ServerManager.StopConnection(true);
        }

        void OnServerState(ServerConnectionStateArgs args)
        {
            Debug.Log("NET server " + args.ConnectionState);
            if (args.ConnectionState == LocalConnectionState.Stopped && !manager.ClientManager.Started)
                status = "Сервер остановлен";
        }

        void OnClientState(ClientConnectionStateArgs args)
        {
            Debug.Log("NET client " + args.ConnectionState);
            if (args.ConnectionState == LocalConnectionState.Started) {clientWasConnected = true; status = "";}
            if (args.ConnectionState != LocalConnectionState.Stopped) return;
            status = clientWasConnected ? "Соединение закрыто" : "Не удалось подключиться";
            clientWasConnected = false;
            if (manager.ServerManager.Started) manager.ServerManager.StopConnection(true);
        }

        void Update() => MenuOpen = !Online || Cursor.lockState != CursorLockMode.Locked;

        void LateUpdate()
        {
            if (lobbyCamera) lobbyCamera.enabled = !PlayerNet.Local;
        }

        void OnGUI()
        {
            if (!builtInMenu) return;
            bool online = Online;
            if (!online) {Lobby(); return;}

            string role = manager.IsHostStarted ? "Хост :" + port : manager.IsServerStarted ? "Сервер :" + port : "Клиент " + address;
            string rtt = manager.IsClientOnlyStarted ? $"   {manager.TimeManager.RoundTripTime} мс" : "";
            GUI.Box(new Rect(Screen.width - 274, 14, 260, 28), $"{role}   игроков {PlayerNet.All.Count}{rtt}");
            if (!string.IsNullOrEmpty(status)) GUI.Box(new Rect(Screen.width - 274, 46, 260, 28), status);
            if (!PlayerNet.Local || Cursor.lockState == CursorLockMode.Locked) return;

            GUILayout.BeginArea(new Rect(Screen.width * .5f - 130, Screen.height * .5f - 60, 260, 120), GUI.skin.box);
            if (GUILayout.Button("Продолжить")) Cursor.lockState = CursorLockMode.Locked;
            if (GUILayout.Button("Отключиться")) Leave();
            if (GUILayout.Button("Выйти из игры")) Application.Quit();
            GUILayout.EndArea();
        }

        void Lobby()
        {
            GUILayout.BeginArea(new Rect(Screen.width * .5f - 170, Screen.height * .5f - 130, 340, 260), GUI.skin.box);
            GUILayout.Label("BAD DECISIONS · сетевой тест", CenteredLabel);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Имя", GUILayout.Width(60));
            PlayerName = GUILayout.TextField(PlayerName, 24);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Адрес", GUILayout.Width(60));
            address = GUILayout.TextField(address, 64);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Порт", GUILayout.Width(60));
            portText = GUILayout.TextField(portText, 5);
            GUILayout.EndHorizontal();
            bool portValid = ushort.TryParse(portText, out var p) && p > 0;
            GUI.enabled = portValid;
            if (portValid) port = p;
            if (GUILayout.Button("Создать игру")) Host();
            if (GUILayout.Button("Подключиться")) Join(address);
            GUI.enabled = true;
            if (GUILayout.Button("Выход")) Application.Quit();
            if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, CenteredLabel);
            GUILayout.EndArea();
        }
    }
}
