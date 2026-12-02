using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.Slingshot
{
    public static class SlingshotSceneBuilder
    {
        const string ScenePath = "Assets/Slingshot/Slingshot.unity";
        const float ViewHeight = 14.8f;
        const float ViewWidth = 26.4f;
        static readonly Vector2 Rest = new Vector2(-9f, -2.3f);
        static readonly Vector2 ForkCentre = new Vector2(-9f, SlingshotLevels.Ground + SlingshotArt.ForkSize.y * 0.5f - 0.05f);
        static readonly Vector2 LongBlock = new Vector2(4f, 0.4f);

        [MenuItem("IPZ/Rebuild Slingshot Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string f = SlingshotArt.Folder;
            float groundHeight = SlingshotLevels.Ground + ViewHeight * 0.5f + 0.3f;
            var sky = Unlit(f, "Sky", SlingshotArt.Sky(ViewWidth + 0.4f, ViewHeight + 0.4f), Color.white, Blending.Alpha);
            var ground = Unlit(f, "Ground", SlingshotArt.Ground(ViewWidth + 0.4f, groundHeight), Color.white, Blending.Alpha);
            var longMaterials = new[]
            {
                Unlit(f, "WoodLong", SlingshotArt.Wood("WoodLong", LongBlock), Color.white, Blending.Alpha),
                Unlit(f, "GlassLong", SlingshotArt.Glass("GlassLong", LongBlock), Color.white, Blending.Alpha),
                Unlit(f, "StoneLong", SlingshotArt.Stone("StoneLong", LongBlock), Color.white, Blending.Alpha),
                Unlit(f, "Target", SlingshotArt.Target(), Color.white, Blending.Alpha),
            };
            var squareMaterials = new[]
            {
                Unlit(f, "WoodBox", SlingshotArt.Wood("WoodBox", Vector2.one), Color.white, Blending.Alpha),
                Unlit(f, "GlassBox", SlingshotArt.Glass("GlassBox", Vector2.one), Color.white, Blending.Alpha),
                Unlit(f, "StoneBox", SlingshotArt.Stone("StoneBox", Vector2.one), Color.white, Blending.Alpha),
                longMaterials[3],
            };
            var ball = SlingshotArt.Ball();
            var projectiles = new[]
            {
                Unlit(f, "Ball1", ball, ZutColors.Light(ZutColors.Player(0)), Blending.Alpha),
                Unlit(f, "Ball2", ball, ZutColors.Light(ZutColors.Player(1)), Blending.Alpha),
            };
            var soft = SlingshotArt.Soft("Dot");
            var dotMaterials = new[]
            {
                Unlit(f, "Dot1", soft, ZutColors.Glow(ZutColors.Player(0), 2.2f), Blending.Additive),
                Unlit(f, "Dot2", soft, ZutColors.Glow(ZutColors.Player(1), 2.2f), Blending.Additive),
            };
            var cursorTexture = SlingshotArt.Cursor();
            var cursorMaterials = new[]
            {
                Unlit(f, "Cursor1", cursorTexture, ZutColors.Glow(ZutColors.Player(0), 2.4f), Blending.Additive),
                Unlit(f, "Cursor2", cursorTexture, ZutColors.Glow(ZutColors.Player(1), 2.4f), Blending.Additive),
            };
            var fork = Unlit(f, "Fork", SlingshotArt.Fork(), Color.white, Blending.Alpha);
            var band = Transparent(f, "Band", new Color(0.35f, 0.08f, 0.08f, 1f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = GameHud.Camera(ViewHeight * 0.5f);
            var hud = GameHud.Build(f, "Proca", new Vector3(0f, 0.5f, 0f));

            var world = new GameObject("World").transform;
            NeonStyle.GlowQuad("Sky", world, new Vector3(0f, 0f, 5f), new Vector2(ViewWidth + 0.4f, ViewHeight + 0.4f), sky);
            float groundCentre = SlingshotLevels.Ground - groundHeight * 0.5f + 0.3f;
            NeonStyle.GlowQuad("Ground", world, new Vector3(0f, groundCentre, 0.5f), new Vector2(ViewWidth + 0.4f, groundHeight), ground);
            var floor = new GameObject("Ground Collider");
            floor.transform.SetParent(world, false);
            var floorCollider = floor.AddComponent<BoxCollider2D>();
            floorCollider.offset = new Vector2(0f, SlingshotLevels.Ground - 5f);
            floorCollider.size = new Vector2(80f, 10f);

            NeonStyle.GlowQuad("Fork", world, new Vector3(ForkCentre.x, ForkCentre.y, 0f), SlingshotArt.ForkSize, fork);
            var bandBack = NeonStyle.GlowQuad("Band Back", world, Vector3.zero, Vector2.one, band).transform;
            var bandFront = NeonStyle.GlowQuad("Band Front", world, Vector3.zero, Vector2.one, band).transform;

            var effects = new GameObject("Effects").transform;
            var dots = new Renderer[24];
            for (int i = 0; i < dots.Length; i++)
                dots[i] = NeonStyle.GlowQuad($"Dot {i + 1}", effects, Vector3.zero, Vector2.one * 0.3f, dotMaterials[0]).GetComponent<Renderer>();
            var debris = new Renderer[48];
            for (int i = 0; i < debris.Length; i++)
                debris[i] = NeonStyle.GlowQuad($"Debris {i + 1}", effects, Vector3.zero, Vector2.one * 0.3f, longMaterials[0]).GetComponent<Renderer>();
            var popups = new TextMesh[12];
            for (int i = 0; i < popups.Length; i++)
                popups[i] = NeonStyle.Text(effects, $"Popup {i + 1}", "", 0.9f, Vector3.zero, Color.white, FontStyle.Bold);
            var cursors = new Renderer[2];
            for (int p = 0; p < cursors.Length; p++)
                cursors[p] = NeonStyle.GlowQuad($"Cursor {p + 1}", effects, Vector3.zero, Vector2.one * 1.2f, cursorMaterials[p]).GetComponent<Renderer>();

            var scores = new[]
            {
                NeonStyle.Text(hud.Root, "Score 1", "", 0.8f, new Vector3(-0.5f, 6.35f, GameHud.Z), ZutColors.Light(ZutColors.Player(0)), FontStyle.Bold),
                NeonStyle.Text(hud.Root, "Score 2", "", 0.8f, new Vector3(5.5f, 6.35f, GameHud.Z), ZutColors.Light(ZutColors.Player(1)), FontStyle.Bold),
            };
            var levelText = NeonStyle.Text(hud.Root, "Level", "", 0.7f, new Vector3(0f, 5.15f, GameHud.Z), ZutColors.Muted);
            var turnText = NeonStyle.Text(hud.Root, "Turn", "", 1f, new Vector3(0f, 4.3f, GameHud.Z), Color.white, FontStyle.Bold);

            var root = new GameObject("Slingshot");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<SlingshotGame>();
            GameHud.AddCameraView(hud.Root, root, f, hud.BlueGlow);

            var so = new SerializedObject(game);
            GameHud.Set(so, "view", camera);
            so.FindProperty("rest").vector2Value = Rest;
            so.FindProperty("forkBack").vector2Value = ForkCentre + new Vector2(-0.38f, 1.48f);
            so.FindProperty("forkFront").vector2Value = ForkCentre + new Vector2(0.38f, 1.48f);
            GameHud.Set(so, "bandBack", bandBack);
            GameHud.Set(so, "bandFront", bandFront);
            GameHud.SetArray(so, "cursors", cursors);
            GameHud.SetArray(so, "dots", dots);
            GameHud.SetArray(so, "dotMaterials", dotMaterials);
            GameHud.SetArray(so, "debris", debris);
            GameHud.SetArray(so, "popups", popups);
            GameHud.SetArray(so, "longMaterials", longMaterials);
            GameHud.SetArray(so, "squareMaterials", squareMaterials);
            GameHud.SetArray(so, "projectileMaterials", projectiles);
            GameHud.SetArray(so, "scoreTexts", scores);
            GameHud.Set(so, "levelText", levelText);
            GameHud.Set(so, "turnText", turnText);
            GameHud.Set(so, "messageText", hud.Message);
            GameHud.Set(so, "detailText", hud.Detail);
            GameHud.Set(so, "hintText", hud.Hint);
            GameHud.Set(so, "messagePanel", hud.Panel);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            GameHud.Register(ScenePath);
        }
    }
}
