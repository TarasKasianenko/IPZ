using System;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.Rendering;

namespace IPZ.Lobby
{
    // Заставка лобі («режим привернення уваги»): космос із зірками, астероїдами, планетами й падаючими зірками.
    // Руки перед камерою стають світними точками, що розштовхують зірки й астероїди, а щипок пускає ударну хвилю.
    // Підняти долоню й потримати (або клацнути мишею) — перехід до меню. Без активності меню знову змінюється заставкою.
    [RequireComponent(typeof(HandTrackingReceiver))]
    public class AttractMode : MonoBehaviour
    {
        // Номери точок руки MediaPipe, ідентифікатори властивостей шейдера.
        const int Wrist = 0, ThumbTip = 4, IndexTip = 8, MiddleKnuckle = 9;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        // Заставка показується лише при першому запуску лобі; після повернення з гри одразу відкривається меню.
        static bool startedOnce;

        // Дані однієї зірки: зсув від рук (push), колір, розмір, «глибина» для паралаксу і випадкове зерно для мерехтіння.
        class Star
        {
            public Transform transform;
            public Renderer renderer;
            public Vector3 push;
            public Color color;
            public float size, depth, seed;
        }

        // Астероїд летить і обертається; руки можуть його відштовхнути.
        class Asteroid
        {
            public Transform transform;
            public Vector3 velocity, spinAxis;
            public float speed, spin;
        }

        // Планета повільно обертається.
        class Planet
        {
            public Transform transform;
            public float spin;
        }

        // Ударна хвиля від щипка: розширюється й згасає за ringSeconds.
        class Ring
        {
            public Transform transform;
            public Renderer renderer;
            public float age = float.PositiveInfinity;
        }

        // Посилання, які заповнює генератор сцени лобі.
        [Header("Scene")]
        [SerializeField] Camera view;
        [SerializeField] GameObject menuRoot;
        [SerializeField] GameObject attractRoot;
        [SerializeField] TextMesh prompt;
        [SerializeField] Transform progressFill;
        [SerializeField] float progressWidth = 8f;

        [Header("Materials")]
        [SerializeField] Material backgroundMaterial;
        [SerializeField] Material additiveMaterial;
        [SerializeField] Material asteroidMaterial;
        [SerializeField] Material planetMaterial;
        [SerializeField] Material shadeMaterial;
        [SerializeField] Color spaceColor = new Color(0.005f, 0.01f, 0.035f);
        [SerializeField] Color nebulaA = new Color(0.35f, 0.08f, 0.45f);
        [SerializeField] Color nebulaB = new Color(0.02f, 0.25f, 0.45f);

        // Скільки тримати руку, щоб прокинутися, і через скільки секунд бездіяльності знову показати заставку.
        [Header("Timing")]
        [SerializeField] float wakeSeconds = 1.2f;
        [SerializeField] float idleSeconds = 30f;

        // Кількість і поведінка космічних об'єктів.
        [Header("Space")]
        [SerializeField] Vector2 halfExtents = new Vector2(11f, 6.2f);
        [SerializeField] int starCount = 160;
        [SerializeField] int asteroidCount = 10;
        [SerializeField] float driftSpeed = 0.6f;
        [SerializeField] float pushRadius = 3.5f;
        [SerializeField] float pushStrength = 9f;
        [SerializeField] float pullRadius = 6f;
        [SerializeField] float shootingStarEvery = 4f;

        [Header("Shockwaves")]
        [SerializeField] int ringCount = 14;
        [SerializeField] float ringSeconds = 1.2f;
        [SerializeField] float ringSpacing = 0.8f;

        // Як рука з кадру камери відображається на екран (як у HandPointer).
        [Header("Hands")]
        [SerializeField] float edgeMargin = 0.15f;
        [SerializeField] float cameraAspect = 4f / 3f;

        readonly Vector3[] points = new Vector3[HandTrackingReceiver.LandmarkCount];
        // Видимі зараз руки у світових координатах заставки, чи щипок, і де востаннє була ударна хвиля.
        readonly Vector3[] hands = new Vector3[HandTrackingReceiver.HandCount];
        readonly bool[] pinching = new bool[HandTrackingReceiver.HandCount];
        readonly Vector3[] lastRingAt = new Vector3[HandTrackingReceiver.HandCount];
        HandTrackingReceiver receiver;
        MaterialPropertyBlock block;
        Star[] stars;
        Asteroid[] asteroids;
        Planet[] planets;
        Ring[] rings;
        Transform[] handGlows;
        Transform shootingStar;
        Renderer shootingStarRenderer;
        Vector3 shootingStarVelocity;
        float shootingStarAge = float.PositiveInfinity, nextShootingStar;
        Material nebulaNear, nebulaFar;
        Color promptColor;
        int handCount, nextRing;
        float hold, lastActivity;
        Vector3 lastMouse;

