using IPZ.AirHockey;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.TicTacToe
{
    [RequireComponent(typeof(HandTrackingReceiver), typeof(GameAudio))]
    public class TicTacToeGame : MonoBehaviour
    {
        const string PlayersKey = "ipz.players";
        const string SoundKey = "ipz.sound";
        const string LobbyScene = "Lobby";
        const int Players = 2;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        enum State { Waiting, Playing, RoundOver, Paused }

        struct Pointer
        {
            public Vector2 Position;
            public bool Visible;
            public bool Pinching;
            public bool Immediate;
        }

        [Header("Scene")]
        [SerializeField] Camera view;
        [SerializeField] TicTacToePiece[] pieces;
        [SerializeField] Vector2 boardCentre = new Vector2(0f, -0.5f);
        [SerializeField] float pitch = 2.95f;
        [SerializeField] Renderer cellHighlight;
        [SerializeField] Renderer winLine;
        [SerializeField] Renderer[] cursors;
        [SerializeField] TextMesh scoreText;
        [SerializeField] TextMesh drawsText;
        [SerializeField] TextMesh turnText;
        [SerializeField] TextMesh messageText;
        [SerializeField] TextMesh detailText;
        [SerializeField] TextMesh hintText;
        [SerializeField] GameObject messagePanel;

        [Header("Hands")]
        [SerializeField] Rect reach = new Rect(-11.5f, -5.8f, 23f, 10.8f);
        [SerializeField] float cursorSharpness = 16f;
        [SerializeField] float grabRadius = 1.4f;
        [SerializeField] float releaseSeconds = 0.12f;
        [SerializeField] float dropAfterLostSeconds = 0.6f;
        [SerializeField] float mouseOverrideSeconds = 2f;

        [Header("Look")]
        [SerializeField] float idleGlow = 0.35f;
        [SerializeField] float cursorGlow = 2.4f;
        [SerializeField] float highlightGlow = 2.2f;
        [SerializeField] float winGlow = 3f;
        [SerializeField] float cursorScale = 1f;

        [Header("Flow")]
        [SerializeField] float readySeconds = 0.6f;
        [SerializeField] float commandSeconds = 1f;
        [SerializeField] float menuSeconds = 3f;
        [SerializeField] float roundOverSeconds = 1.5f;
        [SerializeField] float computerDelay = 0.9f;
        [SerializeField, Range(0f, 1f)] float computerMistake = 0.2f;

        readonly int[] board = new int[9];
        readonly int[] score = new int[Players];
        readonly bool[] ready = new bool[Players];
        readonly Pointer[] pointers = new Pointer[Players];
        readonly Vector2[] cursorPositions = new Vector2[Players];
        readonly bool[] cursorPlaced = new bool[Players];
        readonly System.Random random = new System.Random();

        HandTrackingReceiver receiver;
        GameAudio gameAudio;
        PlayerHand[] hands;
        Material[] cursorMaterials;
        Material highlightMaterial, winMaterial;
        TicTacToePiece held, hovered, computerPiece;
        State state;
        int draws, turn, starter, hoverCell = -1, winningLine = -1, computerCell = -1;
        float stateTime, turnTime, releaseTimer, lostTimer, mouseAt = float.NegativeInfinity;
        Vector3 lastMouse;
        bool singlePlayer;

        void Awake()
        {
            receiver = GetComponent<HandTrackingReceiver>();
            gameAudio = GetComponent<GameAudio>();
            Application.runInBackground = true;
            AudioListener.volume = PlayerPrefs.GetInt(SoundKey, 1) == 1 ? 1f : 0f;

            singlePlayer = Mathf.Clamp(PlayerPrefs.GetInt(PlayersKey, 2), 1, 2) == 1;
            hands = singlePlayer
                ? new[] { new PlayerHand(1, 0, 3, 2) }
                : new[] { new PlayerHand(1, 0), new PlayerHand(3, 2) };

            cursorMaterials = new Material[cursors.Length];
            for (int i = 0; i < cursors.Length; i++)
                cursorMaterials[i] = cursors[i].material;
            highlightMaterial = cellHighlight.material;
            winMaterial = winLine.material;
            lastMouse = Input.mousePosition;

            SetState(State.Waiting);
        }

        void OnDestroy()
        {
            if (cursorMaterials != null)
                foreach (var material in cursorMaterials)
                    Destroy(material);
            if (highlightMaterial != null)
                Destroy(highlightMaterial);
            if (winMaterial != null)
                Destroy(winMaterial);
        }

        void Update()
        {
            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;
            foreach (var hand in hands)
                hand.Update(receiver, now);

            if (Input.mousePosition != lastMouse || Input.GetMouseButton(0))
            {
                lastMouse = Input.mousePosition;
                mouseAt = now;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || WantsMenu())
            {
                SceneManager.LoadScene(LobbyScene);
                return;
            }

            stateTime += dt;
            UpdatePointers(now, dt);
            switch (state)
            {
                case State.Waiting: UpdateWaiting(); break;
                case State.Playing: UpdatePlaying(dt); break;
                case State.RoundOver: UpdateRoundOver(); break;
                case State.Paused: UpdatePaused(); break;
            }

            UpdatePieces(now);
            UpdateView();
        }

        bool IsComputer(int player) => singlePlayer && player == 1;

        static int MarkOf(int player) => player == 0 ? TicTacToeRules.Cross : TicTacToeRules.Nought;

        static string Symbol(int player) => player == 0 ? "X" : "O";

        void SetState(State next)
        {
            state = next;
            stateTime = 0f;
            foreach (var hand in hands)
                hand.Consume();
        }

        bool WantsMenu()
        {
            if (state != State.Waiting && state != State.Paused)
                return false;
            foreach (var hand in hands)
                if (hand.HasHeld(HandGesture.Fist, menuSeconds))
                    return true;
            return false;
        }

        void UpdatePointers(float now, float dt)
        {
            float k = 1f - Mathf.Exp(-cursorSharpness * dt);
            for (int p = 0; p < Players; p++)
            {
                pointers[p] = IsComputer(p) ? default : ReadPointer(p, now);
                if (!pointers[p].Visible)
                    continue;
                cursorPositions[p] = cursorPlaced[p] && !pointers[p].Immediate
                    ? Vector2.Lerp(cursorPositions[p], pointers[p].Position, k)
                    : pointers[p].Position;
                cursorPlaced[p] = true;
            }
        }

        Pointer ReadPointer(int player, float now)
        {
            var pointer = new Pointer();
            if (player == turn && now - mouseAt < mouseOverrideSeconds)
            {
                if (HandArea.TryMouseWorld(view, out var mouse))
                {
                    pointer.Position = mouse;
                    pointer.Visible = true;
                    pointer.Pinching = Input.GetMouseButton(0);
                    pointer.Immediate = true;
                }
                return pointer;
            }

            if (player >= hands.Length || !hands[player].IsPresent)
                return pointer;
            pointer.Position = HandArea.ToWorld(hands[player].PinchPoint, player, !singlePlayer && HandArea.IsSharedCamera(receiver), reach);
            pointer.Visible = true;
            pointer.Pinching = hands[player].IsPinching;
            return pointer;
        }

        void UpdateWaiting()
        {
            bool allReady = true;
            for (int i = 0; i < hands.Length; i++)
            {
                if (hands[i].IsHolding(HandGesture.OpenPalm, readySeconds))
                    ready[i] = true;
                allReady &= ready[i];
            }
            if (allReady || Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0))
                StartRound();
        }

        void StartRound()
        {
            System.Array.Clear(board, 0, board.Length);
            foreach (var piece in pieces)
                piece.ReturnHome();
            held = hovered = computerPiece = null;
            hoverCell = winningLine = computerCell = -1;
            turn = starter;
            starter = 1 - starter;
            turnTime = 0f;
            SetState(State.Playing);
        }

        void UpdatePlaying(float dt)
        {
            if (held == null && (Input.GetKeyDown(KeyCode.P) || WantsPause()))
            {
                SetState(State.Paused);
                return;
            }

            turnTime += dt;
            if (IsComputer(turn))
            {
                UpdateComputer();
                return;
            }

            var pointer = pointers[turn];
            var position = cursorPositions[turn];
            if (held == null)
            {
                hovered = pointer.Visible ? NearestFree(position, turn) : null;
                if (hovered != null && pointer.Pinching)
                {
                    held = hovered;
                    hovered = null;
                    releaseTimer = lostTimer = 0f;
                    gameAudio.PlayTick();
                }
                return;
            }

            if (pointer.Visible)
            {
                lostTimer = 0f;
                held.MoveTo(position, true);
                hoverCell = CellAt(position);
            }
            else
            {
                lostTimer += dt;
            }
            releaseTimer = pointer.Visible && pointer.Pinching ? 0f : releaseTimer + dt;
            if ((pointer.Visible && releaseTimer >= releaseSeconds) || lostTimer >= dropAfterLostSeconds)
                Drop();
        }

        bool WantsPause()
        {
            foreach (var hand in hands)
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                    return true;
            return false;
        }

        void Drop()
        {
            var piece = held;
            int cell = hoverCell;
            held = null;
            hoverCell = -1;
            if (cell >= 0 && board[cell] == TicTacToeRules.Empty)
            {
                Place(piece, cell);
                return;
            }
            piece.ReturnHome();
            gameAudio.PlayWall(4f);
        }

        void Place(TicTacToePiece piece, int cell)
        {
            board[cell] = piece.Mark;
            piece.Cell = cell;
            piece.MoveTo(CellCentre(cell), false);
            gameAudio.PlayMallet(9f);

            int winner = TicTacToeRules.Winner(board, out winningLine);
            if (winner != TicTacToeRules.Empty)
            {
                score[winner - 1]++;
                gameAudio.PlayGoal();
                SetState(State.RoundOver);
                return;
            }
            if (TicTacToeRules.IsFull(board))
            {
                draws++;
                gameAudio.PlayWhistle();
                SetState(State.RoundOver);
                return;
            }
            turn = 1 - turn;
            turnTime = 0f;
        }

        void UpdateComputer()
        {
            if (computerPiece == null)
            {
                if (turnTime < computerDelay)
                    return;
                computerCell = TicTacToeRules.ChooseMove(board, MarkOf(turn), computerMistake, random);
                computerPiece = NextFree(turn);
                if (computerCell < 0 || computerPiece == null)
                {
                    computerPiece = null;
                    return;
                }
                computerPiece.MoveTo(CellCentre(computerCell), true);
                return;
            }

            if (!computerPiece.IsSettled)
                return;
            var piece = computerPiece;
            computerPiece = null;
            Place(piece, computerCell);
        }

        void UpdateRoundOver()
        {
            if (stateTime < roundOverSeconds)
                return;
            bool again = Input.GetKeyDown(KeyCode.Space) || Input.GetMouseButtonDown(0);
            foreach (var hand in hands)
            {
                if (hand.IsHolding(HandGesture.Fist, commandSeconds))
                {
                    SceneManager.LoadScene(LobbyScene);
                    return;
                }
                again |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            }
            if (again)
                StartRound();
        }

        void UpdatePaused()
        {
            bool resume = Input.GetKeyDown(KeyCode.P);
            foreach (var hand in hands)
                resume |= hand.IsHolding(HandGesture.ThumbUp, readySeconds);
            if (resume)
            {
                SetState(State.Playing);
                turnTime = 0f;
            }
        }

        TicTacToePiece NearestFree(Vector2 position, int player)
        {
            TicTacToePiece best = null;
            float bestDistance = grabRadius;
            foreach (var piece in pieces)
            {
                if (piece.Mark != MarkOf(player) || piece.Cell >= 0)
                    continue;
                float distance = Vector2.Distance(piece.Home, position);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = piece;
                }
            }
            return best;
        }

        TicTacToePiece NextFree(int player)
        {
            foreach (var piece in pieces)
                if (piece.Mark == MarkOf(player) && piece.Cell < 0 && piece != held)
                    return piece;
            return null;
        }

        int CellAt(Vector2 position)
        {
            var local = (position - boardCentre) / pitch;
            if (Mathf.Abs(local.x) > 1.5f || Mathf.Abs(local.y) > 1.5f)
                return -1;
            int column = Mathf.Clamp(Mathf.RoundToInt(local.x) + 1, 0, 2);
            int row = Mathf.Clamp(1 - Mathf.RoundToInt(local.y), 0, 2);
            return row * 3 + column;
        }

        Vector2 CellCentre(int cell) => boardCentre + new Vector2((cell % 3 - 1) * pitch, (1 - cell / 3) * pitch);

        void UpdatePieces(float now)
        {
            bool choosing = state == State.Playing && !IsComputer(turn);
            float pulse = 0.75f + 0.25f * Mathf.Sin(now * 6f);
            foreach (var piece in pieces)
            {
                float glow = 0f;
                if (piece == held || piece == hovered || piece == computerPiece)
                    glow = 1f;
                else if (choosing && held == null && piece.Mark == MarkOf(turn) && piece.Cell < 0)
                    glow = idleGlow;
                else if (state == State.RoundOver && winningLine >= 0 && piece.Cell >= 0
                         && System.Array.IndexOf(TicTacToeRules.Lines[winningLine], piece.Cell) >= 0)
                    glow = pulse;
                piece.Glow(glow);
            }

            bool showCell = held != null && hoverCell >= 0;
            cellHighlight.enabled = showCell;
            if (showCell)
            {
                var centre = CellCentre(hoverCell);
                cellHighlight.transform.localPosition = new Vector3(centre.x, centre.y, cellHighlight.transform.localPosition.z);
                bool free = board[hoverCell] == TicTacToeRules.Empty;
                highlightMaterial.SetColor(BaseColor, ZutColors.Glow(free ? ZutColors.Player(turn) : ZutColors.Red, highlightGlow));
            }

            bool showLine = state == State.RoundOver && winningLine >= 0;
            winLine.enabled = showLine;
            if (showLine)
            {
                var line = TicTacToeRules.Lines[winningLine];
                Vector2 from = CellCentre(line[0]), to = CellCentre(line[2]);
                var direction = to - from;
                var mid = (from + to) * 0.5f;
                var t = winLine.transform;
                t.localPosition = new Vector3(mid.x, mid.y, t.localPosition.z);
                t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
                float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(stateTime / 0.35f));
                t.localScale = new Vector3((direction.magnitude + pitch * 0.75f) * grow, t.localScale.y, 1f);
                int winner = board[line[0]] - 1;
                winMaterial.SetColor(BaseColor, ZutColors.Glow(ZutColors.Player(winner), winGlow * pulse));
            }

            for (int p = 0; p < cursors.Length; p++)
            {
                bool visible = (state == State.Playing || state == State.Waiting) && pointers[p].Visible && cursorPlaced[p];
                cursors[p].enabled = visible;
                if (!visible)
                    continue;
                bool active = state != State.Playing || p == turn;
                var t = cursors[p].transform;
                t.localPosition = new Vector3(cursorPositions[p].x, cursorPositions[p].y, t.localPosition.z);
                t.localScale = Vector3.one * (pointers[p].Pinching ? 0.7f : 1f) * cursorScale;
                cursorMaterials[p].SetColor(BaseColor, ZutColors.Glow(ZutColors.Player(p), active ? cursorGlow : cursorGlow * 0.3f));
            }
        }

        string Name(int player)
        {
            if (singlePlayer)
                return player == 0 ? "Ty (X)" : "Komputer (O)";
            return $"Gracz {player + 1} ({Symbol(player)})";
        }

        void UpdateView()
        {
            scoreText.text = $"{Name(0)}   {score[0]} : {score[1]}   {Name(1)}";
            drawsText.text = $"Remisy: {draws}";

            string turnLine = "", message = "", detail = "", hint = "";
            var turnColour = Color.white;
            switch (state)
            {
                case State.Waiting:
                    message = hands.Length == 1 ? "Pokaż otwartą dłoń" : "Pokażcie otwarte dłonie";
                    detail = receiver.IsReceiving ? ReadinessText() + "\nTrzymaj pięść: menu"
                        : TrackerLauncher.IsLaunching ? "Uruchamianie trackera…"
                        : "Brak danych z trackera. Kliknij, aby grać myszą";
                    break;
                case State.Playing:
                    turnLine = IsComputer(turn) ? "Ruch komputera…" : $"Ruch: {Name(turn)}";
                    turnColour = ZutColors.Light(ZutColors.Player(turn));
                    hint = PlayingHint();
                    break;
                case State.RoundOver:
                    int winner = winningLine >= 0 ? board[TicTacToeRules.Lines[winningLine][0]] - 1 : -1;
                    turnLine = winner < 0 ? "Remis!"
                        : singlePlayer ? (winner == 0 ? "Wygrywasz!" : "Wygrywa komputer")
                        : $"Wygrywa {Name(winner)}!";
                    turnColour = winner < 0 ? Color.white : ZutColors.Light(ZutColors.Player(winner));
                    if (stateTime >= roundOverSeconds)
                        hint = "Kciuk w górę: kolejna runda   ·   Trzymaj pięść: menu";
                    break;
                case State.Paused:
                    message = "Pauza";
                    detail = "Kciuk w górę: wznów. Trzymaj pięść: menu";
                    break;
            }

            turnText.text = turnLine;
            turnText.color = turnColour;
            messageText.text = message;
            detailText.text = detail;
            messagePanel.SetActive(message.Length > 0);
            hintText.text = hint;
        }

        string PlayingHint()
        {
            if (IsComputer(turn))
                return "";
            if (!pointers[turn].Visible)
                return $"{Name(turn)}: pokaż dłoń";
            if (held == null)
                return "Złap swoją figurę: złącz kciuk z palcem wskazującym";
            return hoverCell >= 0 && board[hoverCell] == TicTacToeRules.Empty
                ? "Rozłącz palce, aby położyć figurę"
                : "Przenieś figurę nad wolne pole";
        }

        string ReadinessText()
        {
            var text = "";
            for (int i = 0; i < hands.Length; i++)
            {
                if (i > 0)
                    text += "\n";
                text += $"{Name(i)}: {(ready[i] ? "gotowy" : hands[i].IsPresent ? "otwórz dłoń" : "nie widać dłoni")}";
            }
            return text;
        }
    }
}
