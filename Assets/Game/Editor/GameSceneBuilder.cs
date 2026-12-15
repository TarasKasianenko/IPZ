using System.IO;
using System.Linq;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace IPZ.AirHockey
{
    /// Generates Assets/Game/Game.unity with its textures and materials.
    /// Rebuilding overwrites manual edits made to that scene.
    public static class GameSceneBuilder
    {
        const string ScenePath = "Assets/Game/Game.unity";
        const string ArtFolder = "Assets/Game/Art";
        // Центр стола по вертикалі (місце зверху лишається для рахунку) і товщина дерев'яної рамки.
        const float CentreY = -0.9f;
        const float FrameThickness = 0.55f;


        static Font font;

        // Пункт меню редактора Unity: IPZ → Rebuild Game Scene. Також викликається з GeneratedScenes.
        [MenuItem("IPZ/Rebuild Game Scene")]
        // Створює матеріали й текстури, камеру, світло, стіл, битки, шайбу, інтерфейс, логіку гри і зберігає сцену.
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            if (!AssetDatabase.IsValidFolder(ArtFolder))
                AssetDatabase.CreateFolder("Assets/Game", "Art");

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var tableTexture = SaveTexture("Table", PaintTable(2048, 1024));

            var surfaceMaterial = GetMaterial("TableSurface", "Universal Render Pipeline/Unlit", Color.white, tableTexture);
            var railMaterial = GetMaterial("Rail", "Universal Render Pipeline/Lit", ZutColors.Deep, null);
            var slotMaterial = NeonStyle.Glow(ArtFolder, "GoalSlot", ZutColors.Red, 1.3f);
            var puckMaterial = NeonStyle.Glow(ArtFolder, "Puck", ZutColors.White, 1.3f);
            var malletMaterials = new[]
            {
                GetMaterial("Mallet1", "Universal Render Pipeline/Lit", ZutColors.Player(0), null),
                GetMaterial("Mallet2", "Universal Render Pipeline/Lit", ZutColors.Player(1), null),
            };
            var knobMaterials = new[]
            {
                NeonStyle.Glow(ArtFolder, "Knob1", ZutColors.Player(0), 1.35f),
                NeonStyle.Glow(ArtFolder, "Knob2", ZutColors.Player(1), 1.35f),
            };
            var glowMaterials = new[]
            {
                NeonStyle.Glow(ArtFolder, "Glow1", ZutColors.Player(0), 1.25f),
                NeonStyle.Glow(ArtFolder, "Glow2", ZutColors.Player(1), 1.25f),
            };
            var screenMaterial = NeonStyle.Screen(ArtFolder);
            var panelMaterial = GetTransparent("MessagePanel", "Universal Render Pipeline/Unlit", new Color(ZutColors.Night.r, ZutColors.Night.g, ZutColors.Night.b, 0.86f));
            var flashMaterial = GetTransparent("Flash", "Universal Render Pipeline/Unlit", Color.white);
            var trailMaterial = GetTransparent("PuckTrail", "Universal Render Pipeline/Particles/Unlit", Color.white);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.52f, 0.58f);

            var camera = BuildCamera();
            NeonStyle.AddBloom();
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(25f, -20f, 0f);
            light.intensity = 1.2f;
            light.shadows = LightShadows.None;

            BuildTable(surfaceMaterial, railMaterial, slotMaterial, glowMaterials);

            var puck = MakeDisc("Puck", null, AirHockeyPhysics.PuckRadius, -0.2f, puckMaterial);
            var trail = puck.gameObject.AddComponent<TrailRenderer>();
            trail.time = 0.28f;
            trail.widthMultiplier = AirHockeyPhysics.PuckRadius * 1.7f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.minVertexDistance = 0.04f;
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(ZutColors.Blue, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) },
            };
            trail.sharedMaterial = trailMaterial;
            trail.shadowCastingMode = ShadowCastingMode.Off;

            var malletA = MakeMallet("Mallet Left", malletMaterials[0], knobMaterials[0]);
            var malletB = MakeMallet("Mallet Right", malletMaterials[1], knobMaterials[1]);

            var scoreboard = MakeQuad("Scoreboard", null, new Vector3(0f, 4.55f, -3.9f), new Vector2(11.2f, 1.72f), panelMaterial);
            foreach (float edge in new[] { 0.5f, -0.5f })
            {
                NeonStyle.GlowQuad("Score Line Green", scoreboard.transform, new Vector3(-0.25f, edge, -0.01f), new Vector2(0.5f, 0.05f / 1.72f), glowMaterials[0]);
                NeonStyle.GlowQuad("Score Line Blue", scoreboard.transform, new Vector3(0.25f, edge, -0.01f), new Vector2(0.5f, 0.05f / 1.72f), glowMaterials[1]);
            }
            var score = MakeText(null, "Score", "0 : 0", 2.2f, new Vector3(0f, 4.86f, -4.05f), ZutColors.White, FontStyle.Bold);
            score.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(ArtFolder, font, ZutColors.White, 1.15f);
            var timer = MakeText(null, "Timer", "3:00", 0.92f, new Vector3(0f, 4.0f, -4.05f), ZutColors.Muted);
            var leftName = MakeText(null, "Name Left", "Gracz 1", 1.05f, new Vector3(-2.15f, 4.72f, -4.05f), ZutColors.Light(ZutColors.Player(0)), FontStyle.Bold);
            leftName.anchor = TextAnchor.MiddleRight;
            var rightName = MakeText(null, "Name Right", "Gracz 2", 1.05f, new Vector3(2.15f, 4.72f, -4.05f), ZutColors.Light(ZutColors.Player(1)), FontStyle.Bold);
            rightName.anchor = TextAnchor.MiddleLeft;
            var hint = MakeText(null, "LostHandHint", "", 1f, new Vector3(0f, -5.68f, -4f), ZutColors.Muted);
            NeonStyle.Logo(null, new Vector3(0f, CentreY, 0.45f), 1.45f);

            var panel = MakeQuad("MessagePanel", null, new Vector3(0f, CentreY, -3f), new Vector2(15f, 4.4f), panelMaterial);
            var message = MakeText(panel.transform, "Message", "", 2.1f, new Vector3(0f, 0.9f, -1f), Color.white, FontStyle.Bold);
            var detail = MakeText(panel.transform, "Detail", "", 1.05f, new Vector3(0f, -0.9f, -1f), ZutColors.Muted);
            foreach (float edge in new[] { 0.5f, -0.5f })
            {
                NeonStyle.GlowQuad("Panel Line Green", panel.transform, new Vector3(-0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.4f), glowMaterials[0]);
                NeonStyle.GlowQuad("Panel Line Blue", panel.transform, new Vector3(0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.4f), glowMaterials[1]);
            }
            FixScale(message.transform, panel.transform);
            FixScale(detail.transform, panel.transform);

            var flash = MakeQuad("GoalFlash", null, new Vector3(0f, 0f, -6f), new Vector2(60f, 40f), flashMaterial);
            flash.SetActive(false);

            var thumbnail = BuildThumbnail(screenMaterial, railMaterial, glowMaterials[1]);

            var root = new GameObject("Game");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<AirHockeyGame>();
            var cameraView = root.AddComponent<CameraThumbnail>();

            var viewSo = new SerializedObject(cameraView);
            viewSo.FindProperty("screen").objectReferenceValue = thumbnail;
            viewSo.ApplyModifiedPropertiesWithoutUndo();

            var so = new SerializedObject(game);
            so.FindProperty("gameCamera").objectReferenceValue = camera;
            so.FindProperty("puck").objectReferenceValue = puck;
            so.FindProperty("puckTrail").objectReferenceValue = trail;
            var malletList = so.FindProperty("mallets");
            malletList.arraySize = 2;
            malletList.GetArrayElementAtIndex(0).objectReferenceValue = malletA;
            malletList.GetArrayElementAtIndex(1).objectReferenceValue = malletB;
            so.FindProperty("scoreText").objectReferenceValue = score;
            so.FindProperty("timerText").objectReferenceValue = timer;
            so.FindProperty("namesText").objectReferenceValue = leftName;
            so.FindProperty("rightNameText").objectReferenceValue = rightName;
            so.FindProperty("messageText").objectReferenceValue = message;
            so.FindProperty("detailText").objectReferenceValue = detail;
            so.FindProperty("hintText").objectReferenceValue = hint;
            so.FindProperty("messagePanel").objectReferenceValue = panel;
            so.FindProperty("flash").objectReferenceValue = flash.GetComponent<Renderer>();
            so.FindProperty("tableCentre").vector2Value = new Vector2(0f, CentreY);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
        }

        // Ортографічна камера над столом (без перспективи, як вид зверху).
        static Camera BuildCamera()
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = new Vector3(0f, 0f, -20f);
            var camera = go.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 6f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            NeonStyle.SetUpCamera(camera);
            go.AddComponent<AudioListener>();
            return camera;
        }

        // Ігрове поле з розміткою, дерев'яна рамка-борт і світні ворота в кольорах гравців.
        static void BuildTable(Material surface, Material wood, Material slot, Material[] glow)
        {
            var table = new GameObject("Table").transform;
            table.position = new Vector3(0f, CentreY, 0f);

            float l = AirHockeyPhysics.HalfLength, w = AirHockeyPhysics.HalfWidth, g = AirHockeyPhysics.GoalHalfWidth, t = FrameThickness;
            MakeQuad("Surface", table, new Vector3(0f, 0f, 0.5f), new Vector2(l * 2f, w * 2f), surface);

            MakeBlock("Rail Top", table, new Vector3(0f, w + t * 0.5f, 0f), new Vector3((l + t) * 2f, t, 1f), wood);
            MakeBlock("Rail Bottom", table, new Vector3(0f, -w - t * 0.5f, 0f), new Vector3((l + t) * 2f, t, 1f), wood);

            float endHeight = w - g;
            float endY = g + endHeight * 0.5f;
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * (l + t * 0.5f);
                MakeBlock(side < 0 ? "End Left Upper" : "End Right Upper", table, new Vector3(x, endY, 0f), new Vector3(t, endHeight, 1f), wood);
                MakeBlock(side < 0 ? "End Left Lower" : "End Right Lower", table, new Vector3(x, -endY, 0f), new Vector3(t, endHeight, 1f), wood);
                MakeQuad(side < 0 ? "Goal Left" : "Goal Right", table, new Vector3(x, 0f, -0.55f), new Vector2(t, g * 2f), slot);

                var sideGlow = glow[side < 0 ? 0 : 1];
                float edge = side * l;
                NeonStyle.GlowQuad("Neon Top", table, new Vector3(edge * 0.5f, w, -0.52f), new Vector2(l + 0.06f, 0.08f), sideGlow);
                NeonStyle.GlowQuad("Neon Bottom", table, new Vector3(edge * 0.5f, -w, -0.52f), new Vector2(l + 0.06f, 0.08f), sideGlow);
                NeonStyle.GlowQuad("Neon End Upper", table, new Vector3(edge, endY, -0.52f), new Vector2(0.08f, endHeight + 0.08f), sideGlow);
                NeonStyle.GlowQuad("Neon End Lower", table, new Vector3(edge, -endY, -0.52f), new Vector2(0.08f, endHeight + 0.08f), sideGlow);
            }
        }

        // Мініатюра з камери трекера в рамці.
        static Renderer BuildThumbnail(Material screen, Material wood, Material glow)
        {
            var position = new Vector3(9.15f, 4.78f, -1f);
            MakeBlock("Camera Frame", null, position + new Vector3(0f, 0f, 0.5f), new Vector3(2.75f, 2.1f, 0.5f), wood);
            NeonStyle.GlowFrame("Camera Glow", null, position + new Vector3(0f, 0f, -0.02f), new Vector2(2.6f, 1.95f), 0.06f, glow);
            return MakeQuad("Camera View", null, position, new Vector2(2.5f, 1.875f), screen).GetComponent<Renderer>();
        }

        // Битка: широкий диск і ручка зверху.
        static Transform MakeMallet(string name, Material body, Material knob)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Models/AirHockeyMallet.obj");
            if (mesh != null)
            {
                var root = new GameObject(name).transform;
                root.localPosition = new Vector3(0f, 0f, -0.4f);
                var visual = MakeMesh("Body", root, mesh, body);
                visual.localScale = new Vector3(AirHockeyPhysics.MalletRadius * 2f, AirHockeyPhysics.MalletRadius * 2f, 1f);
                return root;
            }
            var mallet = MakeDisc(name, null, AirHockeyPhysics.MalletRadius, -0.4f, body);
            var top = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            top.name = "Knob";
            Object.DestroyImmediate(top.GetComponent<Collider>());
            top.transform.SetParent(mallet, false);
            top.transform.localPosition = new Vector3(0f, 0f, -0.2f);
            top.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            top.transform.localScale = new Vector3(AirHockeyPhysics.MalletRadius * 0.95f, 0.1f, AirHockeyPhysics.MalletRadius * 0.95f);
            top.GetComponent<Renderer>().sharedMaterial = knob;
            return mallet;
        }

        /// A flat cylinder facing the camera, under an unrotated parent so game code can move it freely.
        static Transform MakeDisc(string name, Transform parent, float radius, float z, Material material)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(0f, 0f, z);

            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Resources/Models/AirHockeyPuck.obj");
            if (mesh != null)
            {
                var visual = MakeMesh("Body", root, mesh, material);
                visual.localScale = new Vector3(radius * 2f, radius * 2f, 1f);
                return root;
            }

            var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "Body";
            Object.DestroyImmediate(disc.GetComponent<Collider>());
            disc.transform.SetParent(root, false);
            disc.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            disc.transform.localScale = new Vector3(radius * 2f, 0.12f, radius * 2f);
            disc.GetComponent<Renderer>().sharedMaterial = material;
            return root;
        }

        static Transform MakeMesh(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go.transform;
        }

        // Прості будівельні цеглинки сцени: блок (куб) і плаский прямокутник (quad) без колайдерів.
        static void MakeBlock(string name, Transform parent, Vector3 position, Vector3 size, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = name;
            Object.DestroyImmediate(block.GetComponent<Collider>());
            block.transform.SetParent(parent, false);
            block.transform.localPosition = position;
            block.transform.localScale = size;
            block.GetComponent<Renderer>().sharedMaterial = material;
        }

        static GameObject MakeQuad(string name, Transform parent, Vector3 position, Vector2 size, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(size.x, size.y, 1f);
            quad.GetComponent<Renderer>().sharedMaterial = material;
            return quad;
        }

        /// Undoes a parent's non-uniform scale, keeping the child's offset in world units.
        static void FixScale(Transform child, Transform parent)
        {
            var scale = parent.localScale;
            var position = child.localPosition;
            child.localPosition = new Vector3(position.x / scale.x, position.y / scale.y, position.z);
            child.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f);
        }

        // 3D-текст (TextMesh) зі вбудованим шрифтом Unity.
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

        // Малює текстуру стола: темне поле з тонкими світними лініями розмітки (центр, кола, зони воріт).
        static Texture2D PaintTable(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            float l = AirHockeyPhysics.HalfLength, w = AirHockeyPhysics.HalfWidth;
            const float lineHalf = 0.035f;
            const float haloWidth = 0.22f;
            float pixel = l * 2f / width;
            var pixels = new Color[width * height];

            for (int py = 0; py < height; py++)
            {
                for (int px = 0; px < width; px++)
                {
                    float x = ((px + 0.5f) / width - 0.5f) * l * 2f;
                    float y = ((py + 0.5f) / height - 0.5f) * w * 2f;

                    float vignette = Mathf.Clamp01(new Vector2(x / l, y / w).magnitude * 0.75f);
                    var side = x < 0f ? ZutColors.Green : ZutColors.Blue;
                    var colour = Color.Lerp(Color.Lerp(ZutColors.Deep, side, 0.06f), ZutColors.Night, vignette);

                    Add(ref colour, Mathf.Abs(y) > 1.25f ? Mathf.Abs(x) : float.MaxValue, Color.Lerp(side, Color.white, 0.25f));
                    Add(ref colour, Mathf.Abs(new Vector2(x, y).magnitude - 1.25f), side);
                    Add(ref colour, Mathf.Abs(new Vector2(x - l, y).magnitude - 2.3f), ZutColors.Blue);
                    Add(ref colour, Mathf.Abs(new Vector2(x + l, y).magnitude - 2.3f), ZutColors.Green);
                    colour.a = 1f;
                    pixels[py * width + px] = colour;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            return texture;

            void Add(ref Color target, float distance, Color line)
            {
                float outside = Mathf.Max(distance - lineHalf, 0f);
                float halo = Mathf.Exp(-outside / haloWidth) * 0.45f;
                float core = 1f - Mathf.Clamp01(outside / pixel);
                target += line * halo;
                target = Color.Lerp(target, Color.Lerp(line, Color.white, 0.55f), core);
            }
        }

        // Зберігає згенеровану текстуру як PNG-асет, щоб сцена могла на неї посилатися.
        static Texture2D SaveTexture(string name, Texture2D texture)
        {
            var path = $"{ArtFolder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // Знаходить або створює матеріал-асет із потрібним шейдером, кольором і текстурою.
        static Material GetMaterial(string name, string shader, Color color, Texture texture)
        {
            var path = $"{ArtFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            if (texture != null)
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_Smoothness"))
                material.SetFloat("_Smoothness", 0.35f);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Напівпрозорий варіант матеріалу (для спалаху гола й панелі повідомлень).
        static Material GetTransparent(string name, string shader, Color color)
        {
            var material = GetMaterial(name, shader, color, null);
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

        // Додає сцену в Build Settings, щоб її можна було завантажити з меню.
        static void AddToBuildSettings()
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