        // Чи показується заставка; подія Started сповіщає меню, що воно сховане й треба скинути його стан.
        public static bool ForceNextStart { get; set; }
        public bool IsActive { get; private set; }
        public event Action Started;

        // Створюємо весь космос один раз; при першому запуску або після бездіяльності в грі показуємо заставку.
        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            block = new MaterialPropertyBlock();
            promptColor = prompt.color;
            lastMouse = Input.mousePosition;
            lastActivity = Time.unscaledTime;
            BuildSky();
            SpawnPlanets();
            SpawnStars();
            SpawnAsteroids();
            SpawnEffects();
            bool showAttract = !startedOnce || ForceNextStart;
            ForceNextStart = false;
            SetActive(showAttract);
            startedOnce = true;
        }

        // У заставці: накопичуємо час утримання руки (або клік) і анімуємо космос.
        // У меню: стежимо за активністю, і після idleSeconds без рук і миші знову вмикаємо заставку.
        void Update()
        {
            ReadHands();
            bool mouseUsed = ReadMouse(out bool clicked);

            if (IsActive)
            {
                hold = handCount > 0 ? hold + Time.unscaledDeltaTime : Mathf.Max(0f, hold - 2f * Time.unscaledDeltaTime);
                if (hold >= wakeSeconds || clicked)
                {
                    SetActive(false);
                    return;
                }
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                UpdateSky(dt);
                UpdateStars(dt);
                UpdateAsteroids(dt);
                UpdateShootingStar(dt);
                UpdateHands(dt);
                UpdatePrompt();
            }
            else
            {
                if (handCount > 0 || mouseUsed)
                    lastActivity = Time.unscaledTime;
                if (Time.unscaledTime - lastActivity > idleSeconds)
                    SetActive(true);
            }
        }

        // Перемикання між заставкою і меню.
        void SetActive(bool active)
        {
            IsActive = active;
            hold = 0f;
            lastActivity = Time.unscaledTime;
            attractRoot.SetActive(active);
            menuRoot.SetActive(!active);
            if (active)
                Started?.Invoke();
        }

        // Зчитуємо всі видимі руки: центр долоні → точка на екрані, плюс чи зведені пальці (щипок).
        void ReadHands()
        {
            handCount = 0;
            for (int i = 0; i < HandTrackingReceiver.HandCount; i++)
            {
                if (!receiver.TryGetHand(i, points))
                    continue;
                var palm = (points[Wrist] + points[MiddleKnuckle]) * 0.5f;
                hands[handCount] = ToWorld(new Vector2(Remap(palm.x), Remap(palm.y)));
                float size = Distance(points[Wrist], points[MiddleKnuckle]);
                pinching[handCount] = size > 1e-4f && Distance(points[ThumbTip], points[IndexTip]) / size < 0.3f;
                handCount++;
            }
        }

        // Будь-яка дія мишею чи клавіатурою вважається активністю; клік або клавіша — ще й «прокинутися».
        bool ReadMouse(out bool clicked)
        {
            clicked = Input.GetMouseButtonDown(0) || Input.anyKeyDown;
            bool moved = Input.mousePosition != lastMouse;
            lastMouse = Input.mousePosition;
            return clicked || moved || Input.mouseScrollDelta.y != 0f;
        }

        // Тло: темне небо з двома шарами туманностей (згенеровані текстури).
        void BuildSky()
        {
            var background = new Material(backgroundMaterial);
            background.SetColor(BaseColor, spaceColor);
            CreateQuad("Space", background, new Vector3(0f, 0f, 20f), new Vector2(90f, 54f));

            nebulaFar = AdditiveMaterial(NebulaTexture(nebulaA, nebulaB, 1), new Color(0.55f, 0.55f, 0.55f));
            nebulaFar.mainTextureScale = new Vector2(1.2f, 0.8f);
            nebulaNear = AdditiveMaterial(NebulaTexture(nebulaB, nebulaA, 2), new Color(0.35f, 0.35f, 0.35f));
            nebulaNear.mainTextureScale = new Vector2(1.6f, 1f);
            CreateQuad("Nebula Far", nebulaFar, new Vector3(0f, 0f, 18f), new Vector2(80f, 48f));
            CreateQuad("Nebula Near", nebulaNear, new Vector3(0f, 0f, 16f), new Vector2(76f, 46f));
        }

        // Кілька планет із різними реалістичними текстурами; тінь кожної покриває нічний бік із позиції камери.
        void SpawnPlanets()
        {
            planets = new[]
            {
                CreatePlanet("Planet Terra", new Vector3(-15f, 6.5f, 14f), 7f, new Color(0.24f, 0.58f, 0.52f), new Color(0.06f, 0.16f, 0.34f), false, true),
                CreatePlanet("Planet Giant", new Vector3(14f, -7f, 12f), 5f, new Color(0.45f, 0.72f, 0.88f), new Color(0.11f, 0.22f, 0.42f), true, false),
            };
        }

