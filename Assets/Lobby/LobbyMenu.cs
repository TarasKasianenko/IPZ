using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Lobby
{
    /// 3D-лобі: усі кнопки видно одразу (сітка без прокрутки). Вказівник-рука і миша дають однакові
    /// натискання, кнопку під курсором шукаємо променем (raycast) у сцену. Натискання — це зведення
    /// пальців над кнопкою, а клік спрацьовує, коли пальці розводяться над тією самою кнопкою.
    [RequireComponent(typeof(HandPointer), typeof(CameraSettingsPanel))]
    public class LobbyMenu : MonoBehaviour
    {
        // Ключі збережених налаштувань (кількість гравців і звук), спільні з іграми.
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // Кольори рядка стану трекера і курсора (звичайний / під час щипка).
        static readonly Color StatusOk = ZutColors.Light(ZutColors.Green);
        static readonly Color StatusBad = ZutColors.Red;
        static Color CursorIdle => ZutColors.Glow(ZutColors.Blue, 2.5f);
        static Color CursorPinched => ZutColors.Glow(ZutColors.Green, 2.5f);

        [Header("Scene")]
        [SerializeField] Camera menuCamera;
        [Tooltip("Корінь сітки кнопок; ховається, коли відкрито інформаційну панель або налаштування камер.")]
        [SerializeField] GameObject menuGrid;
        [SerializeField] MenuButton3D[] items;
        [SerializeField] MenuButton3D backButton;
        [SerializeField] GameObject infoPanel;
        [SerializeField] TextMesh infoTitle;
        [SerializeField] TextMesh infoBody;
        [SerializeField] TextMesh statusText;
        [SerializeField] TextMesh toastText;
        [SerializeField] Renderer cursor;
        // Площина перед кнопками, у якій літає кулька-курсор руки.
        [SerializeField] float cursorPlaneZ = -2f;

        [Header("Layout")]
        [Tooltip("Ширина меню у світових одиницях, яка завжди має поміститися на екрані.")]
        [SerializeField] float designWidth = 20.8f;
        [Tooltip("Висота меню у світових одиницях, яка завжди має поміститися на екрані.")]
        [SerializeField] float designHeight = 11.4f;

        [Header("Game")]
        [SerializeField] string gameSceneName = "Game";
        [SerializeField] string mazeSceneName = "Maze";
        [SerializeField] string slingshotSceneName = "Slingshot";
        // Скільки секунд після руху миші вона має пріоритет над рукою.
        [SerializeField] float mouseOverrideSeconds = 2f;

        HandPointer hand;
        CameraSettingsPanel cameras;
        HandTrackingReceiver receiver;
        AttractMode attract;
        MaterialPropertyBlock cursorBlock;
        float toastUntil;
        float mouseActiveUntil = float.NegativeInfinity;
        Vector2 lastMouse;
        bool wasPressed, usingHand, handCheckOpen;
        MenuButton3D pressedButton, hoveredButton;
        int players;
        bool soundOn;

        bool IsInfoOpen => infoPanel.activeSelf || cameras.IsOpen;

        // Читаємо збережені налаштування, підписуємося на заставку і виставляємо підписи кнопок.
        void Awake()
        {
            hand = GetComponent<HandPointer>();
            cameras = GetComponent<CameraSettingsPanel>();
            receiver = GetComponent<HandTrackingReceiver>();
            attract = GetComponent<AttractMode>();
            if (attract != null)
                attract.Started += ResetView;
            cursorBlock = new MaterialPropertyBlock();
            players = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2);
            soundOn = PlayerPrefs.GetInt(SoundKey, 1) == 1;
            AudioListener.volume = soundOn ? 1f : 0f;
            lastMouse = Input.mousePosition;

            infoPanel.SetActive(false);
            toastText.text = "";
            foreach (var item in items)
            {
                if (item.Action == MenuAction.Players) item.Text = PlayersText();
                if (item.Action == MenuAction.Sound) item.Text = SoundText();
            }
        }

        // Поки показується заставка (AttractMode), меню не реагує; після неї натискання «з'їдається», щоб не клікнути випадково.
        void Update()
        {
            if (attract != null && attract.IsActive)
            {
                pressedButton = null;
                wasPressed = true;
                return;
            }

            FitCamera();
            ReadPointer(out var viewport, out bool pressed, out bool cursorVisible);
            Physics.SyncTransforms();
            HandlePointer(viewport, pressed);
            if (menuGrid.activeSelf == IsInfoOpen)
                menuGrid.SetActive(!IsInfoOpen);
            UpdateTexts();
            UpdateCursor(viewport, pressed, cursorVisible);
        }

        /// Підбирає кут огляду камери так, щоб усе меню (designWidth × designHeight навколо центру)
        /// поміщалося на екрані за будь-яких пропорцій: 16:9, 16:10, 4:3 тощо.
        void FitCamera()
        {
            float distance = Mathf.Abs(menuCamera.transform.position.z);
            float verticalForHeight = 2f * Mathf.Atan(designHeight * 0.5f / distance) * Mathf.Rad2Deg;
            float horizontal = 2f * Mathf.Atan(designWidth * 0.5f / distance) * Mathf.Rad2Deg;
            float verticalForWidth = Camera.HorizontalToVerticalFieldOfView(horizontal, menuCamera.aspect);
            menuCamera.fieldOfView = Mathf.Max(verticalForHeight, verticalForWidth);
        }

        /// Hand input wins unless the mouse has just been used, so a visible hand never locks out the mouse.
        void ReadPointer(out Vector2 viewport, out bool pressed, out bool cursorVisible)
        {
            Vector2 mouse = Input.mousePosition;
            if (mouse != lastMouse || Input.GetMouseButton(0))
                mouseActiveUntil = Time.unscaledTime + mouseOverrideSeconds;
            lastMouse = mouse;

            bool useHand = hand.IsVisible && Time.unscaledTime >= mouseActiveUntil;
            if (useHand != usingHand)
            {
                // Switching source mid-gesture must not turn into a click.
                pressedButton = null;
                wasPressed = false;
                usingHand = useHand;
            }

            viewport = useHand ? hand.Position : new Vector2(mouse.x / Screen.width, mouse.y / Screen.height);
            pressed = useHand ? hand.IsPressing : Input.GetMouseButton(0);
            cursorVisible = useHand;
        }

        // Підсвітка кнопки під курсором і клік (натиснути й відпустити над тією самою кнопкою).
        void HandlePointer(Vector2 viewport, bool pressed)
        {
            var hovered = usingHand || !hand.IsVisible || Time.unscaledTime < mouseActiveUntil
                ? FindButton(viewport)
                : null;

            // Початок натискання запам'ятовує кнопку; клік буде, лише якщо відпустити над нею ж.
            if (pressed && !wasPressed)
                pressedButton = hovered;

            MenuButton3D clicked = null;
            if (!pressed && wasPressed)
            {
                if (pressedButton != null && pressedButton == hovered)
                    clicked = pressedButton;
                pressedButton = null;
            }
            wasPressed = pressed;

            hoveredButton = hovered;
            foreach (var item in items)
                item.SetState(item == hoveredButton, item == hoveredButton && item == pressedButton);
            backButton.SetState(backButton == hoveredButton, backButton == hoveredButton && backButton == pressedButton);
            foreach (var button in cameras.Buttons)
                button.SetState(button == hoveredButton, button == hoveredButton && button == pressedButton);

            if (clicked != null)
                Run(clicked);
        }

        // Промінь з камери через точку курсора: перша кнопка, в колайдер якої він влучив.
        MenuButton3D FindButton(Vector2 viewport)
        {
            var ray = menuCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            return Physics.Raycast(ray, out var hit, 100f) ? hit.collider.GetComponentInParent<MenuButton3D>() : null;
        }

        // Рядок стану трекера, живий текст «Test dłoni» і підписи кнопок з камерами.
        void UpdateTexts()
        {
            bool receiving = hand.IsReceiving;
            statusText.text = receiving ? "Tracker połączony"
                : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                : "Tracker nie jest uruchomiony, działa tylko mysz";
            statusText.color = receiving ? StatusOk : StatusBad;

            if (handCheckOpen)
                infoBody.text = HandCheckText();

            var cameraState = receiver.Cameras;
            foreach (var item in items)
            {
                if (item.Action == MenuAction.CameraP1Next)
                    item.Text = $"Gracz 1: {CameraText(cameraState?.p1 ?? -2)}";
                else if (item.Action == MenuAction.CameraP2Next)
                    item.Text = $"Gracz 2: {CameraText(cameraState?.p2 ?? -2)}";
            }

            if (toastText.text.Length > 0 && Time.unscaledTime >= toastUntil)
                toastText.text = "";
        }

        // Кулька-курсор руки: ставимо в точку перетину променя з площиною курсора, колір залежить від щипка.
        void UpdateCursor(Vector2 viewport, bool pressed, bool visible)
        {
            if (cursor.gameObject.activeSelf != visible)
                cursor.gameObject.SetActive(visible);
            if (!visible)
                return;

            var ray = menuCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            float distance = (cursorPlaneZ - ray.origin.z) / ray.direction.z;
            cursor.transform.position = ray.GetPoint(distance);
            cursorBlock.SetColor(BaseColor, pressed ? CursorPinched : CursorIdle);
            cursor.SetPropertyBlock(cursorBlock);
        }

        // Що робить кожна кнопка меню.
        void Run(MenuButton3D button)
        {
            switch (button.Action)
            {
                case MenuAction.Play:
                    Play(gameSceneName);
                    break;
                case MenuAction.PlayMaze:
                    Play(mazeSceneName);
                    break;
                case MenuAction.PlaySlingshot:
                    Play(slingshotSceneName);
                    break;
                case MenuAction.Players:
                    players = players == 1 ? 2 : 1;
                    PlayerPrefs.SetInt(PlayersKey, players);
                    button.Text = PlayersText();
                    break;
                case MenuAction.HowToPlay:
                    OpenInfo("Jak grać",
                        "Gra 1 – Air Hockey: odbijaj krążek do bramki rywala.\n" +
                        "Z kamerą RealSense: dłoń do kamery – atak, do siebie – obrona.\n" +
                        "Wygrywa 7 goli albo prowadzenie po 3 minutach.\n\n" +
                        "Gra 2 – Labirynt: gracz 1 przechyla planszę\n" +
                        "góra–dół, gracz 2 lewo–prawo. Doprowadźcie\n" +
                        "kulkę do zielonej mety, omijajcie dziury.\n\n" +
                        "Gra 3 – Proca: złap pocisk szczypnięciem, odciągnij\n" +
                        "(z kamerą RealSense – dłonią do siebie) i puść.\n" +
                        "Zbij wszystkie cele w fortecy rywala.\n\n" +
                        "Otwarta dłoń: start.  Pięść przez sekundę: pauza.\n" +
                        "Kciuk w górę: jeszcze raz.");
                    break;
                case MenuAction.HandCheck:
                    OpenInfo("Test dłoni", HandCheckText());
                    handCheckOpen = true;
                    break;
                case MenuAction.Sound:
                    soundOn = !soundOn;
                    AudioListener.volume = soundOn ? 1f : 0f;
                    PlayerPrefs.SetInt(SoundKey, soundOn ? 1 : 0);
                    button.Text = SoundText();
                    break;
                case MenuAction.Fullscreen:
                    Screen.fullScreen = !Screen.fullScreen;
                    break;
                case MenuAction.About:
                    OpenInfo("O projekcie",
                        "Inżynierski projekt zespołowy 1\n" +
                        "Gry: Air Hockey, Labirynt i Proca\n\n" +
                        "Sterowanie gestami dłoni:\n" +
                        "kamera, MediaPipe Hand Landmarker i Unity.");
                    break;
                case MenuAction.Quit:
                    Quit();
                    break;
                case MenuAction.Cameras:
                    cameras.Open();
                    break;
                case MenuAction.Back:
                    infoPanel.SetActive(false);
                    cameras.Close();
                    handCheckOpen = false;
                    PlayerPrefs.Save();
                    break;
                default:
                    cameras.Handle(button.Action);
                    break;
            }
        }

        // Після заставки меню повертається у вихідний стан.
        void ResetView()
        {
            infoPanel.SetActive(false);
            cameras.Close();
            handCheckOpen = false;
            PlayerPrefs.Save();
        }

        // Показати інформаційну панель із заголовком і текстом.
        void OpenInfo(string title, string body)
        {
            infoTitle.text = title;
            infoBody.text = body;
            infoPanel.SetActive(true);
        }

        // Завантаження гри; якщо сцени немає в Build Settings, показуємо підказку замість помилки.
        void Play(string sceneName)
        {
            PlayerPrefs.Save();
            if (Application.CanStreamedLevelBeLoaded(sceneName))
                SceneManager.LoadScene(sceneName);
            else
            {
                toastText.text = $"Scena „{sceneName}” nie została jeszcze dodana do Build Settings";
                toastUntil = Time.unscaledTime + 3f;
            }
        }

        // Вихід: у редакторі зупиняє Play Mode, у зібраній грі закриває програму.
        void Quit()
        {
            PlayerPrefs.Save();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        string PlayersText() => $"Gracze: {players}";

        // -1 — спільна камера, -2 — даних про камери немає.
        static string CameraText(int index) => index >= 0 ? $"kamera {index}" : index == -1 ? "wspólna" : "kamera —";
        string SoundText() => soundOn ? "Dźwięk: włączony" : "Dźwięk: wyłączony";

        // Текст панелі «Test dłoni»: чи є зв'язок із трекером, чи видно руки, чи зведені пальці.
        string HandCheckText()
        {
            if (!hand.IsReceiving)
                return "Brak danych z trackera.\nUruchom tracker.py --show";
            return "Tracker połączony.\n\n" +
                   $"Dłoń gracza 1: {HandText(0)}\n" +
                   $"Dłoń gracza 2: {HandText(1)}\n" +
                   $"Złączone palce: {(hand.IsPressing ? "tak" : "nie")}";
        }

        // «widoczna», з відстанню в метрах, якщо камера дає глибину (RealSense).
        string HandText(int player)
        {
            int first = player * HandTrackingReceiver.HandsPerPlayer;
            for (int h = first; h < first + HandTrackingReceiver.HandsPerPlayer; h++)
                if (hand.IsHandPresent(h))
                    return hand.TryGetDepth(h, out float metres) ? $"widoczna, {metres:0.00} m" : "widoczna";
            return "niewidoczna";
        }
    }
}
