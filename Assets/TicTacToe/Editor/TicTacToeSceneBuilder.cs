using System.Linq;
using IPZ.AirHockey;
using IPZ.Style;
using IPZ.Tracking;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static IPZ.Style.ProceduralArt;

namespace IPZ.TicTacToe
{
    public static class TicTacToeSceneBuilder
    {
        const string ScenePath = "Assets/TicTacToe/TicTacToe.unity";
        const float Pitch = 2.95f;
        const float PieceSize = 2.2f;
        const float PieceZ = -0.05f;
        static readonly Vector2 BoardCentre = new Vector2(0f, -0.5f);
        static readonly Vector2[] TraySpots =
        {
            new Vector2(1.25f, 2.5f), new Vector2(-1.25f, 2.5f), new Vector2(1.25f, 0f), new Vector2(-1.25f, 0f), new Vector2(0f, -2.5f),
        };
        const float TrayX = 8.45f;

        [MenuItem("IPZ/Rebuild Tic-Tac-Toe Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            var boardMaterial = Unlit("Board", TicTacToeArt.Board(Pitch), Color.white, Blending.Alpha);
            var crossMaterial = Unlit("Cross", TicTacToeArt.Piece("Cross", TicTacToeArt.Cross), Color.white, Blending.Alpha);
            var noughtMaterial = Unlit("Nought", TicTacToeArt.Piece("Nought", TicTacToeArt.Nought), Color.white, Blending.Alpha);
            var crossShadow = Unlit("CrossShadow", TicTacToeArt.Shadow("CrossShadow", TicTacToeArt.Cross), Color.black, Blending.Alpha);
            var noughtShadow = Unlit("NoughtShadow", TicTacToeArt.Shadow("NoughtShadow", TicTacToeArt.Nought), Color.black, Blending.Alpha);
            var crossHalo = Unlit("CrossHalo", TicTacToeArt.Halo("CrossHalo", TicTacToeArt.Cross), ZutColors.Glow(ZutColors.Player(0), 2.4f), Blending.Additive);
            var noughtHalo = Unlit("NoughtHalo", TicTacToeArt.Halo("NoughtHalo", TicTacToeArt.Nought), ZutColors.Glow(ZutColors.Player(1), 2.4f), Blending.Additive);
            var cursorTexture = TicTacToeArt.Cursor();
            var cursorMaterials = new[]
            {
                Unlit("Cursor1", cursorTexture, ZutColors.Glow(ZutColors.Player(0), 2.4f), Blending.Additive),
                Unlit("Cursor2", cursorTexture, ZutColors.Glow(ZutColors.Player(1), 2.4f), Blending.Additive),
            };
            var cellMaterial = Unlit("CellGlow", TicTacToeArt.CellGlow(), ZutColors.Glow(ZutColors.Green, 2f), Blending.Additive);
            var lineMaterial = Unlit("WinLine", TicTacToeArt.Line(), ZutColors.Glow(ZutColors.Green, 3f), Blending.Additive);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = GameHud.Camera(7.4f);
            var hud = GameHud.Build(TicTacToeArt.Folder, "Kółko i krzyżyk", new Vector3(0f, -0.5f, 0f));
            var greenGlow = hud.GreenGlow;
            var blueGlow = hud.BlueGlow;

            var table = new GameObject("Table").transform;
            NeonStyle.GlowQuad("Board", table, new Vector3(BoardCentre.x, BoardCentre.y, 0.1f), Vector2.one * TicTacToeArt.BoardSpan, boardMaterial);
            var cellHighlight = NeonStyle.GlowQuad("Cell Highlight", table, new Vector3(BoardCentre.x, BoardCentre.y, 0.02f),
                Vector2.one * TicTacToeArt.CellHalf * 2.5f, cellMaterial);
            var winLine = NeonStyle.GlowQuad("Win Line", table, new Vector3(BoardCentre.x, BoardCentre.y, -0.4f), new Vector2(1f, 1.1f), lineMaterial);

            var pieces = new System.Collections.Generic.List<TicTacToePiece>();
            for (int player = 0; player < 2; player++)
            {
                float side = player == 0 ? -1f : 1f;
                var trayCentre = new Vector2(side * TrayX, BoardCentre.y);
                NeonStyle.GlowFrame($"Tray {player + 1}", table, new Vector3(trayCentre.x, trayCentre.y, 0.1f), new Vector2(5f, 7.9f), 0.05f,
                    player == 0 ? greenGlow : blueGlow);
                for (int i = 0; i < TraySpots.Length; i++)
                {
                    var spot = trayCentre + new Vector2(TraySpots[i].x * side, TraySpots[i].y);
                    pieces.Add(player == 0
                        ? MakePiece(table, $"X {i + 1}", TicTacToeRules.Cross, spot, crossMaterial, crossShadow, crossHalo)
                        : MakePiece(table, $"O {i + 1}", TicTacToeRules.Nought, spot, noughtMaterial, noughtShadow, noughtHalo));
                }
            }

            var cursors = new Renderer[2];
            for (int p = 0; p < 2; p++)
                cursors[p] = NeonStyle.GlowQuad($"Cursor {p + 1}", table, new Vector3(0f, 0f, -1.6f), Vector2.one * 1.3f, cursorMaterials[p])
                    .GetComponent<Renderer>();

            var score = NeonStyle.Text(hud.Root, "Score", "", 0.9f, new Vector3(3f, 6.5f, GameHud.Z), Color.white, FontStyle.Bold);
            var draws = NeonStyle.Text(hud.Root, "Draws", "", 0.62f, new Vector3(3f, 5.85f, GameHud.Z), ZutColors.Muted);
            var turn = NeonStyle.Text(hud.Root, "Turn", "", 1f, new Vector3(0f, 4.95f, GameHud.Z), Color.white, FontStyle.Bold);
            var root = new GameObject("TicTacToe");
            root.AddComponent<HandTrackingReceiver>();
            root.AddComponent<AudioSource>();
            root.AddComponent<GameAudio>();
            var game = root.AddComponent<TicTacToeGame>();
            GameHud.AddCameraView(hud.Root, root, TicTacToeArt.Folder, blueGlow);

            var so = new SerializedObject(game);
            so.FindProperty("view").objectReferenceValue = camera;
            var pieceArray = so.FindProperty("pieces");
            pieceArray.arraySize = pieces.Count;
            for (int i = 0; i < pieces.Count; i++)
                pieceArray.GetArrayElementAtIndex(i).objectReferenceValue = pieces[i];
            so.FindProperty("boardCentre").vector2Value = BoardCentre;
            so.FindProperty("pitch").floatValue = Pitch;
            so.FindProperty("cellHighlight").objectReferenceValue = cellHighlight.GetComponent<Renderer>();
            so.FindProperty("winLine").objectReferenceValue = winLine.GetComponent<Renderer>();
            var cursorArray = so.FindProperty("cursors");
            cursorArray.arraySize = cursors.Length;
            for (int i = 0; i < cursors.Length; i++)
                cursorArray.GetArrayElementAtIndex(i).objectReferenceValue = cursors[i];
            so.FindProperty("scoreText").objectReferenceValue = score;
            so.FindProperty("drawsText").objectReferenceValue = draws;
            so.FindProperty("turnText").objectReferenceValue = turn;
            so.FindProperty("messageText").objectReferenceValue = hud.Message;
            so.FindProperty("detailText").objectReferenceValue = hud.Detail;
            so.FindProperty("hintText").objectReferenceValue = hud.Hint;
            so.FindProperty("messagePanel").objectReferenceValue = hud.Panel;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);
            GameHud.Register(ScenePath);
        }