        Planet CreatePlanet(string name, Vector3 position, float size, Color light, Color dark, bool ringed, bool terrestrial)
        {
            var material = new Material(planetMaterial);
            material.SetTexture(BaseMap, terrestrial ? TerrestrialPlanetTexture(light, dark) : PlanetTexture(light, dark));
            var sphere = CreatePart(attractRoot.transform, PrimitiveType.Sphere, material, position, Vector3.one * size,
                new Vector3(20f, 0f, -15f));
            sphere.name = name;

            var halo = AdditiveMaterial(HaloTexture(), light * 0.6f);
            CreatePart(attractRoot.transform, PrimitiveType.Quad, halo, position, Vector3.one * size * 1.45f, Vector3.zero).name = $"{name} Halo";

            float radius = size * 0.5f;
            var cameraLocal = attractRoot.transform.InverseTransformPoint(view.transform.position);
            float distance = Vector3.Distance(cameraLocal, position);
            var towardCamera = (cameraLocal - position) / distance;
            float shadeDistance = distance - radius - 0.05f;
            float shadeSize = 2f * radius * shadeDistance / Mathf.Sqrt(distance * distance - radius * radius);
            var shade = new Material(shadeMaterial);
            shade.SetTexture(BaseMap, ShadeTexture());
            var shadeQuad = CreatePart(attractRoot.transform, PrimitiveType.Quad, shade, position + towardCamera * (radius + 0.05f),
                Vector3.one * shadeSize, Vector3.zero);
            shadeQuad.name = $"{name} Shade";
            shadeQuad.localRotation = Quaternion.LookRotation(-towardCamera);
            if (ringed)
            {
                var ring = AdditiveMaterial(RingTexture(0.75f, 0.12f), new Color(0.35f, 0.6f, 0.6f));
                var quad = CreatePart(attractRoot.transform, PrimitiveType.Quad, ring, position, Vector3.one * size * 2.1f,
                    new Vector3(72f, 0f, -18f));
                quad.name = $"{name} Ring";
            }
            return new Planet { transform = sphere, spin = UnityEngine.Random.Range(4f, 8f) };
        }

        // Зірки різного розміру й відтінку; «глибші» (ближчі) зірки більші.
        void SpawnStars()
        {
            var material = AdditiveMaterial(StarTexture(), Color.white);
            stars = new Star[starCount];
            for (int i = 0; i < starCount; i++)
            {
                float depth = UnityEngine.Random.value;
                float size = Mathf.Lerp(0.06f, 0.22f, depth * depth) * UnityEngine.Random.Range(0.7f, 1.3f);
                var transform = CreateQuad($"Star {i}", material, new Vector3(
                    UnityEngine.Random.Range(-halfExtents.x - 1f, halfExtents.x + 1f),
                    UnityEngine.Random.Range(-halfExtents.y - 1f, halfExtents.y + 1f),
                    Mathf.Lerp(8f, 0f, depth)), Vector2.one * size);
                float tint = UnityEngine.Random.value;
                stars[i] = new Star
                {
                    transform = transform,
                    renderer = transform.GetComponent<Renderer>(),
                    size = size,
                    depth = depth,
                    seed = UnityEngine.Random.Range(0f, 100f),
                    color = tint < 0.2f ? new Color(0.7f, 0.8f, 1.6f)
                        : tint < 0.35f ? new Color(1.6f, 1.2f, 0.8f)
                        : new Color(1.3f, 1.3f, 1.4f),
                };
            }
        }

        // Астероїди з кам'янистими текстурами, що дрейфують у різних напрямках.
        void SpawnAsteroids()
        {
            var rocks = new[]
            {
                RockMaterial(new Color(0.75f, 0.55f, 0.4f), 1),
                RockMaterial(new Color(0.55f, 0.6f, 0.75f), 2),
                RockMaterial(new Color(0.8f, 0.45f, 0.55f), 3),
            };
            asteroids = new Asteroid[asteroidCount];
            for (int i = 0; i < asteroidCount; i++)
            {
                float size = UnityEngine.Random.Range(0.35f, 0.9f);
                var rock = rocks[i % rocks.Length];
                var transform = CreatePart(attractRoot.transform, PrimitiveType.Sphere, rock, new Vector3(
                    UnityEngine.Random.Range(-halfExtents.x, halfExtents.x),
                    UnityEngine.Random.Range(-halfExtents.y, halfExtents.y),
                    UnityEngine.Random.Range(0.5f, 3f)),
                    new Vector3(size * UnityEngine.Random.Range(0.8f, 1.2f), size * UnityEngine.Random.Range(0.6f, 0.9f), size),
                    UnityEngine.Random.rotation.eulerAngles);
                transform.name = $"Asteroid {i}";
                for (int k = 0; k < 2; k++)
                {
                    var lump = CreatePart(transform, PrimitiveType.Sphere, rock,
                        UnityEngine.Random.onUnitSphere * 0.3f, Vector3.one * UnityEngine.Random.Range(0.5f, 0.75f), Vector3.zero);
                    lump.name = "Lump";
                }
                var direction = UnityEngine.Random.insideUnitCircle.normalized;
                float speed = driftSpeed * UnityEngine.Random.Range(0.5f, 1.2f);
                asteroids[i] = new Asteroid
                {
                    transform = transform,
                    speed = speed,
                    velocity = new Vector3(direction.x, direction.y * 0.5f, 0f) * speed,
                    spinAxis = UnityEngine.Random.onUnitSphere,
                    spin = UnityEngine.Random.Range(15f, 60f),
                };
            }
        }

