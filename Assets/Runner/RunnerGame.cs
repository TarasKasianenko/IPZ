using System.Collections.Generic;
using IPZ.AirHockey;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Runner
{
    /// Гра «Bieg»: нескінченний біг трьома доріжками неоновим тунелем, керування всім тілом.
    /// Крок убік — інша доріжка, підскок — стрибок, присідання — перекид під балкою.
    /// По дорозі збираються монети й бонуси: реактивний ранець (політ над перешкодами), супер-черевики
    /// (вищий стрибок, можна заскочити на високі блоки), магніт (притягує монети) і подвійні монети.
    /// Три життя: удар об перешкоду забирає одне й дає коротку невразливість.
    /// Без трекера грається з клавіатури: стрілки / WASD, пробіл — стрибок.
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class RunnerGame : MonoBehaviour
    {
        const string SoundKey = "ipz.sound";
        const string BestKey = "ipz.runner.best";
        const string LobbyScene = "Lobby";

        // ---------- Розміри світу ----------
        const float LaneWidth = 2.2f;
        const float PlayerHalfWidth = 0.38f;
        const float PlayerHalfDepth = 0.35f;
        const float PlayerHeight = 1.8f;
        const float RollHeight = 0.8f;
        // На блок можна «заступити» з висоти, трохи нижчої за його верх (інакше приземлення на край було б ударом).
        const float StepUp = 0.4f;
        const float LowHeight = 1f;
        const float LowDepth = 0.5f;
        const float BeamBottom = 1.2f;
        const float BeamTop = 2.8f;
        const float BlockHeight = 3.2f;
        const float SegmentLength = 20f;

        enum State { Waiting, Countdown, Running, Paused, GameOver }
        enum ObstacleKind { Low, High, Block }
        enum PowerKind { Jetpack, Boots, Magnet, Double }

        class Obstacle
        {
            public ObstacleKind Kind;
            public Bounds Box;
            public Transform View;
            public bool Hit;
        }

        class Coin
        {
            public Transform View;
        }

        class Pickup
        {
            public PowerKind Kind;
            public Transform View;
        }

        [Header("Scene")]
        [SerializeField] Camera view;
        [SerializeField] TextMesh scoreText;
        [SerializeField] TextMesh coinsText;
        [SerializeField] TextMesh bestText;
        [SerializeField] TextMesh livesText;
        [SerializeField] TextMesh powerText;
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;
        // Три клітинки внизу екрана: на якій доріжці зараз стоїть тіло гравця.
        [SerializeField] Renderer[] laneCells = new Renderer[3];
        [SerializeField] Material laneIdleMaterial;
        [SerializeField] Material laneActiveMaterial;

        [Header("Materials")]
        [SerializeField] Material floorMaterial;
        [SerializeField] Material lineMaterial;
        [SerializeField] Material[] archMaterials = new Material[2];
        [SerializeField] Material lowMaterial;
        [SerializeField] Material beamMaterial;
        [SerializeField] Material blockMaterial;
        [SerializeField] Material coinMaterial;
        [SerializeField] Material playerMaterial;
        [SerializeField] Material playerGlowMaterial;
        [SerializeField] Material flameMaterial;
        [SerializeField] Material jetpackMaterial;
        [SerializeField] Material bootsMaterial;
        [SerializeField] Material magnetMaterial;
        [SerializeField] Material doubleMaterial;

        [Header("Speed")]
        [SerializeField] float startSpeed = 10f;
        [SerializeField] float maxSpeed = 24f;
        [SerializeField, Tooltip("На скільки одиниць за секунду зростає швидкість.")]
        float acceleration = 0.12f;
        [SerializeField, Tooltip("Скільки секунд до наступного ряду перешкод (з урахуванням затримки трекера).")]
        float reactionSeconds = 1.4f;
        [SerializeField] float laneSwitchSpeed = 13f;

        [Header("Jumping")]
        [SerializeField] float gravity = 38f;
        [SerializeField] float jumpSpeed = 13f;
        [SerializeField] float bootsJumpSpeed = 18f;
        [SerializeField] float rollSeconds = 0.75f;

        [Header("Power-ups")]
        [SerializeField] float jetpackSeconds = 8f;
        [SerializeField] float jetpackHeight = 7f;
        [SerializeField] float bootsSeconds = 12f;
        [SerializeField] float magnetSeconds = 12f;
        [SerializeField] float doubleSeconds = 15f;
        [SerializeField] float pickupEvery = 260f;

        [Header("Flow")]
        [SerializeField] int startLives = 3;
        [SerializeField] float hitInvulnerability = 1.5f;
        [SerializeField] float countdownSeconds = 3f;
        [SerializeField] float pauseHoldSeconds = 1.5f;
        [SerializeField] float resumeHoldSeconds = 1f;
        [SerializeField] float menuHoldSeconds = 3f;

        readonly List<Obstacle> obstacles = new List<Obstacle>();
        readonly List<Coin> coins = new List<Coin>();
        readonly List<Pickup> pickups = new List<Pickup>();
        readonly List<Transform> scenery = new List<Transform>();
        readonly BodyControl body = new BodyControl();

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        Transform world;
        State state;
        float stateTime;
        float lastPoseRequest = float.NegativeInfinity;

        // Гравець.
        Transform player, figure, leftLeg, rightLeg, leftArm, rightArm, jetpackView, flame;
        Renderer[] feet;
        float x, y, z, vy, speed, rollTime, runPhase;
        int laneTarget, lastBodyLane;
        bool grounded;
        // Таймери бонусів (секунд, що лишилися) і невразливості після удару чи польоту.
        float jetpackLeft, bootsLeft, magnetLeft, doubleLeft, invulnerableLeft;

        // Перебіг забігу.
        int lives, coinCount, best;
        float distance;
        float nextRowZ, nextSceneryZ, nextAirCoinZ, nextPickupAt;
        int airLane;
        int segmentIndex;
        float lastCoinSound;
        float shake;
        // Пауза, яку викликало зникнення гравця з кадру: знімається сама, коли він повернеться.
        bool pausedByLoss;
        bool pauseNeedsRelease;
        // Гра запущена з клавіатури: зникнення тіла з кадру не ставить її на паузу.
        bool keyboardOnly;
        bool newRecord;
        Vector3 cameraLook;

        float PlayerTop => y + (rollTime > 0f ? RollHeight : PlayerHeight);
        int Score => Mathf.FloorToInt(distance) + coinCount * 5;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;
            Time.timeScale = 1f;
            best = PlayerPrefs.GetInt(BestKey, 0);

            world = new GameObject("World").transform;
            BuildPlayer();
            ResetRun();
            SetState(State.Waiting);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // Поза тіла потрібна лише цій грі, тож трекеру щосекунди нагадуємо її шукати.
            if (now - lastPoseRequest > 1f)
            {
                lastPoseRequest = now;
                receiver.RequestPose();
            }
            body.Update(receiver, now);

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                SceneManager.LoadScene(LobbyScene);
                return;
            }

            stateTime += dt;
            switch (state)
            {
                case State.Waiting: UpdateWaiting(); break;
                case State.Countdown: UpdateCountdown(); break;
                case State.Running: UpdateRunning(dt); break;
                case State.Paused: UpdatePaused(); break;
                case State.GameOver: UpdateGameOver(); break;
            }
            if (state == State.Running || state == State.Countdown)
                AnimatePlayer(dt);
            SpinCollectables(dt);
            UpdateCamera(dt);
            UpdateHud();
        }

        void SetState(State next)
        {
            state = next;
            stateTime = 0f;
        }

        // ---------- Стани ----------

        /// Очікування: гравець стає перед камерою й стоїть рівно, поки його не відкалібрує. Enter — гра з клавіатури.
        void UpdateWaiting()
        {
            if (WantsMenu())
                return;
            if (body.IsPresent && body.IsCalibrated)
            {
                keyboardOnly = false;
                StartCountdown();
            }
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                keyboardOnly = true;
                StartCountdown();
            }
        }

        void StartCountdown()
        {
            body.ClearGestures();
            laneTarget = lastBodyLane = body.IsCalibrated ? body.Lane : 0;
            SetState(State.Countdown);
        }

        void UpdateCountdown()
        {
            // Під час відліку гравець уже може вибрати доріжку.
            ReadLane();
            x = Mathf.MoveTowards(x, laneTarget * LaneWidth, laneSwitchSpeed * Time.deltaTime);
            if (stateTime < countdownSeconds)
                return;
            body.ClearGestures();
            pauseNeedsRelease = true;
            SetState(State.Running);
        }

        void UpdateRunning(float dt)
        {
            // Пауза: обидві руки над головою, клавіша P, або гравець вийшов з кадру.
            if (Input.GetKeyDown(KeyCode.P) || (!pauseNeedsRelease && body.BothHandsUpSeconds >= pauseHoldSeconds))
            {
                Pause(false);
                return;
            }
            if (body.BothHandsUpSeconds <= 0f)
                pauseNeedsRelease = false;
            if (!keyboardOnly && !body.IsPresent)
            {
                Pause(true);
                return;
            }

            ReadLane();
            if (body.TakeJump() | Input.GetKeyDown(KeyCode.UpArrow) | Input.GetKeyDown(KeyCode.W) | Input.GetKeyDown(KeyCode.Space))
                Jump();
            if (body.TakeRoll() | Input.GetKeyDown(KeyCode.DownArrow) | Input.GetKeyDown(KeyCode.S))
                Roll();

            // Рух уперед з поступовим прискоренням.
            speed = Mathf.Min(maxSpeed, speed + acceleration * dt);
            z += speed * dt;
            distance += speed * dt;
            x = Mathf.MoveTowards(x, laneTarget * LaneWidth, laneSwitchSpeed * dt);

            UpdateVertical(dt);
            UpdatePowerTimers(dt);
            CheckObstacles();
            CollectCoins(dt);
            CollectPickups();

            SpawnAhead();
            Cleanup();
        }

        /// Доріжка: тіло задає її прямо (де стоїш — там біжиш), а клавіші зсувають на одну.
        void ReadLane()
        {
            if (body.IsCalibrated && body.Lane != lastBodyLane)
            {
                lastBodyLane = body.Lane;
                laneTarget = body.Lane;
            }
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))
                laneTarget = Mathf.Max(-1, laneTarget - 1);
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))
                laneTarget = Mathf.Min(1, laneTarget + 1);
        }

        void Pause(bool byLoss)
        {
            pausedByLoss = byLoss;
            pauseNeedsRelease = true;
            SetState(State.Paused);
        }

        /// Пауза: після виходу з кадру гра продовжується сама, щойно гравець повернеться (з відліком).
        /// Інакше — знову підняти обидві руки (спершу їх треба опустити). Одна рука вгору 3 с — меню.
        void UpdatePaused()
        {
            if (WantsMenu())
                return;
            if (body.BothHandsUpSeconds <= 0f)
                pauseNeedsRelease = false;
            bool resume = Input.GetKeyDown(KeyCode.P) || Input.GetKeyDown(KeyCode.Return);
            if (pausedByLoss)
                resume |= body.IsPresent && stateTime > 0.5f;
            else
                resume |= !pauseNeedsRelease && body.BothHandsUpSeconds >= resumeHoldSeconds;
            if (resume)
                StartCountdown();
        }

        /// Кінець забігу: обидві руки вгору (або Enter) — ще раз, одна рука вгору 3 с — меню.
        void UpdateGameOver()
        {
            if (WantsMenu())
                return;
            if (body.BothHandsUpSeconds <= 0f)
                pauseNeedsRelease = false;
            bool again = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)
                         || (!pauseNeedsRelease && stateTime > 1f && body.BothHandsUpSeconds >= resumeHoldSeconds);
            if (!again)
                return;
            ResetRun();
            keyboardOnly = !body.IsCalibrated;
            StartCountdown();
        }

        bool WantsMenu()
        {
            if (body.OneHandUpSeconds < menuHoldSeconds)
                return false;
            SceneManager.LoadScene(LobbyScene);
            return true;
        }

        void GameOver()
        {
            gameAudio.PlayWhistle();
            newRecord = Score > best;
            if (newRecord)
            {
                best = Score;
                PlayerPrefs.SetInt(BestKey, best);
                PlayerPrefs.Save();
            }
            pauseNeedsRelease = true;
            SetState(State.GameOver);
        }

        // ---------- Рух гравця ----------

        void Jump()
        {
            if (jetpackLeft > 0f || !grounded)
                return;
            vy = bootsLeft > 0f ? bootsJumpSpeed : jumpSpeed;
            grounded = false;
            rollTime = 0f;
            gameAudio.PlayMallet(8f);
        }

        void Roll()
        {
            if (jetpackLeft > 0f)
                return;
            rollTime = rollSeconds;
            // У повітрі перекид — це швидке падіння вниз.
            if (!grounded)
                vy = Mathf.Min(vy, -22f);
        }

        void UpdateVertical(float dt)
        {
            if (rollTime > 0f)
                rollTime = Mathf.Max(0f, rollTime - dt);

            if (jetpackLeft > 0f)
            {
                // Ранець плавно піднімає на висоту польоту й тримає там.
                y = Mathf.MoveTowards(y, jetpackHeight, 9f * dt);
                vy = 0f;
                grounded = false;
                return;
            }

            vy -= gravity * dt;
            y += vy * dt;
            float ground = GroundHeight();
            if (y <= ground)
            {
                y = ground;
                vy = 0f;
                grounded = true;
            }
            else
            {
                grounded = false;
            }
        }

        /// Висота опори під гравцем: земля або верх блока, на який він приземлився чи заскочив.
        float GroundHeight()
        {
            float ground = 0f;
            foreach (var o in obstacles)
            {
                if (o.Kind != ObstacleKind.Block || !OverlapsFootprint(o.Box))
                    continue;
                float top = o.Box.max.y;
                if (y >= top - StepUp && top > ground)
                    ground = top;
            }
            return ground;
        }

        bool OverlapsFootprint(Bounds box) =>
            x + PlayerHalfWidth > box.min.x && x - PlayerHalfWidth < box.max.x &&
            z + PlayerHalfDepth > box.min.z && z - PlayerHalfDepth < box.max.z;

        void CheckObstacles()
        {
            if (jetpackLeft > 0f)
                return;
            float top = PlayerTop;
            foreach (var o in obstacles)
            {
                if (o.Hit || !OverlapsFootprint(o.Box))
                    continue;
                // На блоці стоїмо згори — це не удар.
                if (o.Kind == ObstacleKind.Block && y >= o.Box.max.y - StepUp)
                    continue;
                if (top > o.Box.min.y && y < o.Box.max.y - 0.05f)
                {
                    Crash(o);
                    return;
                }
            }
        }

        void Crash(Obstacle o)
        {
            o.Hit = true;
            if (invulnerableLeft > 0f)
                return;
            lives--;
            invulnerableLeft = hitInvulnerability;
            speed = Mathf.Max(startSpeed, speed * 0.8f);
            shake = 0.5f;
            gameAudio.PlayWall(14f);
            if (lives <= 0)
                GameOver();
        }

        void UpdatePowerTimers(float dt)
        {
            if (jetpackLeft > 0f)
            {
                jetpackLeft = Mathf.Max(0f, jetpackLeft - dt);
                // Після польоту коротка невразливість, щоб не приземлитися просто в перешкоду.
                if (jetpackLeft <= 0f)
                    invulnerableLeft = Mathf.Max(invulnerableLeft, 1.5f);
            }
            bootsLeft = Mathf.Max(0f, bootsLeft - dt);
            magnetLeft = Mathf.Max(0f, magnetLeft - dt);
            doubleLeft = Mathf.Max(0f, doubleLeft - dt);
            invulnerableLeft = Mathf.Max(0f, invulnerableLeft - dt);
        }

        // ---------- Монети й бонуси ----------

        void CollectCoins(float dt)
        {
            var centre = new Vector3(x, y + 0.9f, z);
            for (int i = coins.Count - 1; i >= 0; i--)
            {
                var coin = coins[i].View;
                var p = coin.position;
                if (p.z < z - 3f || p.z > z + 40f)
                    continue;
                // Магніт притягує монети з усіх доріжок попереду.
                if (magnetLeft > 0f && p.z < z + 14f)
                {
                    p = Vector3.MoveTowards(p, centre, (speed + 18f) * dt);
                    coin.position = p;
                }
                if (Mathf.Abs(p.z - z) < 0.9f && Mathf.Abs(p.x - x) < 0.9f && Mathf.Abs(p.y - centre.y) < 1.3f)
                {
                    coinCount += doubleLeft > 0f ? 2 : 1;
                    Destroy(coin.gameObject);
                    coins.RemoveAt(i);
                    // Звук не частіше ніж раз на 60 мс, щоб ряд монет не «тріщав».
                    if (Time.unscaledTime - lastCoinSound > 0.06f)
                    {
                        lastCoinSound = Time.unscaledTime;
                        gameAudio.PlayTick();
                    }
                }
            }
        }

        void CollectPickups()
        {
            for (int i = pickups.Count - 1; i >= 0; i--)
            {
                var p = pickups[i].View.position;
                if (Mathf.Abs(p.z - z) > 1f || Mathf.Abs(p.x - x) > 1f || Mathf.Abs(p.y - (y + 0.9f)) > 1.6f)
                    continue;
                Activate(pickups[i].Kind);
                Destroy(pickups[i].View.gameObject);
                pickups.RemoveAt(i);
            }
        }

        void Activate(PowerKind kind)
        {
            gameAudio.PlayGoal();
            switch (kind)
            {
                case PowerKind.Jetpack:
                    jetpackLeft = jetpackSeconds;
                    rollTime = 0f;
                    nextAirCoinZ = z + 12f;
                    airLane = laneTarget;
                    break;
                case PowerKind.Boots: bootsLeft = bootsSeconds; break;
                case PowerKind.Magnet: magnetLeft = magnetSeconds; break;
                case PowerKind.Double: doubleLeft = doubleSeconds; break;
            }
        }

        static string PowerName(PowerKind kind) => kind switch
        {
            PowerKind.Jetpack => "Plecak odrzutowy",
            PowerKind.Boots => "Super buty",
            PowerKind.Magnet => "Magnes",
            _ => "Monety x2",
        };

        // ---------- Генерація траси ----------

        void ResetRun()
        {
            foreach (var o in obstacles)
                if (o.View != null)
                    Destroy(o.View.gameObject);
            foreach (var c in coins)
                if (c.View != null)
                    Destroy(c.View.gameObject);
            foreach (var p in pickups)
                if (p.View != null)
                    Destroy(p.View.gameObject);
            foreach (var s in scenery)
                if (s != null)
                    Destroy(s.gameObject);
            obstacles.Clear();
            coins.Clear();
            pickups.Clear();
            scenery.Clear();

            x = y = z = vy = 0f;
            rollTime = 0f;
            grounded = true;
            speed = startSpeed;
            laneTarget = lastBodyLane = 0;
            lives = startLives;
            coinCount = 0;
            distance = 0f;
            jetpackLeft = bootsLeft = magnetLeft = doubleLeft = invulnerableLeft = 0f;
            nextRowZ = 45f;
            nextSceneryZ = -SegmentLength;
            nextPickupAt = pickupEvery * 0.6f;
            segmentIndex = 0;
            shake = 0f;
            SpawnAhead();
            // Перші монети одразу перед гравцем, щоб було зрозуміло, що їх треба збирати.
            for (int i = 0; i < 8; i++)
                SpawnCoin(new Vector3(0f, 1f, 12f + i * 2.5f));
            cameraLook = new Vector3(0f, 1.4f, 7f);
            view.transform.position = new Vector3(0f, 3.3f, -6.8f);
        }

        void SpawnAhead()
        {
            const float ahead = 150f;
            while (nextSceneryZ < z + ahead)
            {
                SpawnSegment(nextSceneryZ);
                nextSceneryZ += SegmentLength;
            }
            while (nextRowZ < z + ahead)
                SpawnRow();
            // Під час польоту — доріжка монет у повітрі, що плавно змінює смугу.
            if (jetpackLeft > 0f)
            {
                float flightEnd = z + jetpackLeft * speed - 10f;
                while (nextAirCoinZ < Mathf.Min(z + 60f, flightEnd))
                {
                    if (Random.value < 0.12f)
                        airLane = Mathf.Clamp(airLane + (Random.value < 0.5f ? -1 : 1), -1, 1);
                    SpawnCoin(new Vector3(airLane * LaneWidth, jetpackHeight + 0.9f, nextAirCoinZ));
                    nextAirCoinZ += 2.5f;
                }
            }
        }

        /// Один ряд перешкод поперек трьох доріжок. Хоча б одну доріжку завжди можна пройти
        /// (вільна, або низький бар'єр — перестрибнути, або балка — перекотитися).
        void SpawnRow()
        {
            float rowZ = nextRowZ;
            float gap = Mathf.Max(14f, speed * reactionSeconds);
            var kinds = new ObstacleKind?[3];
            float roll = Random.value;
            if (roll < 0.3f)
            {
                kinds[Random.Range(0, 3)] = RandomKind(true);
            }
            else if (roll < 0.62f)
            {
                int free = Random.Range(0, 3);
                for (int l = 0; l < 3; l++)
                    if (l != free)
                        kinds[l] = RandomKind(true);
            }
            else if (roll < 0.82f)
            {
                // Усі три доріжки зайняті, але кожну можна пройти стрибком або перекидом.
                for (int l = 0; l < 3; l++)
                    kinds[l] = RandomKind(false);
            }

            float rowEnd = rowZ;
            for (int l = 0; l < 3; l++)
            {
                float laneX = (l - 1) * LaneWidth;
                if (kinds[l] == null)
                {
                    // Вільна доріжка — часто з рядом монет.
                    if (Random.value < 0.55f)
                        for (int i = 0; i < 6; i++)
                            SpawnCoin(new Vector3(laneX, 1f, rowZ - 4f + i * 2.2f));
                    continue;
                }
                float end = SpawnObstacle(kinds[l].Value, laneX, rowZ);
                rowEnd = Mathf.Max(rowEnd, end);
            }

            // Бонус — у вільній доріжці перед рядом, не частіше ніж раз на pickupEvery.
            if (distance + (rowZ - z) > nextPickupAt)
            {
                int lane = System.Array.FindIndex(kinds, k => k == null);
                if (lane >= 0)
                {
                    SpawnPickup((PowerKind)Random.Range(0, 4), new Vector3((lane - 1) * LaneWidth, 1.2f, rowZ - gap * 0.5f));
                    nextPickupAt = distance + (rowZ - z) + pickupEvery * Random.Range(0.8f, 1.3f);
                }
            }
            nextRowZ = rowEnd + gap;
        }

        static ObstacleKind RandomKind(bool allowBlock)
        {
            float r = Random.value;
            if (allowBlock && r < 0.4f)
                return ObstacleKind.Block;
            return Random.value < 0.5f ? ObstacleKind.Low : ObstacleKind.High;
        }

        /// Створює перешкоду й повертає z її кінця.
        float SpawnObstacle(ObstacleKind kind, float laneX, float rowZ)
        {
            var root = new GameObject(kind.ToString()).transform;
            root.SetParent(world, false);
            Bounds box;
            switch (kind)
            {
                case ObstacleKind.Low:
                {
                    box = new Bounds(new Vector3(laneX, LowHeight * 0.5f, rowZ), new Vector3(LaneWidth * 0.8f, LowHeight, LowDepth));
                    Box(root, box.center, box.size, lowMaterial);
                    // Світна смуга зверху, щоб бар'єр було видно здалеку.
                    Box(root, new Vector3(laneX, LowHeight + 0.04f, rowZ), new Vector3(LaneWidth * 0.82f, 0.08f, LowDepth + 0.04f), lineMaterial);
                    // Дугою над бар'єром іноді лежать монети — підказка «стрибай».
                    if (Random.value < 0.5f)
                        for (int i = -2; i <= 2; i++)
                            SpawnCoin(new Vector3(laneX, 1.3f + 1.2f * (1f - i * i / 5f), rowZ + i * 1.8f));
                    break;
                }
                case ObstacleKind.High:
                {
                    box = new Bounds(new Vector3(laneX, (BeamBottom + BeamTop) * 0.5f, rowZ),
                        new Vector3(LaneWidth * 0.85f, BeamTop - BeamBottom, 0.6f));
                    Box(root, box.center, box.size, beamMaterial);
                    // Стійки з боків доріжки — лише вигляд, у них не врізаєшся.
                    foreach (float side in new[] { -1f, 1f })
                        Box(root, new Vector3(laneX + side * LaneWidth * 0.45f, BeamTop * 0.5f, rowZ), new Vector3(0.12f, BeamTop, 0.12f), lineMaterial);
                    break;
                }
                default:
                {
                    float length = Random.Range(6f, 14f);
                    box = new Bounds(new Vector3(laneX, BlockHeight * 0.5f, rowZ + length * 0.5f),
                        new Vector3(LaneWidth * 0.9f, BlockHeight, length));
                    Box(root, box.center, box.size, blockMaterial);
                    Box(root, new Vector3(laneX, BlockHeight + 0.03f, rowZ + length * 0.5f), new Vector3(LaneWidth * 0.92f, 0.06f, length), lineMaterial);
                    // Монети на даху — нагорода тим, хто заскочить туди в супер-черевиках.
                    if (Random.value < 0.6f)
                        for (float cz = rowZ + 1.5f; cz < rowZ + length - 1f; cz += 2.2f)
                            SpawnCoin(new Vector3(laneX, BlockHeight + 1f, cz));
                    break;
                }
            }
            obstacles.Add(new Obstacle { Kind = kind, Box = box, View = root });
            return box.max.z;
        }

        void SpawnCoin(Vector3 at)
        {
            var coin = Primitive(world, PrimitiveType.Cylinder, coinMaterial);
            coin.name = "Coin";
            coin.position = at;
            coin.localScale = new Vector3(0.7f, 0.05f, 0.7f);
            coins.Add(new Coin { View = coin });
        }

        void SpawnPickup(PowerKind kind, Vector3 at)
        {
            var root = new GameObject($"Pickup {kind}").transform;
            root.SetParent(world, false);
            root.position = at;
            Material material;
            switch (kind)
            {
                case PowerKind.Jetpack:
                    material = jetpackMaterial;
                    Primitive(root, PrimitiveType.Capsule, material).localScale = new Vector3(0.45f, 0.45f, 0.45f);
                    Primitive(root, PrimitiveType.Sphere, flameMaterial).localPosition = new Vector3(0f, -0.55f, 0f);
                    break;
                case PowerKind.Boots:
                    material = bootsMaterial;
                    Primitive(root, PrimitiveType.Cube, material).localScale = new Vector3(0.45f, 0.35f, 0.8f);
                    Primitive(root, PrimitiveType.Cube, material).localScale = new Vector3(0.35f, 0.6f, 0.35f);
                    break;
                case PowerKind.Magnet:
                    material = magnetMaterial;
                    foreach (float side in new[] { -1f, 1f })
                        Primitive(root, PrimitiveType.Cube, material).localPosition = new Vector3(side * 0.3f, 0.1f, 0f);
                    foreach (var t in root.GetComponentsInChildren<Transform>())
                        if (t != root)
                            t.localScale = new Vector3(0.22f, 0.7f, 0.22f);
                    Primitive(root, PrimitiveType.Cube, material).localScale = new Vector3(0.82f, 0.22f, 0.22f);
                    root.GetChild(2).localPosition = new Vector3(0f, -0.35f, 0f);
                    break;
                default:
                    material = doubleMaterial;
                    foreach (float side in new[] { -0.2f, 0.2f })
                    {
                        var c = Primitive(root, PrimitiveType.Cylinder, coinMaterial);
                        c.localPosition = new Vector3(side, side, 0f);
                        c.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        c.localScale = new Vector3(0.7f, 0.05f, 0.7f);
                    }
                    break;
            }
            // Бонус більший за монету, щоб його було видно здалеку.
            root.localScale = Vector3.one * 1.5f;
            pickups.Add(new Pickup { Kind = kind, View = root });
        }

        /// Ділянка тунелю: підлога, світні лінії між доріжками й арка з двох кольорів ZUT.
        void SpawnSegment(float startZ)
        {
            var root = new GameObject("Segment").transform;
            root.SetParent(world, false);
            float mid = startZ + SegmentLength * 0.5f;
            Box(root, new Vector3(0f, -0.15f, mid), new Vector3(LaneWidth * 3f + 1.6f, 0.3f, SegmentLength), floorMaterial);
            foreach (float lx in new[] { -1.5f, -0.5f, 0.5f, 1.5f })
                Box(root, new Vector3(lx * LaneWidth, 0.01f, mid), new Vector3(0.06f, 0.02f, SegmentLength - 0.4f), lineMaterial);

            var arch = archMaterials[segmentIndex % 2];
            float half = LaneWidth * 1.5f + 1f;
            foreach (float side in new[] { -1f, 1f })
                Box(root, new Vector3(side * half, 2.75f, startZ), new Vector3(0.25f, 5.5f, 0.25f), arch);
            Box(root, new Vector3(0f, 5.5f, startZ), new Vector3(half * 2f + 0.25f, 0.25f, 0.25f), arch);
            segmentIndex++;
            scenery.Add(root);
        }

        void Cleanup()
        {
            float behind = z - 15f;
            for (int i = obstacles.Count - 1; i >= 0; i--)
                if (obstacles[i].Box.max.z < behind)
                {
                    Destroy(obstacles[i].View.gameObject);
                    obstacles.RemoveAt(i);
                }
            for (int i = coins.Count - 1; i >= 0; i--)
                if (coins[i].View.position.z < behind)
                {
                    Destroy(coins[i].View.gameObject);
                    coins.RemoveAt(i);
                }
            for (int i = pickups.Count - 1; i >= 0; i--)
                if (pickups[i].View.position.z < behind)
                {
                    Destroy(pickups[i].View.gameObject);
                    pickups.RemoveAt(i);
                }
            for (int i = scenery.Count - 1; i >= 0; i--)
                if (scenery[i].position.z + SegmentLength < behind)
                {
                    Destroy(scenery[i].gameObject);
                    scenery.RemoveAt(i);
                }
        }

        // ---------- Вигляд ----------

        /// Бігун зі світних примітивів: тулуб, голова, руки й ноги, що махають у такт бігу, і ранець на спині.
        void BuildPlayer()
        {
            player = new GameObject("Player").transform;
            player.SetParent(world, false);
            figure = new GameObject("Figure").transform;
            figure.SetParent(player, false);

            var torso = Primitive(figure, PrimitiveType.Capsule, playerMaterial);
            torso.localPosition = new Vector3(0f, 1.15f, 0f);
            torso.localScale = new Vector3(0.55f, 0.42f, 0.38f);
            var head = Primitive(figure, PrimitiveType.Sphere, playerGlowMaterial);
            head.localPosition = new Vector3(0f, 1.68f, 0f);
            head.localScale = Vector3.one * 0.36f;

            leftLeg = Limb(figure, new Vector3(-0.14f, 0.78f, 0f), 0.75f);
            rightLeg = Limb(figure, new Vector3(0.14f, 0.78f, 0f), 0.75f);
            leftArm = Limb(figure, new Vector3(-0.36f, 1.42f, 0f), 0.6f);
            rightArm = Limb(figure, new Vector3(0.36f, 1.42f, 0f), 0.6f);
            feet = new[]
            {
                Primitive(leftLeg, PrimitiveType.Cube, playerGlowMaterial).GetComponent<Renderer>(),
                Primitive(rightLeg, PrimitiveType.Cube, playerGlowMaterial).GetComponent<Renderer>(),
            };
            foreach (var foot in feet)
            {
                foot.transform.localPosition = new Vector3(0f, -0.72f, 0.06f);
                foot.transform.localScale = new Vector3(0.18f, 0.1f, 0.3f);
            }

            jetpackView = Primitive(figure, PrimitiveType.Cube, jetpackMaterial);
            jetpackView.localPosition = new Vector3(0f, 1.2f, -0.3f);
            jetpackView.localScale = new Vector3(0.5f, 0.6f, 0.22f);
            flame = Primitive(jetpackView, PrimitiveType.Sphere, flameMaterial);
            flame.localPosition = new Vector3(0f, -0.85f, 0f);
            flame.localScale = new Vector3(0.6f, 0.9f, 0.9f);
            jetpackView.gameObject.SetActive(false);
        }

        // Кінцівка, що обертається від плеча чи стегна: опорна точка вгорі, сам циліндр звисає вниз.
        Transform Limb(Transform parent, Vector3 pivot, float length)
        {
            var joint = new GameObject("Joint").transform;
            joint.SetParent(parent, false);
            joint.localPosition = pivot;
            var limb = Primitive(joint, PrimitiveType.Cube, playerMaterial);
            limb.localPosition = new Vector3(0f, -length * 0.5f, 0f);
            limb.localScale = new Vector3(0.15f, length, 0.15f);
            return joint;
        }

        void AnimatePlayer(float dt)
        {
            player.position = new Vector3(x, y, z);
            bool running = state == State.Running;
            runPhase += dt * (running && grounded ? speed * 0.9f : 2f);
            float swing = running && grounded && rollTime <= 0f ? Mathf.Sin(runPhase) * 40f : 0f;
            leftLeg.localRotation = Quaternion.Euler(swing, 0f, 0f);
            rightLeg.localRotation = Quaternion.Euler(-swing, 0f, 0f);
            leftArm.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, jetpackLeft > 0f ? -30f : 0f);
            rightArm.localRotation = Quaternion.Euler(swing * 0.8f, 0f, jetpackLeft > 0f ? 30f : 0f);

            // Перекид: фігура згортається й робить оберт уперед.
            if (rollTime > 0f)
            {
                float t = 1f - rollTime / rollSeconds;
                figure.localScale = new Vector3(1f, 0.5f, 1f);
                figure.localRotation = Quaternion.Euler(t * 360f, 0f, 0f);
                figure.localPosition = new Vector3(0f, 0.45f, 0f);
            }
            else
            {
                figure.localScale = Vector3.one;
                figure.localPosition = Vector3.zero;
                // У стрибку й польоті трохи нахиляємося вперед, при зміні доріжки — убік.
                float lean = Mathf.Clamp((laneTarget * LaneWidth - x) * 6f, -15f, 15f);
                figure.localRotation = Quaternion.Euler(grounded ? 0f : 12f, 0f, -lean);
            }

            jetpackView.gameObject.SetActive(jetpackLeft > 0f);
            if (jetpackLeft > 0f)
                flame.localScale = new Vector3(0.6f, 0.9f + Mathf.PerlinNoise(Time.time * 12f, 0f) * 0.8f, 0.9f);
            foreach (var foot in feet)
                foot.sharedMaterial = bootsLeft > 0f ? bootsMaterial : playerGlowMaterial;

            // Невразливість — фігура блимає.
            bool visible = invulnerableLeft <= 0f || Mathf.Repeat(Time.time * 10f, 1f) < 0.6f;
            if (figure.gameObject.activeSelf != visible)
                figure.gameObject.SetActive(visible);
        }

        void SpinCollectables(float dt)
        {
            var spin = Quaternion.Euler(90f, Time.time * 180f, 0f);
            foreach (var c in coins)
                c.View.localRotation = spin;
            var turn = Quaternion.Euler(0f, Time.time * 120f, 0f);
            float bob = Mathf.Sin(Time.time * 3f) * 0.15f;
            foreach (var p in pickups)
            {
                p.View.localRotation = turn;
                var pos = p.View.position;
                p.View.position = new Vector3(pos.x, 1.2f + bob, pos.z);
            }
        }

        /// Камера позаду й трохи вище бігуна, ледь іде за ним убік і вгору; при ударі струшується.
        void UpdateCamera(float dt)
        {
            var target = new Vector3(x * 0.6f, 3.3f + y * 0.75f, z - 6.8f);
            var look = new Vector3(x * 0.6f, 1.4f + y * 0.6f, z + 7f);
            float t = 1f - Mathf.Exp(-8f * dt);
            var position = Vector3.Lerp(view.transform.position, target, t);
            // По z камера не відстає: інакше на великій швидкості бігун «від'їжджав» би від неї.
            position.z = target.z;
            cameraLook = Vector3.Lerp(cameraLook, look, t);
            cameraLook.z = look.z;
            shake = Mathf.Max(0f, shake - dt);
            view.transform.position = position + (Vector3)(Random.insideUnitCircle * shake * 0.4f);
            view.transform.rotation = Quaternion.LookRotation(cameraLook - view.transform.position);
        }

        // ---------- Інтерфейс ----------

        void UpdateHud()
        {
            scoreText.text = $"Wynik: {Score}";
            coinsText.text = $"Monety: {coinCount}";
            bestText.text = $"Rekord: {best}";
            livesText.text = "Życia: " + new string('●', Mathf.Max(0, lives)) + new string('○', Mathf.Max(0, startLives - lives));

            var power = "";
            AddPower(ref power, PowerKind.Jetpack, jetpackLeft);
            AddPower(ref power, PowerKind.Boots, bootsLeft);
            AddPower(ref power, PowerKind.Magnet, magnetLeft);
            AddPower(ref power, PowerKind.Double, doubleLeft);
            powerText.text = power;

            int bodyLane = body.IsCalibrated && body.IsPresent ? body.Lane : laneTarget;
            for (int i = 0; i < laneCells.Length; i++)
                if (laneCells[i] != null)
                    laneCells[i].sharedMaterial = i - 1 == bodyLane ? laneActiveMaterial : laneIdleMaterial;

            string message = "", detail = "";
            switch (state)
            {
                case State.Waiting:
                    message = "Bieg";
                    if (!receiver.IsReceiving)
                        detail = TrackerLauncher.IsLaunching ? "Uruchamianie trackera…" : "Brak danych z trackera. Enter: gra klawiaturą";
                    else if (!body.IsPresent)
                        detail = "Stań przed kamerą tak, aby było widać całą sylwetkę\nEnter: gra klawiaturą";
                    else
                        detail = $"Stój prosto i nieruchomo… {Mathf.RoundToInt(body.CalibrationProgress * 100f)}%\n" +
                                 "Tu jest środek – krok w bok zmienia tor";
                    break;
                case State.Countdown:
                    message = Mathf.CeilToInt(countdownSeconds - stateTime).ToString();
                    detail = "Krok w bok: tor.  Podskok: skok.  Przysiad: przewrót";
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = pausedByLoss ? "Wróć przed kamerę, aby biec dalej"
                        : "Obie ręce w górę: wznów.  Jedna ręka w górę przez 3 s: menu";
                    break;
                case State.GameOver:
                    message = newRecord ? "Nowy rekord!" : "Koniec biegu";
                    detail = $"Wynik {Score}   Monety {coinCount}   Dystans {Mathf.FloorToInt(distance)} m\n" +
                             "Obie ręce w górę: jeszcze raz.  Jedna ręka w górę przez 3 s: menu";
                    break;
            }
            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);

            hintText.text = state == State.Running
                ? (keyboardOnly ? "Strzałki: tor, skok, przewrót.  P: pauza" : "Obie ręce w górę: pauza")
                : "";
        }

        static void AddPower(ref string text, PowerKind kind, float left)
        {
            if (left <= 0f)
                return;
            if (text.Length > 0)
                text += "   ";
            text += $"{PowerName(kind)} {Mathf.CeilToInt(left)} s";
        }

        // ---------- Допоміжне ----------

        static Transform Primitive(Transform parent, PrimitiveType type, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform Box(Transform parent, Vector3 centre, Vector3 size, Material material)
        {
            var box = Primitive(parent, PrimitiveType.Cube, material);
            box.position = centre;
            box.localScale = size;
            return box;
        }
    }
}
