using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.Shooter
{
    public static class ShooterSceneBuilder
    {
        const string ScenePath = "Assets/Shooter/Shooter.unity";
        const float ViewHeight = 14.8f;
        const float ViewWidth = 26.4f;
        static readonly Color Amber = new Color(1f, 0.68f, 0.15f);
        static readonly Color Violet = new Color(0.66f, 0.4f, 1f);
        static readonly Color Cyan = new Color(0.35f, 0.9f, 1f);

        [MenuItem("IPZ/Rebuild Shooter Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            string f = ShooterArt.Folder;
            var farStars = Unlit(f, "StarsFar", ShooterArt.Stars("StarsFar", 0.1f, 0.55f, true), Color.white, Blending.Additive);
            var nearStars = Unlit(f, "StarsNear", ShooterArt.Stars("StarsNear", 0.04f, 1.1f, false), Color.white, Blending.Additive);
            var shipMaterials = new[]
            {
                Unlit(f, "Ship1", ShooterArt.Ship("Ship1", Color.Lerp(ZutColors.Player(0), Color.white, 0.15f)), Color.white, Blending.Alpha),
                Unlit(f, "Ship2", ShooterArt.Ship("Ship2", Color.Lerp(ZutColors.Player(1), Color.white, 0.15f)), Color.white, Blending.Alpha),
            };
            var enemyMaterials = new[]
            {
                Unlit(f, "Enemy1", ShooterArt.Enemy("Enemy1", 0, Amber), Color.white, Blending.Alpha),
                Unlit(f, "Enemy2", ShooterArt.Enemy("Enemy2", 1, Violet), Color.white, Blending.Alpha),
                Unlit(f, "Enemy3", ShooterArt.Enemy("Enemy3", 2, ZutColors.Red), Color.white, Blending.Alpha),
            };
            var flash = Unlit(f, "EnemyFlash", ShooterArt.Enemy("EnemyFlash", 1, Color.white), ZutColors.Glow(Color.white, 2f), Blending.Alpha);
            var bolt = ShooterArt.Bolt("Bolt");
            var playerShots = new[]
            {
                Unlit(f, "Shot1", bolt, ZutColors.Glow(ZutColors.Light(ZutColors.Player(0)), 2.6f), Blending.Additive),
                Unlit(f, "Shot2", bolt, ZutColors.Glow(ZutColors.Light(ZutColors.Player(1)), 2.6f), Blending.Additive),
            };
            var orb = ShooterArt.Orb("Orb");
            var enemyShot = Unlit(f, "EnemyShot", orb, ZutColors.Glow(new Color(1f, 0.35f, 0.25f), 2.6f), Blending.Additive);
            var particleMaterials = new[]
            {
                Unlit(f, "Spark1", orb, ZutColors.Glow(ZutColors.Player(0), 2.4f), Blending.Additive),
                Unlit(f, "Spark2", orb, ZutColors.Glow(ZutColors.Player(1), 2.4f), Blending.Additive),
                Unlit(f, "SparkHot", orb, ZutColors.Glow(Amber, 2.6f), Blending.Additive),
                Unlit(f, "SparkWhite", orb, ZutColors.Glow(Color.white, 2.2f), Blending.Additive),
            };
            var engineMaterial = Unlit(f, "Engine", orb, ZutColors.Glow(Cyan, 2.4f), Blending.Additive);
            var shieldMaterial = Unlit(f, "Shield", ShooterArt.Ring("Shield"), ZutColors.Glow(Cyan, 1.8f), Blending.Additive);
            var beamTexture = ShooterArt.Beam("Beam");
            var beamMaterials = new[]
            {
                Unlit(f, "Beam1", beamTexture, ZutColors.Glow(ZutColors.Light(ZutColors.Player(0)), 3f), Blending.Additive),
                Unlit(f, "Beam2", beamTexture, ZutColors.Glow(ZutColors.Light(ZutColors.Player(1)), 3f), Blending.Additive),
            };
            var barTexture = ShooterArt.Bar("Bar");
            var barBack = Unlit(f, "BarBack", barTexture, new Color(1f, 1f, 1f, 0.18f), Blending.Alpha);
            var shieldBar = Unlit(f, "ShieldBar", barTexture, ZutColors.Glow(Cyan, 1.6f), Blending.Alpha);
            var chargeBar = Unlit(f, "ChargeBar", barTexture, ZutColors.Glow(Amber, 1.6f), Blending.Alpha);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameHud.Camera(ViewHeight * 0.5f);
            var hud = GameHud.Build(f, "Kosmos", new Vector3(0f, 0.3f, 0f));

            var world = new GameObject("World").transform;
            var far = NeonStyle.GlowQuad("Stars Far", world, new Vector3(0f, 0f, 6f), new Vector2(ViewWidth, ViewWidth), farStars);
            var near = NeonStyle.GlowQuad("Stars Near", world, new Vector3(0f, 0f, 5f), new Vector2(ViewWidth, ViewWidth), nearStars);
            farStars.SetTextureScale("_BaseMap", Vector2.one * 1.5f);
            nearStars.SetTextureScale("_BaseMap", Vector2.one * 2.5f);

            int players = 2;
            var ships = new Transform[players];
            var bodies = new Renderer[players];
            var engines = new Renderer[players];
            var shields = new Renderer[players];
            var beams = new Renderer[players];
            var shieldFills = new Transform[players];
            var chargeFills = new Transform[players];
            var chargeGlows = new Renderer[players];
            for (int p = 0; p < players; p++)
            {
                var ship = new GameObject($"Ship {p + 1}").transform;
                ship.SetParent(world, false);
                ships[p] = ship;
                beams[p] = NeonStyle.GlowQuad("Beam", ship, new Vector3(0f, 8.6f, 0.05f), new Vector2(2.2f, 16f), beamMaterials[p]).GetComponent<Renderer>();
                engines[p] = NeonStyle.GlowQuad("Engine", ship, new Vector3(0f, -0.62f, 0.02f), new Vector2(0.45f, 0.7f), engineMaterial).GetComponent<Renderer>();
                bodies[p] = NeonStyle.GlowQuad("Body", ship, Vector3.zero, Vector2.one * 1.6f, shipMaterials[p]).GetComponent<Renderer>();
                shields[p] = NeonStyle.GlowQuad("Shield", ship, new Vector3(0f, 0.05f, -0.05f), Vector2.one * 2.3f, shieldMaterial).GetComponent<Renderer>();
                chargeGlows[p] = NeonStyle.GlowQuad("Charge Glow", ship, new Vector3(0f, 0f, 0.03f), Vector2.one * 1.5f, particleMaterials[2]).GetComponent<Renderer>();
                NeonStyle.GlowQuad("Shield Bar Back", ship, new Vector3(0f, -1.05f, 0f), new Vector2(1.3f, 0.1f), barBack);
                NeonStyle.GlowQuad("Charge Bar Back", ship, new Vector3(0f, -1.22f, 0f), new Vector2(1.3f, 0.1f), barBack);
                shieldFills[p] = NeonStyle.GlowQuad("Shield Bar", ship, new Vector3(0f, -1.05f, -0.01f), new Vector2(1.3f, 0.1f), shieldBar).transform;
                chargeFills[p] = NeonStyle.GlowQuad("Charge Bar", ship, new Vector3(0f, -1.22f, -0.01f), new Vector2(1.3f, 0.1f), chargeBar).transform;
            }

            var pools = new GameObject("Pools").transform;
            var playerShotRenderers = Quads(pools, "Shot", 80, new Vector2(0.34f, 1f), playerShots[0]);
            var enemyShotRenderers = Quads(pools, "Enemy Shot", 60, Vector2.one * 0.55f, enemyShot);
            var enemyRenderers = Quads(pools, "Enemy", 32, Vector2.one, enemyMaterials[0]);
            var sparks = Quads(pools, "Spark", 220, Vector2.one, particleMaterials[0]);

            var scores = new[]
            {
                NeonStyle.Text(hud.Root, "Score 1", "", 0.75f, new Vector3(-0.5f, 6.35f, GameHud.Z), ZutColors.Light(ZutColors.Player(0)), FontStyle.Bold),
                NeonStyle.Text(hud.Root, "Score 2", "", 0.75f, new Vector3(5.5f, 6.35f, GameHud.Z), ZutColors.Light(ZutColors.Player(1)), FontStyle.Bold),
            };
            var waveText = NeonStyle.Text(hud.Root, "Wave", "", 0.75f, new Vector3(-5.5f, 6.35f, GameHud.Z), ZutColors.Muted, FontStyle.Bold);

            var root = new GameObject("Shooter");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<ShooterGame>();
            GameHud.AddCameraView(hud.Root, root, f, hud.BlueGlow);

            var so = new SerializedObject(game);
            GameHud.SetArray(so, "ships", ships);
            GameHud.SetArray(so, "shipBodies", bodies);
            GameHud.SetArray(so, "engines", engines);
            GameHud.SetArray(so, "shields", shields);
            GameHud.SetArray(so, "beams", beams);
            GameHud.SetArray(so, "shieldBars", shieldFills);
            GameHud.SetArray(so, "chargeBars", chargeFills);
            GameHud.SetArray(so, "chargeGlows", chargeGlows);
            GameHud.SetArray(so, "playerShots", playerShotRenderers);
            GameHud.SetArray(so, "enemyShots", enemyShotRenderers);
            GameHud.SetArray(so, "enemyRenderers", enemyRenderers);
            GameHud.SetArray(so, "particles", sparks);
            GameHud.SetArray(so, "starLayers", new[] { far.GetComponent<Renderer>(), near.GetComponent<Renderer>() });
            GameHud.SetArray(so, "enemyMaterials", enemyMaterials);
            GameHud.Set(so, "flashMaterial", flash);
            GameHud.SetArray(so, "playerShotMaterials", playerShots);
            GameHud.SetArray(so, "particleMaterials", particleMaterials);
            GameHud.SetArray(so, "scoreTexts", scores);
            GameHud.Set(so, "waveText", waveText);
            GameHud.Set(so, "messageText", hud.Message);
            GameHud.Set(so, "detailText", hud.Detail);
            GameHud.Set(so, "hintText", hud.Hint);
            GameHud.Set(so, "messagePanel", hud.Panel);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            GameHud.Register(ScenePath);
        }

        static Renderer[] Quads(Transform parent, string name, int count, Vector2 size, Material material)
        {
            var result = new Renderer[count];
            for (int i = 0; i < count; i++)
                result[i] = NeonStyle.GlowQuad($"{name} {i + 1}", parent, new Vector3(0f, -20f, 0f), size, material).GetComponent<Renderer>();
            return result;
        }
    }
}