        // Пули об'єктів для ударних хвиль, світіння рук і падаючої зірки (створюються заздалегідь, щоб не смикати пам'ять).
        void SpawnEffects()
        {
            var ringMaterial = AdditiveMaterial(RingTexture(0.85f, 0.06f), Color.white);
            rings = new Ring[ringCount];
            for (int i = 0; i < ringCount; i++)
            {
                var transform = CreateQuad($"Shockwave {i}", ringMaterial, new Vector3(0f, 0f, -0.5f), Vector2.zero);
                transform.gameObject.SetActive(false);
                rings[i] = new Ring { transform = transform, renderer = transform.GetComponent<Renderer>() };
            }

            var glow = AdditiveMaterial(StarTexture(), new Color(0.9f, 0.85f, 1.4f));
            handGlows = new Transform[HandTrackingReceiver.HandCount];
            for (int i = 0; i < handGlows.Length; i++)
            {
                handGlows[i] = CreateQuad($"Hand {i}", glow, new Vector3(0f, 0f, -0.6f), Vector2.one * 1.8f);
                handGlows[i].gameObject.SetActive(false);
            }

            shootingStar = CreateQuad("Shooting Star", AdditiveMaterial(StreakTexture(), Color.white), Vector3.zero, new Vector2(4f, 0.12f));
            shootingStarRenderer = shootingStar.GetComponent<Renderer>();
            shootingStar.gameObject.SetActive(false);
            nextShootingStar = Time.unscaledTime + 2f;
        }

        // Туманності повільно пливуть і «дихають».
        void UpdateSky(float dt)
        {
            float time = Time.unscaledTime;
            nebulaFar.mainTextureOffset = new Vector2(time * 0.002f, time * 0.001f);
            nebulaNear.mainTextureOffset = new Vector2(time * 0.004f, -time * 0.0015f);
            foreach (var planet in planets)
                planet.transform.Rotate(Vector3.up, planet.spin * dt, Space.Self);
        }

        // Зірки дрейфують, загортаються по краях екрана, розштовхуються руками й мерехтять (сильніше, коли їх штовхнули).
        void UpdateStars(float dt)
        {
            float time = Time.unscaledTime;
            float spanX = halfExtents.x + 1f, spanY = halfExtents.y + 1f;
            foreach (var star in stars)
            {
                var p = star.transform.localPosition;
                p.x -= driftSpeed * (0.2f + star.depth) * dt;

                var target = Vector3.zero;
                for (int h = 0; h < handCount; h++)
                {
                    var offset = p - hands[h];
                    offset.z = 0f;
                    float distance = offset.magnitude;
                    if (distance < 1e-3f)
                        continue;
                    var away = offset / distance;
                    if (pinching[h] && distance < pullRadius)
                    {
                        float strength = 1f - distance / pullRadius;
                        var swirl = new Vector3(-away.y, away.x, 0f);
                        target += (swirl * 3f - away * 1.5f * Mathf.Clamp01(distance - 0.5f)) * strength;
                    }
                    else if (!pinching[h] && distance < pushRadius)
                        target += away * pushStrength * (1f - distance / pushRadius);
                }
                star.push = Vector3.Lerp(star.push, target, 1f - Mathf.Exp(-4f * dt));
                p += star.push * (0.4f + star.depth) * dt;

                if (p.x < -spanX) { p.x += 2f * spanX; p.y = UnityEngine.Random.Range(-spanY, spanY); }
                else if (p.x > spanX) p.x -= 2f * spanX;
                if (p.y < -spanY) p.y += 2f * spanY;
                else if (p.y > spanY) p.y -= 2f * spanY;
                star.transform.localPosition = p;

                float twinkle = 0.55f + 0.45f * Mathf.Sin(time * (1.5f + star.seed % 3f) + star.seed);
                float excite = Mathf.Clamp01(star.push.magnitude * 0.25f);
                star.transform.localScale = Vector3.one * star.size * (1f + excite);
                block.SetColor(BaseColor, star.color * (twinkle + excite));
                star.renderer.SetPropertyBlock(block);
            }
        }

