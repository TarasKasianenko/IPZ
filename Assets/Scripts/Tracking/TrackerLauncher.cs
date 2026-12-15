using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace IPZ.Tracking
{
    // Автоматично запускає Python-трекер (Tracker/tracker.py) під час старту гри, якщо він ще не працює,
    // і зупиняє його при виході. Так гравцям не треба окремо запускати трекер вручну.
    public static class TrackerLauncher
    {
        // Порт керування трекера: якщо він зайнятий, трекер уже запущено.
        const int ControlPort = 5056;

        static Process process;
        static bool quittingSubscribed;

        // Чи трекер запущено нами й він ще працює (сцени показують «Uruchamianie trackera…»).
        public static bool IsLaunching
        {
            get
            {
                try
                {
                    return process != null && !process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }
        }

        // Викликається Unity автоматично ще до завантаження першої сцени.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Launch() => EnsureRunning();

        // Перевіряє, чи працює трекер, і за потреби запускає його знову.
        public static void EnsureRunning()
        {
            if (IsLaunching || IsTrackerRunning())
                return;

            var folder = FindTrackerFolder();
            if (folder == null)
            {
                UnityEngine.Debug.LogWarning("TrackerLauncher: Tracker folder not found, start the tracker manually.");
                return;
            }

            try
            {
                process?.Dispose();
                process = Process.Start(CreateStartInfo(folder));
                if (!quittingSubscribed)
                {
                    Application.quitting += Stop;
#if UNITY_EDITOR
                    UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeChanged;
#endif
                    quittingSubscribed = true;
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"TrackerLauncher: {e.Message}");
            }
        }

        // Перезапускає трекер (наприклад, якщо він завис і перестав слати кадри).
        public static void Restart()
        {
            SendQuit();
            Stop();
            EnsureRunning();
        }

#if UNITY_EDITOR
        static void OnPlayModeChanged(UnityEditor.PlayModeStateChange state)
        {
            if (state == UnityEditor.PlayModeStateChange.ExitingPlayMode)
                Stop();
        }
#endif

        // Спроба зайняти порт керування: вдалося — трекера немає; помилка — порт уже тримає працюючий трекер.
        static bool IsTrackerRunning()
        {
            try
            {
                using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, ControlPort));
                return false;
            }
            catch (SocketException)
            {
                return true;
            }
        }

        // Шукаємо теку Tracker поруч із проєктом або на рівень вище (для зібраної гри).
        static string FindTrackerFolder()
        {
            var root = Path.GetDirectoryName(Application.dataPath);
            foreach (var candidate in new[] { root, Path.GetDirectoryName(root) })
            {
                if (candidate == null)
                    continue;
                var folder = Path.Combine(candidate, "Tracker");
                if (File.Exists(Path.Combine(folder, "tracker.py")))
                    return folder;
            }
            return null;
        }

        // Як запускати: напряму через Python з віртуального середовища .venv, якщо воно є;
        // інакше через run.cmd (Windows) або run.sh (Linux/macOS), які самі створять середовище.
        static ProcessStartInfo CreateStartInfo(string folder)
        {
            bool windows = Application.platform == RuntimePlatform.WindowsEditor
                           || Application.platform == RuntimePlatform.WindowsPlayer;
            var python = windows
                ? Path.Combine(folder, ".venv", "Scripts", "python.exe")
                : Path.Combine(folder, ".venv", "bin", "python");

            if (File.Exists(python))
                return new ProcessStartInfo(python, "tracker.py --hide")
                {
                    WorkingDirectory = folder,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };

            if (windows)
                return new ProcessStartInfo(Path.Combine(folder, "run.cmd"), "--hide")
                {
                    WorkingDirectory = folder,
                    UseShellExecute = true,
                };

            return new ProcessStartInfo("/bin/bash", "-c \"exec ./run.sh --hide > tracker.log 2>&1\"")
            {
                WorkingDirectory = folder,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
        }

        // При виході з гри просимо трекер завершитися коректно, а потім прибираємо дерево процесів.
        static void Stop()
        {
            Application.quitting -= Stop;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeChanged;
#endif
            quittingSubscribed = false;
            if (process == null)
                return;
            try
            {
                if (!process.HasExited)
                {
                    SendQuit();
                    if (!process.WaitForExit(200))
                        process.Kill();
                }
            }
            catch (InvalidOperationException) { }
            process.Dispose();
            process = null;
        }

        static void SendQuit()
        {
            try
            {
                using var udp = new UdpClient();
                var bytes = System.Text.Encoding.UTF8.GetBytes("{\"quit\":true}");
                udp.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, ControlPort));
            }
            catch (SocketException) { }
        }
    }
}
