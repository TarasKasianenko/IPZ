using System.Collections.Generic;

namespace IPZ.TicTacToe
{
    public static class TicTacToeRules
    {
        public const int Empty = 0;
        public const int Cross = 1;
        public const int Nought = 2;

        public static readonly int[][] Lines =
        {
            new[] { 0, 1, 2 }, new[] { 3, 4, 5 }, new[] { 6, 7, 8 },
            new[] { 0, 3, 6 }, new[] { 1, 4, 7 }, new[] { 2, 5, 8 },
            new[] { 0, 4, 8 }, new[] { 2, 4, 6 },
        };

        static readonly int[] Corners = { 0, 2, 6, 8 };

        public static int Opponent(int mark) => mark == Cross ? Nought : Cross;

        public static int Winner(int[] board, out int line)
        {
            for (line = 0; line < Lines.Length; line++)
            {
                int a = board[Lines[line][0]];
                if (a != Empty && a == board[Lines[line][1]] && a == board[Lines[line][2]])
                    return a;
            }
            line = -1;
            return Empty;
        }

        public static bool IsFull(int[] board)
        {
            foreach (int cell in board)
                if (cell == Empty)
                    return false;
            return true;
        }

        public static int ChooseMove(int[] board, int mark, float mistakeChance, System.Random random)
        {
            var free = new List<int>();
            for (int i = 0; i < board.Length; i++)
                if (board[i] == Empty)
                    free.Add(i);
            if (free.Count == 0)
                return -1;

            int win = Completing(board, mark);
            if (win >= 0)
                return win;
            if (random.NextDouble() < mistakeChance)
                return free[random.Next(free.Count)];
            int block = Completing(board, Opponent(mark));
            if (block >= 0)
                return block;
            if (board[4] == Empty)
                return 4;

            var corners = free.FindAll(i => System.Array.IndexOf(Corners, i) >= 0);
            return corners.Count > 0 ? corners[random.Next(corners.Count)] : free[random.Next(free.Count)];
        }

        static int Completing(int[] board, int mark)
        {
            foreach (var line in Lines)
            {
                int own = 0, empty = -1;
                foreach (int cell in line)
                {
                    if (board[cell] == mark)
                        own++;
                    else if (board[cell] == Empty)
                        empty = cell;
                }
                if (own == 2 && empty >= 0)
                    return empty;
            }
            return -1;
        }
    }
}
