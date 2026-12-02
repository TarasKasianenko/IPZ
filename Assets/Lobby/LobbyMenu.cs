using System.Collections;
using System.Collections.Generic;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Lobby
{
    /// 3D lobby: a console of physical push buttons. The fingertip aims, pushing the hand towards the
    /// camera sinks the button under it, and it fires when it bottoms out. The mouse presses the same way.
    [RequireComponent(typeof(HandPointer), typeof(CameraSettingsPanel))]
    public class LobbyMenu : MonoBehaviour
    {
        const string PlayersKey = "ipz.players";
        const string LastRandomKey = "ipz.lastRandomGame";
        const string SoundKey = "ipz.sound";

        static readonly Color StatusOk = ZutColors.Light(ZutColors.Green);
        static readonly Color StatusBad = ZutColors.Red;

        [Header("Scene")]
        [SerializeField] Camera menuCamera;
        [SerializeField] GameObject console;
        [SerializeField] MenuButton3D[] items;
        [SerializeField] MenuButton3D backButton;
        [SerializeField] GameObject infoPanel;
        [SerializeField] TextMesh infoTitle;
        [SerializeField] TextMesh infoBody;
        [SerializeField] TextMesh statusText;
        [SerializeField] TextMesh toastText;
        [SerializeField] DepthCursor cursor;
        [SerializeField] float cursorPlaneZ = -2f;

        [Header("Pressing")]
        [SerializeField, Tooltip("Press depth at which the button under the pointer is locked in, so the push cannot slide onto a neighbour.")]
        float lockDepth = 0.4f;
        [SerializeField, Tooltip("Seconds for the mouse to push a held button all the way down.")]
        float mousePressSeconds = 0.25f;

        [Header("Game")]
        [SerializeField] string gameSceneName = "Game";
        [SerializeField] string mazeSceneName = "Maze";
        [SerializeField] string ticTacToeSceneName = "TicTacToe";
        [SerializeField] string slingshotSceneName = "Slingshot";
        [SerializeField] string shooterSceneName = "Shooter";
        [SerializeField] float mouseOverrideSeconds = 2f;

        [Header("Random game")]
        [SerializeField] int rouletteSteps = 14;
        [SerializeField] float rouletteFirstStep = 0.07f;
        [SerializeField] float rouletteLastStep = 0.4f;
        [SerializeField] float rouletteHoldSeconds = 0.9f;

        HandPointer hand;
        CameraSettingsPanel cameras;
        HandTrackingReceiver receiver;
        AttractMode attract;
        float toastUntil, mouseDepth;
        float mouseActiveUntil = float.NegativeInfinity;
        Vector2 lastMouse;
        bool wasPressed, usingHand, handCheckOpen, mousePressed, locked, rolling;
        MenuButton3D lockedButton;
        int players;
        bool soundOn;

        bool IsInfoOpen => infoPanel.activeSelf || cameras.IsOpen;

        void Awake()
        {
            hand = GetComponent<HandPointer>();
            cameras = GetComponent<CameraSettingsPanel>();
            receiver = GetComponent<HandTrackingReceiver>();
            attract = GetComponent<AttractMode>();
            if (attract != null)
                attract.Started += ResetView;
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

        void Update()
        {
            if (attract != null && attract.IsActive)
            {
                locked = false;
                lockedButton = null;
                wasPressed = true;
                return;
            }

            ReadPointer(out var viewport, out float depth, out bool pressed, out bool cursorVisible);
            if (console.activeSelf == IsInfoOpen)
                console.SetActive(!IsInfoOpen);
            Physics.SyncTransforms();
            HandlePointer(viewport, depth, pressed);
            UpdateTexts();
            UpdateCursor(viewport, depth, pressed, cursorVisible);
        }

        /// Hand input wins unless the mouse has just been used, so a visible hand never locks out the mouse.
        void ReadPointer(out Vector2 viewport, out float depth, out bool pressed, out bool cursorVisible)
        {
            Vector2 mouse = Input.mousePosition;
            bool mouseHeld = Input.GetMouseButton(0);
            if (mouse != lastMouse || mouseHeld)
                mouseActiveUntil = Time.unscaledTime + mouseOverrideSeconds;
            lastMouse = mouse;

            bool useHand = hand.IsVisible && Time.unscaledTime >= mouseActiveUntil;
            if (useHand != usingHand)
            {
                // Switching source mid-gesture must not turn into a click.
                locked = false;
                lockedButton = null;
                wasPressed = true;
                mouseDepth = 0f;
                mousePressed = false;
                usingHand = useHand;
            }

            mouseDepth = Mathf.MoveTowards(mouseDepth, mouseHeld ? 1f : 0f, Time.unscaledDeltaTime / mousePressSeconds);
            mousePressed = mouseHeld && (mousePressed || mouseDepth >= 1f);

            viewport = useHand ? hand.Position : new Vector2(mouse.x / Screen.width, mouse.y / Screen.height);
            depth = useHand ? hand.PressDepth : mouseDepth;
            pressed = useHand ? hand.IsPressing : mousePressed;
            cursorVisible = useHand;
        }

        void HandlePointer(Vector2 viewport, float depth, bool pressed)
        {
            var hovered = usingHand || !hand.IsVisible || Time.unscaledTime < mouseActiveUntil
                ? FindButton(viewport)
                : null;

            if (!locked && (depth >= lockDepth || pressed))
            {
                locked = true;
                lockedButton = wasPressed ? null : hovered;
            }
            else if (locked && depth < lockDepth * 0.5f && !pressed)
            {
                locked = false;
                lockedButton = null;
            }

            var target = rolling ? null : locked ? lockedButton : hovered;
            MenuButton3D clicked = null;
            if (pressed && !wasPressed && target != null)
                clicked = target;
            if (!pressed)
                wasPressed = false;
            else if (!wasPressed)
                wasPressed = true;

            foreach (var item in items)
                Show(item, target, depth, pressed);
            Show(backButton, target, depth, pressed);
            foreach (var button in cameras.Buttons)
                Show(button, target, depth, pressed);

            if (clicked != null)
            {
                clicked.Flash();
                Run(clicked);
            }
        }

        static void Show(MenuButton3D button, MenuButton3D target, float depth, bool pressed)
        {
            bool isTarget = button == target;
            button.SetState(isTarget, isTarget ? depth : 0f, isTarget && pressed);
        }

        MenuButton3D FindButton(Vector2 viewport)
        {
            var ray = menuCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            return Physics.Raycast(ray, out var hit, 100f) ? hit.collider.GetComponentInParent<MenuButton3D>() : null;
        }

        void UpdateTexts()
        {
            bool receiving = hand.IsReceiving;
            statusText.text = receiving ? "Tracker połączony"
                : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                : "Tracker nie jest uruchomiony, działa tylko mysz";
            statusText.color = receiving ? StatusOk : StatusBad;

            if (handCheckOpen)
                infoBody.text = HandCheckText();

            if (toastText.text.Length > 0 && Time.unscaledTime >= toastUntil)
                toastText.text = "";
        }

        void UpdateCursor(Vector2 viewport, float depth, bool pressed, bool visible)
        {
            var ray = menuCamera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            float distance = (cursorPlaneZ - ray.origin.z) / ray.direction.z;
            cursor.Show(visible, ray.GetPoint(distance), depth, pressed);
        }

        void Run(MenuButton3D button)
        {
            switch (button.Action)
            {
                case MenuAction.PlayRandom:
                    if (!rolling)
                        StartCoroutine(PlayRandom(button));
                    break;
                case MenuAction.Play:
                    Play(gameSceneName);
                    break;
                case MenuAction.PlayMaze:
                    Play(mazeSceneName);
                    break;
                case MenuAction.PlayTicTacToe:
                    Play(ticTacToeSceneName);
                    break;
                case MenuAction.PlaySlingshot:
                    Play(slingshotSceneName);
                    break;
                case MenuAction.PlayShooter:
                    Play(shooterSceneName);
                    break;
                case MenuAction.Players:
                    players = players == 1 ? 2 : 1;
                    PlayerPrefs.SetInt(PlayersKey, players);
                    button.Text = PlayersText();
                    break;
                case MenuAction.HowToPlay:
                    OpenInfo("Jak grać",
                        "1 Air Hockey: odbijaj krążek do bramki rywala.\n" +
                        "2 Labirynt: gracz 1 przechyla planszę góra–dół, gracz 2 lewo–prawo.\n" +
                        "3 Kółko i krzyżyk: złap figurę szczypnięciem i połóż na wolnym polu.\n" +
                        "4 Proca: złap pocisk szczypnięciem, odciągnij dłoń i rozłącz palce.\n" +
                        "5 Kosmos: dłoń w bok steruje statkiem, strzały są automatyczne;\n" +
                        "   pięść to tarcza, szczypnięcie to super atak.\n\n" +
                        "Otwarta dłoń: start.  Kciuk w górę: jeszcze raz.  Pięść: pauza / menu.\n" +
                        "Menu: wskaż przycisk palcem i pchnij dłoń w stronę kamery.");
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
                        "Gry: Air Hockey i Labirynt\n\n" +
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

        void ResetView()
        {
            infoPanel.SetActive(false);
            cameras.Close();
            handCheckOpen = false;
            PlayerPrefs.Save();
        }

        void OpenInfo(string title, string body)
        {
            infoTitle.text = title;
            infoBody.text = body;
            infoPanel.SetActive(true);
        }

        IEnumerator PlayRandom(MenuButton3D randomButton)
        {
            var pool = new List<MenuButton3D>();
            foreach (var item in items)
                if (SceneFor(item.Action) is string scene && Application.CanStreamedLevelBeLoaded(scene))
                    pool.Add(item);
            if (pool.Count == 0)
            {
                ShowToast("Żadna gra nie została jeszcze dodana do Build Settings");
                yield break;
            }

            int last = PlayerPrefs.GetInt(LastRandomKey, -1);
            var choices = pool.FindAll(b => (int)b.Action != last);
            var chosen = choices.Count > 0 ? choices[Random.Range(0, choices.Count)] : pool[0];
            PlayerPrefs.SetInt(LastRandomKey, (int)chosen.Action);

            rolling = true;
            string idleText = randomButton.Label;
            randomButton.LabelScale = 0.72f;
            int end = pool.IndexOf(chosen);
            int start = ((end - rouletteSteps) % pool.Count + pool.Count) % pool.Count;
            for (int step = 0; step <= rouletteSteps; step++)
            {
                var current = pool[(start + step) % pool.Count];
                current.Flash();
                randomButton.Text = current.Label;
                float progress = (float)step / rouletteSteps;
                yield return new WaitForSecondsRealtime(Mathf.Lerp(rouletteFirstStep, rouletteLastStep, progress * progress));
            }

            for (float t = 0f; t < rouletteHoldSeconds; t += 0.15f)
            {
                chosen.Flash();
                randomButton.Flash();
                yield return new WaitForSecondsRealtime(0.15f);
            }

            if (!Play(SceneFor(chosen.Action)))
            {
                randomButton.Text = idleText;
                randomButton.LabelScale = 1f;
                rolling = false;
            }
        }

        string SceneFor(MenuAction action) => action switch
        {
            MenuAction.Play => gameSceneName,
            MenuAction.PlayMaze => mazeSceneName,
            MenuAction.PlayTicTacToe => ticTacToeSceneName,
            MenuAction.PlaySlingshot => slingshotSceneName,
            MenuAction.PlayShooter => shooterSceneName,
            _ => null,
        };

        void ShowToast(string text)
        {
            toastText.text = text;
            toastUntil = Time.unscaledTime + 3f;
        }

        bool Play(string sceneName)
        {
            PlayerPrefs.Save();
            if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                SceneManager.LoadScene(sceneName);
                return true;
            }
            ShowToast($"Scena „{sceneName}” nie została jeszcze dodana do Build Settings");
            return false;
        }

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

        string SoundText() => soundOn ? "Dźwięk: wł." : "Dźwięk: wył.";

        string HandCheckText()
        {
            if (!hand.IsReceiving)
                return "Brak danych z trackera.\nUruchom tracker.py --show";
            return "Tracker połączony.\n\n" +
                   $"Dłoń gracza 1: {HandText(0)}\n" +
                   $"Dłoń gracza 2: {HandText(1)}\n\n" +
                   $"Głębokość nacisku: {Mathf.RoundToInt(hand.PressDepth * 100f)}%{(hand.IsPressing ? "  (wciśnięty)" : "")}\n" +
                   $"Pomiar: {DepthSourceText()}";
        }

        string DepthSourceText()
        {
            if (!hand.IsVisible)
                return "brak dłoni";
            return hand.UsesDepthCamera
                ? $"kamera głębi, dłoń {hand.DistanceMetres:0.00} m od kamery"
                : "rozmiar dłoni (brak danych głębi)";
        }

        string HandText(int player)
        {
            int first = player * HandTrackingReceiver.HandsPerPlayer;
            return hand.IsHandPresent(first) || hand.IsHandPresent(first + 1) ? "widoczna" : "niewidoczna";
        }
    }
}
