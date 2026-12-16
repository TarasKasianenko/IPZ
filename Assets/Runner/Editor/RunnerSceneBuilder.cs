using System.Linq;
using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace IPZ.Runner
{
    // Генерує сцену Assets/Runner/Runner.unity для гри «Bieg»: матеріали, камеру, світло, туман, інтерфейс і логіку.
    // Трасу, перешкоди й бігуна будує RunnerGame під час гри. Перебудова затирає ручні зміни в сцені.
    public static class RunnerSceneBuilder
    {
        const string ScenePath = "Assets/Runner/Runner.unity";
        const string ArtFolder = "Assets/Runner/Art";
        // Шар інтерфейсу: його малює окрема камера поверх світу, щоб тунель і перешкоди не закривали написи.
        const int HudLayer = 5;
        // Інтерфейс стоїть за 3 одиниці перед камерою; масштаб підібрано так, щоб координати написів були
        // такими ж, як в інших іграх (видима висота ±7.46 при куті огляду 60°).
        const float HudDistance = 3f;
        const float CameraFov = 60f;

        static readonly Color Gold = new Color(1f, 0.78f, 0.22f);
        static readonly Color Orange = new Color(1f, 0.5f, 0.12f);

        [MenuItem("IPZ/Rebuild Runner Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (!AssetDatabase.IsValidFolder(ArtFolder))
                AssetDatabase.CreateFolder("Assets/Runner", "Art");

            var floor = NeonStyle.GlowLit(ArtFolder, "Floor", ZutColors.Deep, ZutColors.Navy, 0.35f);
            var line = NeonStyle.Glow(ArtFolder, "Line", ZutColors.Blue, 2.2f);
            var arch1 = NeonStyle.Glow(ArtFolder, "Arch1", ZutColors.Green, 1.8f);
            var arch2 = NeonStyle.Glow(ArtFolder, "Arch2", ZutColors.Blue, 1.8f);
            var low = NeonStyle.GlowLit(ArtFolder, "Low", ZutColors.Red, ZutColors.Red, 0.9f);
            var beam = NeonStyle.GlowLit(ArtFolder, "Beam", Orange, Orange, 1.1f);
            var block = NeonStyle.GlowLit(ArtFolder, "Block", ZutColors.Navy, ZutColors.Blue, 0.35f);
            var coin = NeonStyle.Glow(ArtFolder, "Coin", Gold, 1.7f);
            var player = NeonStyle.GlowLit(ArtFolder, "Player", ZutColors.White, ZutColors.White, 0.2f);
            var playerGlow = NeonStyle.Glow(ArtFolder, "PlayerGlow", ZutColors.Green, 2f);
            var flame = NeonStyle.Glow(ArtFolder, "Flame", Orange, 3f);
            var jetpack = NeonStyle.GlowLit(ArtFolder, "Jetpack", Orange, Orange, 0.7f);
            var boots = NeonStyle.Glow(ArtFolder, "Boots", ZutColors.Green, 2.6f);
            var magnet = NeonStyle.Glow(ArtFolder, "Magnet", ZutColors.Red, 2.2f);
            var laneIdle = NeonStyle.Glow(ArtFolder, "LaneIdle", Color.Lerp(ZutColors.Deep, ZutColors.Blue, 0.35f), 1f);
            var laneActive = NeonStyle.Glow(ArtFolder, "LaneActive", ZutColors.Green, 2f);
            var greenGlow = NeonStyle.Glow(ArtFolder, "Glow1", ZutColors.Green, 2f);
            var blueGlow = NeonStyle.Glow(ArtFolder, "Glow2", ZutColors.Blue, 2f);
            var screenMaterial = NeonStyle.Screen(ArtFolder);
            var panelMaterial = Transparent("MessagePanel", new Color(ZutColors.Night.r, ZutColors.Night.g, ZutColors.Night.b, 0.86f));

            // Темний тунель: туман ховає появу траси вдалині.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.45f, 0.5f, 0.6f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = ZutColors.Night;
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 150f;

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.position = new Vector3(0f, 3.3f, -6.8f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.fieldOfView = CameraFov;
            camera.farClipPlane = 220f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.cullingMask = ~(1 << HudLayer);
            NeonStyle.SetUpCamera(camera);
            cameraObject.AddComponent<AudioListener>();

            // Камера інтерфейсу накладається поверх основної (стек камер URP).
            var hudCameraObject = new GameObject("HUD Camera");
            hudCameraObject.transform.SetParent(cameraObject.transform, false);
            var hudCamera = hudCameraObject.AddComponent<Camera>();
            hudCamera.fieldOfView = CameraFov;
            hudCamera.cullingMask = 1 << HudLayer;
            hudCamera.nearClipPlane = 0.1f;
            hudCamera.farClipPlane = 10f;
            var hudData = hudCamera.GetUniversalAdditionalCameraData();
            hudData.renderType = CameraRenderType.Overlay;
            hudData.renderPostProcessing = false;
            camera.GetUniversalAdditionalCameraData().cameraStack.Add(hudCamera);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(40f, 25f, 0f);
            light.intensity = 1.1f;
            light.shadows = LightShadows.None;
            NeonStyle.AddBloom();

            // Інтерфейс: назва, рахунок, монети, рекорд, життя, бонуси, підказка, доріжка тіла й мініатюра камери.
            var hud = new GameObject("HUD").transform;
            hud.SetParent(hudCameraObject.transform, false);
            hud.localPosition = new Vector3(0f, 0f, HudDistance);
            hud.localScale = Vector3.one * (HudDistance * Mathf.Tan(CameraFov * 0.5f * Mathf.Deg2Rad) / 7.46f);

            NeonStyle.Logo(hud, new Vector3(-11.9f, 6.45f, 0f), 1.2f);
            var title = NeonStyle.Text(hud, "Title", "Bieg", 1.5f, new Vector3(-10.9f, 6.45f, 0f), Color.white, FontStyle.Bold);
            title.anchor = TextAnchor.MiddleLeft;
            var score = NeonStyle.Text(hud, "Score", "", 1.1f, new Vector3(-4.2f, 6.45f, 0f), Color.white, FontStyle.Bold);
            var coins = NeonStyle.Text(hud, "Coins", "", 1.1f, new Vector3(0.6f, 6.45f, 0f), Gold, FontStyle.Bold);
            var best = NeonStyle.Text(hud, "Best", "", 0.9f, new Vector3(5.2f, 6.45f, 0f), ZutColors.Muted);
            var lives = NeonStyle.Text(hud, "Lives", "", 1f, new Vector3(-12.6f, 5.2f, 0f), ZutColors.Light(ZutColors.Red), FontStyle.Bold);
            lives.anchor = TextAnchor.MiddleLeft;
            var power = NeonStyle.Text(hud, "Power", "", 0.9f, new Vector3(0f, 5.2f, 0f), ZutColors.Light(ZutColors.Green), FontStyle.Bold);
            var hint = NeonStyle.Text(hud, "Hint", "", 0.85f, new Vector3(0f, -6.85f, 0f), ZutColors.Muted);

            // Три клітинки: на якій доріжці зараз стоїть тіло гравця.
            NeonStyle.Text(hud, "Lane Label", "Twoja pozycja", 0.7f, new Vector3(0f, -4.85f, 0f), ZutColors.Muted);
            var cells = new Renderer[3];
            for (int i = 0; i < 3; i++)
                cells[i] = NeonStyle.GlowQuad($"Lane {i}", hud, new Vector3((i - 1) * 1.5f, -5.6f, 0f), new Vector2(1.3f, 0.55f), laneIdle)
                    .GetComponent<Renderer>();

            // Центральна панель повідомлень із двоколірними лініями зверху й знизу.
            var panel = NeonStyle.GlowQuad("MessagePanel", hud, new Vector3(0f, 0.6f, 0.2f), new Vector2(15f, 4.4f), panelMaterial);
            foreach (float edge in new[] { 0.5f, -0.5f })
            {
                NeonStyle.GlowQuad("Line Green", panel.transform, new Vector3(-0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.4f), greenGlow);
                NeonStyle.GlowQuad("Line Blue", panel.transform, new Vector3(0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.4f), blueGlow);
            }
            var message = NeonStyle.Text(hud, "Message", "", 1.9f, new Vector3(0f, 1.45f, 0f), Color.white, FontStyle.Bold);
            message.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(ArtFolder, message.font, ZutColors.White, 1.15f);
            var detail = NeonStyle.Text(hud, "Detail", "", 0.8f, new Vector3(0f, -0.25f, 0f), ZutColors.Muted);
            message.transform.SetParent(panel.transform, true);
            detail.transform.SetParent(panel.transform, true);

            // Мініатюра камери більша, ніж в інших іграх: гравцеві видно, чи камера бачить усе тіло.
            var thumbnailPosition = new Vector3(10.6f, 3.9f, 0f);
            NeonStyle.GlowFrame("Camera Glow", hud, thumbnailPosition + new Vector3(0f, 0f, -0.02f), new Vector2(4.1f, 3.08f), 0.06f, blueGlow);
            var thumbnail = NeonStyle.GlowQuad("Camera View", hud, thumbnailPosition, new Vector2(4f, 3f), screenMaterial);

            foreach (var t in hud.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = HudLayer;

            // Об'єкт з логікою гри, звуком і мініатюрою камери; посилання прив'язуються через SerializedObject.
            var root = new GameObject("Runner");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<RunnerGame>();
            var cameraView = root.AddComponent<CameraThumbnail>();

            var viewSo = new SerializedObject(cameraView);
            viewSo.FindProperty("screen").objectReferenceValue = thumbnail.GetComponent<Renderer>();
            viewSo.ApplyModifiedPropertiesWithoutUndo();

            var so = new SerializedObject(game);
            so.FindProperty("view").objectReferenceValue = camera;
            so.FindProperty("scoreText").objectReferenceValue = score;
            so.FindProperty("coinsText").objectReferenceValue = coins;
            so.FindProperty("bestText").objectReferenceValue = best;
            so.FindProperty("livesText").objectReferenceValue = lives;
            so.FindProperty("powerText").objectReferenceValue = power;
            so.FindProperty("messageText").objectReferenceValue = message;
            so.FindProperty("detailText").objectReferenceValue = detail;
            so.FindProperty("hintText").objectReferenceValue = hint;
            so.FindProperty("messagePanel").objectReferenceValue = panel;
            var cellsProperty = so.FindProperty("laneCells");
            cellsProperty.arraySize = cells.Length;
            for (int i = 0; i < cells.Length; i++)
                cellsProperty.GetArrayElementAtIndex(i).objectReferenceValue = cells[i];
            so.FindProperty("laneIdleMaterial").objectReferenceValue = laneIdle;
            so.FindProperty("laneActiveMaterial").objectReferenceValue = laneActive;
            so.FindProperty("floorMaterial").objectReferenceValue = floor;
            so.FindProperty("lineMaterial").objectReferenceValue = line;
            var arches = so.FindProperty("archMaterials");
            arches.arraySize = 2;
            arches.GetArrayElementAtIndex(0).objectReferenceValue = arch1;
            arches.GetArrayElementAtIndex(1).objectReferenceValue = arch2;
            so.FindProperty("lowMaterial").objectReferenceValue = low;
            so.FindProperty("beamMaterial").objectReferenceValue = beam;
            so.FindProperty("blockMaterial").objectReferenceValue = block;
            so.FindProperty("coinMaterial").objectReferenceValue = coin;
            so.FindProperty("playerMaterial").objectReferenceValue = player;
            so.FindProperty("playerGlowMaterial").objectReferenceValue = playerGlow;
            so.FindProperty("flameMaterial").objectReferenceValue = flame;
            so.FindProperty("jetpackMaterial").objectReferenceValue = jetpack;
            so.FindProperty("bootsMaterial").objectReferenceValue = boots;
            so.FindProperty("magnetMaterial").objectReferenceValue = magnet;
            so.FindProperty("doubleMaterial").objectReferenceValue = coin;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.All(s => s.path != ScenePath))
                scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }

        // Напівпрозорий матеріал для підкладки повідомлень.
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
