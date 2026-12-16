using IPZ.Guide;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.AirHockey
{
    /// Match flow and presentation: readiness, countdown, play, goals, pause and the winner screen.
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class AirHockeyGame : MonoBehaviour
    {
        // Ключі налаштувань, спільні з лобі, і назва сцени меню.
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        const string LobbyScene = "Lobby";
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        // Стани матчу: очікування готовності, відлік, гра, пауза після гола, пауза, кінець.
        enum State { Waiting, Countdown, Playing, GoalPause, Paused, GameOver }

        [Header("Scene")]
        [SerializeField] Camera gameCamera;
        [SerializeField] Transform puck;
        [SerializeField] TrailRenderer puckTrail;
        [SerializeField] Transform[] mallets;
        [SerializeField] TextMesh scoreText;
        [SerializeField] TextMesh timerText;
        [SerializeField] TextMesh namesText;
        [SerializeField] TextMesh rightNameText;
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;
        [SerializeField] Renderer flash;
        // Де у світі центр стола, і яку ширину сцени камера має показувати завжди.
        [SerializeField] Vector2 tableCentre = new Vector2(0f, -0.9f);
        [SerializeField] float viewHalfWidth = 10.7f;

        [Header("Match")]
        // Матч до 7 голів або 3 хвилини.
        [SerializeField] int winningScore = 7;
        [SerializeField] float matchSeconds = 180f;
        [SerializeField] float countdownSeconds = 3f;
        [SerializeField] float goalPauseSeconds = 1.2f;

        [Header("Gestures")]
        // Скільки тримати жест: готовність/відновлення, команда (пауза), вихід у меню.
        [SerializeField] float readySeconds = 0.6f;
        [SerializeField] float commandSeconds = 1f;
        [SerializeField] float menuSeconds = 3f;

        [Header("Hand to table")]
        [SerializeField, Tooltip("Table units per camera frame width.")]
        // Підсилення руху руки: зсув руки на весь кадр камери переміщує битку на стільки одиниць стола.
        float gainX = 25f;
        [SerializeField, Tooltip("Table units per camera frame height.")]
        float gainY = 20f;

        [Header("Depth control (RealSense)")]
        // З камерою глибини битка йде вперед-назад рухом руки до камери й від неї, а вгору-вниз — як і раніше.
        [SerializeField] bool depthControl = true;
        [SerializeField, Tooltip("Table units per metre of moving the hand towards or away from the camera.")]
        float gainDepth = 14f;

        [Header("Computer")]
        // Швидкість битки комп'ютера в режимі одного гравця.
        [SerializeField] float computerSpeed = 11f;

        readonly AirHockeyPhysics physics = new AirHockeyPhysics();
        readonly int[] score = new int[2];
        readonly bool[] ready = new bool[2];
        // Точки, де гравці тримали відкриту долоню на старті: від них рахується зсув руки (центр «зони керування»).
        readonly Vector2[] anchors = new Vector2[2];
        // Відстань до руки в ту ж мить (якщо камера дає глибину): від неї рахується рух уперед-назад.
        readonly float[] anchorDepths = new float[2];
        readonly bool[] anchorHasDepth = new bool[2];
        // Куди кожен гравець зараз тягне свою битку.
        readonly Vector2[] targets = new Vector2[2];

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        ControlsGuide guide;
        PlayerHand[] hands;
        MaterialPropertyBlock flashBlock;
        Color flashColor;
        State state;
        int humanPlayers;
        float timeLeft, stateTime, flashLevel;
        int lastTick;
        // З якого боку з'явиться шайба після гола (на половині того, хто пропустив).
        int respawnSide;
        bool newMatchCountdown;

        // В одиночному режимі другою биткою керує комп'ютер.
        bool HasComputer => humanPlayers == 1;

        // Читаємо налаштування з лобі, створюємо руки гравців, підключаємо звуки ударів і підганяємо камеру.
        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            // Анімована інструкція без тексту під панеллю повідомлень: як керувати грою.
            guide = ControlsGuide.Attach(messagePanel.gameObject, GuideArt.AirHockey);
            flashBlock = new MaterialPropertyBlock();
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;

            humanPlayers = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2);
            // Гравець 1 — ліві слоти трекера (0–1), гравець 2 — праві (2–3); один гравець може грати будь-якою рукою.
            hands = HasComputer
                ? new[] { new PlayerHand(1, 0, 3, 2) }
                : new[] { new PlayerHand(1, 0), new PlayerHand(3, 2) };

            physics.MalletHit += gameAudio.PlayMallet;
            physics.WallHit += gameAudio.PlayWall;

            if (rightNameText != null)
            {
                namesText.text = "Gracz 1";
                rightNameText.text = HasComputer ? "Komputer" : "Gracz 2";
            }
            else
            {
                namesText.text = HasComputer ? "Gracz 1                    Komputer" : "Gracz 1                    Gracz 2";
            }
            float needed = viewHalfWidth / gameCamera.aspect;
            // На вузьких екранах камера віддаляється, щоб весь стіл поміщався по ширині.
            gameCamera.orthographicSize = Mathf.Max(gameCamera.orthographicSize, needed);
            EnterWaiting();
        }

        // Щокадру: оновлюємо руки, перевіряємо вихід у меню, виконуємо логіку поточного стану, рухаємо стіл і малюємо.
        void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            foreach (var hand in hands)
                hand.Update(receiver, now);

            if (Input.GetKeyDown(KeyCode.Escape) || WantsMenu())
            {
                SceneManager.LoadScene(LobbyScene);
                return;
            }

            stateTime += dt;
            switch (state)
            {
                case State.Waiting: UpdateWaiting(); break;
                case State.Countdown: UpdateCountdown(); break;
                case State.Playing: UpdatePlaying(dt); break;
                case State.GoalPause: UpdateGoalPause(); break;
                case State.Paused: UpdatePaused(); break;
                case State.GameOver: UpdateGameOver(); break;
            }

            if (state != State.Paused && state != State.GameOver)
                StepTable(dt);

            UpdateView(dt);
        }

        // Вихід у меню: тримати кулак кілька секунд, коли гра чекає або на паузі.
        bool WantsMenu()
        {
            if (state != State.Waiting && state != State.Paused)
                return false;
            foreach (var hand in hands)
                if (hand.HasHeld(HandGesture.Fist, menuSeconds))
                    return true;
            return false;
        }

        // Перехід у новий стан; поточні жести «гасяться», щоб не спрацювати двічі.
        void SetState(State next)
        {
            state = next;
            stateTime = 0f;
            foreach (var hand in hands)
                hand.Consume();
        }

        // Новий матч: нульовий рахунок, повний час, битки вдома, шайба в центрі.
        void EnterWaiting()
        {
            SetState(State.Waiting);
            score[0] = score[1] = 0;
            ready[0] = ready[1] = false;
            timeLeft = matchSeconds;
            targets[0] = AirHockeyPhysics.Home(0);
            targets[1] = AirHockeyPhysics.Home(1);
            PlacePuck(Vector2.zero);
        }

        // Очікування: гравці показують відкриті долоні. Старт, коли всі тримають долоню,
        // або коли всі вже були готові й хтось стиснув кулак (зручно, якщо рука вже в позиції).
        void UpdateWaiting()
        {
            bool allOpen = true;
            bool allReady = true;
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i].IsHolding(HandGesture.OpenPalm, readySeconds))
                {
                    // The zone is wherever the player holds their open hand, kept fresh until the match starts.
                    anchors[i] = hands[i].Palm;
                    anchorHasDepth[i] = hands[i].HasDepth;
                    anchorDepths[i] = hands[i].Depth;
                    ready[i] = true;
                }
                else
                {
                    allOpen = false;
                }
                allReady &= ready[i];
            }

            bool fist = false;
            foreach (var hand in hands)
                fist |= hand.IsHolding(HandGesture.Fist, commandSeconds);

            if (allOpen || (allReady && fist))
                StartCountdown(true);
        }

        // Зворотний відлік 3-2-1 перед стартом або після паузи.
        void StartCountdown(bool newMatch)
        {
            newMatchCountdown = newMatch;
            lastTick = -1;
            SetState(State.Countdown);
        }

        // Тік на кожну нову секунду відліку, потім гра.
        void UpdateCountdown()
        {
            int tick = Mathf.CeilToInt(countdownSeconds - stateTime);
            if (tick != lastTick && tick > 0)
            {
                lastTick = tick;
                gameAudio.PlayTick();
            }
            if (stateTime >= countdownSeconds)
                SetState(State.Playing);
        }

        // Гра: йде час матчу; кулак на секунду ставить паузу.
        void UpdatePlaying(float dt)
        {
            timeLeft -= dt;
            if (timeLeft <= 0f)
            {
                timeLeft = 0f;
                EndMatch();
                return;
            }

            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                {
                    SetState(State.Paused);
                    return;
                }
            }
        }

        // Коротка пауза після гола, потім шайба з'являється на половині того, хто пропустив.
        void UpdateGoalPause()
        {
            if (stateTime < goalPauseSeconds)
                return;
            // Between the centre line and the mallet's home, so the puck does not land under the mallet.
            PlacePuck(new Vector2(respawnSide * AirHockeyPhysics.HalfLength * 0.25f, 0f));
            SetState(State.Playing);
        }

        // Пауза: великий палець угору — продовжити з відліком.
        void UpdatePaused()
        {
            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.ThumbUp, readySeconds))
                {
                    StartCountdown(false);
                    return;
                }
            }
        }

        // Кінець матчу: великий палець — новий матч, кулак — меню.
        void UpdateGameOver()
        {
            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.ThumbUp, readySeconds))
                {
                    EnterWaiting();
                    return;
                }
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                {
                    SceneManager.LoadScene(LobbyScene);
                    return;
                }
            }
        }

        // Переводимо руки в цілі для биток (зсув від стартової точки долоні) і крокуємо фізику.
        // Шайба рухається лише під час гри; битки можна пробувати й під час відліку.
        void StepTable(float dt)
        {
            if (state != State.Waiting)
            {
                for (int i = 0; i < hands.Length; i++)
                {
                    // A lost hand leaves the target untouched, so its mallet stops where it was.
                    if (hands[i].IsPresent)
                        targets[i] = HandTarget(i);
                }
            }
            if (HasComputer && state != State.Waiting)
                targets[1] = ComputerTarget(dt);

            int scorer = physics.Step(dt, targets[0], targets[1], state == State.Playing);
            if (scorer >= 0)
                OnGoal(scorer);
        }

        // Зсув долоні в кадрі камери → зсув битки на столі.
        Vector2 Scale(Vector2 handOffset) => new Vector2(handOffset.x * gainX, handOffset.y * gainY);

        // Чи керує гравець биткою глибиною: увімкнено, і камера давала глибину і на старті, і зараз.
        bool UsesDepth(int player) => depthControl && anchorHasDepth[player] && hands[player].HasDepth;

        // Куди гравець веде битку. З глибиною: рука до камери — битка вперед до центральної лінії (атака),
        // рука до себе — назад до своїх воріт; вгору-вниз — як у звичайному керуванні.
        // Без глибини — зсув долоні в кадрі по обох осях, як раніше.
        Vector2 HandTarget(int player)
        {
            var offset = Scale(hands[player].Palm - anchors[player]);
            if (UsesDepth(player))
            {
                float forward = player == 0 ? 1f : -1f;
                offset.x = (anchorDepths[player] - hands[player].Depth) * gainDepth * forward;
            }
            return AirHockeyPhysics.Home(player) + offset;
        }

        // Простий суперник: якщо шайба на його половині й не летить на нього надто швидко — атакує її,
        // інакше стоїть біля своїх воріт навпроти шайби.
        Vector2 ComputerTarget(float dt)
        {
            var puckPosition = physics.PuckPosition;
            var current = physics.MalletPositions[1];
            bool attack = state == State.Playing && puckPosition.x > 0f && physics.PuckVelocity.x < 6f;
            var wanted = attack
                ? puckPosition + new Vector2(0.3f, 0f)
                : new Vector2(AirHockeyPhysics.HalfLength * 0.72f, puckPosition.y * 0.5f);
            return Vector2.MoveTowards(current, wanted, computerSpeed * dt);
        }

        // Гол: очко, спалах кольором гравця, звук; шайба ховається до наступного розіграшу.
        void OnGoal(int scorer)
        {
            score[scorer]++;
            flashLevel = 1f;
            flashColor = ZutColors.Player(scorer);
            gameAudio.PlayGoal();
            respawnSide = scorer == 0 ? 1 : -1;
            HidePuck();

            if (score[scorer] >= winningScore)
                EndMatch();
            else
                SetState(State.GoalPause);
        }

        // Свисток і екран переможця.
        void EndMatch()
        {
            gameAudio.PlayWhistle();
            SetState(State.GameOver);
        }

        // Ставить шайбу й очищає її слід, щоб він не тягнувся через увесь стіл.
        void PlacePuck(Vector2 position)
        {
            physics.PlacePuck(position);
            puck.gameObject.SetActive(true);
            puck.localPosition = ToWorld(position, puck.localPosition.z);
            puckTrail.Clear();
        }

        void HidePuck() => puck.gameObject.SetActive(false);

        // Координати стола → світові координати сцени.
        Vector3 ToWorld(Vector2 position, float z) => new Vector3(position.x + tableCentre.x, position.y + tableCentre.y, z);

        // Малювання: положення шайби й биток, рахунок, таймер і спалах після гола, що поступово згасає.
        void UpdateView(float dt)
        {
            if (puck.gameObject.activeSelf)
                puck.localPosition = ToWorld(physics.PuckPosition, puck.localPosition.z);
            for (int i = 0; i < mallets.Length; i++)
                mallets[i].localPosition = ToWorld(physics.MalletPositions[i], mallets[i].localPosition.z);

            scoreText.text = $"{score[0]} : {score[1]}";
            int seconds = Mathf.CeilToInt(timeLeft);
            timerText.text = $"{seconds / 60}:{seconds % 60:00}";

            flashLevel = Mathf.MoveTowards(flashLevel, 0f, dt * 2.2f);
            flash.gameObject.SetActive(flashLevel > 0f);
            if (flashLevel > 0f)
            {
                flashBlock.SetColor(BaseColor, new Color(flashColor.r, flashColor.g, flashColor.b, flashLevel * 0.7f));
                flash.SetPropertyBlock(flashBlock);
            }

            UpdateMessages();
        }

        // Тексти центральної панелі й підказок залежно від стану матчу.
        void UpdateMessages()
        {
            string message = "", detail = "";
            switch (state)
            {
                case State.Waiting:
                    message = hands.Length == 1 ? "Pokaż otwartą dłoń" : "Pokażcie otwarte dłonie";
                    detail = receiver.IsReceiving ? ReadinessText() + "\nTrzymaj pięść: menu"
                        : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                        : "Brak danych z trackera. Uruchom Tracker/run.cmd";
                    break;
                case State.Countdown:
                    message = Mathf.CeilToInt(countdownSeconds - stateTime).ToString();
                    detail = newMatchCountdown ? "Do 7 goli albo 3 minuty" : "Wznawianie gry";
                    if (UsesDepth(0) || (!HasComputer && UsesDepth(1)))
                        detail += "\nDłoń do kamery: atak, do siebie: obrona";
                    break;
                case State.GoalPause:
                    message = "GOL!";
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = "Kciuk w górę: wznów. Trzymaj pięść: menu";
                    break;
                case State.GameOver:
                    message = WinnerText();
                    detail = "Kciuk w górę: rewanż. Pięść: menu";
                    break;
            }

            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);
            guide.SetVisible(state == State.Waiting || state == State.Paused);
            hintText.text = LostHandText();
        }

        // Хто з гравців уже готовий.
        string ReadinessText()
        {
            var text = "";
            for (int i = 0; i < hands.Length; i++)
            {
                if (i > 0)
                    text += "\n";
                text += $"Gracz {i + 1}: {(ready[i] ? "gotowy" : hands[i].IsPresent ? "otwórz dłoń" : "nie widać dłoni")}";
            }
            return text;
        }

        // Хто переміг (або нічия за часом).
        string WinnerText()
        {
            if (score[0] == score[1])
                return "Remis!";
            if (score[0] > score[1])
                return "Wygrywa Gracz 1!";
            return HasComputer ? "Wygrywa Komputer!" : "Wygrywa Gracz 2!";
        }

        // Підказка, якщо трекер загубив руку гравця під час гри.
        string LostHandText()
        {
            if (state != State.Playing && state != State.Countdown)
                return "";
            var text = "";
            for (int i = 0; i < hands.Length; i++)
            {
                if (!hands[i].IsPresent)
                    text += $"{(text.Length > 0 ? "   " : "")}Gracz {i + 1}: pokaż dłoń";
            }
            return text;
        }
    }
}