        // Астероїди летять, обертаються й відскакують від рук; за межами екрана з'являються з протилежного боку.
        void UpdateAsteroids(float dt)
        {
            foreach (var a in asteroids)
            {
                var p = a.transform.localPosition;
                var desired = a.velocity.normalized * a.speed;
                for (int h = 0; h < handCount; h++)
                {
                    var offset = p - hands[h];
                    offset.z = 0f;
                    float distance = offset.magnitude;
                    if (distance < 1e-3f)
                        continue;
                    var away = offset / distance;
                    if (pinching[h] && distance < pullRadius)
                        desired += (new Vector3(-away.y, away.x, 0f) * 2.5f - away * Mathf.Clamp01(distance - 1.2f) * 2f)
                                   * (1f - distance / pullRadius);
                    else if (!pinching[h] && distance < pushRadius)
                        desired += away * pushStrength * (1f - distance / pushRadius);
                }

                a.velocity = Vector3.Lerp(a.velocity, desired, 1f - Mathf.Exp(-1.5f * dt));
                if (a.velocity.sqrMagnitude < 0.01f)
                    a.velocity = UnityEngine.Random.insideUnitCircle.normalized * a.speed;
                p += a.velocity * dt;
                p.x = Wrap(p.x, halfExtents.x + 1.5f);
                p.y = Wrap(p.y, halfExtents.y + 1.5f);
                a.transform.localPosition = p;
                a.transform.Rotate(a.spinAxis, (a.spin + a.velocity.magnitude * 20f) * dt, Space.World);
            }
        }

        // Час від часу через небо пролітає падаюча зірка, що плавно з'являється й зникає.
        void UpdateShootingStar(float dt)
        {
            float time = Time.unscaledTime;
            if (shootingStarAge > 1.2f && time >= nextShootingStar)
            {
                shootingStarAge = 0f;
                nextShootingStar = time + shootingStarEvery * UnityEngine.Random.Range(0.6f, 1.6f);
                float fromLeft = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                var start = new Vector3(fromLeft * UnityEngine.Random.Range(2f, halfExtents.x),
                    UnityEngine.Random.Range(1f, halfExtents.y), 6f);
                shootingStarVelocity = new Vector3(-fromLeft * 16f, -UnityEngine.Random.Range(4f, 8f), 0f);
                shootingStar.localPosition = start;
                float angle = Mathf.Atan2(shootingStarVelocity.y, shootingStarVelocity.x) * Mathf.Rad2Deg;
                shootingStar.localRotation = Quaternion.Euler(0f, 0f, angle);
                shootingStar.gameObject.SetActive(true);
            }
            if (shootingStarAge > 1.2f)
                return;

            shootingStarAge += dt;
            shootingStar.localPosition += shootingStarVelocity * dt;
            float fade = Mathf.Sin(Mathf.Clamp01(shootingStarAge / 1.2f) * Mathf.PI);
            block.SetColor(BaseColor, new Color(1.4f, 1.4f, 1.6f) * fade);
            shootingStarRenderer.SetPropertyBlock(block);
            if (shootingStarAge > 1.2f)
                shootingStar.gameObject.SetActive(false);
        }

