using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace IPZ.Tracking
{
    // Структури JSON-пакета, який трекер надсилає по UDP кожен кадр: час, руки та стан камер.
    [Serializable]
    class HandPacket
    {
        public long t;
        public HandData[] hands;
        public CameraState cameras;
        public PoseData pose;
    }

    [Serializable]
    // Поза всього тіла (MediaPipe Pose): 33 точки як плаский масив x, y, z, видимість. Є лише тоді, коли гра її попросила.
    class PoseData
    {
        public bool present;
        public float[] points;
    }

    [Serializable]
    // Які камери вибрані для гравців 1 і 2 (-1 — спільна камера), які доступні, чи йде пошук і помилка.
    public class CameraState
    {
        public int p1;
        public int p2 = -1;
        public int[] available;
        public bool scanning;
        public string error;
    }

    [Serializable]
    // Одна рука: гравець, сторона (ліва/права), чи видно її, і 21 точка як плаский масив x, y, z.
    class HandData
    {
        public int player;
        public string side;
        public bool present;
        public float[] points;
        // Справжня відстань до руки в метрах з камери глибини RealSense; 0 — глибини немає.
        public float depth;
    }

    // Приймає дані рук від трекера по UDP у фоновому потоці й віддає грі найсвіжіший стан.
    // Руки нумеруються 0..3: 0–1 — ліва й права рука гравця 1, 2–3 — гравця 2.
    public class HandTrackingReceiver : MonoBehaviour
    {
        public const int LandmarkCount = 21;
        public const int PlayerCount = 2;
        public const int HandsPerPlayer = 2;
        public const int HandCount = PlayerCount * HandsPerPlayer;
        public const int PoseLandmarkCount = 33;

        // Порт, на який трекер шле дані рук.
        [SerializeField] int port = 5052;
        // Дані, старші за це, вважаються застарілими (трекер завис або вимкнувся).
        [SerializeField] float staleAfterSeconds = 0.5f;

        readonly object sync = new object();
        readonly Stopwatch clock = Stopwatch.StartNew();
        HandPacket latest;
        double latestAt;
        UdpClient commands;
        UdpClient client;
        Thread thread;
        volatile bool running;

        // Номер гравця й сторона руки за її індексом.
        public static int PlayerOf(int hand) => hand / HandsPerPlayer;
        public static bool IsLeft(int hand) => hand % HandsPerPlayer == 0;

        // Чи надходять свіжі дані від трекера.
        public bool IsReceiving
        {
            get
            {
                lock (sync)
                    return latest != null && clock.Elapsed.TotalSeconds - latestAt < staleAfterSeconds;
            }
        }

        // Копіює 21 точку руки в result. Повертає false, якщо руки не видно або дані застарілі.
        public bool TryGetHand(int hand, Vector3[] result)
        {
            if (result == null || result.Length < LandmarkCount)
                throw new ArgumentException($"result must hold {LandmarkCount} points");

            lock (sync)
            {
                if (latest?.hands == null || hand < 0 || hand >= latest.hands.Length
                    || clock.Elapsed.TotalSeconds - latestAt >= staleAfterSeconds)
                    return false;

                var h = latest.hands[hand];
                if (!h.present || h.points == null || h.points.Length < LandmarkCount * 3)
                    return false;

                for (int i = 0; i < LandmarkCount; i++)
                    // У кадрі камери y росте вниз, а в Unity вгору, тому y перевертаємо.
                    result[i] = new Vector3(h.points[i * 3], 1f - h.points[i * 3 + 1], h.points[i * 3 + 2]);
                return true;
            }
        }

        // Копіює 33 точки тіла в result: x, y (0..1, y вгору), z і видимість точки (0..1) у w.
        // false — тіла не видно, дані застарілі або поза не запитувалася (див. RequestPose).
        public bool TryGetPose(Vector4[] result)
        {
            if (result == null || result.Length < PoseLandmarkCount)
                throw new ArgumentException($"result must hold {PoseLandmarkCount} points");

            lock (sync)
            {
                if (!IsReceivingUnlocked())
                    return false;
                var pose = latest.pose;
                if (pose == null || !pose.present || pose.points == null || pose.points.Length < PoseLandmarkCount * 4)
                    return false;
                for (int i = 0; i < PoseLandmarkCount; i++)
                    result[i] = new Vector4(pose.points[i * 4], 1f - pose.points[i * 4 + 1], pose.points[i * 4 + 2], pose.points[i * 4 + 3]);
                return true;
            }
        }

        // Чи видно зараз людину (для перевірки активності в режимі кіоску).
        public bool HasPose
        {
            get
            {
                lock (sync)
                    return IsReceivingUnlocked() && latest.pose != null && latest.pose.present;
            }
        }

        // Просить трекер шукати позу тіла ще кілька секунд; гра, якій потрібна поза, викликає це щосекунди.
        public void RequestPose() => SendCommand("{\"pose\":true}");

        // Відстань від камери до руки в метрах (RealSense). false — руки не видно, дані застарілі або камера без глибини.
        public bool TryGetDepth(int hand, out float metres)
        {
            metres = 0f;
            lock (sync)
            {
                if (latest?.hands == null || hand < 0 || hand >= latest.hands.Length
                    || clock.Elapsed.TotalSeconds - latestAt >= staleAfterSeconds)
                    return false;
                var h = latest.hands[hand];
                if (!h.present || h.depth <= 0f)
                    return false;
                metres = h.depth;
                return true;
            }
        }

        // Стан камер з останнього пакета (null, якщо трекер мовчить).
        public CameraState Cameras
        {
            get
            {
                lock (sync)
                    return IsReceivingUnlocked() ? latest.cameras : null;
            }
        }

        // Команди трекеру (JSON по UDP на порт + 4): вибрати камери для гравців або пошукати нові камери.
        public void SelectCameras(int p1, int p2) => SendCommand($"{{\"p1\":{p1},\"p2\":{p2}}}");

        public void ScanCameras() => SendCommand("{\"scan\":true}");

        void SendCommand(string json)
        {
            try
            {
                commands ??= new UdpClient();
                var bytes = Encoding.UTF8.GetBytes(json);
                commands.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port + 4));
            }
            catch (SocketException e)
            {
                UnityEngine.Debug.LogWarning($"HandTrackingReceiver: {e.Message}");
            }
        }

        bool IsReceivingUnlocked() => latest != null && clock.Elapsed.TotalSeconds - latestAt < staleAfterSeconds;

        // Відкриваємо сокет і запускаємо фоновий потік прийому.
        void OnEnable()
        {
            try
            {
                client = new UdpClient();
                client.ExclusiveAddressUse = false;
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.Client.Bind(new IPEndPoint(IPAddress.Loopback, port));
                running = true;
                thread = new Thread(Listen) { IsBackground = true, Name = "HandTrackingReceiver" };
                thread.Start();
            }
            catch (SocketException e)
            {
                UnityEngine.Debug.LogWarning($"HandTrackingReceiver: {e.Message}");
            }
        }

        // Зупиняємо потік і закриваємо сокети, щоб порт звільнився для наступної сцени.
        void OnDisable()
        {
            running = false;
            client?.Close();
            thread?.Join(500);
            client = null;
            thread = null;
            commands?.Close();
            commands = null;
        }

        // Фоновий потік: розбирає кожен пакет із JSON і запам'ятовує його разом із часом отримання.
        void Listen()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    var bytes = client.Receive(ref remote);
                    var packet = JsonUtility.FromJson<HandPacket>(Encoding.UTF8.GetString(bytes));
                    lock (sync)
                    {
                        latest = packet;
                        latestAt = clock.Elapsed.TotalSeconds;
                    }
                }
                catch (SocketException) when (!running) { }
                catch (ObjectDisposedException) { }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning($"HandTrackingReceiver: {e.Message}");
                }
            }
        }
    }
}
