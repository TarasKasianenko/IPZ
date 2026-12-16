using IPZ.Lobby;
using IPZ.Tracking;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IPZ
{
    public class KioskGuard : MonoBehaviour
    {
        const float GameIdleSeconds = 45f;
        const string LobbyScene = "Lobby";

        static bool allowQuit;

        readonly Vector3[] handPoints = new Vector3[HandTrackingReceiver.LandmarkCount];
        HandTrackingReceiver receiver;
        Vector3 lastMouse;
        float lastActivity;
        float lastTrackerCheck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Init()
        {
            if (FindFirstObjectByType<KioskGuard>() != null)
                return;
            var go = new GameObject("KioskGuard");
            DontDestroyOnLoad(go);
            go.AddComponent<KioskGuard>();
        }

        void Awake()
        {
            Application.wantsToQuit += OnWantsToQuit;
            SceneManager.sceneLoaded += OnSceneLoaded;
            lastMouse = Input.mousePosition;
            lastActivity = Time.unscaledTime;
        }

        void OnDestroy()
        {
            Application.wantsToQuit -= OnWantsToQuit;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            receiver = FindFirstObjectByType<HandTrackingReceiver>();
            lastActivity = Time.unscaledTime;
        }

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
                return;
            }

            if (HasActivity())
                lastActivity = Time.unscaledTime;

            if (receiver != null && !receiver.IsReceiving && !TrackerLauncher.IsLaunching && Time.unscaledTime - lastTrackerCheck >= 8f)
            {
                lastTrackerCheck = Time.unscaledTime;
                TrackerLauncher.Restart();
            }

            if (SceneManager.GetActiveScene().name != LobbyScene && Time.unscaledTime - lastActivity >= GameIdleSeconds)
            {
                Time.timeScale = 1f;
                AttractMode.ForceNextStart = true;
                lastActivity = Time.unscaledTime;
                SceneManager.LoadScene(LobbyScene);
            }
        }

        bool HasActivity()
        {
            if (Input.mousePosition != lastMouse || Input.GetMouseButton(0) || Input.anyKey || Input.mouseScrollDelta.y != 0f)
            {
                lastMouse = Input.mousePosition;
                return true;
            }
            if (receiver != null)
            {
                // У грі «Bieg» гравець керує всім тілом, і рук трекер може не бачити.
                if (receiver.HasPose)
                    return true;
                for (int i = 0; i < HandTrackingReceiver.HandCount; i++)
                    if (receiver.TryGetHand(i, handPoints))
                        return true;
            }
            return false;
        }
    }
}
