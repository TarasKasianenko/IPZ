using System.IO;
using IPZ.AirHockey;
using IPZ.Lobby;
using IPZ.Maze;
using IPZ.Runner;
using IPZ.Slingshot;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ.Style
{
    // Автоматична перебудова всіх сцен: сцени генеруються кодом, і коли код генераторів змінюється,
    // Version збільшують — тоді при наступному відкритті редактора сцени перебудуються самі.
    [InitializeOnLoad]
    public static class GeneratedScenes
    {
        // Поточна версія генераторів і файл (у Library, не в git), де записано, яку версію вже зібрано на цій машині.
        const int Version = 11;
        const string StampPath = "Library/IPZGeneratedScenes.txt";

        // Статичний конструктор виконується при завантаженні редактора; у batchmode перебудову запускають явно.
        static GeneratedScenes()
        {
            if (Application.isBatchMode)
                return;
            EditorApplication.delayCall += RebuildIfOutdated;
        }

        // Чекаємо, поки редактор не зайнятий (компіляція, імпорт, Play Mode), і перебудовуємо, якщо версія застаріла.
        static void RebuildIfOutdated()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += RebuildIfOutdated;
                return;
            }
            if (File.Exists(StampPath) && File.ReadAllText(StampPath).Trim() == Version.ToString())
                return;

            RebuildAll();
        }

        [MenuItem("IPZ/Rebuild All Scenes")]
        // Перебудовує всі сцени й повертає відкритою ту сцену, з якою працювали.
        public static void RebuildAll()
        {
            var active = SceneManager.GetActiveScene().path;
            GameSceneBuilder.Build();
            MazeSceneBuilder.Build();
            SlingshotSceneBuilder.Build();
            RunnerSceneBuilder.Build();
            LobbySceneBuilder.Build();
            File.WriteAllText(StampPath, Version.ToString());
            if (!string.IsNullOrEmpty(active) && active != "Assets/Lobby/Lobby.unity" && File.Exists(active))
                EditorSceneManager.OpenScene(active);
            Debug.Log("IPZ: Lobby and Game scenes rebuilt.");
        }
    }
}
