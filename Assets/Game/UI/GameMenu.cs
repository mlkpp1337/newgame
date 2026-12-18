using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Net;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Game.UI
{
    // Lobby, settings and pause menu of the game build, built in code with uGUI (legacy Text, built-in font).
    // Drives NetSession: host on a port, join by address, leave. The world behind the lobby is the live scene.
    public sealed class GameMenu : MonoBehaviour
    {
        enum Page {Main, Host, Join, Settings, Pause, Hidden}

        static readonly Color Panel = new(.07f, .05f, .05f, .86f), Accent = new(1f, .56f, .24f), Ink = new(.93f, .88f, .82f),
            Dim = new(.68f, .62f, .56f), ButtonFace = new(.16f, .11f, .09f, .95f);

        public NetSession session;

        Font font;
        Page page = Page.Main, back = Page.Main;
        readonly Dictionary<Page, GameObject> pages = new();
        GameObject title, hud;
        Text status, hostInfo, players, hudLine;
        InputField nameField, hostPort, joinAddress, joinPort;
        float hudUntil;
        bool wasOnline, pauseShown;

        void Awake()
        {
            if (!session) session = FindAnyObjectByType<NetSession>();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            LoadSettings();
            Build();
        }

        // ---------- settings ----------

        static float Sensitivity {get => PlayerPrefs.GetFloat("look", 1); set => PlayerPrefs.SetFloat("look", value);}
        static float Fov {get => PlayerPrefs.GetFloat("fov", 74); set => PlayerPrefs.SetFloat("fov", value);}
        static float Volume {get => PlayerPrefs.GetFloat("volume", .8f); set => PlayerPrefs.SetFloat("volume", value);}
        static bool Fullscreen {get => PlayerPrefs.GetInt("fullscreen", 1) == 1; set => PlayerPrefs.SetInt("fullscreen", value ? 1 : 0);}

        static void LoadSettings()
        {
            PlayerNet.LookSensitivity = Sensitivity;
            PlayerNet.FieldOfView = Fov;
            AudioListener.volume = Volume;
            if (string.IsNullOrEmpty(NetSession.PlayerName)) NetSession.PlayerName = PlayerPrefs.GetString("name", "");
        }

        // ---------- layout ----------

        void Build()
        {
            if (!FindAnyObjectByType<EventSystem>())
            {
                var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(transform, false);
                events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            }
            var canvasObject = new GameObject("Menu", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = .5f;
            var root = (RectTransform)canvasObject.transform;

            // Left-hand shade so the menu reads over the bright sunset.
            var shade = Rect("Shade", root, new Vector2(0, 0), new Vector2(.58f, 1));
            var gradient = shade.gameObject.AddComponent<Image>();
            gradient.sprite = FadeSprite();
            gradient.type = Image.Type.Simple;
            gradient.color = new Color(.02f, .015f, .02f, 1);
            gradient.raycastTarget = false;
            title = shade.gameObject;

            var heading = Label(shade, "BAD DECISIONS", 92, TextAnchor.UpperLeft, Ink, FontStyle.Bold);
            var shadow = heading.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .6f);
            shadow.effectDistance = new Vector2(3, -3);
            Place(heading.rectTransform, new Vector2(0, 1), new Vector2(80, -90), new Vector2(760, 110));
            var slogan = Label(shade, "You should have stayed home.", 30, TextAnchor.UpperLeft, Accent, FontStyle.Italic);
            Place(slogan.rectTransform, new Vector2(0, 1), new Vector2(84, -196), new Vector2(760, 40));

            pages[Page.Main] = Column(shade, "Main");
            nameField = Field(pages[Page.Main].transform, "Имя игрока", NetSession.PlayerName, 24);
            nameField.onEndEdit.AddListener(v => {NetSession.PlayerName = v.Trim(); PlayerPrefs.SetString("name", NetSession.PlayerName);});
            Gap(pages[Page.Main].transform, 10);
            Button(pages[Page.Main].transform, "Создать игру", () => Show(Page.Host));
            Button(pages[Page.Main].transform, "Подключиться", () => Show(Page.Join));
            Button(pages[Page.Main].transform, "Настройки", () => {back = Page.Main; Show(Page.Settings);});
            Button(pages[Page.Main].transform, "Выход", Application.Quit);

            pages[Page.Host] = Column(shade, "Host");
            Caption(pages[Page.Host].transform, "СОЗДАТЬ ИГРУ");
            hostPort = Field(pages[Page.Host].transform, "Порт (UDP)", PlayerPrefs.GetInt("port", session ? session.port : 7770).ToString(), 5);
            hostPort.contentType = InputField.ContentType.IntegerNumber;
            hostInfo = Label(pages[Page.Host].transform, "", 20, TextAnchor.UpperLeft, Dim);
            Sized(hostInfo.gameObject, 210);
            Button(pages[Page.Host].transform, "Запустить", StartHost);
            Button(pages[Page.Host].transform, "Назад", () => Show(Page.Main));

            pages[Page.Join] = Column(shade, "Join");
            Caption(pages[Page.Join].transform, "ПОДКЛЮЧИТЬСЯ");
            joinAddress = Field(pages[Page.Join].transform, "Адрес хоста", PlayerPrefs.GetString("address", "127.0.0.1"), 64);
            joinPort = Field(pages[Page.Join].transform, "Порт (UDP)", PlayerPrefs.GetInt("port", session ? session.port : 7770).ToString(), 5);
            joinPort.contentType = InputField.ContentType.IntegerNumber;
            Button(pages[Page.Join].transform, "Подключиться", StartJoin);
            Button(pages[Page.Join].transform, "Назад", () => Show(Page.Main));

            pages[Page.Settings] = Column(shade, "Settings");
            Caption(pages[Page.Settings].transform, "НАСТРОЙКИ");
            Slider(pages[Page.Settings].transform, "Чувствительность мыши", .2f, 3, Sensitivity, v => {Sensitivity = v; PlayerNet.LookSensitivity = v;}, v => v.ToString("0.00"));
            Slider(pages[Page.Settings].transform, "Угол обзора", 60, 100, Fov, v =>
            {
                Fov = v;
                PlayerNet.FieldOfView = v;
                if (PlayerNet.Local && PlayerNet.Local.View) PlayerNet.Local.View.fieldOfView = v;
            }, v => v.ToString("0") + "°");
            Slider(pages[Page.Settings].transform, "Громкость", 0, 1, Volume, v => {Volume = v; AudioListener.volume = v;}, v => (v * 100).ToString("0") + "%");
            Toggle(pages[Page.Settings].transform, "Полный экран", Fullscreen, v =>
            {
                Fullscreen = v;
                Screen.fullScreenMode = v ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            });
            Button(pages[Page.Settings].transform, "Назад", () => {PlayerPrefs.Save(); Show(back);});

            pages[Page.Pause] = Column(shade, "Pause");
            Caption(pages[Page.Pause].transform, "ПАУЗА");
            Button(pages[Page.Pause].transform, "Продолжить", Resume);
            Button(pages[Page.Pause].transform, "Настройки", () => {back = Page.Pause; Show(Page.Settings);});
            Button(pages[Page.Pause].transform, "Отключиться", () => {session.Leave(); Show(Page.Main);});
            Button(pages[Page.Pause].transform, "Выйти из игры", Application.Quit);
            Gap(pages[Page.Pause].transform, 10);
            players = Label(pages[Page.Pause].transform, "", 22, TextAnchor.UpperLeft, Dim);
            Sized(players.gameObject, 170);

            status = Label(shade, "", 22, TextAnchor.LowerLeft, Accent);
            Place(status.rectTransform, new Vector2(0, 0), new Vector2(84, 60), new Vector2(720, 60));

            hud = new GameObject("Hud", typeof(RectTransform));
            hud.transform.SetParent(root, false);
            Stretch((RectTransform)hud.transform);
            var dot = Rect("Crosshair", (RectTransform)hud.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
            dot.sizeDelta = new Vector2(6, 6);
            var dotImage = dot.gameObject.AddComponent<Image>();
            dotImage.color = new Color(1, 1, 1, .7f);
            dotImage.raycastTarget = false;
            hudLine = Label((RectTransform)hud.transform, "", 20, TextAnchor.UpperRight, new Color(1, 1, 1, .75f));
            Place(hudLine.rectTransform, new Vector2(1, 1), new Vector2(-24, -18), new Vector2(600, 30), new Vector2(1, 1));

            Show(Page.Main);
        }

        // Horizontal fade: dark behind the menu column, clear toward the middle of the screen.
        static Sprite FadeSprite()
        {
            var tex = new Texture2D(256, 1, TextureFormat.RGBA32, false) {wrapMode = TextureWrapMode.Clamp};
            for (int x = 0; x < 256; x++)
            {
                float t = x / 255f;
                tex.SetPixel(x, 0, new Color(1, 1, 1, .78f * (1 - Mathf.SmoothStep(.45f, 1, t))));
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, 256, 1), new Vector2(.5f, .5f));
        }

        void Start()
        {
            if (nameField && string.IsNullOrEmpty(nameField.text)) nameField.text = NetSession.PlayerName;
        }

        RectTransform Rect(string name, RectTransform parent, Vector2 min, Vector2 max)
        {
            var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0, 1);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        GameObject Column(RectTransform parent, string name)
        {
            var rt = Rect(name, parent, new Vector2(0, 1), new Vector2(0, 1));
            Place(rt, new Vector2(0, 1), new Vector2(84, -280), new Vector2(560, 700));
            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12;
            layout.childControlHeight = layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;
            return rt.gameObject;
        }

        static void Sized(GameObject obj, float height)
        {
            var e = obj.GetComponent<LayoutElement>() ?? obj.AddComponent<LayoutElement>();
            e.minHeight = e.preferredHeight = height;
        }

        static void Gap(Transform parent, float height)
        {
            var gap = new GameObject("Gap", typeof(RectTransform));
            gap.transform.SetParent(parent, false);
            Sized(gap, height);
        }

        Text Label(Transform parent, string text, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
        {
            var t = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            t.transform.SetParent(parent, false);
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.alignment = align;
            t.color = color;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        void Caption(Transform parent, string text) => Sized(Label(parent, text, 26, TextAnchor.LowerLeft, Accent, FontStyle.Bold).gameObject, 40);

        void Style(Text t, int size, Color color, TextAnchor align)
        {
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
        }

        void Button(Transform parent, string text, UnityAction onClick)
        {
            var obj = DefaultControls.CreateButton(new DefaultControls.Resources());
            obj.name = text;
            obj.transform.SetParent(parent, false);
            obj.GetComponent<Image>().color = ButtonFace;
            var b = obj.GetComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.6f, 1.15f, .8f);
            colors.pressedColor = new Color(2f, 1.3f, .8f);
            colors.selectedColor = Color.white;
            colors.colorMultiplier = 1.6f;
            b.colors = colors;
            b.onClick.AddListener(onClick);
            var label = obj.GetComponentInChildren<Text>();
            Style(label, 28, Ink, TextAnchor.MiddleLeft);
            label.text = "   " + text;
            Sized(obj, 58);
        }

        InputField Field(Transform parent, string caption, string value, int limit)
        {
            Sized(Label(parent, caption, 20, TextAnchor.LowerLeft, Dim).gameObject, 26);
            var obj = DefaultControls.CreateInputField(new DefaultControls.Resources());
            obj.transform.SetParent(parent, false);
            obj.GetComponent<Image>().color = new Color(.95f, .9f, .84f, .95f);
            var field = obj.GetComponent<InputField>();
            foreach (var t in obj.GetComponentsInChildren<Text>(true)) Style(t, 26, new Color(.12f, .08f, .06f), TextAnchor.MiddleLeft);
            field.placeholder.GetComponent<Text>().text = "";
            field.characterLimit = limit;
            field.text = value;
            Sized(obj, 50);
            return field;
        }

        void Slider(Transform parent, string caption, float min, float max, float value, UnityAction<float> changed, System.Func<float, string> format)
        {
            var label = Label(parent, "", 20, TextAnchor.LowerLeft, Dim);
            Sized(label.gameObject, 26);
            var obj = DefaultControls.CreateSlider(new DefaultControls.Resources());
            obj.transform.SetParent(parent, false);
            var s = obj.GetComponent<Slider>();
            s.minValue = min;
            s.maxValue = max;
            s.value = value;
            foreach (var image in obj.GetComponentsInChildren<Image>()) image.color = image.name == "Fill" ? Accent : image.name == "Handle" ? Ink : new Color(.25f, .2f, .18f);
            void Refresh(float v) => label.text = $"{caption}: {format(v)}";
            s.onValueChanged.AddListener(v => {changed(v); Refresh(v);});
            Refresh(value);
            Sized(obj, 30);
        }

        void Toggle(Transform parent, string caption, bool value, UnityAction<bool> changed)
        {
            var obj = DefaultControls.CreateToggle(new DefaultControls.Resources());
            obj.transform.SetParent(parent, false);
            var t = obj.GetComponent<Toggle>();
            t.isOn = value;
            t.onValueChanged.AddListener(changed);
            var label = obj.GetComponentInChildren<Text>();
            Style(label, 24, Ink, TextAnchor.MiddleLeft);
            label.text = caption;
            Sized(obj, 36);
        }

        // ---------- actions ----------

        void Show(Page next)
        {
            page = next;
            foreach (var (key, obj) in pages) obj.SetActive(key == next);
            if (next == Page.Host) hostInfo.text = HostHint();
        }

        void StartHost()
        {
            if (!ushort.TryParse(hostPort.text, out var p) || p == 0) {status.text = "Неверный порт"; return;}
            Remember(p);
            session.port = p;
            session.Host();
        }

        void StartJoin()
        {
            if (!ushort.TryParse(joinPort.text, out var p) || p == 0) {status.text = "Неверный порт"; return;}
            string address = joinAddress.text.Trim();
            if (address.Length == 0) {status.text = "Введите адрес хоста"; return;}
            PlayerPrefs.SetString("address", address);
            Remember(p);
            session.Join(address, p);
        }

        void Remember(ushort p)
        {
            if (nameField.text.Trim().Length > 0) NetSession.PlayerName = nameField.text.Trim();
            PlayerPrefs.SetString("name", NetSession.PlayerName);
            PlayerPrefs.SetInt("port", p);
            PlayerPrefs.Save();
        }

        void Resume()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Show(Page.Hidden);
        }

        // Addresses a friend can type into "Подключиться". VPN adapters (Radmin, ZeroTier, Tailscale) show up here too.
        static string HostHint()
        {
            var lines = new List<string>();
            try
            {
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
                            lines.Add($"{a.Address}   ({nic.Name})");
                }
            }
            catch (System.Exception e) {lines.Add("адреса не прочитаны: " + e.Message);}
            return "Друг вводит один из адресов:\n" + (lines.Count > 0 ? string.Join("\n", lines.Take(4)) : "сетевых адаптеров нет") +
                   "\nЧерез интернет: открой этот порт UDP на роутере и дай внешний IP, либо зайдите в одну сеть Radmin VPN / ZeroTier.";
        }

        // LateUpdate: after PlayerNet reads Esc in its Update, so one key press is handled exactly once.
        void LateUpdate()
        {
            if (!session) return;
            bool online = session.Online, inGame = session.Connected;
            var k = Keyboard.current;
            bool esc = k != null && k.escapeKey.wasPressedThisFrame;

            if (!online)
            {
                if (wasOnline || page == Page.Hidden || page == Page.Pause) Show(Page.Main);
                if (page == Page.Settings && esc) Show(back);
                else if ((page == Page.Host || page == Page.Join) && esc) Show(Page.Main);
            }
            else if (inGame)
            {
                bool unlocked = Cursor.lockState != CursorLockMode.Locked;
                if (pauseShown && esc && page == Page.Pause) Resume();
                else if (pauseShown && esc && page == Page.Settings) Show(Page.Pause);
                else if (unlocked && page == Page.Hidden) Show(Page.Pause);
                else if (!unlocked && page != Page.Hidden) Show(Page.Hidden);
                if (page == Page.Pause) players.text = PlayerList();
            }
            // Online but no own player yet: connecting; the page stays and the status line says what is happening.

            pauseShown = inGame && page != Page.Hidden;
            if (!wasOnline && online) hudUntil = Time.unscaledTime + 6;
            wasOnline = online;

            bool menu = page != Page.Hidden;
            title.SetActive(menu);
            hud.SetActive(inGame && !menu);
            status.text = !online || !inGame ? session.Status : "";
            if (inGame && !menu)
            {
                var m = session.manager;
                string role = m.IsServerStarted ? $"Хост · порт {session.port}" : $"Клиент · {session.Address} · {m.TimeManager.RoundTripTime} мс";
                hudLine.text = Time.unscaledTime < hudUntil || Keyboard.current?.tabKey.isPressed == true ? $"{role} · игроков {PlayerNet.All.Count}" : "";
            }
        }

        static string PlayerList()
        {
            var names = PlayerNet.All.Where(p => p).Select(p => (p.IsOwner ? "• " : "  ") + (string.IsNullOrEmpty(p.DisplayName) ? "…" : p.DisplayName));
            return "Игроки:\n" + string.Join("\n", names);
        }
    }
}
