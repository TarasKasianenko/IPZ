using System.Collections.Generic;
using IPZ.AirHockey;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Shooter
{
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class ShooterGame : MonoBehaviour
    {
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        const string LobbyScene = "Lobby";
        const int Players = 2;
        const int Rows = 4;
        const int Columns = 8;
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        static readonly int[] RowType = { 2, 1, 1, 0 };
        static readonly int[] TypePoints = { 100, 150, 300 };
        static readonly int[] TypeHealth = { 1, 1, 2 };

        enum State { Waiting, Countdown, Playing, WaveDone, Paused, Finished }
        enum Mode { Entering, Formation, Diving, Returning }

        class Ship
        {
            public Transform Transform;
            public float X;
            public int Lives;
            public int Score;
            public float Shield = 1f;
            public bool ShieldOn, ShieldEmpty;
            public float Charge;
            public float Beam;
            public float FireTimer;
            public float Invulnerable;
            public bool Alive => Lives > 0;
        }

        class Enemy
        {
            public Renderer Renderer;
            public int Type, Health, Row, Column;
            public Mode Mode;
            public Vector2 Position, DiveFrom;
            public float DiveTime, DiveTargetX, DiveSide, EnterDelay, Flash, ShotAt;
            public bool Alive;
        }

        struct Shot
        {
            public Renderer Renderer;
            public Vector2 Position, Velocity;
            public int Owner;
            public bool Live;
        }

        struct Particle
        {
            public Renderer Renderer;
            public Vector2 Position, Velocity;
            public float Life, Size;
        }

        [Header("Scene")]
        [SerializeField] Transform[] ships;
        [SerializeField] Renderer[] shipBodies;
        [SerializeField] Renderer[] engines;
        [SerializeField] Renderer[] shields;
        [SerializeField] Renderer[] beams;
        [SerializeField] Transform[] shieldBars;
        [SerializeField] Transform[] chargeBars;
        [SerializeField] Renderer[] chargeGlows;
        [SerializeField] Renderer[] playerShots;
        [SerializeField] Renderer[] enemyShots;
        [SerializeField] Renderer[] enemyRenderers;
        [SerializeField] Renderer[] particles;
        [SerializeField] Renderer[] starLayers;
        [SerializeField] float[] starSpeeds = { 0.02f, 0.05f };

        [Header("Materials")]
        [SerializeField] Material[] enemyMaterials;
        [SerializeField] Material flashMaterial;
        [SerializeField] Material[] playerShotMaterials;
        [SerializeField] Material[] particleMaterials;

        [Header("HUD")]
        [SerializeField] TextMesh[] scoreTexts;
        [SerializeField] TextMesh waveText;
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;

        [Header("Ships")]
        [SerializeField] float shipY = -5.3f;
        [SerializeField] float fieldHalfWidth = 11.6f;
        [SerializeField] float shipSharpness = 12f;
        [SerializeField] float keyboardSpeed = 14f;
        [SerializeField] float fireInterval = 0.2f;
        [SerializeField] float shotSpeed = 20f;
        [SerializeField] float shipRadius = 0.55f;
        [SerializeField] int startLives = 3;
        [SerializeField] float invulnerableSeconds = 2f;
        [SerializeField] float shieldDrain = 0.5f;
        [SerializeField] float shieldRegen = 0.18f;
        [SerializeField] float shieldRestart = 0.3f;
        [SerializeField] float chargePerKill = 0.1f;
        [SerializeField] float beamSeconds = 1.8f;
        [SerializeField] float beamHalfWidth = 1.1f;

        [Header("Enemies")]
        [SerializeField] float columnSpacing = 2.1f;
        [SerializeField] float rowSpacing = 1.25f;
        [SerializeField] float topRowY = 4.5f;
        [SerializeField] float enemyRadius = 0.55f;
        [SerializeField] float sway = 1.6f;
        [SerializeField] float diveSeconds = 3.4f;
        [SerializeField] float diveEvery = 3f;
        [SerializeField] float shootEvery = 1.5f;
        [SerializeField] float enemyShotSpeed = 7f;

        [Header("Flow")]
        [SerializeField] float readySeconds = 0.6f;
        [SerializeField] float menuSeconds = 3f;
        [SerializeField] float commandSeconds = 1f;
        [SerializeField] float countdownSeconds = 3f;
        [SerializeField] float waveDoneSeconds = 2f;
        [SerializeField] float lostPauseSeconds = 1.5f;
        [SerializeField] float keyboardSeconds = 2f;

        readonly Ship[] crew = new Ship[Players];
        readonly bool[] ready = new bool[Players];
        readonly bool[] wasPinching = new bool[Players];
        readonly List<Enemy> enemies = new List<Enemy>();
        Shot[] friendly;
        Shot[] hostile;
        Particle[] sparks;
        Material[] starMaterials;

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        PlayerHand[] hands;
        State state;
        int wave, lastTick, nextSpark;
        float stateTime, waveTime, diveTimer, shootTimer, lostTime, keyboardAt = float.NegativeInfinity;
        bool singlePlayer, lostPause;

        int PlayerCount => singlePlayer ? 1 : Players;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;

            singlePlayer = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2) == 1;
            hands = singlePlayer
                ? new[] { new PlayerHand(1, 0, 3, 2) }
                : new[] { new PlayerHand(1, 0), new PlayerHand(3, 2) };

            for (int p = 0; p < Players; p++)
                crew[p] = new Ship { Transform = ships[p] };
            friendly = Pool(playerShots);
            hostile = Pool(enemyShots);
            sparks = new Particle[particles.Length];
            for (int i = 0; i < particles.Length; i++)
            {
                sparks[i].Renderer = particles[i];
                particles[i].enabled = false;
            }
            foreach (var r in enemyRenderers)
            {
                enemies.Add(new Enemy { Renderer = r });
                r.enabled = false;
            }
            starMaterials = new Material[starLayers.Length];
            for (int i = 0; i < starLayers.Length; i++)
                starMaterials[i] = starLayers[i].material;

            ResetShips();
            SetState(State.Waiting);
        }

        void OnDestroy()
        {
            if (starMaterials == null)
                return;
            foreach (var material in starMaterials)
                Destroy(material);
        }

        static Shot[] Pool(Renderer[] renderers)
        {
            var pool = new Shot[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                pool[i].Renderer = renderers[i];
                renderers[i].enabled = false;
            }
            return pool;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            foreach (var hand in hands)
                hand.Update(receiver, now);
            if (Input.anyKey)
                keyboardAt = now;

            if (Input.GetKeyDown(KeyCode.Escape) || WantsMenu())
            {
                SceneManager.LoadScene(LobbyScene);
                return;
            }

            stateTime += dt;
            for (int i = 0; i < starMaterials.Length; i++)
                starMaterials[i].SetTextureOffset(BaseMap, new Vector2(0f, now * starSpeeds[Mathf.Min(i, starSpeeds.Length - 1)]));

            switch (state)
            {
                case State.Waiting: UpdateWaiting(); break;
                case State.Countdown: UpdateCountdown(dt); break;
                case State.Playing: UpdatePlaying(dt, now); break;
                case State.WaveDone: UpdateWaveDone(dt); break;
                case State.Paused: UpdatePaused(dt); break;
                case State.Finished: UpdateFinished(); break;
            }

            UpdateParticles(dt);
            Draw(now);
            UpdateView();
        }

        void SetState(State next)
        {
            state = next;
            stateTime = 0f;
            foreach (var hand in hands)
                hand.Consume();
        }

        bool WantsMenu()
        {
            if (state != State.Waiting && state != State.Paused)
                return false;
            foreach (var hand in hands)
                if (hand.HasHeld(HandGesture.Fist, menuSeconds))
                    return true;
            return false;
        }

        void ResetShips()
        {
            for (int p = 0; p < Players; p++)
            {
                var ship = crew[p];
                ship.Lives = p < PlayerCount ? startLives : 0;
                ship.Score = 0;
                ship.Shield = 1f;
                ship.ShieldOn = ship.ShieldEmpty = false;
                ship.Charge = 0f;
                ship.Beam = 0f;
                ship.Invulnerable = 0f;
                ship.X = PlayerCount == 1 ? 0f : (p == 0 ? -4f : 4f);
            }
        }

        void UpdateWaiting()
        {
            bool allReady = true;
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i].IsHolding(HandGesture.OpenPalm, readySeconds))
                    ready[i] = true;
                allReady &= ready[i];
            }
            for (int p = 0; p < PlayerCount; p++)
                SteerShip(p, Time.unscaledDeltaTime, Time.unscaledTime);
            if (allReady || Input.GetKeyDown(KeyCode.Space))
                StartGame();
        }

        void StartGame()
        {
            ResetShips();
            wave = 0;
            ClearShots();
            StartWave();
        }

        void StartWave()
        {
            wave++;
            waveTime = 0f;
            diveTimer = DiveEvery;
            shootTimer = ShootEvery;
            int index = 0;
            for (int row = 0; row < Rows; row++)
            {
                for (int column = 0; column < Columns; column++)
                {
                    if (index >= enemies.Count)
                        break;
                    var e = enemies[index++];
                    e.Row = row;
                    e.Column = column;
                    e.Type = RowType[row];
                    e.Health = TypeHealth[e.Type] + (wave >= 4 && e.Type == 1 ? 1 : 0);
                    e.Alive = true;
                    e.Mode = Mode.Entering;
                    e.EnterDelay = 0.06f * column + 0.18f * (Rows - 1 - row);
                    e.Position = Slot(row, column, 0f) + new Vector2((column < Columns / 2 ? -1f : 1f) * 6f, 9f);
                    e.Flash = 0f;
                    e.Renderer.sharedMaterial = enemyMaterials[e.Type];
                }
            }
            for (int i = index; i < enemies.Count; i++)
                enemies[i].Alive = false;
            lastTick = -1;
            SetState(State.Countdown);
        }

        float DiveEvery => Mathf.Max(1.1f, diveEvery - (wave - 1) * 0.3f);
        float ShootEvery => Mathf.Max(0.45f, shootEvery - (wave - 1) * 0.15f);
        float DiveSeconds => Mathf.Max(2f, diveSeconds - (wave - 1) * 0.2f);
        float EnemyShotSpeed => enemyShotSpeed + (wave - 1) * 0.6f;

        Vector2 Slot(int row, int column, float time)
        {
            float breathe = 1f + 0.06f * Mathf.Sin(time * 1.4f);
            float x = (column - (Columns - 1) * 0.5f) * columnSpacing * breathe + Mathf.Sin(time * 0.55f) * sway;
            return new Vector2(x, topRowY - row * rowSpacing);
        }

        void UpdateCountdown(float dt)
        {
            int tick = Mathf.CeilToInt(countdownSeconds - stateTime);
            if (tick != lastTick && tick > 0)
            {
                lastTick = tick;
                gameAudio.PlayTick();
            }
            for (int p = 0; p < PlayerCount; p++)
                SteerShip(p, dt, Time.unscaledTime);
            waveTime += dt;
            MoveEnemies(dt);
            if (stateTime >= countdownSeconds)
                SetState(State.Playing);
        }

        void UpdatePlaying(float dt, float now)
        {
            if (Input.GetKeyDown(KeyCode.P))
            {
                lostPause = false;
                SetState(State.Paused);
                return;
            }
            if (AllHandsLost(dt) && now - keyboardAt > keyboardSeconds)
            {
                lostPause = true;
                SetState(State.Paused);
                return;
            }

            waveTime += dt;
            for (int p = 0; p < PlayerCount; p++)
                UpdateShip(p, dt, now);
            MoveEnemies(dt);
            EnemyAttacks(dt);
            MoveShots(friendly, dt);
            MoveShots(hostile, dt);
            Collide();

            bool anyAlive = false;
            foreach (var ship in crew)
                anyAlive |= ship.Alive;
            if (!anyAlive)
            {
                gameAudio.PlayWhistle();
                SetState(State.Finished);
                return;
            }
            if (enemies.TrueForAll(e => !e.Alive))
            {
                gameAudio.PlayGoal();
                SetState(State.WaveDone);
            }
        }

        bool AllHandsLost(float dt)
        {
            bool anyVisible = false;
            for (int p = 0; p < PlayerCount; p++)
                if (crew[p].Alive && HandFor(p).IsPresent)
                    anyVisible = true;
            lostTime = anyVisible ? 0f : lostTime + dt;
            return lostTime >= lostPauseSeconds;
        }

        PlayerHand HandFor(int player) => hands[Mathf.Min(player, hands.Length - 1)];

        bool UsesKeyboard(int player, float now) => player == 0 && now - keyboardAt < keyboardSeconds;

        void SteerShip(int p, float dt, float now)
        {
            var ship = crew[p];
            if (UsesKeyboard(p, now))
            {
                float axis = (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1f : 0f)
                             - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? 1f : 0f);
                ship.X = Mathf.Clamp(ship.X + axis * keyboardSpeed * dt, -fieldHalfWidth, fieldHalfWidth);
                return;
            }
            var hand = HandFor(p);
            if (!hand.IsPresent)
                return;
            float u = HandArea.Normalise(hand.Palm, p, !singlePlayer && HandArea.IsSharedCamera(receiver)).x;
            float target = Mathf.Lerp(-fieldHalfWidth, fieldHalfWidth, Mathf.Clamp01(u));
            ship.X = Mathf.Lerp(ship.X, target, 1f - Mathf.Exp(-shipSharpness * dt));
        }

        void UpdateShip(int p, float dt, float now)
        {
            var ship = crew[p];
            if (!ship.Alive)
                return;
            SteerShip(p, dt, now);
            ship.Invulnerable = Mathf.Max(0f, ship.Invulnerable - dt);

            var hand = HandFor(p);
            bool keyboard = UsesKeyboard(p, now);
            bool active = keyboard || hand.IsPresent;
            bool wantsShield = keyboard ? Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S)
                : hand.IsPresent && hand.Gesture == HandGesture.Fist;
            if (ship.ShieldEmpty && ship.Shield >= shieldRestart)
                ship.ShieldEmpty = false;
            ship.ShieldOn = wantsShield && !ship.ShieldEmpty && ship.Shield > 0f;
            if (ship.ShieldOn)
            {
                ship.Shield = Mathf.Max(0f, ship.Shield - shieldDrain * dt);
                if (ship.Shield <= 0f)
                    ship.ShieldEmpty = true;
            }
            else
            {
                ship.Shield = Mathf.Min(1f, ship.Shield + shieldRegen * dt);
            }

            bool pinch = keyboard ? Input.GetKey(KeyCode.Space) || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W)
                : hand.IsPresent && hand.IsPinching && hand.Gesture != HandGesture.Fist;
            if (pinch && !wasPinching[p] && ship.Charge >= 1f && ship.Beam <= 0f)
            {
                ship.Charge = 0f;
                ship.Beam = beamSeconds;
                gameAudio.PlayGoal();
            }
            wasPinching[p] = pinch;

            if (ship.Beam > 0f)
            {
                ship.Beam -= dt;
                FireBeam(p);
            }

            ship.FireTimer -= dt;
            if (active && !ship.ShieldOn && ship.Beam <= 0f && ship.FireTimer <= 0f)
            {
                ship.FireTimer = fireInterval;
                Spawn(friendly, new Vector2(ship.X, shipY + 0.7f), new Vector2(0f, shotSpeed), p);
                gameAudio.PlayWall(1.2f);
            }
        }

        void FireBeam(int p)
        {
            float x = crew[p].X;
            foreach (var e in enemies)
            {
                if (e.Alive && Mathf.Abs(e.Position.x - x) < beamHalfWidth + enemyRadius * 0.5f && e.Position.y > shipY)
                    Hit(e, p, 99);
            }
            for (int i = 0; i < hostile.Length; i++)
            {
                if (hostile[i].Live && Mathf.Abs(hostile[i].Position.x - x) < beamHalfWidth)
                {
                    hostile[i].Live = false;
                    Burst(hostile[i].Position, 3, 3, 0.18f);
                }
            }
        }

        void MoveEnemies(float dt)
        {
            foreach (var e in enemies)
            {
                if (!e.Alive)
                    continue;
                e.Flash = Mathf.Max(0f, e.Flash - dt);
                var slot = Slot(e.Row, e.Column, waveTime);
                switch (e.Mode)
                {
                    case Mode.Entering:
                        e.EnterDelay -= dt;
                        if (e.EnterDelay > 0f)
                            break;
                        e.Position = Vector2.MoveTowards(e.Position, slot, 14f * dt);
                        e.Position = Vector2.Lerp(e.Position, slot, 1f - Mathf.Exp(-4f * dt));
                        if ((e.Position - slot).sqrMagnitude < 0.01f)
                            e.Mode = Mode.Formation;
                        break;
                    case Mode.Formation:
                        e.Position = slot;
                        break;
                    case Mode.Diving:
                        e.DiveTime += dt / DiveSeconds;
                        float t = e.DiveTime;
                        float ease = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 1.3f));
                        float loop = Mathf.Sin(Mathf.Clamp01(t * 3f) * Mathf.PI) * 1.2f;
                        e.Position = new Vector2(
                            Mathf.Lerp(e.DiveFrom.x, e.DiveTargetX, ease) + Mathf.Sin(t * Mathf.PI * 2f) * 1.8f * e.DiveSide,
                            Mathf.Lerp(e.DiveFrom.y, -9.5f, Mathf.Pow(t, 1.4f)) + loop);
                        if (t >= 1f)
                        {
                            e.Mode = Mode.Returning;
                            e.Position = new Vector2(slot.x, 9f);
                        }
                        break;
                    case Mode.Returning:
                        e.Position = Vector2.MoveTowards(e.Position, slot, 9f * dt);
                        if ((e.Position - slot).sqrMagnitude < 0.01f)
                            e.Mode = Mode.Formation;
                        break;
                }
            }
        }

        void EnemyAttacks(float dt)
        {
            diveTimer -= dt;
            if (diveTimer <= 0f)
            {
                diveTimer = DiveEvery * Random.Range(0.7f, 1.3f);
                var diver = PickDiver();
                if (diver != null)
                {
                    var target = RandomAliveShip();
                    diver.Mode = Mode.Diving;
                    diver.DiveFrom = diver.Position;
                    diver.DiveTime = 0f;
                    diver.DiveTargetX = target != null ? target.X : diver.Position.x;
                    diver.DiveSide = Random.value < 0.5f ? -1f : 1f;
                    diver.ShotAt = Random.Range(0.25f, 0.5f);
                }
            }

            shootTimer -= dt;
            if (shootTimer <= 0f)
            {
                shootTimer = ShootEvery * Random.Range(0.6f, 1.4f);
                var shooter = PickShooter();
                if (shooter != null)
                    EnemyFire(shooter, false);
            }

            foreach (var e in enemies)
            {
                if (e.Alive && e.Mode == Mode.Diving && e.ShotAt > 0f && e.DiveTime >= e.ShotAt)
                {
                    e.ShotAt = e.DiveTime < 0.5f && wave >= 3 ? e.DiveTime + 0.2f : -1f;
                    EnemyFire(e, true);
                }
            }
        }

        Enemy PickDiver()
        {
            var candidates = enemies.FindAll(e => e.Alive && e.Mode == Mode.Formation);
            return candidates.Count == 0 ? null : candidates[Random.Range(0, candidates.Count)];
        }

        Enemy PickShooter()
        {
            Enemy best = null;
            int column = Random.Range(0, Columns);
            for (int attempt = 0; attempt < Columns && best == null; attempt++)
            {
                int c = (column + attempt) % Columns;
                foreach (var e in enemies)
                    if (e.Alive && e.Column == c && e.Mode == Mode.Formation && (best == null || e.Row > best.Row))
                        best = e;
            }
            return best;
        }

        Ship RandomAliveShip()
        {
            var alive = new List<Ship>();
            foreach (var ship in crew)
                if (ship.Alive)
                    alive.Add(ship);
            return alive.Count == 0 ? null : alive[Random.Range(0, alive.Count)];
        }

        void EnemyFire(Enemy e, bool aimed)
        {
            var direction = Vector2.down;
            var target = RandomAliveShip();
            if (aimed && target != null)
                direction = (new Vector2(target.X, shipY) - e.Position).normalized;
            if (direction.y > -0.4f)
                direction = new Vector2(direction.x, -0.4f).normalized;
            Spawn(hostile, e.Position + Vector2.down * 0.4f, direction * EnemyShotSpeed, -1);
        }

        void Spawn(Shot[] pool, Vector2 position, Vector2 velocity, int owner)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (pool[i].Live)
                    continue;
                pool[i].Live = true;
                pool[i].Position = position;
                pool[i].Velocity = velocity;
                pool[i].Owner = owner;
                if (owner >= 0 && playerShotMaterials.Length > owner)
                    pool[i].Renderer.sharedMaterial = playerShotMaterials[owner];
                return;
            }
        }

        static void MoveShots(Shot[] pool, float dt)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                if (!pool[i].Live)
                    continue;
                pool[i].Position += pool[i].Velocity * dt;
                if (Mathf.Abs(pool[i].Position.y) > 9f || Mathf.Abs(pool[i].Position.x) > 15f)
                    pool[i].Live = false;
            }
        }

        void ClearShots()
        {
            for (int i = 0; i < friendly.Length; i++)
                friendly[i].Live = false;
            for (int i = 0; i < hostile.Length; i++)
                hostile[i].Live = false;
        }

        void Collide()
        {
            for (int i = 0; i < friendly.Length; i++)
            {
                if (!friendly[i].Live)
                    continue;
                foreach (var e in enemies)
                {
                    if (!e.Alive || (e.Position - friendly[i].Position).sqrMagnitude > enemyRadius * enemyRadius)
                        continue;
                    friendly[i].Live = false;
                    Hit(e, friendly[i].Owner, 1);
                    break;
                }
            }

            for (int p = 0; p < Players; p++)
            {
                var ship = crew[p];
                if (!ship.Alive)
                    continue;
                var at = new Vector2(ship.X, shipY);
                float reach = ship.ShieldOn ? shipRadius * 1.9f : shipRadius;
                for (int i = 0; i < hostile.Length; i++)
                {
                    if (!hostile[i].Live || (hostile[i].Position - at).sqrMagnitude > reach * reach)
                        continue;
                    hostile[i].Live = false;
                    if (ship.ShieldOn)
                        Burst(hostile[i].Position, 1, 5, 0.2f);
                    else
                        Damage(p);
                }
                foreach (var e in enemies)
                {
                    if (!e.Alive || e.Mode != Mode.Diving || (e.Position - at).sqrMagnitude > (reach + enemyRadius) * (reach + enemyRadius))
                        continue;
                    Hit(e, p, 99);
                    if (!ship.ShieldOn)
                        Damage(p);
                }
            }
        }

        void Hit(Enemy e, int player, int damage)
        {
            e.Health -= damage;
            e.Flash = 0.08f;
            if (e.Health > 0)
            {
                gameAudio.PlayWall(4f);
                return;
            }
            e.Alive = false;
            int points = TypePoints[e.Type] * (e.Mode == Mode.Diving ? 2 : 1);
            if (player >= 0 && player < Players)
            {
                crew[player].Score += points;
                if (crew[player].Beam <= 0f)
                    crew[player].Charge = Mathf.Min(1f, crew[player].Charge + chargePerKill);
            }
            Burst(e.Position, 2 + Mathf.Min(e.Type, 1), 16, 0.32f);
            gameAudio.PlayMallet(10f);
        }

        void Damage(int p)
        {
            var ship = crew[p];
            if (ship.Invulnerable > 0f || ship.ShieldOn)
                return;
            ship.Lives--;
            ship.Invulnerable = invulnerableSeconds;
            Burst(new Vector2(ship.X, shipY), p, ship.Alive ? 14 : 34, ship.Alive ? 0.3f : 0.45f);
            gameAudio.PlayWhistle();
        }

        void Burst(Vector2 at, int colour, int count, float size)
        {
            for (int i = 0; i < count && sparks.Length > 0; i++)
            {
                ref var s = ref sparks[nextSpark];
                nextSpark = (nextSpark + 1) % sparks.Length;
                float angle = Random.Range(0f, Mathf.PI * 2f);
                s.Position = at;
                s.Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(2f, 9f);
                s.Life = Random.Range(0.5f, 1f);
                s.Size = size * Random.Range(0.5f, 1.2f);
                s.Renderer.sharedMaterial = particleMaterials[Mathf.Clamp(colour, 0, particleMaterials.Length - 1)];
                s.Renderer.enabled = true;
            }
        }

        void UpdateParticles(float dt)
        {
            for (int i = 0; i < sparks.Length; i++)
            {
                ref var s = ref sparks[i];
                if (!s.Renderer.enabled)
                    continue;
                s.Life -= dt * 1.4f;
                if (s.Life <= 0f)
                {
                    s.Renderer.enabled = false;
                    continue;
                }
                s.Velocity *= Mathf.Exp(-2.5f * dt);
                s.Position += s.Velocity * dt;
                var t = s.Renderer.transform;
                t.localPosition = new Vector3(s.Position.x, s.Position.y, -0.4f);
                t.localScale = Vector3.one * s.Size * s.Life;
            }
        }

        void UpdateWaveDone(float dt)
        {
            for (int p = 0; p < PlayerCount; p++)
                if (crew[p].Alive)
                    SteerShip(p, dt, Time.unscaledTime);
            MoveShots(friendly, dt);
            MoveShots(hostile, dt);
            if (stateTime < waveDoneSeconds)
                return;
            ClearShots();
            for (int p = 0; p < PlayerCount; p++)
                if (!crew[p].Alive && wave % 2 == 0)
                {
                    crew[p].Lives = 1;
                    crew[p].Invulnerable = invulnerableSeconds;
                }
            StartWave();
        }

        void UpdatePaused(float dt)
        {
            if (lostPause)
            {
                bool back = true;
                for (int p = 0; p < PlayerCount; p++)
                    if (crew[p].Alive && !HandFor(p).IsPresent)
                        back = false;
                if (back && stateTime > 0.5f)
                {
                    lostTime = 0f;
                    SetState(State.Playing);
                    return;
                }
            }
            bool resume = Input.GetKeyDown(KeyCode.P);
            foreach (var hand in hands)
                resume |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            if (resume)
            {
                lostTime = 0f;
                keyboardAt = Time.unscaledTime;
                SetState(State.Playing);
            }
        }

        void UpdateFinished()
        {
            bool again = Input.GetKeyDown(KeyCode.Space);
            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.Fist, commandSeconds) && stateTime > 1.5f)
                {
                    SceneManager.LoadScene(LobbyScene);
                    return;
                }
                again |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            }
            if (again && stateTime > 1f)
                StartGame();
        }

        void Draw(float now)
        {
            for (int p = 0; p < Players; p++)
            {
                var ship = crew[p];
                bool visible = ship.Invulnerable <= 0f || Mathf.Repeat(now * 10f, 1f) > 0.35f;
                ships[p].gameObject.SetActive(ship.Alive);
                ships[p].localPosition = new Vector3(ship.X, shipY, -0.2f);
                shipBodies[p].enabled = visible;
                engines[p].enabled = visible;
                engines[p].transform.localScale = new Vector3(0.45f, 0.7f + 0.25f * Mathf.Sin(now * 40f + p), 1f);

                shields[p].enabled = ship.Alive && ship.ShieldOn;
                if (shields[p].enabled)
                    shields[p].transform.localScale = Vector3.one * (2.3f + 0.08f * Mathf.Sin(now * 18f));
                beams[p].enabled = ship.Alive && ship.Beam > 0f;
                if (beams[p].enabled)
                {
                    float width = beamHalfWidth * 2f * Mathf.Clamp01(ship.Beam / 0.25f) * (0.9f + 0.1f * Mathf.Sin(now * 50f));
                    beams[p].transform.localScale = new Vector3(width, 16f, 1f);
                }
                Bar(shieldBars[p], ship.Shield);
                Bar(chargeBars[p], ship.Charge);
                chargeGlows[p].enabled = ship.Alive && ship.Charge >= 1f && ship.Beam <= 0f;
            }

            foreach (var e in enemies)
            {
                e.Renderer.enabled = e.Alive && (e.Mode != Mode.Entering || e.EnterDelay <= 0f);
                if (!e.Renderer.enabled)
                    continue;
                e.Renderer.sharedMaterial = e.Flash > 0f ? flashMaterial : enemyMaterials[e.Type];
                var t = e.Renderer.transform;
                t.localPosition = new Vector3(e.Position.x, e.Position.y, 0f);
                float tilt = e.Mode == Mode.Diving ? Mathf.Cos(e.DiveTime * Mathf.PI * 2f) * 25f * e.DiveSide : Mathf.Sin(now * 3f + e.Column) * 4f;
                t.localRotation = Quaternion.Euler(0f, 0f, tilt);
                float flap = 1f + 0.06f * Mathf.Sin(now * 8f + e.Column + e.Row);
                t.localScale = new Vector3(1.35f * flap, 1.35f, 1f);
            }

            DrawShots(friendly, -0.1f);
            DrawShots(hostile, -0.1f);
        }

        static void Bar(Transform fill, float amount)
        {
            float width = 1.3f * Mathf.Clamp01(amount);
            fill.localScale = new Vector3(Mathf.Max(width, 0.001f), fill.localScale.y, 1f);
            fill.localPosition = new Vector3(-0.65f + width * 0.5f, fill.localPosition.y, fill.localPosition.z);
        }

        static void DrawShots(Shot[] pool, float z)
        {
            for (int i = 0; i < pool.Length; i++)
            {
                var r = pool[i].Renderer;
                r.enabled = pool[i].Live;
                if (!pool[i].Live)
                    continue;
                r.transform.localPosition = new Vector3(pool[i].Position.x, pool[i].Position.y, z);
                var v = pool[i].Velocity;
                r.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg - 90f);
            }
        }

        string Name(int p) => singlePlayer ? "Wynik" : $"Gracz {p + 1}";

        void UpdateView()
        {
            for (int p = 0; p < Players; p++)
            {
                scoreTexts[p].gameObject.SetActive(p < PlayerCount);
                var ship = crew[p];
                scoreTexts[p].text = $"{Name(p)}: {ship.Score}\n{(ship.Alive ? $"Życia: {ship.Lives}" : "Zestrzelony")}";
            }
            waveText.text = wave > 0 ? $"Fala {wave}" : "";

            string message = "", detail = "", hint = "";
            switch (state)
            {
                case State.Waiting:
                    message = hands.Length == 1 ? "Pokaż otwartą dłoń" : "Pokażcie otwarte dłonie";
                    detail = receiver.IsReceiving ? ReadinessText() + "\nTrzymaj pięść: menu"
                        : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                        : "Brak danych z trackera. Spacja: gra klawiaturą";
                    break;
                case State.Countdown:
                    message = Mathf.CeilToInt(countdownSeconds - stateTime).ToString();
                    detail = $"Fala {wave}: dłoń w bok steruje statkiem, strzały są automatyczne";
                    break;
                case State.Playing:
                    hint = PlayingHint();
                    break;
                case State.WaveDone:
                    message = $"Fala {wave} pokonana!";
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = lostPause ? "Pokażcie dłonie, aby grać dalej. Trzymaj pięść: menu" : "Kciuk w górę: wznów. Trzymaj pięść: menu";
                    break;
                case State.Finished:
                    message = "Koniec gry";
                    detail = (singlePlayer ? $"Wynik: {crew[0].Score}   Fala: {wave}" : $"Gracz 1: {crew[0].Score}   Gracz 2: {crew[1].Score}   Fala: {wave}")
                             + "\nKciuk w górę: jeszcze raz. Pięść: menu";
                    break;
            }
            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);
            hintText.text = hint;
        }

        string PlayingHint()
        {
            for (int p = 0; p < PlayerCount; p++)
                if (crew[p].Alive && crew[p].Charge >= 1f && crew[p].Beam <= 0f)
                    return $"{(singlePlayer ? "Super atak gotowy" : $"Gracz {p + 1}: super atak gotowy")}: szczypnięcie (kciuk + palec wskazujący)";
            return "Pięść: tarcza   ·   Szczypnięcie: super atak (gdy pasek pełny)";
        }

        string ReadinessText()
        {
            var text = "";
            for (int i = 0; i < hands.Length; i++)
            {
                if (i > 0)
                    text += "\n";
                string who = singlePlayer ? "Gracz" : $"Gracz {i + 1}";
                text += $"{who}: {(ready[i] ? "gotowy" : hands[i].IsPresent ? "otwórz dłoń" : "nie widać dłoni")}";
            }
            return text;
        }
    }
}
