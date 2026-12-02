using System.Collections.Generic;
using IPZ.AirHockey;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Slingshot
{
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class SlingshotGame : MonoBehaviour
    {
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        const string LobbyScene = "Lobby";
        const int Players = 2;
        const int TargetPoints = 100;
        const int BlockPoints = 10;
        const int ShotBonus = 50;

        enum State { Waiting, Aiming, Flying, Settling, LevelDone, Paused, Finished }

        struct Debris
        {
            public Transform Transform;
            public Vector2 Velocity;
            public float Spin;
            public float Life;
            public float Size;
        }

        [Header("Scene")]
        [SerializeField] Camera view;
        [SerializeField] Vector2 rest = new Vector2(-9f, -2.3f);
        [SerializeField] Vector2 forkBack = new Vector2(-9.38f, -2.05f);
        [SerializeField] Vector2 forkFront = new Vector2(-8.62f, -2.05f);
        [SerializeField] Transform bandBack;
        [SerializeField] Transform bandFront;
        [SerializeField] Renderer[] cursors;
        [SerializeField] Renderer[] dots;
        [SerializeField] Material[] dotMaterials;
        [SerializeField] Renderer[] debris;
        [SerializeField] TextMesh[] popups;

        [Header("Materials")]
        [SerializeField] Material[] longMaterials;
        [SerializeField] Material[] squareMaterials;
        [SerializeField] Material[] projectileMaterials;

        [Header("HUD")]
        [SerializeField] TextMesh[] scoreTexts;
        [SerializeField] TextMesh levelText;
        [SerializeField] TextMesh turnText;
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;

        [Header("Aiming")]
        [SerializeField] Rect reach = new Rect(-14f, -6.4f, 13f, 10f);
        [SerializeField] float cursorSharpness = 14f;
        [SerializeField] float grabRadius = 2f;
        [SerializeField] float maxPull = 2.6f;
        [SerializeField] float minPull = 0.6f;
        [SerializeField] float maxSpeed = 18f;
        [SerializeField] float releaseSeconds = 0.08f;
        [SerializeField] float releaseLookBack = 0.1f;
        [SerializeField] float gravity = 15f;
        [SerializeField] float dotStep = 0.1f;
        [SerializeField] float mouseOverrideSeconds = 2f;

        [Header("Physics")]
        [SerializeField] float projectileRadius = 0.42f;
        [SerializeField] float projectileDensity = 9f;
        [SerializeField] float woodBreak = 7.5f;
        [SerializeField] float glassBreak = 4f;
        [SerializeField] float targetBreak = 3.2f;
        [SerializeField] float killY = -9f;
        [SerializeField] float killX = 17f;

        [Header("Flow")]
        [SerializeField] float readySeconds = 0.6f;
        [SerializeField] float commandSeconds = 1f;
        [SerializeField] float menuSeconds = 3f;
        [SerializeField] float maxFlightSeconds = 7f;
        [SerializeField] float restSpeed = 0.35f;
        [SerializeField] float restSeconds = 0.8f;
        [SerializeField] float maxSettleSeconds = 3f;
        [SerializeField] float levelDoneSeconds = 2.2f;

        readonly int[] score = new int[Players];
        readonly int[] shotsLeft = new int[Players];
        readonly bool[] ready = new bool[Players];
        readonly List<SlingshotBody> bodies = new List<SlingshotBody>();
        readonly List<(float time, Vector2 pull)> pullHistory = new List<(float, Vector2)>();
        readonly Debris[] debrisState = new Debris[64];
        readonly float[] popupLife = new float[16];

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        PlayerHand[] hands;
        PhysicsMaterial2D surface;
        Transform levelRoot;
        Rigidbody2D projectile;
        Vector2 previousGravity;
        Vector2 cursor, grabOffset, pull;
        State state, pausedFrom;
        int level, turn, targetsLeft, nextDebris, nextPopup, lastShooter = -1;
        float stateTime, restTime, releaseTimer, lostTimer, mouseAt = float.NegativeInfinity;
        Vector3 lastMouse;
        bool singlePlayer, cursorPlaced, cursorVisible, pinching, holding, levelCleared;

        public bool CanBreak => state == State.Flying || state == State.Settling;
        public int Shooter => lastShooter;
        public int LevelCount => SlingshotLevels.Count;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;
            previousGravity = Physics2D.gravity;
            Physics2D.gravity = new Vector2(0f, -gravity);
            Time.timeScale = 1f;

            singlePlayer = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2) == 1;
            hands = singlePlayer
                ? new[] { new PlayerHand(1, 0, 3, 2) }
                : new[] { new PlayerHand(1, 0), new PlayerHand(3, 2) };
            lastMouse = Input.mousePosition;

            for (int i = 0; i < debris.Length && i < debrisState.Length; i++)
            {
                debrisState[i].Transform = debris[i].transform;
                debris[i].enabled = false;
            }
            foreach (var popup in popups)
                popup.gameObject.SetActive(false);
            foreach (var dot in dots)
                dot.enabled = false;

            BuildLevel(0);
            SetState(State.Waiting);
        }

        void OnDestroy()
        {
            Physics2D.gravity = previousGravity;
            Time.timeScale = 1f;
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            foreach (var hand in hands)
                hand.Update(receiver, now);

            if (Input.mousePosition != lastMouse || Input.GetMouseButton(0))
            {
                lastMouse = Input.mousePosition;
                mouseAt = now;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || WantsMenu())
            {
                SceneManager.LoadScene(LobbyScene);
                return;
            }

            stateTime += dt;
            ReadCursor(now, dt);
            switch (state)
            {
                case State.Waiting: UpdateWaiting(); break;
                case State.Aiming: UpdateAiming(now, dt); break;
                case State.Flying: UpdateFlying(); break;
                case State.Settling: UpdateSettling(); break;
                case State.LevelDone: UpdateLevelDone(); break;
                case State.Paused: UpdatePaused(); break;
                case State.Finished: UpdateFinished(); break;
            }

            KillStrays();
            UpdateSling();
            UpdateEffects(dt);
            UpdateView();
        }

        bool IsSharedSplit => !singlePlayer && HandArea.IsSharedCamera(receiver);

        PlayerHand HandOf(int player) => hands[Mathf.Min(player, hands.Length - 1)];

        void ReadCursor(float now, float dt)
        {
            cursorVisible = false;
            pinching = false;
            Vector2 target;
            bool immediate = false;
            if (now - mouseAt < mouseOverrideSeconds && HandArea.TryMouseWorld(view, out var mouse))
            {
                target = mouse;
                pinching = Input.GetMouseButton(0);
                immediate = true;
            }
            else
            {
                var hand = HandOf(turn);
                if (!hand.IsPresent)
                    return;
                target = HandArea.ToWorld(hand.PinchPoint, turn, IsSharedSplit, reach);
                pinching = hand.IsPinching;
            }

            cursor = cursorPlaced && !immediate ? Vector2.Lerp(cursor, target, 1f - Mathf.Exp(-cursorSharpness * dt)) : target;
            cursorPlaced = true;
            cursorVisible = true;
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

        public void BuildLevel(int index)
        {
            level = index;
            levelCleared = false;
            surface ??= new PhysicsMaterial2D("Surface") { friction = 0.8f, bounciness = 0.05f };
            bodies.Clear();
            if (levelRoot != null)
                Remove(levelRoot.gameObject);
            levelRoot = new GameObject("Level").transform;
            levelRoot.SetParent(transform.parent, false);

            targetsLeft = 0;
            foreach (var piece in SlingshotLevels.Build(index))
            {
                var body = MakePiece(piece);
                bodies.Add(body);
                if (piece.Kind == PieceKind.Target)
                    targetsLeft++;
            }
            foreach (var body in bodies)
                body.Body.Sleep();

            int shots = singlePlayer ? 4 : 3;
            for (int p = 0; p < Players; p++)
                shotsLeft[p] = !singlePlayer || p == 0 ? shots : 0;
            turn = 0;
            SpawnProjectile();
        }

        SlingshotBody MakePiece(Piece piece)
        {
            bool round = piece.Kind == PieceKind.Target;
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = piece.Kind.ToString();
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(levelRoot, false);
            go.transform.localPosition = new Vector3(piece.Centre.x, piece.Centre.y, round ? -0.05f : 0f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, piece.Angle);
            go.transform.localScale = new Vector3(piece.Size.x, piece.Size.y, 1f);
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = MaterialFor(piece);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Collider2D collider;
            if (round)
                collider = go.AddComponent<CircleCollider2D>();
            else
                collider = go.AddComponent<BoxCollider2D>();
            collider.sharedMaterial = surface;
            collider.density = piece.Kind switch
            {
                PieceKind.Stone => 3f,
                PieceKind.Glass => 0.8f,
                PieceKind.Target => 0.7f,
                _ => 1f,
            };

            var rigidbody = go.AddComponent<Rigidbody2D>();
            rigidbody.useAutoMass = true;
            rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
            rigidbody.angularDamping = 0.4f;

            var body = go.AddComponent<SlingshotBody>();
            body.Init(this, piece.Kind, piece.Kind switch
            {
                PieceKind.Wood => woodBreak,
                PieceKind.Glass => glassBreak,
                PieceKind.Target => targetBreak,
                _ => float.PositiveInfinity,
            });
            return body;
        }

        Material MaterialFor(Piece piece)
        {
            bool square = piece.Size.x < piece.Size.y * 2f;
            return (square ? squareMaterials : longMaterials)[(int)piece.Kind];
        }

        void SpawnProjectile()
        {
            if (projectile != null)
                Remove(projectile.gameObject);
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Projectile";
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(levelRoot, false);
            go.transform.localPosition = new Vector3(rest.x, rest.y, -0.2f);
            go.transform.localScale = Vector3.one * projectileRadius * 2f;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = projectileMaterials[turn];
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var collider = go.AddComponent<CircleCollider2D>();
            collider.sharedMaterial = surface;
            collider.density = projectileDensity;
            projectile = go.AddComponent<Rigidbody2D>();
            projectile.useAutoMass = true;
            projectile.bodyType = RigidbodyType2D.Kinematic;
            projectile.interpolation = RigidbodyInterpolation2D.Interpolate;
            projectile.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            projectile.angularDamping = 1.5f;
            holding = false;
            pull = Vector2.zero;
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
            if (allReady || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
                StartGame();
        }

        void StartGame()
        {
            System.Array.Clear(score, 0, score.Length);
            BuildLevel(0);
            SetState(State.Aiming);
        }

        void UpdateAiming(float now, float dt)
        {
            if (!holding && (Input.GetKeyDown(KeyCode.P) || HandOf(turn).IsHolding(HandGesture.Fist, commandSeconds)))
            {
                Pause();
                return;
            }

            if (!holding)
            {
                if (cursorVisible && pinching && (cursor - rest).magnitude < grabRadius)
                {
                    holding = true;
                    grabOffset = cursor - rest;
                    releaseTimer = lostTimer = 0f;
                    pullHistory.Clear();
                    gameAudio.PlayTick();
                }
                return;
            }

            if (cursorVisible)
            {
                lostTimer = 0f;
                pull = Vector2.ClampMagnitude(cursor - grabOffset - rest, maxPull);
                if (pull.y > 0.6f)
                    pull.y = 0.6f + (pull.y - 0.6f) * 0.3f;
                pullHistory.Add((now, pull));
                while (pullHistory.Count > 0 && now - pullHistory[0].time > 0.5f)
                    pullHistory.RemoveAt(0);
            }
            else
            {
                lostTimer += dt;
            }

            releaseTimer = cursorVisible && pinching ? 0f : releaseTimer + dt;
            if (lostTimer > 0.6f)
            {
                holding = false;
                pull = Vector2.zero;
                return;
            }
            if (releaseTimer < releaseSeconds)
                return;

            var shot = PullBefore(now - releaseSeconds - releaseLookBack);
            holding = false;
            if (shot.magnitude < minPull)
            {
                pull = Vector2.zero;
                return;
            }
            Launch(shot);
        }

        Vector2 PullBefore(float time)
        {
            var result = pull;
            for (int i = pullHistory.Count - 1; i >= 0; i--)
            {
                result = pullHistory[i].pull;
                if (pullHistory[i].time <= time)
                    break;
            }
            return result;
        }

        Vector2 LaunchVelocity(Vector2 stretch) => -stretch / maxPull * maxSpeed;

        void Launch(Vector2 stretch)
        {
            pull = Vector2.zero;
            lastShooter = turn;
            shotsLeft[turn]--;
            projectile.transform.localPosition = new Vector3(rest.x + stretch.x, rest.y + stretch.y, -0.2f);
            projectile.position = rest + stretch;
            projectile.bodyType = RigidbodyType2D.Dynamic;
            projectile.linearVelocity = LaunchVelocity(stretch);
            projectile.angularVelocity = -projectile.linearVelocity.x * 40f;
            restTime = 0f;
            gameAudio.PlayMallet(14f);
            SetState(State.Flying);
        }

        void UpdateFlying()
        {
            bool gone = projectile == null || !projectile.gameObject.activeSelf;
            if (!gone)
            {
                var p = projectile.position;
                gone = p.y < killY || Mathf.Abs(p.x) > killX;
                restTime = projectile.linearVelocity.magnitude < restSpeed ? restTime + Time.unscaledDeltaTime : 0f;
            }
            if (gone || restTime >= restSeconds || stateTime >= maxFlightSeconds)
                SetState(State.Settling);
        }

        void UpdateSettling()
        {
            bool moving = false;
            foreach (var body in bodies)
                if (!body.Broken && body.Body.IsAwake() && body.Body.linearVelocity.magnitude > 0.15f)
                    moving = true;
            if ((moving && stateTime < maxSettleSeconds) || stateTime < 0.5f)
                return;
            EndTurn();
        }

        void EndTurn()
        {
            if (targetsLeft == 0)
            {
                levelCleared = true;
                if (singlePlayer)
                    score[0] += shotsLeft[0] * ShotBonus;
                gameAudio.PlayGoal();
                SetState(State.LevelDone);
                return;
            }

            int next = -1;
            for (int step = 1; step <= Players; step++)
            {
                int candidate = (turn + step) % Players;
                if (shotsLeft[candidate] > 0)
                {
                    next = candidate;
                    break;
                }
            }
            if (next < 0)
            {
                gameAudio.PlayWhistle();
                SetState(State.LevelDone);
                return;
            }
            turn = next;
            cursorPlaced = false;
            SpawnProjectile();
            SetState(State.Aiming);
        }

        void UpdateLevelDone()
        {
            if (stateTime < levelDoneSeconds)
                return;
            if (singlePlayer && !levelCleared)
            {
                BuildLevel(level);
                SetState(State.Aiming);
                return;
            }
            if (level + 1 >= LevelCount)
            {
                SetState(State.Finished);
                return;
            }
            BuildLevel(level + 1);
            SetState(State.Aiming);
        }

        void Pause()
        {
            pausedFrom = state;
            Time.timeScale = 0f;
            SetState(State.Paused);
        }

        void UpdatePaused()
        {
            bool resume = Input.GetKeyDown(KeyCode.P);
            foreach (var hand in hands)
                resume |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            if (!resume)
                return;
            Time.timeScale = 1f;
            SetState(pausedFrom);
        }

        void UpdateFinished()
        {
            bool again = Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                {
                    SceneManager.LoadScene(LobbyScene);
                    return;
                }
                again |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            }
            if (again)
                StartGame();
        }

        public void OnBroken(SlingshotBody body)
        {
            int points = body.Kind == PieceKind.Target ? TargetPoints : BlockPoints;
            if (body.BrokenBy >= 0)
                score[body.BrokenBy] += points;
            if (body.Kind == PieceKind.Target)
            {
                targetsLeft--;
                gameAudio.PlayGoal();
            }
            else
            {
                gameAudio.PlayWall(10f);
            }
            var renderer = body.GetComponent<Renderer>();
            Burst(body.transform.position, renderer.sharedMaterial, body.Kind == PieceKind.Target ? 10 : 6, body.transform.localScale);
            Popup(body.transform.position, $"+{points}");
            foreach (var other in bodies)
                if (!other.Broken)
                    other.Body.WakeUp();
        }

        void KillStrays()
        {
            foreach (var body in bodies)
            {
                if (body.Broken)
                    continue;
                var p = body.Body.position;
                if (p.y < killY || Mathf.Abs(p.x) > killX)
                    body.Break();
            }
        }

        void Burst(Vector3 at, Material material, int count, Vector3 scale)
        {
            float size = Mathf.Clamp(Mathf.Min(scale.x, scale.y), 0.2f, 0.5f);
            for (int i = 0; i < count && debris.Length > 0; i++)
            {
                int slot = nextDebris;
                nextDebris = (nextDebris + 1) % debris.Length;
                var angle = Random.Range(0f, Mathf.PI * 2f);
                debrisState[slot].Velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.6f + 0.8f) * Random.Range(3f, 7f);
                debrisState[slot].Spin = Random.Range(-540f, 540f);
                debrisState[slot].Life = 1f;
                debrisState[slot].Size = size * Random.Range(0.5f, 1f);
                var t = debrisState[slot].Transform;
                t.position = new Vector3(at.x + Random.Range(-0.3f, 0.3f), at.y + Random.Range(-0.3f, 0.3f), -0.3f);
                debris[slot].sharedMaterial = material;
                debris[slot].enabled = true;
            }
        }

        void Popup(Vector3 at, string text)
        {
            if (popups.Length == 0)
                return;
            int slot = nextPopup;
            nextPopup = (nextPopup + 1) % popups.Length;
            var popup = popups[slot];
            popup.text = text;
            popup.color = ZutColors.Light(ZutColors.Player(Mathf.Max(lastShooter, 0)));
            popup.transform.position = new Vector3(at.x, at.y + 0.4f, -1f);
            popup.gameObject.SetActive(true);
            popupLife[slot] = 1f;
        }

        void UpdateEffects(float dt)
        {
            for (int i = 0; i < debris.Length && i < debrisState.Length; i++)
            {
                if (!debris[i].enabled)
                    continue;
                ref var d = ref debrisState[i];
                d.Life -= dt / 0.9f;
                if (d.Life <= 0f)
                {
                    debris[i].enabled = false;
                    continue;
                }
                d.Velocity.y -= gravity * dt;
                d.Transform.position += (Vector3)(d.Velocity * dt);
                d.Transform.Rotate(0f, 0f, d.Spin * dt);
                d.Transform.localScale = Vector3.one * d.Size * Mathf.Clamp01(d.Life * 1.5f);
            }
            for (int i = 0; i < popups.Length && i < popupLife.Length; i++)
            {
                if (!popups[i].gameObject.activeSelf)
                    continue;
                popupLife[i] -= dt / 1.1f;
                if (popupLife[i] <= 0f)
                {
                    popups[i].gameObject.SetActive(false);
                    continue;
                }
                popups[i].transform.position += Vector3.up * dt * 1.2f;
                var c = popups[i].color;
                c.a = Mathf.Clamp01(popupLife[i] * 2f);
                popups[i].color = c;
            }
        }

        void UpdateSling()
        {
            bool aiming = state == State.Aiming;
            if (projectile != null && aiming)
            {
                var at = rest + pull;
                projectile.transform.localPosition = new Vector3(at.x, at.y, -0.2f);
                projectile.position = at;
            }

            Vector2 pouch = aiming && projectile != null ? (Vector2)projectile.transform.localPosition : (forkBack + forkFront) * 0.5f;
            if (aiming)
                pouch -= pull.normalized * projectileRadius * 0.8f;
            Band(bandBack, forkBack, pouch, 0.1f);
            Band(bandFront, forkFront, pouch, -0.35f);

            bool showDots = aiming && holding && pull.magnitude >= minPull;
            var velocity = LaunchVelocity(pull);
            var position = rest + pull;
            for (int i = 0; i < dots.Length; i++)
            {
                float t = (i + 1) * dotStep;
                var p = position + velocity * t + 0.5f * Physics2D.gravity * t * t;
                bool visible = showDots && p.y > SlingshotLevels.Ground && p.y < 9f;
                dots[i].enabled = visible;
                if (!visible)
                    continue;
                dots[i].sharedMaterial = dotMaterials[turn];
                dots[i].transform.localPosition = new Vector3(p.x, p.y, -0.6f);
                dots[i].transform.localScale = Vector3.one * Mathf.Lerp(0.32f, 0.12f, (float)i / dots.Length);
            }

            for (int p = 0; p < cursors.Length; p++)
            {
                bool visible = p == turn && cursorVisible && (state == State.Aiming || state == State.Waiting);
                cursors[p].enabled = visible;
                if (!visible)
                    continue;
                var t = cursors[p].transform;
                t.localPosition = new Vector3(cursor.x, cursor.y, -1.5f);
                t.localScale = Vector3.one * (pinching ? 0.75f : 1.05f);
            }
        }

        static void Band(Transform band, Vector2 from, Vector2 to, float z)
        {
            var delta = to - from;
            float length = delta.magnitude;
            band.localPosition = new Vector3((from.x + to.x) * 0.5f, (from.y + to.y) * 0.5f, z);
            band.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            band.localScale = new Vector3(Mathf.Max(length, 0.01f), Mathf.Lerp(0.2f, 0.1f, Mathf.Clamp01(length / 3f)), 1f);
        }

        string Name(int player) => singlePlayer ? "Wynik" : $"Gracz {player + 1}";

        void UpdateView()
        {
            for (int p = 0; p < Players && p < scoreTexts.Length; p++)
            {
                bool show = !singlePlayer || p == 0;
                scoreTexts[p].gameObject.SetActive(show);
                scoreTexts[p].text = $"{Name(p)}: {score[p]}\nStrzały: {shotsLeft[p]}";
            }
            levelText.text = $"Poziom {level + 1}/{LevelCount}   ·   Cele: {targetsLeft}";

            string turnLine = "", message = "", detail = "", hint = "";
            var turnColour = ZutColors.Light(ZutColors.Player(turn));
            switch (state)
            {
                case State.Waiting:
                    message = hands.Length == 1 ? "Pokaż otwartą dłoń" : "Pokażcie otwarte dłonie";
                    detail = receiver.IsReceiving ? ReadinessText() + "\nTrzymaj pięść: menu"
                        : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                        : "Brak danych z trackera. Kliknij, aby grać myszą";
                    break;
                case State.Aiming:
                    turnLine = singlePlayer ? "Twój strzał" : $"Strzela: Gracz {turn + 1}";
                    hint = !cursorVisible ? "Pokaż dłoń"
                        : !holding ? "Złap pocisk szczypnięciem (kciuk + palec wskazujący)"
                        : pull.magnitude < minPull ? "Odciągnij dłoń do tyłu"
                        : "Rozłącz palce, aby strzelić";
                    break;
                case State.Flying:
                case State.Settling:
                    turnLine = singlePlayer ? "Twój strzał" : $"Strzela: Gracz {Mathf.Max(lastShooter, 0) + 1}";
                    turnColour = ZutColors.Light(ZutColors.Player(Mathf.Max(lastShooter, 0)));
                    break;
                case State.LevelDone:
                    turnLine = levelCleared ? "Wszystkie cele trafione!" : singlePlayer ? "Zabrakło strzałów – jeszcze raz" : "Koniec strzałów";
                    turnColour = levelCleared ? ZutColors.Light(ZutColors.Green) : ZutColors.Light(ZutColors.Red);
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = "Kciuk w górę: wznów. Trzymaj pięść: menu";
                    break;
                case State.Finished:
                    message = singlePlayer ? $"Wynik: {score[0]}" : WinnerText();
                    detail = singlePlayer ? "Kciuk w górę: jeszcze raz. Pięść: menu"
                        : $"Gracz 1: {score[0]}   Gracz 2: {score[1]}\nKciuk w górę: jeszcze raz. Pięść: menu";
                    break;
            }

            turnText.text = turnLine;
            turnText.color = turnColour;
            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);
            hintText.text = hint;
        }

        string WinnerText()
        {
            if (score[0] == score[1])
                return "Remis!";
            return score[0] > score[1] ? "Wygrywa Gracz 1!" : "Wygrywa Gracz 2!";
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

        static void Remove(Object target)
        {
            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }
    }
}
