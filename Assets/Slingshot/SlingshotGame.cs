using System.Collections.Generic;
using IPZ.AirHockey;
using IPZ.Guide;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Slingshot
{
    /// Гра «Proca» для двох гравців. Кожен має рогатку й фортецю з трьома цілями.
    /// Гравці стріляють по черзі фігурами (кулею, кубом, трикутником, зіркою, колесом) по фортеці
    /// суперника. Щипком (великий + вказівний палець) гравець «бере» снаряд, відводить руку назад,
    /// натягуючи гумку, і відпускає пальці, щоб вистрілити. Перемагає той, хто першим зіб'є всі
    /// цілі суперника або зіб'є більше цілей, коли закінчаться постріли.
    /// Фізика двовимірна (Physics2D), а об'єкти показано об'ємними 3D-мешами.
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class SlingshotGame : MonoBehaviour
    {
        // Ключі налаштувань, спільні з лобі (кількість гравців і звук).
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        const string LobbyScene = "Lobby";

        // Кадр камери трекера має пропорції 4:3, а координати точок нормовані до 0..1 по кожній осі,
        // тому зсув по x треба розтягнути, щоб рух руки вліво-вправо і вгору-вниз важив однаково.
        const float CameraAspect = 4f / 3f;

        // Геометрія поля (у світових одиницях): земля на y = 0, рогатки ближче до центру,
        // фортеці біля країв екрана, у центрі пагорб, через який доводиться стріляти навісом.
        // Відстань між рогаткою (±6) і фортецею (±11) більша за максимальний натяг,
        // тож натягнутий снаряд ніколи не залазить у власну фортецю.
        const float SlingZ = 6f;
        const float FortZ = 11f;
        const float KillY = -6f;
        const float KillRange = 26f;
        // Ціль — куля, і без опору обертанню вона скочується з дошки від найменшого осідання фортеці.
        const float TargetAngularDamping = 4f;
        // Ціль, чий центр нижче за цю висоту, лежить на землі (земля на y = 0, радіус цілі 0.42).
        const float GroundedTargetY = FortPiece.TargetDiameter * 0.5f + 0.12f;

        enum State { Waiting, TurnIntro, Aiming, Flying, Paused, Finished }

        // Які бувають снаряди. Послідовність снарядів у матчі однакова для обох гравців.
        enum ShapeKind { Ball, Cube, Triangle, Star, Wheel }

        /// Властивості одного виду снаряда.
        struct ShapeInfo
        {
            public ShapeKind Kind;
            public string Name;         // назва для екрана (польською, як увесь інтерфейс)
            public string Description;  // коротка підказка, чим снаряд особливий
            public float Mass;
            public float Bounce;        // пружність: наскільки сильно відскакує
            public float Friction;
            public float Damage;        // множник пошкоджень
            public float Speed;         // множник швидкості пострілу (важкі летять повільніше)
            public float Rolling;       // опір кочення (angularDamping); 0 — стандартний Unity. Куля в PhysX без нього котиться без кінця
        }

        static readonly ShapeInfo[] Shapes =
        {
            new ShapeInfo { Kind = ShapeKind.Ball, Name = "Kula", Description = "lekka i szybka, toczy się po trafieniu", Mass = 1.4f, Bounce = 0.3f, Friction = 0.4f, Damage = 1.8f, Speed = 1.15f },
            new ShapeInfo { Kind = ShapeKind.Cube, Name = "Kostka", Description = "ciężka, nie toczy się", Mass = 3f, Bounce = 0.05f, Friction = 0.9f, Damage = 1.1f, Speed = 0.97f },
            new ShapeInfo { Kind = ShapeKind.Triangle, Name = "Trójkąt", Description = "lekki i ostry, mocno tnie", Mass = 1.4f, Bounce = 0.1f, Friction = 0.6f, Damage = 1.7f, Speed = 1.05f },
            new ShapeInfo { Kind = ShapeKind.Star, Name = "Gwiazda", Description = "sprężysta, odbija się", Mass = 1.8f, Bounce = 0.65f, Friction = 0.3f, Damage = 1.15f, Speed = 1f },
            new ShapeInfo { Kind = ShapeKind.Wheel, Name = "Koło", Description = "bardzo ciężkie, wolniejsze", Mass = 5f, Bounce = 0.15f, Friction = 0.5f, Damage = 1.2f, Speed = 0.92f, Rolling = 5f },
        };

        [Header("Scene")]
        [SerializeField] Camera view;
        // Точки спокою «кишені» рогатки (звідки вилітає снаряд), по одній на гравця.
        [SerializeField] Transform[] pouchRests = new Transform[2];
        // Кінчики двох «рогів» кожної рогатки: 0–1 для гравця 1, 2–3 для гравця 2.
        [SerializeField] Transform[] prongTips = new Transform[4];
        // Гумки рогаток (лінія ріг → кишеня → ріг), по одній на гравця.
        [SerializeField] LineRenderer[] bands = new LineRenderer[2];
        [SerializeField] TextMesh turnText;
        [SerializeField] TextMesh shapeText;
        [SerializeField] TextMesh[] scoreTexts = new TextMesh[2];
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;

        [Header("Materials")]
        [SerializeField] Material woodMaterial;
        [SerializeField] Material glassMaterial;
        [SerializeField] Material stoneMaterial;
        [SerializeField] Material groundMaterial;
        [SerializeField] Material[] targetMaterials = new Material[2];
        [SerializeField] Material[] projectileMaterials = new Material[2];
        [SerializeField] Material[] dotMaterials = new Material[2];

        [Header("Shooting")]
        [SerializeField, Tooltip("Скільки світових одиниць натягу дає зсув руки на весь кадр камери.")]
        float pullScale = 8f;
        [SerializeField] float maxPull = 1.8f;
        [SerializeField, Tooltip("Коротший натяг вважається скасованим пострілом.")]
        float minPull = 0.4f;
        [SerializeField] float maxLaunchSpeed = 16f;
        [SerializeField, Min(0.5f), Tooltip("Темп польоту k: швидкість ×k, гравітація ×k². Траєкторія та сама, але снаряд долітає в k разів швидше.")]
        float flightTempo = 1.6f;
        [SerializeField, Min(0.1f), Tooltip("Загальний множник сили ударів снаряда по фортеці.")]
        float projectileImpactBoost = 1.35f;
        [SerializeField, Range(0.3f, 1f), Tooltip("Крива сили натягу: менше 1 — уже неповний натяг дає сильний постріл, 1 — лінійно.")]
        float pullCurve = 0.6f;
        [SerializeField, Tooltip("Матеріал сліду за снарядом у польоті.")]
        Material trailMaterial;
        [Header("3D pull (depth camera)")]
        [SerializeField, Tooltip("На скільки метрів треба відвести руку до себе (від камери) для повного натягу.")]
        float depthPullMetres = 0.18f;
        [SerializeField, Tooltip("Кут пострілу, коли рука не зсунута вгору чи вниз, у градусах.")]
        float depthBaseAngle = 35f;
        [SerializeField, Tooltip("Скільки градусів кута дає зсув руки вниз на 1 метр (як у справжній рогатці: нижче — вище летить).")]
        float depthAimDegreesPerMetre = 220f;
        [SerializeField, Tooltip("Мертва зона: зсув руки вгору-вниз менший за цей (у метрах) кут не змінює.")]
        float depthAimDeadZone = 0.03f;
        [SerializeField] float depthMinAngle = 8f, depthMaxAngle = 75f;
        [SerializeField, Tooltip("Постріл бере натяг, яким він був стільки секунд тому: поки пальці розходяться, рука смикається.")]
        float releaseLookBack = 0.12f;
        [SerializeField] int shotsPerPlayer = 5;
        [SerializeField] int singlePlayerShots = 7;
        [SerializeField] float turnSeconds = 25f;

        [Header("Camera behind the slingshot")]
        // Вид з-за рогатки: камера стоїть за спиною стрільця й дивиться крізь рогатку на фортецю суперника,
        // тож «відвести руку до себе» й «цілитися вище» збігаються з тим, що видно на екрані.
        [SerializeField] bool behindView = true;
        [SerializeField, Tooltip("Наскільки камера позаду кишені рогатки. Власна фортеця стрільця, що стоїть позаду, на цей час ховається.")]
        float behindDistance = 6f;
        [SerializeField] float behindHeight = 3f;
        [SerializeField, Tooltip("Зсув камери вбік від лінії стрільби. Нуль — рівно за рогаткою.")]
        float behindSide = 0f;
        [SerializeField, Tooltip("Ширший кут огляду з-за рогатки, щоб було видно і рогатку, і фортецю суперника.")]
        float behindFov = 50f;
        [SerializeField, Tooltip("На якій висоті фортеці суперника тримається погляд камери.")]
        float lookHeight = 1.8f;
        [SerializeField] float cameraSharpness = 3.5f;
        [SerializeField, Tooltip("Наскільки щільно камера тримається за снарядом у польоті.")]
        float flightCameraSharpness = 7f;

        [Header("Flow")]
        [SerializeField] float readySeconds = 0.6f;
        [SerializeField] float commandSeconds = 1f;
        [SerializeField] float menuSeconds = 3f;
        [SerializeField] float introSeconds = 1.3f;
        [SerializeField] float minFlightSeconds = 1.1f;
        [SerializeField] float maxFlightSeconds = 9f;
        [SerializeField] float quietSeconds = 0.45f;

        // Уламки, що розлітаються, коли блок ламається. Рухаються вручну, без фізики.
        class Debris
        {
            public Transform Piece;
            public Vector3 Velocity;
            public Vector3 Spin;
            public float Age;
            public float Life;
            public Vector3 Scale;
        }

        readonly List<SlingshotBody> bodies = new List<SlingshotBody>();
        readonly List<Debris> debris = new List<Debris>();
        readonly List<Collider> groundColliders = new List<Collider>();
        readonly List<Transform> aimDots = new List<Transform>();
        readonly int[] points = new int[2];
        readonly int[] targetsLeft = new int[2];
        readonly int[] shotsTaken = new int[2];
        readonly bool[] ready = new bool[2];

        Mesh blockMesh, targetMesh, hillMesh;
        Mesh ballMesh, cubeMesh, triangleMesh, starMesh, wheelMesh;

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        ControlsGuide guide;
        PlayerHand[] hands;
        Transform world;
        Transform fortRoot;
        SlingshotBody projectile;
        ShapeKind[] sequence;
        State state, stateBeforePause;
        int current;
        int layout;
        bool singlePlayer;
        float stateTime, quietTime, lastHitSoundAt;
        // Скільки часу минуло в стані до паузи: після паузи таймер ходу продовжується, а не починається знову.
        float stateTimeBeforePause;
        // Скільки цілей було у фортеці суперника на початку матчу (для підсумку в одиночному режимі).
        int targetsAtStart;
        float defaultFixedDelta;
        Vector3 defaultGravity;

        // Стан натягування рогатки.
        bool pulling, pullByMouse, pullByDepth, needRelease;
        Vector2 pullAnchor;
        // Відстань до руки в момент щипка: натяг — це наскільки рука відійшла від камери далі за неї.
        float pullAnchorDepth;
        // Недавній натяг рукою (час, натяг), щоб постріл не брав ривок у мить розведення пальців.
        readonly System.Collections.Generic.List<(float time, Vector3 pull)> pullHistory = new();
        Vector3 pull;
        Vector3 pouch;
        string turnNote = "";

        // Шари: інтерфейс і текстури видів малює основна камера; фортеці та рогатки ховаються від камери одного гравця.
        const int HudLayer = 5;
        const int FortLayer = 8;
        const int SlingLayer = 10;
        const float ScreenQuadZ = -1f;

        Camera[] playerCams;
        RenderTexture[] viewTextures;
        Transform[] viewQuads;
        Transform[] dimQuads;
        Transform[] dividers;
        Vector3[] lookPoints;
        int lastScreenWidth, lastScreenHeight;
        // Натяг мишею у вигляді з-за рогатки рахується від точки, де натиснули кнопку.
        Vector2 mouseStart;

        int ShotLimit => singlePlayer ? singlePlayerShots : shotsPerPlayer;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            // Анімована інструкція без тексту під панеллю повідомлень: як керувати грою.
            guide = ControlsGuide.Attach(messagePanel.gameObject, GuideArt.Slingshot);
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;

            // Дрібніший крок фізики, щоб вежі з блоків стояли стабільно, і гравітація ×k² для швидшого польоту.
            // Крок зменшується в k разів, щоб посилена гравітація не розхитувала вежі.
            // Старі значення повертаються при виході зі сцени, щоб не вплинути на інші ігри.
            defaultFixedDelta = Time.fixedDeltaTime;
            defaultGravity = Physics.gravity;
            Time.fixedDeltaTime = 1f / (60f * flightTempo);
            Physics.gravity = defaultGravity * (flightTempo * flightTempo);
            Time.timeScale = 1f;

            // Гравець 1 керує лівими слотами трекера (0–1), гравець 2 правими (2–3).
            // В одиночному режимі єдиний гравець може використати будь-яку руку.
            singlePlayer = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2) == 1;
            hands = singlePlayer
                ? new[] { new PlayerHand(1, 0, 3, 2) }
                : new[] { new PlayerHand(1, 0), new PlayerHand(3, 2) };

            // Рогатка гравця 2 розвернута до нього, інакше кінчики рогів (зсунуті до стрільця) опиняються з боку суперника.
            for (int p = 0; p < 2; p++)
                pouchRests[p].parent.SetPositionAndRotation(new Vector3(0f, 0f, p == 0 ? -SlingZ : SlingZ),
                    Quaternion.Euler(0f, p == 0 ? 0f : 180f, 0f));
            var decor = GameObject.Find("Decor");
            if (decor != null)
                decor.SetActive(false);

            // В одиночному режимі права рогатка та друга мініатюра камери не потрібні: стріляє лише гравець 1.
            if (singlePlayer)
            {
                pouchRests[1].parent.gameObject.SetActive(false);
                GameObject.Find("Camera View 2")?.SetActive(false);
                GameObject.Find("Camera Glow 2")?.SetActive(false);
            }

            LoadMeshes();
            world = new GameObject("World").transform;
            BuildGround();
            BuildAimDots();
            BuildViews();
            StartMatch();
            EnterWaiting();
        }

        void OnDestroy()
        {
            Time.fixedDeltaTime = defaultFixedDelta;
            Physics.gravity = defaultGravity;
            Time.timeScale = 1f;
            if (viewTextures != null)
                foreach (var texture in viewTextures)
                    if (texture != null)
                        texture.Release();
        }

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
                case State.TurnIntro: UpdateTurnIntro(); break;
                case State.Aiming: UpdateAiming(); break;
                case State.Flying: UpdateFlying(); break;
                case State.Paused: UpdatePaused(); break;
                case State.Finished: UpdateFinished(); break;
            }

            if (state != State.Paused)
            {
                CullOutOfBounds();
                UpdateDebris(Time.deltaTime);
            }
            UpdateSlingshots(dt);
            UpdateCamera(dt);
            UpdateScreenLayout();
            UpdateView();
        }

        // ---------- Вид від першого лиця (розділений екран) ----------

        // Де стоїть камера гравця p і куди вона дивиться: рівно за його рогаткою, крізь неї на фортецю суперника.
        // Коли снаряд цього гравця летить, камера їде за ним, а після удару показує фортецю зблизька.
        void CameraGoal(int p, out Vector3 position, out Vector3 look)
        {
            float facing = p == 0 ? 1f : -1f;
            var fort = new Vector3(0f, lookHeight, facing * FortZ);
            var rest = pouchRests[p].position;
            var behind = new Vector3(behindSide, rest.y + behindHeight, rest.z - facing * behindDistance);
            position = behind;
            look = fort;
            // Пауза посеред польоту лишає камеру там, де вона була, а не повертає її за рогатку.
            bool flying = state == State.Flying || (state == State.Paused && stateBeforePause == State.Flying);
            if (!flying || p != current)
                return;

            if (projectile != null)
            {
                var pos = projectile.transform.position;
                float z = facing > 0 ? Mathf.Clamp(pos.z - behindDistance, behind.z, FortZ - 6f)
                    : Mathf.Clamp(pos.z + behindDistance, -FortZ + 6f, behind.z);
                position = new Vector3(pos.x * 0.5f + behindSide, Mathf.Max(behind.y, pos.y + 1.2f), z);
                look = Vector3.Lerp(pos, fort, 0.35f);
            }
            else
            {
                position = new Vector3(behindSide, 3.2f, facing * (FortZ - 7f));
            }
        }

        /// Кожен гравець бачить поле своїми очима на своїй половині екрана. Камери малюють у текстури, які
        /// основна камера показує поруч з інтерфейсом. Власна фортеця гравця стоїть за камерою, а рогатка
        /// суперника на лінії погляду, тому їх сховано шарами тільки для цієї камери. В одиночній грі одна
        /// камера займає весь екран.
        void BuildViews()
        {
            int count = singlePlayer ? 1 : 2;
            playerCams = new Camera[count];
            viewTextures = new RenderTexture[count];
            viewQuads = new Transform[count];
            dimQuads = new Transform[count];
            lookPoints = new Vector3[count];

            var hud = turnText.transform.parent;
            SetLayer(hud.gameObject, HudLayer);
            for (int p = 0; p < 2; p++)
                SetLayer(pouchRests[p].parent.gameObject, SlingLayer + p);

            var dimMaterial = new Material(messagePanel.GetComponent<Renderer>().sharedMaterial);
            var dimColor = dimMaterial.GetColor("_BaseColor");
            dimColor.a = 0.5f;
            dimMaterial.SetColor("_BaseColor", dimColor);

            for (int p = 0; p < count; p++)
            {
                var go = Instantiate(view.gameObject, world);
                go.name = $"Player {p + 1} Camera";
                go.tag = "Untagged";
                var listener = go.GetComponent<AudioListener>();
                if (listener != null)
                    Destroy(listener);

                var cam = go.GetComponent<Camera>();
                cam.fieldOfView = behindFov;
                cam.cullingMask = ~((1 << HudLayer) | (1 << (FortLayer + p)) | (1 << (SlingLayer + 1 - p)));
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.depth = view.depth - 10 + p;
                playerCams[p] = cam;

                CameraGoal(p, out var position, out var look);
                go.transform.SetPositionAndRotation(position, Quaternion.LookRotation(look - position));
                lookPoints[p] = look;

                var screenMaterial = new Material(dotMaterials[0]);
                screenMaterial.SetColor("_BaseColor", Color.white);
                viewQuads[p] = Visual(hud, PrimitiveType.Quad, screenMaterial);
                viewQuads[p].name = $"Player {p + 1} View";
                dimQuads[p] = Visual(hud, PrimitiveType.Quad, dimMaterial);
                dimQuads[p].name = $"Player {p + 1} Dim";
                dimQuads[p].gameObject.SetActive(false);
                SetLayer(viewQuads[p].gameObject, HudLayer);
                SetLayer(dimQuads[p].gameObject, HudLayer);
            }

            dividers = new Transform[count == 2 ? 2 : 0];
            for (int i = 0; i < dividers.Length; i++)
            {
                dividers[i] = Visual(hud, PrimitiveType.Quad, dotMaterials[i]);
                dividers[i].name = $"Divider {i + 1}";
                SetLayer(dividers[i].gameObject, HudLayer);
            }

            view.cullingMask = 1 << HudLayer;
            lastScreenWidth = lastScreenHeight = 0;
            UpdateScreenLayout();
        }

        static void SetLayer(GameObject root, int layer)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        void UpdateCamera(float dt)
        {
            float sharpness = state == State.Flying ? flightCameraSharpness : cameraSharpness;
            float t = 1f - Mathf.Exp(-sharpness * dt);
            for (int p = 0; p < playerCams.Length; p++)
            {
                CameraGoal(p, out var position, out var look);
                var tr = playerCams[p].transform;
                tr.position = Vector3.Lerp(tr.position, position, t);
                lookPoints[p] = Vector3.Lerp(lookPoints[p], look, t);
                tr.rotation = Quaternion.LookRotation(lookPoints[p] - tr.position);
            }
        }

        /// Розкладає текстури видів по екрану й перестворює їх, коли змінився розмір вікна.
        void UpdateScreenLayout()
        {
            int count = playerCams.Length;
            if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
            {
                lastScreenWidth = Screen.width;
                lastScreenHeight = Screen.height;
                int width = Mathf.Max(16, Screen.width / count);
                int height = Mathf.Max(16, Screen.height);
                for (int p = 0; p < count; p++)
                {
                    playerCams[p].targetTexture = null;
                    if (viewTextures[p] != null)
                        viewTextures[p].Release();
                    viewTextures[p] = new RenderTexture(width, height, 24) { antiAliasing = 4 };
                    playerCams[p].targetTexture = viewTextures[p];
                    viewQuads[p].GetComponent<Renderer>().sharedMaterial.SetTexture("_BaseMap", viewTextures[p]);
                }
            }

            var camPosition = view.transform.position;
            float depth = ScreenQuadZ - camPosition.z;
            float halfHeight = depth * Mathf.Tan(view.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfWidth = halfHeight * view.aspect;
            float partWidth = halfWidth * 2f / count;
            for (int p = 0; p < count; p++)
            {
                float x = camPosition.x - halfWidth + partWidth * (p + 0.5f);
                viewQuads[p].position = new Vector3(x, camPosition.y, ScreenQuadZ);
                viewQuads[p].localScale = new Vector3(partWidth, halfHeight * 2f, 1f);
                dimQuads[p].position = new Vector3(x, camPosition.y, ScreenQuadZ - 0.2f);
                dimQuads[p].localScale = viewQuads[p].localScale;
            }
            for (int i = 0; i < dividers.Length; i++)
            {
                dividers[i].position = new Vector3(camPosition.x + (i == 0 ? -0.06f : 0.06f), camPosition.y, ScreenQuadZ - 0.3f);
                dividers[i].localScale = new Vector3(0.12f, halfHeight * 2f, 1f);
            }
        }

        void LoadMeshes()
        {
            blockMesh = Resources.Load<Mesh>("Models/FortBlock");
            targetMesh = Resources.Load<Mesh>("Models/TargetOrb");
            hillMesh = Resources.Load<Mesh>("Models/HillRidge");
            ballMesh = Resources.Load<Mesh>("Models/ProjectileBall");
            cubeMesh = Resources.Load<Mesh>("Models/ProjectileCube");
            triangleMesh = Resources.Load<Mesh>("Models/ProjectileTriangle");
            starMesh = Resources.Load<Mesh>("Models/ProjectileStar");
            wheelMesh = Resources.Load<Mesh>("Models/ProjectileWheel");
        }

        // ---------- Побудова поля і фортець ----------

        /// Земля й пагорб у центрі. Обидва мають 2D-колайдери; ціль, що їх торкнулася, вважається збитою.
        void BuildGround()
        {
            var ground = new GameObject("Ground");
            ground.transform.SetParent(world, false);
            ground.transform.position = new Vector3(0f, -1.5f, 0f);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(40f, 3f, 80f);
            groundColliders.Add(box);
            var groundView = Visual(ground.transform, PrimitiveType.Cube, groundMaterial);
            groundView.localScale = new Vector3(40f, 3f, 80f);

            var hill = new GameObject("Hill");
            hill.transform.SetParent(world, false);
            hill.transform.position = new Vector3(0f, -0.01f, 0f);
            var mesh = hillMesh != null ? hillMesh : PrismMesh.Extrude(new[] { new Vector2(-2.3f, 0f), new Vector2(2.3f, 0f), new Vector2(0.9f, 2.2f), new Vector2(-0.9f, 2.2f) }, 24f, "Hill");
            var hillCollider = hill.AddComponent<MeshCollider>();
            hillCollider.sharedMesh = mesh;
            hillCollider.convex = true;
            groundColliders.Add(hillCollider);
            MeshVisual(hill.transform, mesh, groundMaterial);
        }

        /// Пул маленьких кульок, якими під час прицілювання показується траєкторія польоту.
        void BuildAimDots()
        {
            for (int i = 0; i < 14; i++)
            {
                var dot = Visual(world, PrimitiveType.Sphere, dotMaterials[0]);
                dot.name = "Aim Dot";
                // Кожна наступна точка трохи менша, щоб траєкторія «згасала».
                dot.localScale = Vector3.one * Mathf.Lerp(0.2f, 0.08f, i / 13f);
                dot.gameObject.SetActive(false);
                aimDots.Add(dot);
            }
        }

        /// Новий матч: випадковий макет фортець, нова послідовність снарядів, обнулений рахунок.
        void StartMatch()
        {
            ClearMatch();
            layout = Random.Range(0, SlingshotLevels.Count);
            fortRoot = new GameObject("Forts").transform;
            fortRoot.SetParent(world, false);

            // В одиночному режимі стріляє лише гравець 1, тож будується тільки права фортеця.
            if (!singlePlayer)
                BuildFort(0);
            BuildFort(1);
            targetsAtStart = targetsLeft[1];

            sequence = new ShapeKind[ShotLimit];
            for (int i = 0; i < sequence.Length; i++)
                sequence[i] = Shapes[Random.Range(0, Shapes.Length)].Kind;

            points[0] = points[1] = 0;
            shotsTaken[0] = shotsTaken[1] = 0;
            current = 0;
        }

        void ClearMatch()
        {
            foreach (var body in bodies)
                if (body != null)
                    Destroy(body.gameObject);
            bodies.Clear();
            if (fortRoot != null)
                Destroy(fortRoot.gameObject);
            if (projectile != null)
                Destroy(projectile.gameObject);
            projectile = null;
            foreach (var d in debris)
                if (d.Piece != null)
                    Destroy(d.Piece.gameObject);
            debris.Clear();
        }

        /// Будує фортецю гравця owner. Ліва фортеця (гравця 1) — дзеркальна копія правої.
        void BuildFort(int owner)
        {
            float side = owner == 0 ? -1f : 1f;
            targetsLeft[owner] = 0;
            foreach (var piece in SlingshotLevels.Build(layout))
            {
                var centre = new Vector3(side * piece.Centre.x, piece.Centre.y, side * FortZ);
                if (piece.IsTarget)
                {
                    SpawnTarget(owner, centre);
                    targetsLeft[owner]++;
                }
                else
                {
                    SpawnBlock(owner, piece.Material, centre, piece.Size);
                }
            }
        }

        void SpawnBlock(int owner, BlockMaterial material, Vector3 centre, Vector2 size)
        {
            // Щільність визначає масу, здоров'я — скільки ударів блок витримає.
            float density, health;
            Material look;
            switch (material)
            {
                case BlockMaterial.Glass: density = 0.7f; health = 3f; look = glassMaterial; break;
                case BlockMaterial.Stone: density = 2.5f; health = 30f; look = stoneMaterial; break;
                default: density = 1f; health = 7f; look = woodMaterial; break;
            }

            var go = new GameObject($"{material} Block");
            go.transform.SetParent(fortRoot, false);
            go.transform.position = centre;
            var collider = go.AddComponent<BoxCollider>();
            collider.size = new Vector3(size.x, size.y, 0.9f);
            var rb = SetUpBody(go, size.x * size.y * density, false);
            var visual = blockMesh != null ? MeshVisual(go.transform, blockMesh, look) : Visual(go.transform, PrimitiveType.Cube, look);
            visual.localScale = new Vector3(size.x, size.y, 0.9f);

            SetLayer(go, FortLayer + owner);
            var body = go.AddComponent<SlingshotBody>();
            body.Init(this, BodyKind.Block, owner, health, 1f, 1f);
            bodies.Add(body);
        }

        void SpawnTarget(int owner, Vector3 centre)
        {
            var go = new GameObject("Target");
            go.transform.SetParent(fortRoot, false);
            go.transform.position = centre;
            var collider = go.AddComponent<SphereCollider>();
            collider.radius = FortPiece.TargetDiameter * 0.5f;
            var rb = SetUpBody(go, 0.6f, false);
            rb.angularDamping = TargetAngularDamping;
            var visual = targetMesh != null
                ? MeshVisual(go.transform, targetMesh, targetMaterials[owner])
                : Visual(go.transform, PrimitiveType.Sphere, targetMaterials[owner]);
            if (targetMesh == null)
                visual.localScale = Vector3.one * FortPiece.TargetDiameter;

            SetLayer(go, FortLayer + owner);
            var body = go.AddComponent<SlingshotBody>();
            body.Init(this, BodyKind.Target, owner, 1.6f, 1f, 1f);
            bodies.Add(body);
        }

        /// Створює снаряд у кишені рогатки поточного гравця. Поки гравець цілиться,
        /// фізика для снаряда вимкнена (isKinematic = true), і він просто йде за кишенею.
        void SpawnProjectile()
        {
            var info = ShapeOf(sequence[Mathf.Min(shotsTaken[current], sequence.Length - 1)]);
            var go = new GameObject($"Projectile {info.Name}");
            go.transform.SetParent(world, false);
            go.transform.position = pouchRests[current].position;
            var material = projectileMaterials[current];

            switch (info.Kind)
            {
                case ShapeKind.Ball:
                {
                    go.AddComponent<SphereCollider>().radius = 0.42f;
                    if (ballMesh != null)
                        MeshVisual(go.transform, ballMesh, material);
                    else
                        Visual(go.transform, PrimitiveType.Sphere, material).localScale = Vector3.one * 0.84f;
                    break;
                }
                case ShapeKind.Cube:
                {
                    go.AddComponent<BoxCollider>().size = Vector3.one * 0.8f;
                    if (cubeMesh != null)
                        MeshVisual(go.transform, cubeMesh, material);
                    else
                        Visual(go.transform, PrimitiveType.Cube, material).localScale = Vector3.one * 0.8f;
                    break;
                }
                case ShapeKind.Triangle:
                {
                    var mesh = triangleMesh != null ? triangleMesh : PrismMesh.Extrude(PrismMesh.Regular(3, 0.58f), 0.6f, "Triangle");
                    var col = go.AddComponent<MeshCollider>();
                    col.sharedMesh = mesh;
                    col.convex = true;
                    MeshVisual(go.transform, mesh, material);
                    break;
                }
                case ShapeKind.Star:
                {
                    var mesh = starMesh != null ? starMesh : PrismMesh.Extrude(PrismMesh.Star(5, 0.62f, 0.28f), 0.5f, "Star");
                    var col = go.AddComponent<MeshCollider>();
                    col.sharedMesh = mesh;
                    col.convex = true;
                    MeshVisual(go.transform, mesh, material);
                    break;
                }
                default:
                {
                    go.AddComponent<SphereCollider>().radius = 0.55f;
                    if (wheelMesh != null)
                    {
                        MeshVisual(go.transform, wheelMesh, material);
                    }
                    else
                    {
                        var wheel = Visual(go.transform, PrimitiveType.Cylinder, material);
                        wheel.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        wheel.localScale = new Vector3(1.1f, 0.25f, 1.1f);
                    }
                    break;
                }
            }

            // Фізичний матеріал задає пружність і тертя конкретного снаряда.
            var surface = new PhysicsMaterial(info.Name)
            {
                bounciness = info.Bounce,
                dynamicFriction = info.Friction,
                staticFriction = info.Friction,
            };
            foreach (var c in go.GetComponents<Collider>())
                c.sharedMaterial = surface;

            var rb = SetUpBody(go, info.Mass, true);
            if (info.Rolling > 0f)
                rb.angularDamping = info.Rolling;
            rb.isKinematic = true;
            projectile = go.AddComponent<SlingshotBody>();
            projectile.Init(this, BodyKind.Projectile, current, 1f, info.Damage, 0f);
        }

        static Rigidbody SetUpBody(GameObject go, float mass, bool fast)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.solverIterations = 12;
            rb.solverVelocityIterations = 4;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = fast ? CollisionDetectionMode.ContinuousDynamic : CollisionDetectionMode.Discrete;
            return rb;
        }

        // Видимий 3D-об'єкт (без власного 3D-колайдера: фізика тут двовимірна).
        static Transform Visual(Transform parent, PrimitiveType type, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform MeshVisual(Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        static ShapeInfo ShapeOf(ShapeKind kind)
        {
            foreach (var shape in Shapes)
                if (shape.Kind == kind)
                    return shape;
            return Shapes[0];
        }

        // ---------- Перебіг гри (стани) ----------

        void SetState(State next)
        {
            state = next;
            stateTime = 0f;
            // Після зміни стану жест, що вже тримається, не повинен одразу спрацювати вдруге.
            foreach (var hand in hands)
                hand.Consume();
        }

        void EnterWaiting()
        {
            ready[0] = ready[1] = false;
            SetState(State.Waiting);
        }

        /// Повернення в меню: довго тримати кулак, коли гра чекає або стоїть на паузі.
        bool WantsMenu()
        {
            if (state != State.Waiting && state != State.Paused)
                return false;
            foreach (var hand in hands)
                if (hand.HasHeld(HandGesture.Fist, menuSeconds))
                    return true;
            return false;
        }

        /// Очікування: кожен гравець показує відкриту долоню, щоб підтвердити готовність.
        /// Пробіл запускає гру без трекера (керування мишею).
        void UpdateWaiting()
        {
            bool allReady = true;
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i].IsHolding(HandGesture.OpenPalm, readySeconds))
                    ready[i] = true;
                allReady &= ready[i];
            }
            if (allReady || Input.GetKeyDown(KeyCode.Space))
                BeginTurn();
        }

        /// Початок ходу: короткий банер «Tura: Gracz N» і новий снаряд у рогатці.
        void BeginTurn()
        {
            pulling = false;
            pull = Vector3.zero;
            // Кишеня нового гравця стартує зі свого місця, а не з позиції попередньої рогатки.
            pouch = pouchRests[current].position;
            SpawnProjectile();
            SetState(State.TurnIntro);
        }

        void UpdateTurnIntro()
        {
            if (stateTime < introSeconds)
                return;
            // Якщо гравець уже тримає пальці зведеними, спершу треба їх розвести,
            // інакше натяг почнеться випадково.
            needRelease = HandOf(current).IsPinching;
            turnNote = "";
            SetState(State.Aiming);
        }

        PlayerHand HandOf(int player) => hands[singlePlayer ? 0 : player];

        /// Прицілювання: щипок — узяти снаряд, рух руки — натяг, розведення пальців — постріл.
        void UpdateAiming()
        {
            var hand = HandOf(current);
            bool pinch = hand.IsPresent && hand.IsPinching;
            if (!pinch)
                needRelease = false;

            // Пауза кулаком працює лише тоді, коли гумка не натягнута по-справжньому:
            // стиснутий кулак трекер іноді бачить як щипок, тому малий натяг не заважає паузі.
            if ((!pulling || pull.magnitude < minPull) && hand.IsHolding(HandGesture.Fist, commandSeconds))
            {
                pulling = false;
                pull = Vector3.zero;
                Pause();
                return;
            }
            if (Input.GetKeyDown(KeyCode.P))
            {
                Pause();
                return;
            }

            if (!pulling)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    pulling = true;
                    pullByMouse = true;
                    mouseStart = Input.mousePosition;
                }
                else if (pinch && !needRelease)
                {
                    pulling = true;
                    pullByMouse = false;
                    // Точка, де почався щипок, — «нуль» натягу: далі важить лише зсув руки від неї.
                    pullAnchor = hand.PinchPoint;
                    // З камерою глибини гумка натягується як справжня: рукою до себе.
                    pullByDepth = hand.HasDepth;
                    pullAnchorDepth = hand.Depth;
                    pullHistory.Clear();
                }
            }

            if (pulling)
            {
                if (!pullByMouse && !pullByDepth && hand.HasDepth)
                {
                    pullByDepth = true;
                    pullAnchorDepth = hand.Depth;
                }
                bool held = pullByMouse ? Input.GetMouseButton(0) : pinch;
                var raw = pullByMouse ? MousePull() : pullByDepth ? DepthPull(hand) : HandPull(hand);
                pull = ClampPull(raw);
                if (!pullByMouse)
                {
                    if (held)
                        RememberPull();
                    else
                        pull = PullBeforeRelease();
                }
                if (!held)
                {
                    pulling = false;
                    if (pull.magnitude >= minPull)
                    {
                        Launch();
                        return;
                    }
                    pull = Vector3.zero;
                }
            }

            if (stateTime <= turnSeconds)
                return;
            // Час ходу вийшов, а гумка натягнута достатньо — стріляємо самі, щоб гравець не «тримав» хід щипком.
            if (pulling && pull.magnitude >= minPull)
            {
                pulling = false;
                Launch();
                return;
            }
            // Інакше хід пропускається (зокрема, якщо гумка лише трохи натягнута).
            pulling = false;
            pull = Vector3.zero;
            gameAudio.PlayWhistle();
            Destroy(projectile.gameObject);
            projectile = null;
            shotsTaken[current]++;
            turnNote = "Czas minął!";
            EndTurn();
        }

        static Vector3 AimDirection(int player, float pitchDeg, float yawDeg)
        {
            float facing = player == 0 ? 1f : -1f;
            var forward = new Vector3(0f, 0f, facing);
            var right = new Vector3(facing, 0f, 0f);
            float pitch = pitchDeg * Mathf.Deg2Rad;
            float yaw = yawDeg * Mathf.Deg2Rad;
            return (forward * Mathf.Cos(yaw) + right * Mathf.Sin(yaw)) * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        }

        Vector3 HandPull(PlayerHand hand)
        {
            var delta = hand.PinchPoint - pullAnchor;
            float strength = Mathf.Clamp01(-delta.y * 2.5f) * maxPull;
            float yaw = Mathf.Clamp(-delta.x * CameraAspect * 50f, -30f, 30f);
            return -AimDirection(current, depthBaseAngle, yaw) * strength;
        }

        /// 3D-натяг, як у справжній рогатці: сила — наскільки рука відійшла до гравця (далі від камери),
        /// висота — зсув руки вниз/угору, а вліво/вправо — горизонтальне прицілювання.
        Vector3 DepthPull(PlayerHand hand)
        {
            if (!hand.HasDepth)
                return pull;
            float strength = Mathf.Clamp01((hand.Depth - pullAnchorDepth) / depthPullMetres) * maxPull;
            float drop = HeightMetres(pullAnchor.y, pullAnchorDepth) - HeightMetres(hand.PinchPoint.y, hand.Depth);
            drop = Mathf.Sign(drop) * Mathf.Max(0f, Mathf.Abs(drop) - depthAimDeadZone);
            float pitch = Mathf.Clamp(depthBaseAngle + drop * depthAimDegreesPerMetre, depthMinAngle, depthMaxAngle);
            float side = (HeightMetres(hand.PinchPoint.x, hand.Depth) - HeightMetres(pullAnchor.x, pullAnchorDepth)) * CameraAspect;
            side = Mathf.Sign(side) * Mathf.Max(0f, Mathf.Abs(side) - depthAimDeadZone);
            float yaw = Mathf.Clamp(-side * depthAimDegreesPerMetre * 0.6f, -30f, 30f);
            return -AimDirection(current, pitch, yaw) * strength;
        }

        // Висота точки кадру над центром кадру в метрах на відстані depth (вертикальний кут огляду D415 ≈ 42°).
        const float CameraVerticalSpan = 0.78f; // 2·tan(42°/2)
        static float HeightMetres(float y, float depth) => (y - 0.5f) * CameraVerticalSpan * depth;

        void RememberPull()
        {
            float now = Time.time;
            pullHistory.Add((now, pull));
            while (pullHistory.Count > 2 && now - pullHistory[0].time > releaseLookBack * 3f)
                pullHistory.RemoveAt(0);
        }

        // Натяг, яким він був трохи раніше за розведення пальців (а якщо історії немає — поточний).
        Vector3 PullBeforeRelease()
        {
            float target = Time.time - releaseLookBack;
            for (int i = pullHistory.Count - 1; i >= 0; i--)
                if (pullHistory[i].time <= target)
                    return pullHistory[i].pull;
            return pullHistory.Count > 0 ? pullHistory[0].pull : pull;
        }

        Vector3 MousePull()
        {
            var drag = ((Vector2)Input.mousePosition - mouseStart) / (Screen.height * 0.35f);
            float strength = Mathf.Clamp01(-drag.y) * maxPull;
            float yaw = Mathf.Clamp(-drag.x * 35f, -30f, 30f);
            return -AimDirection(current, depthBaseAngle, yaw) * strength;
        }

        /// Обмежує натяг за довжиною і кутом: постріл завжди летить у бік суперника.
        Vector3 ClampPull(Vector3 raw)
        {
            float length = Mathf.Min(raw.magnitude, maxPull);
            if (length < 1e-3f)
                return Vector3.zero;
            float facing = current == 0 ? 1f : -1f;
            var forward = new Vector3(0f, 0f, facing);
            var right = new Vector3(facing, 0f, 0f);
            var launch = -raw.normalized;
            float fwd = Vector3.Dot(launch, forward);
            float side = Vector3.Dot(launch, right);
            float pitch = Mathf.Clamp(Mathf.Atan2(launch.y, Mathf.Max(0.01f, fwd)) * Mathf.Rad2Deg, -15f, 85f);
            float yaw = Mathf.Clamp(Mathf.Atan2(side, Mathf.Max(0.01f, fwd)) * Mathf.Rad2Deg, -35f, 35f);
            return -AimDirection(current, pitch, yaw) * length;
        }

        // Початкова швидкість: протилежна натягу, росте з його довжиною за кривою pullCurve, з урахуванням снаряда й темпу.
        Vector3 LaunchVelocity()
        {
            float amount = Mathf.Clamp01(pull.magnitude / maxPull);
            if (amount < 1e-4f)
                return Vector3.zero;
            var info = ShapeOf(sequence[Mathf.Min(shotsTaken[current], sequence.Length - 1)]);
            float speed = Mathf.Pow(amount, pullCurve) * maxLaunchSpeed * flightTempo * info.Speed;
            return -pull.normalized * speed;
        }

        /// Сила ударів зведена до звичайного темпу, щоб швидший політ сам по собі не руйнував фортеці легше.
        public float ImpactScale => flightTempo;

        /// Додатковий множник ударів саме снарядом (на осідання блоків не діє, щоб фортеця не розсипалася сама).
        public float ProjectileImpactBoost => projectileImpactBoost;

        void AddTrail(GameObject go)
        {
            if (trailMaterial == null)
                return;
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.widthMultiplier = 0.55f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.minVertexDistance = 0.08f;
            var color = ZutColors.Light(ZutColors.Player(current));
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) },
            };
            trail.sharedMaterial = trailMaterial;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Launch()
        {
            var rb = projectile.Body;
            // Свій снаряд ніколи не руйнує власну фортецю, навіть якщо відскочить назад.
            var own = projectile.GetComponent<Collider>();
            foreach (var body in bodies)
                if (body != null && body.Owner == current)
                    Physics.IgnoreCollision(own, body.GetComponent<Collider>());
            rb.isKinematic = false;
            rb.WakeUp();
            rb.linearVelocity = LaunchVelocity();
            rb.angularVelocity = new Vector3((current == 0 ? 1f : -1f) * 3f * flightTempo, 0f, 0f);
            AddTrail(projectile.gameObject);
            shotsTaken[current]++;
            pull = Vector3.zero;
            quietTime = 0f;
            gameAudio.PlayMallet(14f);
            SetState(State.Flying);
        }

        /// Політ: чекаємо, поки все на полі заспокоїться (або мине максимальний час), і тоді хід завершується.
        void UpdateFlying()
        {
            if (Input.GetKeyDown(KeyCode.P))
            {
                Pause();
                return;
            }

            quietTime = IsEverythingQuiet() ? quietTime + Time.unscaledDeltaTime : 0f;
            bool settled = stateTime >= minFlightSeconds && quietTime >= quietSeconds;
            if (!settled && stateTime < maxFlightSeconds)
                return;

            if (projectile != null)
            {
                SpawnDebris(projectile.transform.position, projectileMaterials[current], 4);
                Destroy(projectile.gameObject);
                projectile = null;
            }
            EndTurn();
        }

        bool IsEverythingQuiet()
        {
            if (projectile != null && !IsQuiet(projectile.Body))
                return false;
            foreach (var body in bodies)
                if (body != null && !IsQuiet(body.Body))
                    return false;
            return true;
        }

        static bool IsQuiet(Rigidbody rb) =>
            rb.isKinematic || rb.IsSleeping() || (rb.linearVelocity.sqrMagnitude < 0.05f && rb.angularVelocity.sqrMagnitude < 0.25f);

        /// Кінець ходу: перевіряємо перемогу, інакше хід переходить до іншого гравця.
        void EndTurn()
        {
            // Цілі, що впали саме зараз, мають потрапити в рахунок до перевірки кінця матчу.
            CullOutOfBounds();
            if (IsMatchOver())
            {
                gameAudio.PlayGoal();
                SetState(State.Finished);
                return;
            }
            if (!singlePlayer)
                current = 1 - current;
            BeginTurn();
        }

        bool IsMatchOver()
        {
            if (singlePlayer)
                return targetsLeft[1] == 0 || shotsTaken[0] >= ShotLimit;
            // Підсумок підбивається лише після повного раунду (обидва зробили однаково пострілів),
            // щоб гравець 2, який стріляє другим, завжди мав шанс відповісти й зрівняти рахунок.
            if (shotsTaken[0] != shotsTaken[1])
                return false;
            // Хтось втратив усі цілі, або в обох скінчилися постріли.
            return targetsLeft[0] == 0 || targetsLeft[1] == 0 || shotsTaken[0] >= ShotLimit;
        }

        void Pause()
        {
            stateBeforePause = state;
            stateTimeBeforePause = stateTime;
            Time.timeScale = 0f;
            SetState(State.Paused);
        }

        /// Пауза: фізика зупинена (timeScale = 0). Кулак у кадрі тримається далі — вихід у меню,
        /// великий палець угору — продовжити.
        void UpdatePaused()
        {
            bool resume = Input.GetKeyDown(KeyCode.P);
            foreach (var hand in hands)
                resume |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            if (!resume)
                return;
            Time.timeScale = 1f;
            var back = stateBeforePause;
            SetState(back);
            // Таймер ходу (і час польоту) продовжуються з того місця, де їх зупинила пауза.
            stateTime = stateTimeBeforePause;
            if (back == State.Aiming)
                needRelease = HandOf(current).IsPinching;
        }

        /// Кінець матчу: великий палець угору — реванш на новій фортеці, кулак — меню.
        void UpdateFinished()
        {
            bool again = Input.GetKeyDown(KeyCode.Space);
            foreach (var hand in hands)
            {
                again |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                {
                    SceneManager.LoadScene(LobbyScene);
                    return;
                }
            }
            if (!again)
                return;
            StartMatch();
            BeginTurn();
        }

        // ---------- Події від фізичних тіл ----------

        public bool IsGround(Collider collider) => groundColliders.Contains(collider);

        /// Фортеці пошкоджуються лише під час польоту снаряда, а не від осідання між пострілами.
        public bool IsShotInFlight => state == State.Flying;

        /// Звук удару (не частіше ніж раз на 60 мс, щоб не було «тріску» при обвалі вежі).
        public void OnHit(SlingshotBody body, float damage)
        {
            WakeFort(body.Owner);
            if (Time.unscaledTime - lastHitSoundAt < 0.06f)
                return;
            lastHitSoundAt = Time.unscaledTime;
            gameAudio.PlayWall(damage * 3f);
        }

        /// Руйнування тіла: уламки, звук, рахунок (для цілей) і видалення зі сцени.
        public void Break(SlingshotBody body)
        {
            if (body == null || body.IsDestroyed)
                return;
            body.MarkDestroyed();
            bodies.Remove(body);
            WakeFort(body.Owner);

            var look = body.GetComponentInChildren<Renderer>()?.sharedMaterial;
            SpawnDebris(body.transform.position, look, body.Kind == BodyKind.Target ? 8 : 5);

            if (body.Kind == BodyKind.Target)
            {
                targetsLeft[body.Owner] = Mathf.Max(0, targetsLeft[body.Owner] - 1);
                // Очко отримує суперник власника фортеці (в одиночному режимі — гравець 1).
                points[singlePlayer ? 0 : 1 - body.Owner]++;
                gameAudio.PlayGoal();
            }
            else
            {
                gameAudio.PlayWall(12f);
            }
            Destroy(body.gameObject);
        }

        void WakeFort(int owner)
        {
            foreach (var b in bodies)
                if (b != null && b.Owner == owner && b.Body != null)
                    b.Body.WakeUp();
        }

        /// Тіла, що вилетіли за межі поля, прибираються. Ціль, що впала за край, теж зараховується.
        /// Ціль, що лежить на землі, теж зараховується — навіть якщо скотилася вже після польоту й «заснула»:
        /// від сплячого тіла зіткнень із землею більше не надходить, і без цієї перевірки вона б не рахувалася.
        /// До першого пострілу не рахується, щоб фортеця, що осідає на старті, не дарувала очок.
        void CullOutOfBounds()
        {
            bool anyShot = shotsTaken[0] + shotsTaken[1] > 0;
            for (int i = bodies.Count - 1; i >= 0; i--)
            {
                var body = bodies[i];
                if (body == null)
                {
                    bodies.RemoveAt(i);
                    continue;
                }
                var p = body.transform.position;
                if (anyShot && body.Kind == BodyKind.Target && p.y < GroundedTargetY)
                {
                    Break(body);
                    continue;
                }
                if (p.y > KillY && Mathf.Abs(p.x) < KillRange && Mathf.Abs(p.z) < KillRange)
                    continue;
                if (body.Kind == BodyKind.Target)
                    Break(body);
                else
                {
                    bodies.RemoveAt(i);
                    Destroy(body.gameObject);
                }
            }
            if (projectile != null && !projectile.Body.isKinematic)
            {
                var p = projectile.transform.position;
                if (p.y < KillY || Mathf.Abs(p.x) > KillRange || Mathf.Abs(p.z) > KillRange)
                {
                    Destroy(projectile.gameObject);
                    projectile = null;
                }
            }
        }

        // ---------- Візуальні ефекти ----------

        void SpawnDebris(Vector3 at, Material material, int count)
        {
            if (material == null)
                return;
            for (int i = 0; i < count; i++)
            {
                var piece = Visual(world, PrimitiveType.Cube, material);
                piece.name = "Debris";
                piece.position = at + (Vector3)(Random.insideUnitCircle * 0.3f);
                var scale = Vector3.one * Random.Range(0.12f, 0.28f);
                piece.localScale = scale;
                debris.Add(new Debris
                {
                    Piece = piece,
                    Velocity = new Vector3(Random.Range(-4f, 4f), Random.Range(2f, 7f), Random.Range(-2f, 1f)),
                    Spin = Random.insideUnitSphere * 720f,
                    Life = Random.Range(0.6f, 1.1f),
                    Scale = scale,
                });
            }
        }

        // Уламки летять за простою параболою і поступово зменшуються до нуля.
        void UpdateDebris(float dt)
        {
            for (int i = debris.Count - 1; i >= 0; i--)
            {
                var d = debris[i];
                d.Age += dt;
                if (d.Age >= d.Life || d.Piece == null)
                {
                    if (d.Piece != null)
                        Destroy(d.Piece.gameObject);
                    debris.RemoveAt(i);
                    continue;
                }
                d.Velocity += Physics.gravity * dt;
                d.Piece.position += d.Velocity * dt;
                d.Piece.Rotate(d.Spin * dt, Space.Self);
                d.Piece.localScale = d.Scale * (1f - d.Age / d.Life);
            }
        }

        /// Гумки й кишені обох рогаток, снаряд у кишені та точки траєкторії.
        void UpdateSlingshots(float dt)
        {
            bool aiming = state == State.Aiming || state == State.TurnIntro;
            for (int p = 0; p < 2; p++)
            {
                if (bands[p] == null)
                    continue;
                var rest = pouchRests[p].position;
                var target = aiming && p == current ? rest + pull : rest;
                // Кишеня плавно повертається на місце після пострілу.
                var pos = p == current ? Vector3.Lerp(pouch, target, 1f - Mathf.Exp(-30f * dt)) : rest;
                if (p == current)
                    pouch = pos;
                float facing = p == 0 ? 1f : -1f;
                bands[p].positionCount = 3;
                bands[p].SetPosition(0, prongTips[p * 2].position);
                bands[p].SetPosition(1, pos - new Vector3(0f, 0f, facing * 0.2f));
                bands[p].SetPosition(2, prongTips[p * 2 + 1].position);
            }

            if (aiming && projectile != null && projectile.Body.isKinematic)
                projectile.transform.position = pouch;

            bool showDots = state == State.Aiming && pull.magnitude >= minPull;
            if (showDots)
            {
                var velocity = LaunchVelocity();
                var origin = pouchRests[current].position + pull;
                var gravity = Physics.gravity;
                for (int i = 0; i < aimDots.Count; i++)
                {
                    // Крок у часі ділиться на темп, щоб точки покривали той самий відрізок траєкторії.
                    float t = (i + 1) * 0.07f / flightTempo;
                    aimDots[i].position = origin + velocity * t + 0.5f * gravity * t * t;
                    aimDots[i].GetComponent<Renderer>().sharedMaterial = dotMaterials[current];
                }
            }
            foreach (var dot in aimDots)
                if (dot.gameObject.activeSelf != showDots)
                    dot.gameObject.SetActive(showDots);
        }

        // ---------- Інтерфейс ----------

        void UpdateView()
        {
            // Рахунок: ● — збита ціль суперника, ○ — ще стоїть; плюс кількість пострілів, що лишилися.
            int playerCount = singlePlayer ? 1 : 2;
            for (int p = 0; p < 2; p++)
            {
                if (scoreTexts[p] == null)
                    continue;
                if (p >= playerCount)
                {
                    scoreTexts[p].text = "";
                    continue;
                }
                int total = points[p] + targetsLeft[singlePlayer ? 1 : 1 - p];
                scoreTexts[p].text = $"Gracz {p + 1}   {Dots(points[p], total)}   Strzały: {ShotLimit - shotsTaken[p]}";
            }

            bool inTurn = state == State.Aiming || state == State.Flying || state == State.TurnIntro;
            for (int p = 0; p < dimQuads.Length; p++)
                dimQuads[p].gameObject.SetActive(inTurn && !singlePlayer && p != current);
            if (inTurn)
            {
                var info = ShapeOf(sequence[Mathf.Clamp(shotsTaken[current] - (state == State.Flying ? 1 : 0), 0, sequence.Length - 1)]);
                int left = Mathf.Max(0, Mathf.CeilToInt(turnSeconds - (state == State.Aiming ? stateTime : 0f)));
                turnText.text = singlePlayer ? $"Strzał {Mathf.Min(shotsTaken[0] + (state == State.Flying ? 0 : 1), ShotLimit)}/{ShotLimit}"
                    : $"Tura: Gracz {current + 1}";
                if (state == State.Aiming)
                    turnText.text += $"   {left / 60}:{left % 60:00}";
                turnText.color = ZutColors.Light(ZutColors.Player(current));
                shapeText.text = $"Pocisk: {info.Name} – {info.Description}";
            }
            else
            {
                turnText.text = "";
                shapeText.text = "";
            }

            string message = "", detail = "";
            switch (state)
            {
                case State.Waiting:
                    message = hands.Length == 1 ? "Pokaż otwartą dłoń" : "Pokażcie otwarte dłonie";
                    detail = receiver.IsReceiving ? ReadinessText() + "\nTrzymaj pięść: menu"
                        : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                        : "Brak danych z trackera. Spacja: gra myszą";
                    break;
                case State.TurnIntro:
                    message = singlePlayer ? "Strzelaj!" : $"Gracz {current + 1}";
                    detail = (turnNote.Length > 0 ? turnNote + "\n" : "") +
                             $"Forteca: {SlingshotLevels.Names[layout]}. Złap pocisk szczypnięciem, odciągnij i puść";
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = "Kciuk w górę: wznów. Trzymaj pięść: menu";
                    break;
                case State.Finished:
                    message = WinnerText();
                    detail = (singlePlayer ? $"Zbite cele: {points[0]}/{targetsAtStart}" : $"Wynik {points[0]} : {points[1]}") +
                             "\nKciuk w górę: rewanż. Pięść: menu";
                    break;
            }
            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);
            guide.SetVisible(state == State.Waiting || state == State.Paused);

            hintText.text = state == State.Aiming ? AimHint() : "";
        }

        static string Dots(int filled, int total)
        {
            var text = "";
            for (int i = 0; i < total; i++)
                text += i < filled ? "●" : "○";
            return text;
        }

        string WinnerText()
        {
            if (singlePlayer)
                return targetsLeft[1] == 0 ? "Wszystkie cele zbite!" : "Koniec strzałów";
            if (points[0] == points[1])
                return "Remis!";
            return $"Wygrywa Gracz {(points[0] > points[1] ? 1 : 2)}!";
        }

        string AimHint()
        {
            var hand = HandOf(current);
            if (!hand.IsPresent && receiver.IsReceiving)
                return $"Gracz {current + 1}: pokaż dłoń";
            if (needRelease)
                return "Rozłącz palce, a potem złap pocisk";
            if (pulling && pullByDepth)
                return pull.magnitude < minPull ? "Odciągnij dłoń do siebie" : "Niżej – wyżej strzał. Puść palce, aby strzelić";
            if (pulling && pullByMouse && behindView)
                return pull.magnitude < minPull ? "Ciągnij mysz w dół" : "W bok: kąt. Puść przycisk, aby strzelić";
            if (pulling)
                return pull.magnitude < minPull ? "Odciągnij dalej" : "Puść palce, aby strzelić";
            return hand.HasDepth ? "Złap pocisk szczypnięciem i odciągnij dłoń do siebie"
                : "Złącz kciuk i palec wskazujący, aby złapać pocisk";
        }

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
    }
}