        // Світні точки рук пульсують; щипок запускає ударну хвилю (не частіше, ніж рука зрушить на певну відстань).
        void UpdateHands(float dt)
        {
            float time = Time.unscaledTime;
            for (int i = 0; i < handGlows.Length; i++)
            {
                bool visible = i < handCount;
                var glow = handGlows[i];
                if (glow.gameObject.activeSelf != visible)
                {
                    glow.gameObject.SetActive(visible);
                    if (visible)
                    {
                        glow.localPosition = new Vector3(hands[i].x, hands[i].y, glow.localPosition.z);
                        lastRingAt[i] = hands[i];
                        SpawnRing(hands[i]);
                    }
                }
                if (!visible)
                    continue;

                var target = new Vector3(hands[i].x, hands[i].y, glow.localPosition.z);
                glow.localPosition = Vector3.Lerp(glow.localPosition, target, 1f - Mathf.Exp(-18f * dt));
                float pulse = 1f + 0.08f * Mathf.Sin(time * 6f);
                glow.localScale = Vector3.one * (pinching[i] ? 1.2f : 1.8f) * pulse;
                glow.localRotation = Quaternion.Euler(0f, 0f, time * (pinching[i] ? 120f : 15f));
                if ((hands[i] - lastRingAt[i]).magnitude > ringSpacing)
                {
                    lastRingAt[i] = hands[i];
                    SpawnRing(hands[i]);
                }
            }

            foreach (var ring in rings)
            {
                if (ring.age >= ringSeconds)
                    continue;
                ring.age += dt;
                float t = Mathf.Clamp01(ring.age / ringSeconds);
                if (t >= 1f)
                {
                    ring.transform.gameObject.SetActive(false);
                    continue;
                }
                ring.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 3.6f, 1f - (1f - t) * (1f - t));
                block.SetColor(BaseColor, new Color(0.55f, 0.45f, 0.95f) * (1f - t));
                ring.renderer.SetPropertyBlock(block);
            }
        }

        // Наступна вільна ударна хвиля з пулу стартує в точці руки.
        void SpawnRing(Vector3 position)
        {
            var ring = rings[nextRing];
            nextRing = (nextRing + 1) % rings.Length;
            ring.age = 0f;
            ring.transform.localPosition = new Vector3(position.x, position.y, -0.5f);
            ring.transform.localScale = Vector3.zero;
            ring.transform.gameObject.SetActive(true);
        }

        // Смужка прогресу утримання руки та підказка, що робити (мерехтить, поки рук немає).
        void UpdatePrompt()
        {
            float fill = Mathf.Clamp01(hold / wakeSeconds);
            progressFill.localScale = new Vector3(progressWidth * fill, progressFill.localScale.y, 1f);
            progressFill.localPosition = new Vector3(-progressWidth * 0.5f * (1f - fill), progressFill.localPosition.y,
                progressFill.localPosition.z);

            prompt.text = handCount > 0 ? "Trzymaj dłoń w górze…"
                : receiver.IsReceiving ? "Podnieś dłoń przed kamerą, aby zacząć"
                : "Kliknij, aby zacząć";
            var color = promptColor;
            color.a = handCount > 0 ? 1f : 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 2.5f);
            prompt.color = color;
        }

        // Матеріали створюються з шаблонів сцени з підставленою згенерованою текстурою.
        Material RockMaterial(Color color, int seed)
        {
            var material = new Material(asteroidMaterial);
            material.SetTexture(BaseMap, RockTexture(color, seed));
            material.SetColor(BaseColor, Color.white);
            return material;
        }

        Material AdditiveMaterial(Texture texture, Color tint)
        {
            var material = new Material(additiveMaterial);
            material.SetTexture(BaseMap, texture);
            material.SetColor(BaseColor, tint);
            return material;
        }

        // Плоский прямокутник (для спрайтів-ефектів) у корені заставки.
        Transform CreateQuad(string name, Material material, Vector3 position, Vector2 size)
        {
            var quad = CreatePart(attractRoot.transform, PrimitiveType.Quad, material, position, new Vector3(size.x, size.y, 1f), Vector3.zero);
            quad.name = name;
            return quad;
        }

        static Transform CreatePart(Transform parent, PrimitiveType type, Material material, Vector3 position, Vector3 scale,
            Vector3 rotation)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = Quaternion.Euler(rotation);
            part.transform.localScale = scale;
            return part.transform;
        }

        // Процедурна туманність із періодичного багатооктавного шуму (без швів при повторенні).
        static Texture2D NebulaTexture(Color first, Color second, int seed)
        {
            return Generate(512, 512, TextureWrapMode.Repeat, (u, v) =>
            {
                float n1 = FbmSeamless(u, v, 3, seed, 5);
                float n2 = FbmSeamless(u + n1 * 0.12f, v - n1 * 0.1f, 4, seed + 37, 5);
                float a = Mathf.Pow(Mathf.Clamp01(n1 * 1.45f - 0.34f), 1.9f);
                float b = Mathf.Pow(Mathf.Clamp01(n2 * 1.5f - 0.38f), 2.1f);
                var c = first * a + second * b;
                c.a = Mathf.Clamp01(Mathf.Max(c.r, Mathf.Max(c.g, c.b)) * 1.1f);
                return c;
            });
        }

        // Океанічно-континентальна планета з хмарами та полярними шапками.
        static Texture2D TerrestrialPlanetTexture(Color landColor, Color oceanColor)
        {
            int seed = 409;
            var shallow = Color.Lerp(oceanColor, landColor, 0.35f);
            var highland = Color.Lerp(landColor, new Color(0.55f, 0.62f, 0.56f), 0.45f);
            var cloudColor = new Color(0.84f, 0.9f, 0.97f);
            return Generate(512, 256, TextureWrapMode.Repeat, (u, v) =>
            {
                float lon = u * 2f * Mathf.PI;
                float lat = (v - 0.5f) * Mathf.PI;
                Vector3 p = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));

                float elev = Fbm3D(p * 2.6f, seed, 5);
                float detail = Fbm3D(p * 9f, seed + 17, 3);
                float clouds = Mathf.Pow(Mathf.Clamp01(Fbm3D(p * 3.8f + new Vector3(0.4f, 0.1f, -0.3f), seed + 91, 4) * 1.45f - 0.42f), 1.6f);

                Color c;
                if (elev < 0.48f)
                    c = Color.Lerp(oceanColor, shallow, Mathf.Clamp01((elev - 0.34f) / 0.14f));
                else
                    c = Color.Lerp(landColor, highland, Mathf.Clamp01((elev - 0.48f) / 0.25f + (detail - 0.5f) * 0.3f));

                float ice = Mathf.Clamp01((Mathf.Abs(v - 0.5f) * 2f - 0.78f + (detail - 0.5f) * 0.12f) * 6f);
                c = Color.Lerp(c, cloudColor, ice * 0.85f);
                c = Color.Lerp(c, cloudColor, clouds * 0.65f);
                c.a = 1f;
                return c;
            });
        }

        // Реалістичний газовий гігант: вихрові атмосферні смуги, шторми й потемніння до полюсів.
        static Texture2D PlanetTexture(Color light, Color dark)
        {
            int seed = light.GetHashCode() & 0xFFFF;
            var mid = Color.Lerp(dark, light, 0.52f);
            var accent = Color.Lerp(light, ZutColors.White, 0.32f);
            return Generate(512, 256, TextureWrapMode.Repeat, (u, v) =>
            {
                float lon = u * 2f * Mathf.PI;
                float lat = (v - 0.5f) * Mathf.PI;
                Vector3 p = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));

                float warp = Fbm3D(p * 2.4f, seed, 4) * 0.18f;
                float fine = Fbm3D(p * 7.5f + new Vector3(warp, -warp, warp), seed + 19, 4);
                float storm = Mathf.Pow(Mathf.Clamp01(Fbm3D(p * 4.2f, seed + 71, 3)), 3f);

                float bandCoord = (v + warp * 0.55f) * 14f;
                float band = Mathf.Sin(bandCoord) * 0.5f + 0.5f;
                float subBand = Mathf.Sin(bandCoord * 2.7f + fine * 3f) * 0.5f + 0.5f;

                float t = Mathf.Clamp01(band * 0.55f + subBand * 0.25f + fine * 0.3f - 0.1f);
                var c = t < 0.5f ? Color.Lerp(dark, mid, t * 2f) : Color.Lerp(mid, light, (t - 0.5f) * 2f);
                c = Color.Lerp(c, accent, storm * 0.45f);

                float polar = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(v - 0.5f) * 2f, 3.2f) * 0.35f);
                c *= polar;
                c.a = 1f;
                return c;
            });
        }

        // Реалістичний кам'янистий астероїд: 3D fBM-рельєф, кратери з валами й тінями.
        static Texture2D RockTexture(Color color, int seed)
        {
            var random = new System.Random(seed);
            var craters = new Vector3[22];
            for (int i = 0; i < craters.Length; i++)
                craters[i] = new Vector3((float)random.NextDouble(), 0.12f + 0.76f * (float)random.NextDouble(),
                    0.018f + 0.055f * (float)random.NextDouble());
            var light = new Vector3(-0.55f, 0.55f, -0.62f).normalized;

            return Generate(256, 128, TextureWrapMode.Repeat, (u, v) =>
            {
                float lon = u * 2f * Mathf.PI, lat = (v - 0.5f) * Mathf.PI;
                var normal = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                float n = Fbm3D(normal * 5.2f, seed, 4);
                float micro = Fbm3D(normal * 16f, seed + 53, 3);
                float lit = 0.28f + 0.92f * Mathf.Max(0f, Vector3.Dot(normal, -light) + (n - 0.5f) * 0.35f);
                float grain = 0.78f + 0.35f * n + 0.14f * (micro - 0.5f);
                float crater = 1f;
                foreach (var c in craters)
                {
                    float du = Mathf.Min(Mathf.Abs(u - c.x), 1f - Mathf.Abs(u - c.x)) * 2f, dv = v - c.y;
                    float d = Mathf.Sqrt(du * du + dv * dv) / c.z;
                    if (d < 1f)
                        crater = Mathf.Min(crater, 0.45f + 0.55f * d * d);
                    else if (d < 1.28f)
                        crater = Mathf.Max(crater, 1.18f);
                }
                var result = color * lit * grain * crater;
                result.a = 1f;
                return result;
            });
        }

        // Тінь нічної сторони планети з м'яким атмосферним термінатором.
        static Texture2D ShadeTexture()
        {
            var light = new Vector3(-0.55f, 0.5f, 0.67f).normalized;
            return Generate(256, 256, TextureWrapMode.Clamp, (u, v) =>
            {
                float x = u * 2f - 1f, y = v * 2f - 1f, r = Mathf.Sqrt(x * x + y * y);
                if (r >= 1f)
                    return Color.clear;
                var normal = new Vector3(x, y, Mathf.Sqrt(1f - r * r));
                float lit = Mathf.Clamp01(Vector3.Dot(normal, light));
                float edge = Mathf.Clamp01((1f - r) * 48f);
                return new Color(0f, 0.01f, 0.04f, Mathf.Pow(1f - lit, 1.55f) * 0.94f * edge);
            });
        }

        // М'яке світіння, зірка з променями, багатосмугове кільце планети, слід падаючої зірки.
        static Texture2D HaloTexture() => Generate(128, 128, TextureWrapMode.Clamp, (u, v) =>
        {
            float r = Radius(u, v) * 1.45f;
            return Gray(r < 1f ? 0f : Mathf.Exp(-Mathf.Pow((r - 1f) / 0.12f, 2f)));
        });

        static Texture2D StarTexture() => Generate(64, 64, TextureWrapMode.Clamp, (u, v) =>
        {
            float x = Mathf.Abs(u - 0.5f) * 2f, y = Mathf.Abs(v - 0.5f) * 2f;
            float core = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Sqrt(x * x + y * y)), 3f);
            float spikes = Mathf.Clamp01(1f - x) * Mathf.Exp(-y * 25f) + Mathf.Clamp01(1f - y) * Mathf.Exp(-x * 25f);
            return Gray(Mathf.Clamp01(core + 0.5f * spikes * spikes));
        });

        static Texture2D RingTexture(float radius, float width) => Generate(256, 256, TextureWrapMode.Clamp, (u, v) =>
        {
            float r = Radius(u, v);
            float envelope = Mathf.Exp(-Mathf.Pow((r - radius) / width, 2f));
            float bands = 0.65f + 0.35f * Mathf.Sin((r - radius) * 75f) * Mathf.Cos((r - radius) * 32f);
            float gap = 1f - 0.65f * Mathf.Exp(-Mathf.Pow((r - (radius + width * 0.25f)) / (width * 0.12f), 2f));
            return Gray(envelope * bands * gap);
        });

        static float FbmSeamless(float u, float v, int basePeriod, int seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            int period = basePeriod;
            for (int i = 0; i < octaves; i++)
            {
                sum += amp * PeriodicNoise2D(u, v, period, seed + i * 17);
                norm += amp;
                amp *= 0.5f;
                period *= 2;
            }
            return sum / norm;
        }

        static float PeriodicNoise2D(float u, float v, int period, int seed)
        {
            float x = (u - Mathf.Floor(u)) * period;
            float y = (v - Mathf.Floor(v)) * period;
            int ix = Mathf.FloorToInt(x) % period, iy = Mathf.FloorToInt(y) % period;
            int ix1 = (ix + 1) % period, iy1 = (iy + 1) % period;
            float fx = x - Mathf.Floor(x), fy = y - Mathf.Floor(y);
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, seed), b = Hash(ix1, iy, seed);
            float c = Hash(ix, iy1, seed), d = Hash(ix1, iy1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm3D(Vector3 p, int seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, freq = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                float n1 = ValueNoise2D(p.x * freq + p.z * freq * 0.7f, p.y * freq - p.z * freq * 0.5f, seed + i * 31);
                float n2 = ValueNoise2D(p.z * freq + p.y * freq * 0.6f, p.x * freq - p.y * freq * 0.4f, seed + i * 47);
                sum += amp * (n1 + n2) * 0.5f;
                norm += amp;
                amp *= 0.5f;
                freq *= 2f;
            }
            return sum / norm;
        }

        static float ValueNoise2D(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x), iy = Mathf.FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed);
            float c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7FFFFFFF) / (float)0x7FFFFFFF;
            }
        }

        static Texture2D StreakTexture() => Generate(128, 16, TextureWrapMode.Clamp, (u, v) =>
        {
            float across = Mathf.Exp(-Mathf.Pow((v - 0.5f) / 0.18f, 2f));
            return Gray(Mathf.Pow(u, 3f) * across);
        });

        static Color Gray(float value) => new Color(value, value, value, value);

        static float Radius(float u, float v) => Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;

        // Заповнює текстуру за формулою від координат u, v (0..1).
        static Texture2D Generate(int width, int height, TextureWrapMode wrap, Func<float, float, Color> value)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true) { wrapMode = wrap };
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                pixels[y * width + x] = value((float)x / width, (float)y / height);
            texture.SetPixels(pixels);
            texture.Apply();
            return texture;
        }

        // Точка екрана → точка у площині заставки.
        Vector3 ToWorld(Vector2 viewport)
        {
            var ray = view.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            var root = attractRoot.transform;
            float distance = (root.position.z - ray.origin.z) / ray.direction.z;
            return root.InverseTransformPoint(ray.GetPoint(distance));
        }

        // «Загортання» координати: що вилетіло за край, з'являється з іншого боку.
        static float Wrap(float value, float half) =>
            value > half ? value - 2f * half : value < -half ? value + 2f * half : value;

        float Remap(float value) => Mathf.Clamp01((value - edgeMargin) / (1f - 2f * edgeMargin));

        float Distance(Vector3 a, Vector3 b) => new Vector2((a.x - b.x) * cameraAspect, a.y - b.y).magnitude;
    }
}