        static TicTacToePiece MakePiece(Transform parent, string name, int mark, Vector2 home, Material body, Material shadow, Material halo)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = new Vector3(home.x, home.y, PieceZ);
            float size = PieceSize * TicTacToeArt.PieceSpan;

            var haloQuad = NeonStyle.GlowQuad("Halo", root, new Vector3(0f, 0f, 0.03f), Vector2.one * size, halo);
            var shadowRoot = new GameObject("Shadow").transform;
            shadowRoot.SetParent(root, false);
            shadowRoot.localPosition = new Vector3(0.07f, -0.09f, 0.02f);
            NeonStyle.GlowQuad("Quad", shadowRoot, Vector3.zero, Vector2.one * size, shadow);
            var bodyRoot = new GameObject("Body").transform;
            bodyRoot.SetParent(root, false);
            NeonStyle.GlowQuad("Quad", bodyRoot, Vector3.zero, Vector2.one * size, body);

            var piece = root.gameObject.AddComponent<TicTacToePiece>();
            var so = new SerializedObject(piece);
            so.FindProperty("mark").intValue = mark;
            so.FindProperty("body").objectReferenceValue = bodyRoot;
            so.FindProperty("shadow").objectReferenceValue = shadowRoot;
            so.FindProperty("halo").objectReferenceValue = haloQuad.GetComponent<Renderer>();
            so.ApplyModifiedPropertiesWithoutUndo();
            return piece;
        }

        static Material Unlit(string name, Texture2D texture, Color colour, Blending blending) =>
            ProceduralArt.Unlit(TicTacToeArt.Folder, name, texture, colour, blending);
    }
}
