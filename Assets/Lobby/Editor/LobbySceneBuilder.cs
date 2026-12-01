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

        struct Skin
        {
            public string Name;
            public Color Left, Right;

            public Skin(string name, int left, int right)
            {
                Name = name;
                Left = Hex(left);
                Right = Hex(right);
            }

            public Color Accent => Color.Lerp(Left, Right, 0.5f);
        }

        static readonly Skin Blue = new Skin("Blue", 0x2E9BFF, 0x0A5BE8);
        static readonly Skin Navy = new Skin("Navy", 0x1A36C4, 0x0A1670);
        static readonly Skin Pink = new Skin("Pink", 0xFF4D8D, 0xE8115E);
        static readonly Skin Black = new Skin("Black", 0x4A4A4A, 0x0A0A0A);
        static readonly Skin Green = new Skin("Green", 0x2BC23A, 0x0B8A1C);
        static readonly Skin Orange = new Skin("Orange", 0xFFB01F, 0xFF7000);
        static readonly Skin Purple = new Skin("Purple", 0xA040FF, 0x5B1BE6);
        static readonly Skin Teal = new Skin("Teal", 0x1CC6D6, 0x0A8AA6);
        static readonly Skin Indigo = new Skin("Indigo", 0x4B4BFF, 0x1414E6);
        static readonly Skin Red = new Skin("Red", 0xFF8A00, 0xFF2D00);
        static readonly Skin Magenta = new Skin("Magenta", 0xFF3CAC, 0x8A3FD1);

        static readonly (string text, string caption, MenuAction action, Skin skin, float width, float labelSize)[] TopRow =
        {
            ("Air Hockey", "GRA 1", MenuAction.Play, Blue, 4.7f, 1.05f),
            ("Graj", "LOSOWA GRA", MenuAction.PlayRandom, Magenta, 5.6f, 1.5f),
            ("Labirynt", "GRA 2", MenuAction.PlayMaze, Green, 4.7f, 1.05f),
        };
        const float TopRowGap = 0.3f;

        static readonly (string text, MenuAction action, Skin skin)[] Options =
        {
            ("Gracze: 2", MenuAction.Players, Purple),
            ("Jak grać", MenuAction.HowToPlay, Pink),
            ("Test dłoni", MenuAction.HandCheck, Teal),
            ("Kamery", MenuAction.Cameras, Indigo),
            ("Dźwięk: wł.", MenuAction.Sound, Navy),
            ("Pełny ekran", MenuAction.Fullscreen, Orange),
            ("O projekcie", MenuAction.About, Black),
            ("Wyjście", MenuAction.Quit, Red),
        };

        const float SocketMargin = 0.16f;
        static readonly Vector3 GameSize = new Vector3(7.35f, 2.6f, 0.5f);
        static readonly Vector3 OptionSize = new Vector3(3.4f, 1.12f, 0.4f);
        const float GameRowY = 1.3f;
        static readonly float[] OptionRowsY = { -1.1f, -2.75f };
        static readonly float[] OptionColumnsX = { -5.925f, -1.975f, 1.975f, 5.925f };

        static Font font;
        static Material panelMaterial, floorMaterial, cursorMaterial, screenMaterial, frameMaterial;
        static Material rimMaterial, greenGlow, blueGlow, fillMaterial;

        [MenuItem("IPZ/Rebuild Lobby Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            panelMaterial = GetMaterial("Panel", ZutColors.Deep, 0.2f);
            floorMaterial = GetMaterial("Floor", ZutColors.Night, 0.2f);
            cursorMaterial = NeonStyle.Glow(MaterialFolder, "Cursor", Color.white, 1f);
            rimMaterial = NeonStyle.Glow(MaterialFolder, "ButtonRim", ZutColors.Blue, 1.5f);
            greenGlow = NeonStyle.Glow(MaterialFolder, "GlowGreen", ZutColors.Green, 2f);
            blueGlow = NeonStyle.Glow(MaterialFolder, "GlowBlue", ZutColors.Blue, 2f);
            screenMaterial = NeonStyle.Screen(MaterialFolder);
            frameMaterial = GetMaterial("CameraFrame", ZutColors.Night, 0.1f);
            PillArt.Reset();
            fillMaterial = NeonStyle.Glow(MaterialFolder, "DepthFill", ZutColors.Green, 2.5f);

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

            var title = MakeText(menuRoot.transform, "Title", "Gesture Games", 2.6f, new Vector3(0.9f, 4.55f, 0f), Color.white, FontStyle.Bold);
            title.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(MaterialFolder, font, Color.white, 1.5f);
            NeonStyle.Logo(menuRoot.transform, new Vector3(-6.1f, 4.55f, 0f), 1.45f);
            NeonStyle.GlowQuad("Underline Green", menuRoot.transform, new Vector3(-1.8f, 3.98f, 0f), new Vector2(5.35f, 0.07f), greenGlow);
            NeonStyle.GlowQuad("Underline Blue", menuRoot.transform, new Vector3(3.6f, 3.98f, 0f), new Vector2(5.35f, 0.07f), blueGlow);
            var status = MakeText(menuRoot.transform, "Status", "", 1f, new Vector3(0f, 3.5f, 0f), Color.white);
            var hint = "Wskaż przycisk palcem i pchnij dłoń w stronę kamery, aż przycisk wciśnie się do końca.";
            MakeText(menuRoot.transform, "Hint", hint, 0.8f, new Vector3(0f, -5.0f, 0f), ZutColors.Muted);
            var toast = MakeText(menuRoot.transform, "Toast", "", 0.8f, new Vector3(0f, 2.4f, -1.5f), ZutColors.Red);

            var console = BuildConsole(menuRoot.transform, out var buttons);

            var panel = BuildPanel(menuRoot.transform, out var infoTitle, out var infoBody, out var back);
            BuildCameraPanel(menuRoot.transform, cameraSettings);

            var cursor = BuildCursor(menuRoot.transform);

            var so = new SerializedObject(lobby);
            so.FindProperty("menuCamera").objectReferenceValue = camera;
            so.FindProperty("console").objectReferenceValue = console;
            so.FindProperty("backButton").objectReferenceValue = back;
            so.FindProperty("infoPanel").objectReferenceValue = panel;
            so.FindProperty("infoTitle").objectReferenceValue = infoTitle;
            so.FindProperty("infoBody").objectReferenceValue = infoBody;
            so.FindProperty("statusText").objectReferenceValue = status;
            so.FindProperty("toastText").objectReferenceValue = toast;
            so.FindProperty("cursor").objectReferenceValue = cursor;
            var list = so.FindProperty("items");
            list.arraySize = buttons.Length;
            for (int i = 0; i < buttons.Length; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = buttons[i];
            so.ApplyModifiedPropertiesWithoutUndo();

            BuildAttract(menu.transform, attract, camera, menuRoot);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
        }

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

        static GameObject BuildConsole(Transform parent, out MenuButton3D[] buttons)
        {
            var console = new GameObject("Console");
            console.transform.SetParent(parent, false);

            var list = new System.Collections.Generic.List<MenuButton3D>();
            float rowWidth = -TopRowGap;
            foreach (var top in TopRow)
                rowWidth += top.width + TopRowGap;
            float left = -rowWidth * 0.5f;
            foreach (var top in TopRow)
            {
                var size = new Vector3(top.width, GameSize.y, GameSize.z);
                var button = MakeButton(console.transform, top.text, top.action, top.skin, size, top.labelSize, 0.4f, top.caption);
                button.transform.localPosition = new Vector3(left + top.width * 0.5f, GameRowY, 0f);
                left += top.width + TopRowGap;
                list.Add(button);
            }
            for (int i = 0; i < Options.Length; i++)
            {
                int row = i / OptionColumnsX.Length, column = i % OptionColumnsX.Length;
                var option = MakeButton(console.transform, Options[i].text, Options[i].action, Options[i].skin, OptionSize, 0.66f);
                option.transform.localPosition = new Vector3(OptionColumnsX[column], OptionRowsY[row], 0f);
                list.Add(option);
            }
            buttons = list.ToArray();
            return console;
        }

        static DepthCursor BuildCursor(Transform parent)
        {
            var root = new GameObject("HandCursor");
            root.transform.SetParent(parent);

            var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            dot.name = "Dot";
            Object.DestroyImmediate(dot.GetComponent<Collider>());
            dot.transform.SetParent(root.transform, false);
            dot.transform.localScale = Vector3.one * 0.16f;
            dot.GetComponent<Renderer>().sharedMaterial = cursorMaterial;

            var ring = new GameObject("Ring");
            ring.transform.SetParent(root.transform, false);
            var filter = ring.AddComponent<MeshFilter>();
            var ringRenderer = ring.AddComponent<MeshRenderer>();
            ringRenderer.sharedMaterial = cursorMaterial;
            ringRenderer.shadowCastingMode = ShadowCastingMode.Off;

            var cursor = root.AddComponent<DepthCursor>();
            var so = new SerializedObject(cursor);
            so.FindProperty("dot").objectReferenceValue = dot.GetComponent<Renderer>();
            so.FindProperty("ring").objectReferenceValue = filter;
            so.ApplyModifiedPropertiesWithoutUndo();

            root.SetActive(false);
            return cursor;
        }

        static void BuildEnvironment(Transform parent)
        {
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation = Quaternion.Euler(45f, -25f, 0f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;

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

        static void BuildAttract(Transform parent, AttractMode attract, Camera camera, GameObject menuRoot)
        {
            const float barWidth = 8f;
            var root = new GameObject("Attract");
            root.transform.SetParent(parent, false);

            var title = MakeText(root.transform, "Title", "Gesture Games", 4f, new Vector3(0f, 1.2f, -1f), Color.white, FontStyle.Bold);
            title.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(MaterialFolder, font, Color.white, 1.5f);
            NeonStyle.GlowQuad("Underline Green", root.transform, new Vector3(-3f, 0.2f, -1f), new Vector2(6f, 0.08f), greenGlow);
            NeonStyle.GlowQuad("Underline Blue", root.transform, new Vector3(3f, 0.2f, -1f), new Vector2(6f, 0.08f), blueGlow);
            var prompt = MakeText(root.transform, "Prompt", "", 1.1f, new Vector3(0f, -1.2f, -1f), Color.white);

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

        enum Blending { Opaque, Additive, Alpha }

        static Material PillMaterial(string name, Texture2D texture, Color color, Blending blending)
        {
            var material = UnlitMaterial(name, blending, PillArt.Folder);
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material UnlitMaterial(string name, Blending blending, string folder = MaterialFolder)
        {
            var path = $"{folder}/{name}.mat";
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

        static GameObject BuildPanel(Transform parent, out TextMesh title, out TextMesh body, out MenuButton3D back)
        {
            var panel = new GameObject("InfoPanel");
            panel.transform.SetParent(parent);
            panel.transform.localPosition = new Vector3(0f, -0.85f, -0.5f);

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            board.transform.SetParent(panel.transform, false);
            board.transform.localScale = new Vector3(15f, 7.6f, 0.3f);
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            NeonStyle.GlowFrame("Glow", panel.transform, new Vector3(0f, 0f, -0.16f), new Vector2(15f, 7.6f), 0.06f, blueGlow);

            title = MakeText(panel.transform, "Title", "", 1.4f, new Vector3(0f, 3.1f, -0.2f), Color.white, FontStyle.Bold);
            NeonStyle.GlowQuad("Title Line", panel.transform, new Vector3(0f, 2.58f, -0.17f), new Vector2(5f, 0.05f), greenGlow);
            body = MakeText(panel.transform, "Body", "", 0.76f, new Vector3(0f, 0.05f, -0.2f), Color.white);

            back = MakeButton(panel.transform, "Wstecz", MenuAction.Back, Navy, new Vector3(4f, 0.9f, 0.4f), 0.85f);
            back.transform.localPosition = new Vector3(0f, -3.05f, -0.42f);
            return panel;
        }

        static void BuildCameraPanel(Transform parent, CameraSettingsPanel settings)
        {
            var panel = new GameObject("CameraPanel");
            panel.transform.SetParent(parent);
            panel.transform.localPosition = new Vector3(0f, -0.8f, -0.5f);

            var board = GameObject.CreatePrimitive(PrimitiveType.Cube);
            board.name = "Board";
            board.transform.SetParent(panel.transform, false);
            board.transform.localScale = new Vector3(17f, 7.6f, 0.3f);
            NeonStyle.GlowFrame("Glow", panel.transform, new Vector3(0f, 0f, -0.16f), new Vector2(17f, 7.6f), 0.06f, blueGlow);
            Object.DestroyImmediate(board.GetComponent<Collider>());
            board.GetComponent<Renderer>().sharedMaterial = panelMaterial;

            MakeText(panel.transform, "Title", "Kamery", 1.3f, new Vector3(-6.2f, 3.3f, -0.2f), Color.white, FontStyle.Bold);
            var back = MakeButton(panel.transform, "Wstecz", MenuAction.Back, Navy, new Vector3(2.8f, 0.8f, 0.4f), 0.75f);
            back.transform.localPosition = new Vector3(6.6f, 3.3f, -0.42f);

            var p1 = BuildCameraColumn(panel.transform, -4.2f, "Gracz 1", ZutColors.Player(0), 5054,
                MenuAction.CameraP1Prev, MenuAction.CameraP1Next, out var p1Screen, out var p1Label, out _);
            var p2 = BuildCameraColumn(panel.transform, 4.2f, "Gracz 2", ZutColors.Player(1), 5055,
                MenuAction.CameraP2Prev, MenuAction.CameraP2Next, out var p2Screen, out var p2Label, out var p2Placeholder);

            var scan = MakeButton(panel.transform, "Szukaj kamer", MenuAction.CameraScan, Teal, new Vector3(3.6f, 0.75f, 0.4f), 0.7f);
            scan.transform.localPosition = new Vector3(0f, -2.85f, -0.42f);

            var status = MakeText(panel.transform, "Status", "", 0.8f, new Vector3(0f, 3.3f, -0.2f), Color.white);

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

            var left = MakeButton(column, "<", prev, Blue, new Vector3(1.2f, 0.75f, 0.4f), 0.9f);
            left.transform.localPosition = new Vector3(-1.9f, -1.8f, -0.42f);
            var right = MakeButton(column, ">", next, Blue, new Vector3(1.2f, 0.75f, 0.4f), 0.9f);
            right.transform.localPosition = new Vector3(1.9f, -1.8f, -0.42f);
            label = MakeText(column, "Selected", "", 0.9f, new Vector3(0f, -1.8f, -0.3f), Color.white);
            return new[] { left, right };
        }

        static MenuButton3D MakeButton(Transform parent, string text, MenuAction action, Skin skin, Vector3 size,
            float labelSize = 1.25f, float travel = 0.3f, string caption = null)
        {
            var root = new GameObject(text);
            root.transform.SetParent(parent, false);
            var pill = new Vector2(size.x, size.y);
            float lift = size.y * 0.09f;

            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, lift * 0.5f, -travel * 0.5f);
            collider.size = new Vector3(size.x, size.y + lift, travel + 0.05f);

            var shade = skin.Accent * 0.42f;
            shade.a = 1f;
            var glow = skin.Accent * 0.55f;
            glow.a = 1f;
            var faceMaterial = PillMaterial($"{skin.Name}_{PillArt.Key(pill)}", PillArt.Face(skin.Name, pill, skin.Left, skin.Right),
                Color.white, Blending.Alpha);
            var baseMaterial = PillMaterial($"{skin.Name}Base_{PillArt.Key(pill)}", PillArt.Shape(pill), shade, Blending.Alpha);
            var haloMaterial = PillMaterial($"{skin.Name}Halo_{PillArt.Key(pill)}", PillArt.Halo(pill), glow, Blending.Additive);

            float margin = PillArt.HaloMargin(pill);
            var halo = PillQuad("Halo", root.transform, new Vector3(0f, -lift * 0.6f, 0.02f),
                pill + Vector2.one * (2f * margin), haloMaterial, -1);
            PillQuad("Base", root.transform, Vector3.zero, pill, baseMaterial, 0);

            float gaugeY = -size.y * 0.5f - 0.16f;
            float gaugeWidth = size.x - size.y;
            var track = GameObject.CreatePrimitive(PrimitiveType.Quad);
            track.name = "Depth Track";
            Object.DestroyImmediate(track.GetComponent<Collider>());
            track.transform.SetParent(root.transform, false);
            track.transform.localPosition = new Vector3(0f, gaugeY, 0.005f);
            track.transform.localScale = new Vector3(gaugeWidth, 0.04f, 1f);
            track.GetComponent<Renderer>().sharedMaterial = frameMaterial;
            var fill = NeonStyle.GlowQuad("Depth Fill", root.transform, new Vector3(-gaugeWidth * 0.5f, gaugeY, 0f),
                new Vector2(0f, 0.06f), fillMaterial);
            fill.GetComponent<Renderer>().enabled = false;

            var face = new GameObject("Face").transform;
            face.SetParent(root.transform, false);
            face.localPosition = new Vector3(0f, lift, -0.01f - travel);
            var surface = PillQuad("Surface", face, Vector3.zero, pill, faceMaterial, 1);

            var labelY = caption == null ? 0f : -size.y * 0.12f;
            var shadow = MakeText(face, "Label Shadow", text.ToUpperInvariant(), labelSize,
                new Vector3(0.025f * labelSize, labelY - 0.035f * labelSize, -0.015f), new Color(0f, 0f, 0f, 0.35f), FontStyle.Bold);
            shadow.GetComponent<MeshRenderer>().sortingOrder = 2;
            var label = MakeText(face, "Label", text.ToUpperInvariant(), labelSize, new Vector3(0f, labelY, -0.02f), Color.white,
                FontStyle.Bold);
            label.GetComponent<MeshRenderer>().sortingOrder = 3;
            if (caption != null)
            {
                var captionText = MakeText(face, "Caption", caption, 0.62f, new Vector3(0f, size.y * 0.27f, -0.02f),
                    new Color(1f, 1f, 1f, 0.8f), FontStyle.Bold);
                captionText.GetComponent<MeshRenderer>().sortingOrder = 3;
            }

            var button = root.AddComponent<MenuButton3D>();
            var so = new SerializedObject(button);
            so.FindProperty("action").enumValueIndex = (int)action;
            so.FindProperty("face").objectReferenceValue = face;
            so.FindProperty("faceRenderer").objectReferenceValue = surface;
            so.FindProperty("haloRenderer").objectReferenceValue = halo;
            so.FindProperty("accent").colorValue = skin.Accent;
            so.FindProperty("label").objectReferenceValue = label;
            so.FindProperty("labelShadow").objectReferenceValue = shadow;
            so.FindProperty("travel").floatValue = travel;
            so.FindProperty("lift").floatValue = lift;
            so.FindProperty("depthFill").objectReferenceValue = fill.transform;
            so.FindProperty("depthFillWidth").floatValue = gaugeWidth;
            so.ApplyModifiedPropertiesWithoutUndo();
            return button;
        }

        static Renderer PillQuad(string name, Transform parent, Vector3 position, Vector2 size, Material material, int order)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = quad.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sortingOrder = order;
            return renderer;
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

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

        static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.RemoveAll(s => s.path == ScenePath);
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
