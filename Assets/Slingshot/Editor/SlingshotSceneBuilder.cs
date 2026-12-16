using System.Linq;
using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace IPZ.Slingshot
{
    /// Генерує сцену Assets/Slingshot/Slingshot.unity: камеру, світло, рогатки, інтерфейс і матеріали.
    /// Земля, пагорб, фортеці й снаряди створюються вже під час гри в SlingshotGame.
    /// Перебудова сцени затирає ручні зміни в ній.
    public static class SlingshotSceneBuilder
    {
        const string ScenePath = "Assets/Slingshot/Slingshot.unity";
        const string ArtFolder = "Assets/Slingshot/Art";
        // Площина інтерфейсу трохи ближче до камери, ніж ігрове поле (z = 0).
        const float HudZ = -2f;
        // Положення рогаток і висота кишені мають збігатися з константами в SlingshotGame.
        const float SlingZ = 6f;
        const float PouchHeight = 2.6f;

        [MenuItem("IPZ/Rebuild Slingshot Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.IsValidFolder("Assets/Slingshot"))
                AssetDatabase.CreateFolder("Assets", "Slingshot");
            if (!AssetDatabase.IsValidFolder(ArtFolder))
                AssetDatabase.CreateFolder("Assets/Slingshot", "Art");

            // Матеріали: блоки й снаряди освітлювані (Lit) з легким світінням, цілі й точки світяться (bloom).
            var wood = NeonStyle.GlowLit(ArtFolder, "Wood", Color.Lerp(new Color(0.55f, 0.42f, 0.30f), ZutColors.Deep, 0.3f), new Color(0.65f, 0.48f, 0.34f), 0.18f);
            var glass = NeonStyle.GlowLit(ArtFolder, "Glass", Color.Lerp(ZutColors.Blue, ZutColors.White, 0.45f), ZutColors.Blue, 0.35f);
            var stone = NeonStyle.GlowLit(ArtFolder, "Stone", Color.Lerp(ZutColors.Deep, ZutColors.Muted, 0.35f), ZutColors.Muted, 0.12f);
            var ground = NeonStyle.GlowLit(ArtFolder, "Ground", Color.Lerp(ZutColors.Deep, ZutColors.Navy, 0.45f), ZutColors.Navy, 0.25f);
            var fork = NeonStyle.GlowLit(ArtFolder, "Fork", ZutColors.Navy, ZutColors.Blue, 0.45f);
            var targets = new[]
            {
                NeonStyle.Glow(ArtFolder, "Target1", ZutColors.Player(0), 1.35f),
                NeonStyle.Glow(ArtFolder, "Target2", ZutColors.Player(1), 1.35f),
            };
            var projectiles = new[]
            {
                NeonStyle.GlowLit(ArtFolder, "Projectile1", ZutColors.Light(ZutColors.Player(0)), ZutColors.Player(0), 0.55f),
                NeonStyle.GlowLit(ArtFolder, "Projectile2", ZutColors.Light(ZutColors.Player(1)), ZutColors.Player(1), 0.55f),
            };
            var dots = new[]
            {
                NeonStyle.Glow(ArtFolder, "Dot1", ZutColors.Player(0), 1.25f),
                NeonStyle.Glow(ArtFolder, "Dot2", ZutColors.Player(1), 1.25f),
            };
            var glows = new[]
            {
                NeonStyle.Glow(ArtFolder, "Glow1", ZutColors.Player(0), 1.25f),
                NeonStyle.Glow(ArtFolder, "Glow2", ZutColors.Player(1), 1.25f),
            };
            var screenMaterial = NeonStyle.Screen(ArtFolder);
            var panelMaterial = Transparent("MessagePanel", new Color(ZutColors.Night.r, ZutColors.Night.g, ZutColors.Night.b, 0.86f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);

            // Камера трохи вище за землю: видно все поле (приблизно від -13.5 до 13.5 по x) і верх землі в перспективі.
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.position = new Vector3(0f, 5.8f, -22.5f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = 38f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            NeonStyle.SetUpCamera(camera);
            cameraObject.AddComponent<AudioListener>();

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40f, -20f, 0f);
            light.intensity = 1.15f;
            light.shadows = LightShadows.None;
            NeonStyle.AddBloom();

            // Світні смуги вздовж переднього краю землі: зліва колір гравця 1, справа гравця 2.
            var decor = new GameObject("Decor").transform;
            NeonStyle.GlowQuad("Edge Green", decor, new Vector3(-20f, -0.04f, -1.02f), new Vector2(40f, 0.08f), glows[0]);
            NeonStyle.GlowQuad("Edge Blue", decor, new Vector3(20f, -0.04f, -1.02f), new Vector2(40f, 0.08f), glows[1]);

            var pouches = new Transform[2];
            var tips = new Transform[4];
            var bands = new LineRenderer[2];
            for (int p = 0; p < 2; p++)
                BuildSlingshot(p, fork, glows[p], out pouches[p], out tips[p * 2], out tips[p * 2 + 1], out bands[p]);

            // ---------- Інтерфейс ----------
            var hud = new GameObject("HUD").transform;
            // Верхній ряд: логотип і назва зліва, чий хід — по центру, мініатюра камери справа.
            // Нижче: рахунок гравців по краях, опис снаряда й підказка по центру.
            NeonStyle.Logo(hud, new Vector3(-11.1f, 11.9f, HudZ), 1.3f);
            var title = NeonStyle.Text(hud, "Title", "Proca", 1.8f, new Vector3(-10.2f, 11.9f, HudZ), ZutColors.White, FontStyle.Bold);
            title.anchor = TextAnchor.MiddleLeft;
            var score1 = NeonStyle.Text(hud, "Score 1", "", 1f, new Vector3(-11.7f, 10.35f, HudZ), ZutColors.Light(ZutColors.Player(0)), FontStyle.Bold);
            score1.anchor = TextAnchor.MiddleLeft;
            var score2 = NeonStyle.Text(hud, "Score 2", "", 1f, new Vector3(11.7f, 10.35f, HudZ), ZutColors.Light(ZutColors.Player(1)), FontStyle.Bold);
            score2.anchor = TextAnchor.MiddleRight;
            var turn = NeonStyle.Text(hud, "Turn", "", 1.35f, new Vector3(0f, 12f, HudZ), ZutColors.White, FontStyle.Bold);
            var shape = NeonStyle.Text(hud, "Shape", "", 0.95f, new Vector3(0f, 11.2f, HudZ), ZutColors.Muted);
            var hint = NeonStyle.Text(hud, "Hint", "", 1f, new Vector3(0f, 9.5f, HudZ), ZutColors.Muted);

            // Центральна панель повідомлень (очікування, хід, пауза, підсумок), як у «Labiryncie».
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "MessagePanel";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(hud, false);
            panel.transform.localPosition = new Vector3(0f, 6f, HudZ - 1f);
            panel.transform.localScale = new Vector3(16f, 5f, 1f);
            panel.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            foreach (float edge in new[] { 0.5f, -0.5f })
            {
                NeonStyle.GlowQuad("Line Green", panel.transform, new Vector3(-0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 5f), glows[0]);
                NeonStyle.GlowQuad("Line Blue", panel.transform, new Vector3(0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 5f), glows[1]);
            }
            var message = NeonStyle.Text(hud, "Message", "", 2.3f, new Vector3(0f, 6.95f, HudZ - 1.1f), ZutColors.White, FontStyle.Bold);
            message.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(ArtFolder, message.font, ZutColors.White, 1.15f);
            var detail = NeonStyle.Text(hud, "Detail", "", 1f, new Vector3(0f, 5.05f, HudZ - 1.1f), ZutColors.Muted);
            message.transform.SetParent(panel.transform, true);
            detail.transform.SetParent(panel.transform, true);

            // Мініатюри камер гравців: по одній на половині кожного гравця (порти 5054 і 5055; якщо камера одна, друга дублює першу).
            var camPos1 = new Vector3(-11.1f, -0.1f, HudZ);
            NeonStyle.GlowFrame("Camera Glow 1", hud, camPos1 + new Vector3(0f, 0f, -0.02f), new Vector2(2.08f, 1.56f), 0.06f, glows[0]);
            var thumb1 = NeonStyle.GlowQuad("Camera View 1", hud, camPos1, new Vector2(2f, 1.5f), screenMaterial);

            var camPos2 = new Vector3(11.1f, -0.1f, HudZ);
            NeonStyle.GlowFrame("Camera Glow 2", hud, camPos2 + new Vector3(0f, 0f, -0.02f), new Vector2(2.08f, 1.56f), 0.06f, glows[1]);
            var thumb2 = NeonStyle.GlowQuad("Camera View 2", hud, camPos2, new Vector2(2f, 1.5f), screenMaterial);

            // ---------- Логіка гри ----------
            var root = new GameObject("Slingshot");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<SlingshotGame>();

            var camView1 = root.AddComponent<CameraThumbnail>();
            var viewSo1 = new SerializedObject(camView1);
            viewSo1.FindProperty("port").intValue = 5054;
            viewSo1.FindProperty("screen").objectReferenceValue = thumb1.GetComponent<Renderer>();
            viewSo1.ApplyModifiedPropertiesWithoutUndo();

            var camView2 = root.AddComponent<CameraThumbnail>();
            var viewSo2 = new SerializedObject(camView2);
            viewSo2.FindProperty("port").intValue = 5055;
            viewSo2.FindProperty("fallback").objectReferenceValue = camView1;
            viewSo2.FindProperty("screen").objectReferenceValue = thumb2.GetComponent<Renderer>();
            viewSo2.ApplyModifiedPropertiesWithoutUndo();

            // Прив'язуємо всі посилання до серіалізованих полів SlingshotGame.
            var so = new SerializedObject(game);
            so.FindProperty("view").objectReferenceValue = camera;
            SetArray(so, "pouchRests", pouches);
            SetArray(so, "prongTips", tips);
            SetArray(so, "bands", bands);
            so.FindProperty("turnText").objectReferenceValue = turn;
            so.FindProperty("shapeText").objectReferenceValue = shape;
            SetArray(so, "scoreTexts", new Object[] { score1, score2 });
            so.FindProperty("messageText").objectReferenceValue = message;
            so.FindProperty("detailText").objectReferenceValue = detail;
            so.FindProperty("hintText").objectReferenceValue = hint;
            so.FindProperty("messagePanel").objectReferenceValue = panel;
            so.FindProperty("woodMaterial").objectReferenceValue = wood;
            so.FindProperty("glassMaterial").objectReferenceValue = glass;
            so.FindProperty("stoneMaterial").objectReferenceValue = stone;
            so.FindProperty("groundMaterial").objectReferenceValue = ground;
            SetArray(so, "targetMaterials", targets);
            SetArray(so, "projectileMaterials", projectiles);
            SetArray(so, "dotMaterials", dots);
            so.FindProperty("trailMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Art/PuckTrail.mat");
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        /// Рогатка гравця player: ніжка, два роги під кутом, точка спокою кишені й гумка (LineRenderer).
        static void BuildSlingshot(int player, Material fork, Material bandMaterial, out Transform pouch,
            out Transform tipA, out Transform tipB, out LineRenderer band)
        {
            float side = player == 0 ? -1f : 1f;
            var root = new GameObject($"Slingshot {player + 1}").transform;
            root.position = new Vector3(0f, 0f, side * SlingZ);

            var forkMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Models/SlingshotFork.obj");
            if (forkMesh != null)
            {
                var model = new GameObject("Fork");
                model.transform.SetParent(root, false);
                model.AddComponent<MeshFilter>().sharedMesh = forkMesh;
                var renderer = model.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = fork;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
            else
            {
                Part(root, "Stem", fork, new Vector3(0f, 0.9f, 0f), new Vector3(0.32f, 1.8f, 0.32f), 0f);
                const float fallbackTilt = 20f, fallbackLen = 1.3f;
                var fallbackHorn = new Vector2(0.25f, 2.35f);
                Part(root, "Horn L", fork, new Vector3(-fallbackHorn.x, fallbackHorn.y, 0f), new Vector3(0.22f, fallbackLen, 0.26f), fallbackTilt);
                Part(root, "Horn R", fork, new Vector3(fallbackHorn.x, fallbackHorn.y, 0f), new Vector3(0.22f, fallbackLen, 0.26f), -fallbackTilt);
            }
            const float tilt = 20f, length = 1.3f;
            var hornCentre = new Vector2(0.25f, 2.35f);
            float dx = Mathf.Sin(tilt * Mathf.Deg2Rad) * length * 0.5f, dy = Mathf.Cos(tilt * Mathf.Deg2Rad) * length * 0.5f;
            tipA = Point(root, "Tip L", new Vector3(-hornCentre.x - dx, hornCentre.y + dy, -0.1f));
            tipB = Point(root, "Tip R", new Vector3(hornCentre.x + dx, hornCentre.y + dy, -0.1f));
            pouch = Point(root, "Pouch Rest", new Vector3(0f, PouchHeight, 0f));

            var bandObject = new GameObject("Band");
            bandObject.transform.SetParent(root, false);
            band = bandObject.AddComponent<LineRenderer>();
            band.sharedMaterial = bandMaterial;
            band.widthMultiplier = 0.09f;
            band.positionCount = 3;
            band.useWorldSpace = true;
            band.numCapVertices = 4;
            band.shadowCastingMode = ShadowCastingMode.Off;
            band.SetPositions(new[] { tipA.position, pouch.position, tipB.position });
        }

        static Transform Part(Transform parent, string name, Material material, Vector3 position, Vector3 scale, float angle)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        static Transform Point(Transform parent, string name, Vector3 position)
        {
            var point = new GameObject(name).transform;
            point.SetParent(parent, false);
            point.localPosition = position;
            return point;
        }

        static void SetArray(SerializedObject so, string property, Object[] values)
        {
            var list = so.FindProperty(property);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        // Напівпрозорий матеріал для підкладки під повідомленнями.
        static Material Transparent(string name, Color color)
        {
            var material = NeonStyle.Glow(ArtFolder, name, Color.white, 1f);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
