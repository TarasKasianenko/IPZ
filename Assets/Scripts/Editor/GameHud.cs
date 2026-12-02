using IPZ.AirHockey;
using UnityEditor;
using UnityEngine;

namespace IPZ.Style
{
    public static class GameHud
    {
        public const float Z = -3f;

        public struct Parts
        {
            public Transform Root;
            public GameObject Panel;
            public TextMesh Message;
            public TextMesh Detail;
            public TextMesh Hint;
            public Material GreenGlow;
            public Material BlueGlow;
        }

        public static Camera Camera(float orthographicSize)
        {
            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraObject.transform.position = new Vector3(0f, 0f, -20f);
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = orthographicSize;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 60f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            NeonStyle.SetUpCamera(camera);
            cameraObject.AddComponent<AudioListener>();
            NeonStyle.AddBloom();
            return camera;
        }

        public static Parts Build(string folder, string title, Vector3 panelPosition)
        {
            var parts = new Parts
            {
                GreenGlow = NeonStyle.Glow(folder, "Glow1", ZutColors.Player(0), 2f),
                BlueGlow = NeonStyle.Glow(folder, "Glow2", ZutColors.Player(1), 2f),
            };
            var hud = new GameObject("HUD").transform;
            parts.Root = hud;
            NeonStyle.Logo(hud, new Vector3(-11.9f, 6.45f, Z), 1.2f);
            var titleText = NeonStyle.Text(hud, "Title", title, 1.2f, new Vector3(-10.9f, 6.45f, Z), Color.white, FontStyle.Bold);
            titleText.anchor = TextAnchor.MiddleLeft;
            parts.Hint = NeonStyle.Text(hud, "Hint", "", 0.8f, new Vector3(0f, -6.85f, Z), ZutColors.Muted);

            var panelMaterial = ProceduralArt.Transparent(folder, "MessagePanel",
                new Color(ZutColors.Night.r, ZutColors.Night.g, ZutColors.Night.b, 0.88f));
            var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = "MessagePanel";
            Object.DestroyImmediate(panel.GetComponent<Collider>());
            panel.transform.SetParent(hud, false);
            panel.transform.localPosition = panelPosition + new Vector3(0f, 0f, Z - 1f);
            panel.transform.localScale = new Vector3(13f, 4.2f, 1f);
            panel.GetComponent<Renderer>().sharedMaterial = panelMaterial;
            foreach (float edge in new[] { 0.5f, -0.5f })
            {
                NeonStyle.GlowQuad("Line Green", panel.transform, new Vector3(-0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.2f), parts.GreenGlow);
                NeonStyle.GlowQuad("Line Blue", panel.transform, new Vector3(0.25f, edge, -0.01f), new Vector2(0.5f, 0.06f / 4.2f), parts.BlueGlow);
            }
            parts.Message = NeonStyle.Text(hud, "Message", "", 1.9f, panelPosition + new Vector3(0f, 0.75f, Z - 1.1f), Color.white, FontStyle.Bold);
            parts.Message.GetComponent<MeshRenderer>().sharedMaterial = NeonStyle.NeonText(folder, parts.Message.font, Color.white, 1.5f);
            parts.Detail = NeonStyle.Text(hud, "Detail", "", 0.85f, panelPosition + new Vector3(0f, -0.9f, Z - 1.1f), ZutColors.Muted);
            parts.Message.transform.SetParent(panel.transform, true);
            parts.Detail.transform.SetParent(panel.transform, true);
            parts.Panel = panel;
            return parts;
        }

        public static void AddCameraView(Transform hud, GameObject root, string folder, Material frame)
        {
            var position = new Vector3(11.3f, 6.1f, Z);
            NeonStyle.GlowFrame("Camera Glow", hud, position + new Vector3(0f, 0f, -0.02f), new Vector2(2.6f, 1.95f), 0.06f, frame);
            var screen = NeonStyle.GlowQuad("Camera View", hud, position, new Vector2(2.5f, 1.875f), NeonStyle.Screen(folder));
            var view = root.AddComponent<CameraThumbnail>();
            var so = new SerializedObject(view);
            so.FindProperty("screen").objectReferenceValue = screen.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void Set(SerializedObject so, string property, Object value) => so.FindProperty(property).objectReferenceValue = value;

        public static void SetArray<T>(SerializedObject so, string property, T[] values) where T : Object
        {
            var array = so.FindProperty(property);
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        public static void Register(string scenePath)
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.TrueForAll(s => s.path != scenePath))
                scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            AssetDatabase.SaveAssets();
        }
    }
}
