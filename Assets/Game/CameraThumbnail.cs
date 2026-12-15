using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using UnityEngine;

namespace IPZ.AirHockey
{
    /// Shows the JPEG preview the tracker sends, with the hand skeleton already drawn on it.
    /// The tracker owns the webcam, so Unity cannot open the camera itself.
    public class CameraThumbnail : MonoBehaviour
    {
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        // UDP-порт, на який трекер надсилає JPEG-кадри попереднього перегляду.
        [SerializeField] int port = 5053;
        // Якщо на цьому порту кадрів немає (наприклад, одна спільна камера), беремо текстуру з fallback.
        [SerializeField] CameraThumbnail fallback;
        // Площина (quad), на якій показується зображення з камери.
        [SerializeField] Renderer screen;

        // Останній отриманий кадр передається з фонового потоку в головний через lock.
        readonly object sync = new object();
        byte[] latest;
        UdpClient client;
        Thread thread;
        volatile bool running;
        Texture2D texture;
        MaterialPropertyBlock block;
        bool hasFrame;

        public Texture CurrentTexture => hasFrame ? texture : null;

        void Awake()
        {
            texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            block = new MaterialPropertyBlock();
        }

        // Відкриваємо UDP-сокет і запускаємо фоновий потік, що чекає кадрів, щоб не блокувати гру.
        void OnEnable()
        {
            try
            {
                client = new UdpClient();
                client.ExclusiveAddressUse = false;
                client.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                client.Client.Bind(new IPEndPoint(IPAddress.Loopback, port));
                running = true;
                thread = new Thread(Listen) { IsBackground = true, Name = "CameraThumbnail" };
                thread.Start();
            }
            catch (SocketException e)
            {
                Debug.LogWarning($"CameraThumbnail: {e.Message}");
            }
        }

        void OnDisable()
        {
            running = false;
            client?.Close();
            thread?.Join(500);
            client = null;
            thread = null;
        }

        void OnDestroy() => Destroy(texture);

        // У головному потоці забираємо найсвіжіший кадр, декодуємо JPEG у текстуру і ставимо її на екран.
        void Update()
        {
            byte[] frame;
            lock (sync)
            {
                frame = latest;
                latest = null;
            }
            if (frame == null || !texture.LoadImage(frame))
            {
                if (!hasFrame && fallback != null && fallback.CurrentTexture != null)
                {
                    block.SetTexture(BaseMap, fallback.CurrentTexture);
                    screen.SetPropertyBlock(block);
                }
                return;
            }

            hasFrame = true;
            block.SetTexture(BaseMap, texture);
            screen.SetPropertyBlock(block);
        }

        // Фоновий потік: приймає пакети, поки компонент увімкнений; помилки після закриття сокета ігноруються.
        void Listen()
        {
            var remote = new IPEndPoint(IPAddress.Any, 0);
            while (running)
            {
                try
                {
                    var bytes = client.Receive(ref remote);
                    lock (sync)
                        latest = bytes;
                }
                catch (SocketException) when (!running) { }
                catch (ObjectDisposedException) { }
                catch (SocketException e)
                {
                    Debug.LogWarning($"CameraThumbnail: {e.Message}");
                }
            }
        }
    }
}
