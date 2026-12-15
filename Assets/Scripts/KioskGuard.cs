using UnityEngine;

namespace IPZ
{
    public class KioskGuard : MonoBehaviour
    {
        static bool allowQuit;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (FindFirstObjectByType<KioskGuard>() != null)
                return;
            var go = new GameObject("KioskGuard");
            DontDestroyOnLoad(go);
            go.AddComponent<KioskGuard>();
        }

        void Awake() => Application.wantsToQuit += OnWantsToQuit;

        void OnDestroy() => Application.wantsToQuit -= OnWantsToQuit;

        static bool OnWantsToQuit() => allowQuit;

        void Update()
        {
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool rightShift = Input.GetKey(KeyCode.RightShift);
            bool question = Input.GetKey(KeyCode.Slash) || Input.GetKey(KeyCode.Question);
            bool quote = Input.GetKey(KeyCode.Quote) || Input.GetKey(KeyCode.DoubleQuote);
            bool colon = Input.GetKey(KeyCode.Semicolon) || Input.GetKey(KeyCode.Colon);

            if (ctrl && rightShift && question && quote && colon)
            {
                allowQuit = true;
                PlayerPrefs.Save();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }
    }
}
