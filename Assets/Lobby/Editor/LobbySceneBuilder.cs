using System.Collections.Generic;
using System.IO;
using System.Linq;
using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace IPZ.Lobby
{
    /// Generates Assets/Lobby/Lobby.unity. Rebuilding overwrites manual edits made to that scene.
    public static class LobbySceneBuilder
    {
        const string ScenePath = "Assets/Lobby/Lobby.unity";
        const string MaterialFolder = "Assets/Lobby/Materials";
        // Тут зберігаються згенеровані меші заокруглених кнопок (по одному на кожен розмір).
        const string MeshFolder = "Assets/Lobby/Meshes";

        // Великі кнопки ігор у верхньому ряду: підпис «Gra N», назва гри, дія.
        static readonly (string caption, string text, MenuAction action)[] Games =
        {
            ("GRA 1", "Air Hockey", MenuAction.Play),
            ("GRA 2", "Labirynt", MenuAction.PlayMaze),
            ("GRA 3", "Proca", MenuAction.PlaySlingshot),
        };

        // Решта кнопок у сітці по 4 в ряд; останній неповний ряд центрується.
        static readonly (string text, MenuAction action)[] Settings =
        {
            ("Gracze: 2", MenuAction.Players),
            ("Gracz 1: kamera —", MenuAction.CameraP1Next),
            ("Gracz 2: kamera —", MenuAction.CameraP2Next),
            ("Kamery", MenuAction.Cameras),
            ("Jak grać", MenuAction.HowToPlay),
            ("Test dłoni", MenuAction.HandCheck),
            ("Dźwięk: włączony", MenuAction.Sound),
            ("Pełny ekran", MenuAction.Fullscreen),
            ("O projekcie", MenuAction.About),
            ("Wyjście", MenuAction.Quit),
        };

        // Розміри й відступи сітки (світові одиниці, камера дивиться з z = -10).
        static readonly Vector2 GameSize = new Vector2(5.7f, 1.75f);
        const float GameSpacing = 6.25f;
        const float GameRowY = 1.85f;
        static readonly Vector2 SettingSize = new Vector2(4.45f, 1f);
        const float SettingSpacingX = 4.8f;
        const float SettingSpacingY = 1.38f;
        const float FirstSettingRowY = 0.05f;
        const int SettingColumns = 4;

        static Font font;
        static Material buttonMaterial, panelMaterial, floorMaterial, cursorMaterial, screenMaterial, frameMaterial;
        static Material rimMaterial, greenGlow, blueGlow;

        // Пункт меню редактора: IPZ → Rebuild Lobby Scene. Будує камеру, оточення, шапку, сітку кнопок,
        // інформаційну панель, панель камер, курсор руки і заставку, а потім зберігає сцену першою в Build Settings.
        [MenuItem("IPZ/Rebuild Lobby Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var (metalMap, metalNormal) = BrushedMetalTextures("ButtonMetal", 512, 0.08f, 0.35f);
            var (slateMap, slateNormal) = SlateTileTextures("FloorSlate", 512);
            buttonMaterial = LitTexturedMaterial("ButtonFlat", Color.white, metalMap, metalNormal, 0.52f, 0.58f, 0.35f);
            panelMaterial = LitTexturedMaterial("Panel", ZutColors.Deep, metalMap, metalNormal, 0.4f, 0.52f, 0.25f);
            floorMaterial = LitTexturedMaterial("Floor", ZutColors.Night, slateMap, slateNormal, 0.25f, 0.62f, 0.45f, 6f);
            cursorMaterial = NeonStyle.Glow(MaterialFolder, "Cursor", ZutColors.White, 1f);
            rimMaterial = NeonStyle.Glow(MaterialFolder, "ButtonRim", ZutColors.Blue, 1.2f);
            greenGlow = NeonStyle.Glow(MaterialFolder, "GlowGreen", ZutColors.Green, 1.3f);
            blueGlow = NeonStyle.Glow(MaterialFolder, "GlowBlue", ZutColors.Blue, 1.3f);
            screenMaterial = NeonStyle.Screen(MaterialFolder);
            frameMaterial = LitTexturedMaterial("CameraFrame", ZutColors.Night, metalMap, metalNormal, 0.4f, 0.5f, 0.2f);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.42f, 0.46f, 0.56f);

            var camera = BuildCamera();
            NeonStyle.AddBloom();

            var menu = new GameObject("Lobby");
            menu.AddComponent<HandTrackingReceiver>();
            menu.AddComponent<HandPointer>();
            var cameraSettings = menu.AddComponent<CameraSettingsPanel>();
            var attract = menu.AddComponent<AttractMode>();
            var lobby = menu.AddComponent<LobbyMenu>();

            var menuRoot = new GameObject("Menu");
            menuRoot.transform.SetParent(menu.transform, false);
            BuildEnvironment(menuRoot.transform);

            // Шапка: логотип ZUT, назва, двоколірна лінія і стан трекера.
            var title = MakeText(menuRoot.transform, "Title", "Gesture Games", 2.4f, new Vector3(0.9f, 4.75f, 0f), ZutColors.White, FontStyle.Bold);
            title.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(MaterialFolder, font, ZutColors.White, 1.15f);
            NeonStyle.Logo(menuRoot.transform, new Vector3(-5.7f, 4.75f, 0f), 1.35f);
            NeonStyle.GlowQuad("Underline Green", menuRoot.transform, new Vector3(-1.8f, 4.2f, 0f), new Vector2(5.35f, 0.07f), greenGlow);
            NeonStyle.GlowQuad("Underline Blue", menuRoot.transform, new Vector3(3.6f, 4.2f, 0f), new Vector2(5.35f, 0.07f), blueGlow);
            var status = MakeText(menuRoot.transform, "Status", "", 0.85f, new Vector3(0f, 3.62f, 0f), ZutColors.Muted);
            var hint = "Złącz kciuk i palec wskazujący nad przyciskiem, aby go nacisnąć.";
            MakeText(menuRoot.transform, "Hint", hint, 0.75f, new Vector3(0f, -5.3f, 0f), ZutColors.Muted);
            var toast = MakeText(menuRoot.transform, "Toast", "", 0.8f, new Vector3(0f, 3.1f, -1.5f), ZutColors.Red);

            // Усе меню видно одразу: ряд великих кнопок ігор і під ним сітка налаштувань.
            var grid = new GameObject("Grid").transform;
            grid.SetParent(menuRoot.transform, false);
            var buttons = new List<MenuButton3D>();
            for (int i = 0; i < Games.Length; i++)
            {
                var game = MakeButton(grid, Games[i].text, Games[i].action, ZutColors.Green, GameSize, 1.35f, Games[i].caption);
                game.transform.localPosition = new Vector3((i - (Games.Length - 1) * 0.5f) * GameSpacing, GameRowY, 0f);
                buttons.Add(game);
            }
            for (int i = 0; i < Settings.Length; i++)
            {
                int row = i / SettingColumns, column = i % SettingColumns;
                // Скільки кнопок у цьому ряду (останній може бути неповним) — щоб відцентрувати ряд.
                int inRow = Mathf.Min(SettingColumns, Settings.Length - row * SettingColumns);
                // «Wyjście» червона, решта сині — все в палітрі ZUT.
                var color = Settings[i].action == MenuAction.Quit ? ZutColors.Red : ZutColors.Blue;
                var button = MakeButton(grid, Settings[i].text, Settings[i].action, color, SettingSize, 0.74f);
                button.transform.localPosition = new Vector3(
                    (column - (inRow - 1) * 0.5f) * SettingSpacingX, FirstSettingRowY - row * SettingSpacingY, 0f);
                buttons.Add(button);
            }

            var panel = BuildPanel(menuRoot.transform, out var infoTitle, out var infoBody, out var back);
            BuildCameraPanel(menuRoot.transform, cameraSettings);

            var cursor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cursor.name = "HandCursor";
            cursor.transform.SetParent(menuRoot.transform);
            cursor.transform.localScale = Vector3.one * 0.28f;
            Object.DestroyImmediate(cursor.GetComponent<Collider>());
            cursor.GetComponent<Renderer>().sharedMaterial = cursorMaterial;
            cursor.SetActive(false);

            var so = new SerializedObject(lobby);
            so.FindProperty("menuCamera").objectReferenceValue = camera;
            so.FindProperty("menuGrid").objectReferenceValue = grid.gameObject;
            so.FindProperty("backButton").objectReferenceValue = back;
            so.FindProperty("infoPanel").objectReferenceValue = panel;
            so.FindProperty("infoTitle").objectReferenceValue = infoTitle;
            so.FindProperty("infoBody").objectReferenceValue = infoBody;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("toastText").objectReferenceValue = toast;
            so.FindProperty("cursor").objectReferenceValue = cursor.GetComponent<Renderer>();
            var list = so.FindProperty("items");
            list.arraySize = buttons.Count;
            for (int i = 0; i < buttons.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            BuildAttract(menu.transform, attract, camera, menuRoot);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
        }

        // Перспективна камера перед меню (кут огляду потім підганяє LobbyMenu під пропорції екрана).
        static Camera BuildCamera()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = new Vector3(0f, 0f, -10f);
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.fieldOfView = 60f;
            NeonStyle.SetUpCamera(camera);
            go.AddComponent<AudioListener>();
            return camera;
        }

        // Світло, темна «підлога» в перспективі та світні лінії на ній (зліва зелені, справа сині).
        static void BuildEnvironment(Transform parent)
        {
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation = Quaternion.Euler(42f, -24f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(0.95f, 0.97f, 1f);
            light.intensity = 1.35f;
            light.shadows = LightShadows.None;

            var rimLightObject = new GameObject("Rim Light");
            rimLightObject.transform.rotation = Quaternion.Euler(-25f, 155f, 0f);
            var rimLight = rimLightObject.AddComponent<Light>();
            rimLight.type = LightType.Directional;
            rimLight.color = new Color(0.6f, 0.78f, 1f);
            rimLight.intensity = 0.55f;
            rimLight.shadows = LightShadows.None;

            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.name = "Floor";
            floor.transform.SetParent(parent);
            floor.transform.position = new Vector3(0f, -5.4f, 10f);
            floor.transform.localScale = new Vector3(6f, 1f, 6f);
            Object.DestroyImmediate(floor.GetComponent<Collider>());
            floor.GetComponent<Renderer>().sharedMaterial = floorMaterial;

            for (int i = -3; i <= 3; i++)
            {
                var line = NeonStyle.GlowQuad($"Floor Line {i}", parent, new Vector3(i * 4f, -5.38f, 14f), new Vector2(0.05f, 40f),
                    i < 0 ? greenGlow : i > 0 ? blueGlow : rimMaterial);
                line.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            }
        }

        // Елементи заставки: великий заголовок, підказка, смужка прогресу і шаблони матеріалів для космосу.
        static void BuildAttract(Transform parent, AttractMode attract, Camera camera, GameObject menuRoot)
        {
            const float barWidth = 8f;
            var root = new GameObject("Attract");
            root.transform.SetParent(parent, false);

            var title = MakeText(root.transform, "Title", "Gesture Games", 4f, new Vector3(0f, 1.2f, -1f), ZutColors.White, FontStyle.Bold);
            title.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(MaterialFolder, font, ZutColors.White, 1.15f);
            NeonStyle.GlowQuad("Underline Green", root.transform, new Vector3(-3f, 0.2f, -1f), new Vector2(6f, 0.08f), greenGlow);
            NeonStyle.GlowQuad("Underline Blue", root.transform, new Vector3(3f, 0.2f, -1f), new Vector2(6f, 0.08f), blueGlow);
            var prompt = MakeText(root.transform, "Prompt", "", 1.1f, new Vector3(0f, -1.2f, -1f), ZutColors.Muted);

            NeonStyle.GlowQuad("Progress Track", root.transform, new Vector3(0f, -2.2f, -1f), new Vector2(barWidth, 0.06f), rimMaterial);
            var fill = NeonStyle.GlowQuad("Progress Fill", root.transform, new Vector3(0f, -2.2f, -1.01f), new Vector2(0f, 0.16f), greenGlow);

            var so = new SerializedObject(attract);
            so.FindProperty("view").objectReferenceValue = camera;
            so.FindProperty("menuRoot").objectReferenceValue = menuRoot;
            so.FindProperty("attractRoot").objectReferenceValue = root;
            so.FindProperty("prompt").objectReferenceValue = prompt;
            so.FindProperty("progressFill").objectReferenceValue = fill.transform;
            so.FindProperty("progressWidth").floatValue = barWidth;
            so.FindProperty("backgroundMaterial").objectReferenceValue = UnlitMaterial("SpaceBackground", Blending.Opaque);
            so.FindProperty("additiveMaterial").objectReferenceValue = UnlitMaterial("SpaceAdditive", Blending.Additive);
            so.FindProperty("asteroidMaterial").objectReferenceValue = UnlitMaterial("Asteroid", Blending.Opaque);
            so.FindProperty("planetMaterial").objectReferenceValue = UnlitMaterial("Planet", Blending.Opaque);
            so.FindProperty("shadeMaterial").objectReferenceValue = UnlitMaterial("PlanetShade", Blending.Alpha);
            so.ApplyModifiedPropertiesWithoutUndo();

            root.SetActive(false);
        }

        // Режими змішування для неосвітлюваних матеріалів: непрозорий, додавальний (світіння), напівпрозорий.
        enum Blending { Opaque, Additive, Alpha }

        // Неосвітлюваний матеріал URP з потрібним режимом прозорості.
        static Material UnlitMaterial(string name, Blending blending)
        {
            var path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader.name != "Universal Render Pipeline/Unlit")
            {
                if (material != null)
                    AssetDatabase.DeleteAsset(path);
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", Color.white);
            if (blending != Blending.Opaque)
            {
                bool additive = blending == Blending.Additive;
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", additive ? 2f : 0f);
                material.SetFloat("_SrcBlend", (float)(additive ? BlendMode.One : BlendMode.SrcAlpha));
                material.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                material.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                material.SetFloat("_ZWrite", 0f);
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // Інформаційна панель («Jak grać», «O projekcie», «Test dłoni») з кнопкою «Wstecz».
        static GameObject BuildPanel(Transform parent, out TextMesh title, out TextMesh body, out MenuButton3D back)
        {
            var panel = new GameObject("InfoPanel");
            panel.transform.SetParent(parent);
            panel.transform.localPosition = new Vector3(0f, -0.85f, -0.5f);

            var boardMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Models/Lobby/MenuPanel_15.00x7.60.obj");
            GameObject board;
            if (boardMesh != null)
            {
                board = new GameObject("Board");
                board.AddComponent<MeshFilter>().sharedMesh = boardMesh;
                board.AddComponent<MeshRenderer>().sharedMaterial = panelMaterial;
            }
            else
            {
                board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                board.name = "Board";
                board.transform.localScale = new Vector3(15f, 7.6f, 0.3f);
                Object.DestroyImmediate(board.GetComponent<Collider>());
                board.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            }
            board.transform.SetParent(panel.transform, false);
            NeonStyle.GlowFrame("Glow", panel.transform, new Vector3(0f, 0f, -0.16f), new Vector2(15f, 7.6f), 0.06f, blueGlow);

            title = MakeText(panel.transform, "Title", "", 1.4f, new Vector3(0f, 3.1f, -0.2f), ZutColors.White, FontStyle.Bold);
            NeonStyle.GlowQuad("Title Line", panel.transform, new Vector3(0f, 2.58f, -0.17f), new Vector2(5f, 0.05f), greenGlow);
            body = MakeText(panel.transform, "Body", "", 0.76f, new Vector3(0f, 0.05f, -0.2f), ZutColors.White);

            back = MakeButton(panel.transform, "Wstecz", MenuAction.Back, ZutColors.Green, new Vector2(4f, 0.95f), 1f);
            back.transform.localPosition = new Vector3(0f, -2.8f, -0.35f);
            return panel;
        }

        // Панель «Kamery»: дві колонки з попереднім переглядом камер гравців, кнопки пошуку й повернення.
        static void BuildCameraPanel(Transform parent, CameraSettingsPanel settings)
        {
            var panel = new GameObject("CameraPanel");
            panel.transform.SetParent(parent);
            panel.transform.localPosition = new Vector3(0f, -0.8f, -0.5f);

            var boardMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Models/Lobby/MenuPanel_17.00x7.60.obj");
            GameObject board;
            if (boardMesh != null)
            {
                board = new GameObject("Board");
                board.AddComponent<MeshFilter>().sharedMesh = boardMesh;
                board.AddComponent<MeshRenderer>().sharedMaterial = panelMaterial;
            }
            else
            {
                board = GameObject.CreatePrimitive(PrimitiveType.Cube);
                board.name = "Board";
                board.transform.localScale = new Vector3(17f, 7.6f, 0.3f);
                Object.DestroyImmediate(board.GetComponent<Collider>());
                board.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            }
            board.transform.SetParent(panel.transform, false);
            NeonStyle.GlowFrame("Glow", panel.transform, new Vector3(0f, 0f, -0.16f), new Vector2(17f, 7.6f), 0.06f, blueGlow);

            MakeText(panel.transform, "Title", "Kamery", 1.3f, new Vector3(-6.2f, 3.3f, -0.2f), ZutColors.White, FontStyle.Bold);
            var back = MakeButton(panel.transform, "Wstecz", MenuAction.Back, ZutColors.Green, new Vector2(2.8f, 0.85f), 0.9f);
            back.transform.localPosition = new Vector3(6.6f, 3.3f, -0.35f);

            var p1 = BuildCameraColumn(panel.transform, -4.2f, "Gracz 1", ZutColors.Player(0), 5054,
                MenuAction.CameraP1Prev, MenuAction.CameraP1Next, out var p1Screen, out var p1Label, out _);
            var p2 = BuildCameraColumn(panel.transform, 4.2f, "Gracz 2", ZutColors.Player(1), 5055,
                MenuAction.CameraP2Prev, MenuAction.CameraP2Next, out var p2Screen, out var p2Label, out var p2Placeholder);

            var scan = MakeButton(panel.transform, "Szukaj kamer", MenuAction.CameraScan, ZutColors.Blue, new Vector2(3.6f, 0.8f), 0.85f);
            scan.transform.localPosition = new Vector3(0f, -2.85f, -0.35f);

            var status = MakeText(panel.transform, "Status", "", 0.8f, new Vector3(0f, 3.3f, -0.2f), ZutColors.Muted);

            var so = new SerializedObject(settings);
            so.FindProperty("panel").objectReferenceValue = panel;
            so.FindProperty("p1Label").objectReferenceValue = p1Label;
            so.FindProperty("p2Label").objectReferenceValue = p2Label;
            so.FindProperty("p2Placeholder").objectReferenceValue = p2Placeholder;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("p1Screen").objectReferenceValue = p1Screen;
            so.FindProperty("p2Screen").objectReferenceValue = p2Screen;
            var buttons = p1.Concat(p2).Append(scan).Append(back).ToArray();
            var list = so.FindProperty("buttons");
            list.arraySize = buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            panel.SetActive(false);
        }

        // Колонка одного гравця: заголовок, рамка з живим зображенням камери (свій UDP-порт), кнопки «<» і «>».
        static MenuButton3D[] BuildCameraColumn(Transform parent, float x, string title, Color color, int previewPort,
            MenuAction prev, MenuAction next, out GameObject screen, out TextMesh label, out TextMesh placeholder)
        {
            var column = new GameObject(title).transform;
            column.SetParent(parent, false);
            column.localPosition = new Vector3(x, 0f, 0f);

            MakeText(column, "Title", title, 1.1f, new Vector3(0f, 2.45f, -0.2f), ZutColors.Light(color), FontStyle.Bold);

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frame.name = "Frame";
            Object.DestroyImmediate(frame.GetComponent<Collider>());
            frame.transform.SetParent(column, false);
            frame.transform.localPosition = new Vector3(0f, 0.35f, -0.2f);
            frame.transform.localScale = new Vector3(4.8f, 3.6f, 0.1f);
            frame.GetComponent<Renderer>().sharedMaterial = frameMaterial;
            NeonStyle.GlowFrame("Glow", column, new Vector3(0f, 0.35f, -0.32f), new Vector2(4.5f, 3.4f), 0.07f,
                color == ZutColors.Green ? greenGlow : blueGlow);

            screen = GameObject.CreatePrimitive(PrimitiveType.Quad);
            screen.name = "Preview";
            Object.DestroyImmediate(screen.GetComponent<Collider>());
            screen.transform.SetParent(column, false);
            screen.transform.localPosition = new Vector3(0f, 0.35f, -0.3f);
            screen.transform.localScale = new Vector3(4.4f, 3.3f, 1f);
            var renderer = screen.GetComponent<Renderer>();
            renderer.sharedMaterial = screenMaterial;
            var thumbnail = screen.AddComponent<CameraThumbnail>();
            var thumbnailSo = new SerializedObject(thumbnail);
            thumbnailSo.FindProperty("port").intValue = previewPort;
            thumbnailSo.FindProperty("screen").objectReferenceValue = renderer;
            thumbnailSo.ApplyModifiedPropertiesWithoutUndo();

            placeholder = MakeText(column, "Placeholder", "", 0.8f, new Vector3(0f, 0.35f, -0.35f), ZutColors.Muted);

            var left = MakeButton(column, "<", prev, ZutColors.Blue, new Vector2(1f, 0.8f), 1f);
            left.transform.localPosition = new Vector3(-1.9f, -1.8f, -0.35f);
            var right = MakeButton(column, ">", next, ZutColors.Blue, new Vector2(1f, 0.8f), 1f);
            right.transform.localPosition = new Vector3(1.9f, -1.8f, -0.35f);
            label = MakeText(column, "Selected", "", 0.9f, new Vector3(0f, -1.8f, -0.3f), ZutColors.White);
            return new[] { left, right };
        }

        /// Об'ємна заокруглена кнопка одного кольору (як «пігулка» з товщиною):
        ///  • Bottom — темніша основа, трохи нижче й глибше: видно як «бортик» під кнопкою;
        ///  • Visual/Face — кольоровий верх, що опускається при натисканні;
        ///  • Visual/Inner — світліша вставка на верху, яка імітує фаску (скіс країв);
        ///  • Visual/Label — темний напис у тон кнопки (і, за потреби, дрібний підпис Caption над ним).
        /// Відтінки рахує MenuButton3D з одного кольору color.
        static MenuButton3D MakeButton(Transform parent, string text, MenuAction action, Color color, Vector2 size,
            float labelSize, string caption = null)
        {
            const float depth = 0.32f, lift = 0.16f;
            float radius = Mathf.Min(size.y * 0.42f, 0.5f);

            var root = new GameObject(text);
            root.transform.SetParent(parent, false);
            // Колайдер на корені: саме в нього влучає промінь від курсора.
            var collider = root.AddComponent<BoxCollider>();
            collider.size = new Vector3(size.x, size.y + lift, depth);
            collider.center = new Vector3(0f, -lift * 0.5f, 0f);

            var bottom = MeshPart(root.transform, "Bottom", RoundedMesh(size, radius, depth), new Vector3(0f, -lift, lift * 0.5f));

            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            var face = MeshPart(visual, "Face", RoundedMesh(size, radius, depth), Vector3.zero);
            // Вставка менша на 0.14 з кожного боку і дуже тонка, лежить просто перед верхом.
            var insetSize = size - Vector2.one * 0.28f;
            var inner = MeshPart(visual, "Inner", RoundedMesh(insetSize, Mathf.Max(0.05f, radius - 0.14f), 0.02f),
                new Vector3(0f, 0.02f, -depth * 0.5f - 0.012f));

            float textZ = -depth * 0.5f - 0.03f;
            var extras = new List<TextMesh>();
            TextMesh label;
            if (string.IsNullOrEmpty(caption))
            {
                label = MakeText(visual, "Label", text, labelSize, new Vector3(0f, 0.02f, textZ), Color.black, FontStyle.Bold);
            }
            else
            {
                // Дві стрічки: дрібний підпис зверху і велика назва під ним.
                extras.Add(MakeText(visual, "Caption", caption, labelSize * 0.48f, new Vector3(0f, size.y * 0.24f, textZ), Color.black, FontStyle.Bold));
                label = MakeText(visual, "Label", text, labelSize, new Vector3(0f, -size.y * 0.1f, textZ), Color.black, FontStyle.Bold);
            }

            var button = root.AddComponent<MenuButton3D>();
            var so = new SerializedObject(button);
            so.FindProperty("action").enumValueIndex = (int)action;
            so.FindProperty("visual").objectReferenceValue = visual;
            so.FindProperty("face").objectReferenceValue = face;
            so.FindProperty("inner").objectReferenceValue = inner;
            so.FindProperty("bottom").objectReferenceValue = bottom;
            so.FindProperty("label").objectReferenceValue = label;
            so.FindProperty("color").colorValue = color;
            so.FindProperty("lift").floatValue = lift;
            var extraList = so.FindProperty("extraTexts");
            extraList.arraySize = extras.Count;
            for (int i = 0; i < extras.Count; i++)
                extraList.GetArrayElementAtIndex(i).objectReferenceValue = extras[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            return button;
        }

        // Частина кнопки з власним мешем і спільним плоским матеріалом.
        static Renderer MeshPart(Transform parent, string name, Mesh mesh, Vector3 position)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = buttonMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return renderer;
        }

        /// Меш заокругленої «плитки» потрібного розміру. Зберігається як асет, щоб сцена на нього посилалася;
        /// однакові розміри використовують той самий асет.
        static Mesh RoundedMesh(Vector2 size, float radius, float depth)
        {
            string scultaName = System.FormattableString.Invariant($"Btn_{size.x:0.00}x{size.y:0.00}x{depth:0.00}_r{radius:0.00}");
            var scultaMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Resources/Models/Lobby/{scultaName}.obj");
            if (scultaMesh != null)
                return scultaMesh;

            if (!AssetDatabase.IsValidFolder(MeshFolder))
                AssetDatabase.CreateFolder("Assets/Lobby", "Meshes");
            string name = System.FormattableString.Invariant($"Rounded_{size.x:0.00}x{size.y:0.00}x{depth:0.00}_r{radius:0.00}");
            var path = $"{MeshFolder}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var mesh = PrismMesh.Extrude(PrismMesh.RoundedRect(size.x, size.y, radius, 10), depth, name);
            if (existing != null)
            {
                // Оновлюємо вміст наявного асета, щоб посилання з інших сцен не зламалися.
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Material LitTexturedMaterial(string name, Color color, Texture2D albedo, Texture2D normal,
            float metallic, float smoothness, float bumpScale, float tiling = 1f)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Lobby", "Materials");
            var path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (material == null || material.shader != lit)
            {
                if (material != null)
                    AssetDatabase.DeleteAsset(path);
                material = new Material(lit);
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetTexture("_BaseMap", albedo);
            material.SetTextureScale("_BaseMap", new Vector2(tiling, tiling));
            material.SetTexture("_BumpMap", normal);
            material.SetTextureScale("_BumpMap", new Vector2(tiling, tiling));
            material.SetFloat("_BumpScale", bumpScale);
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        static (Texture2D albedo, Texture2D normal) BrushedMetalTextures(string name, int size, float contrast, float streak)
        {
            var heights = new float[size * size];
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                float rowNoise = Hash01(y, 17);
                for (int x = 0; x < size; x++)
                {
                    float fine = Hash01(x / 8 + y * 131, 41);
                    float grain = Hash01(x + y * 577, 93);
                    float h = 0.5f + (rowNoise - 0.5f) * streak + (fine - 0.5f) * 0.22f + (grain - 0.5f) * 0.1f;
                    heights[y * size + x] = h;
                    float shade = 1f - contrast * 0.5f + (h - 0.5f) * contrast;
                    pixels[y * size + x] = new Color(shade, shade, shade, 1f);
                }
            }
            return SavePbrPair(name, size, pixels, heights, 1.4f);
        }

        static (Texture2D albedo, Texture2D normal) SlateTileTextures(string name, int size)
        {
            var heights = new float[size * size];
            var pixels = new Color[size * size];
            int tile = size / 4;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int gx = x % tile, gy = y % tile;
                    float edge = Mathf.Min(Mathf.Min(gx, tile - 1 - gx), Mathf.Min(gy, tile - 1 - gy));
                    float seam = Mathf.Clamp01(edge / 4f);
                    float grain = Hash01(x / 2 + y * 313, 71) * 0.12f + Hash01(x + y * 701, 19) * 0.08f;
                    float h = seam * 0.85f + grain;
                    heights[y * size + x] = h;
                    float shade = Mathf.Lerp(0.45f, 0.96f, seam) * (0.9f + grain);
                    pixels[y * size + x] = new Color(shade, shade, shade, 1f);
                }
            }
            return SavePbrPair(name, size, pixels, heights, 2.2f);
        }

        static (Texture2D albedo, Texture2D normal) SavePbrPair(string name, int size, Color[] albedoPixels, float[] heights, float strength)
        {
            var folder = $"{MaterialFolder}/Textures";
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(MaterialFolder, "Textures");

            var albedoPath = $"{folder}/{name}_Albedo.png";
            var normalPath = $"{folder}/{name}_Normal.png";

            var albedoTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            albedoTex.SetPixels(albedoPixels);
            albedoTex.Apply();
            File.WriteAllBytes(albedoPath, albedoTex.EncodeToPNG());
            Object.DestroyImmediate(albedoTex);

            var normalPixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size, yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size, xp = (x + 1) % size;
                    float dx = (heights[y * size + xp] - heights[y * size + xm]) * strength;
                    float dy = (heights[yp * size + x] - heights[ym * size + x]) * strength;
                    var n = new Vector3(-dx, -dy, 1f).normalized;
                    normalPixels[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            var normalTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            normalTex.SetPixels(normalPixels);
            normalTex.Apply();
            File.WriteAllBytes(normalPath, normalTex.EncodeToPNG());
            Object.DestroyImmediate(normalTex);

            AssetDatabase.ImportAsset(albedoPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);

            var normalImporter = (TextureImporter)AssetImporter.GetAtPath(normalPath);
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.SaveAndReimport();

            return (AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath), AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
        }

        static float Hash01(int x, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + seed * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7FFFFFFF) / (float)0x7FFFFFFF;
            }
        }

        // Білий неосвітлюваний матеріал; справжні кольори задає MenuButton3D через MaterialPropertyBlock.
        static Material FlatMaterial(string name)
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Lobby", "Materials");
            var path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", Color.white);
            EditorUtility.SetDirty(material);
            return material;
        }

        // 3D-текст із вбудованим шрифтом Unity.
        static TextMesh MakeText(Transform parent, string name, string text, float size, Vector3 position, Color color,
            FontStyle style = FontStyle.Normal)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;

            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text;
            mesh.font = font;
            mesh.fontSize = 96;
            mesh.characterSize = 0.05f * size;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = style;
            mesh.color = color;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return mesh;
        }

        // Знаходить або створює освітлюваний матеріал-асет із кольором і гладкістю.
        static Material GetMaterial(string name, Color color, float smoothness, string shader = "Universal Render Pipeline/Lit")
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Lobby", "Materials");

            var path = $"{MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Лобі має бути першою сценою в Build Settings: з неї стартує гра.
        static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
