using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BepInEx;
using UnityEngine;

namespace SilksongSteam
{
    [BepInPlugin("io.github.frazse.silksongandroidsteam.probe", "Silksong Steam map companion", "0.2.0")]
    public sealed class Probe : BaseUnityPlugin
    {
        private UdpClient udp;
        private IPEndPoint panel;
        private string token;
        private Camera cameraProbe;
        private RenderTexture target;
        private Texture2D image;
        private float nextFrame;
        private int sequence, touches;
        private float touchX = .4f, touchY = .6f;
        private bool failed;
        private MapAdapter map;
        private bool mapDisabled;
        private bool mapStarted;
        private string mapState = "probe";
        private Texture2D mapImage;

        private void Awake()
        {
            token = Environment.GetEnvironmentVariable("SILKSCREEN_TOKEN");
            if (string.IsNullOrEmpty(token) || !int.TryParse(Environment.GetEnvironmentVariable("SILKSCREEN_PORT"), out int port)
                || port < 1024 || port > 65535)
            {
                Logger.LogInfo("No Steam companion launch environment; probe inactive.");
                enabled = false;
                return;
            }
            try
            {
                udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
                panel = new IPEndPoint(IPAddress.Loopback, port);
                target = new RenderTexture(320, 280, 0, RenderTextureFormat.ARGB32);
                target.Create();
                image = new Texture2D(320, 280, TextureFormat.RGB24, false);
                var go = new GameObject("SilksongSteamProbeCamera");
                DontDestroyOnLoad(go);
                cameraProbe = go.AddComponent<Camera>();
                cameraProbe.enabled = false;
                cameraProbe.cullingMask = 0;
                cameraProbe.clearFlags = CameraClearFlags.SolidColor;
                cameraProbe.targetTexture = target;
                cameraProbe.allowHDR = false;
                cameraProbe.allowMSAA = false;
                nextFrame = Time.unscaledTime + 1.5f;
                Logger.LogInfo($"Silksong Steam probe ready: Unity {Application.unityVersion}, displays {Display.displays.Length}, UDP {port}");
            }
            catch (Exception ex) { Fail(ex); }
        }

        private void Update()
        {
            if (failed || udp == null) return;
            try
            {
                // Touch is a diagnostic only: no synthetic input or gameplay actions.
                for (int i = 0; i < 16 && udp.Available > 0; ++i)
                {
                    IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = udp.Receive(ref from);
                    if (!from.Equals(panel) || data.Length > 256) continue;
                    string[] parts = Encoding.ASCII.GetString(data).Split(' ');
                    if (parts.Length != 4 || parts[0] != "TOUCH1" || parts[1] != token) continue;
                    if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                        || !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                        || !(x >= 0 && x <= 1 && y >= 0 && y <= 1)) continue;
                    touchX = x; touchY = y; ++touches;
                }
                RenderTexture mapTexture = null;
                if (Environment.GetEnvironmentVariable("SILKSCREEN_MAP") != "0" && !mapDisabled)
                {
                    try
                    {
                        if (!mapStarted && Time.unscaledTime >= nextFrame)
                        {
                            mapStarted = true;
                            map = new MapAdapter(transform);
                            mapImage = new Texture2D(620, 540, TextureFormat.RGB24, false);
                            Logger.LogInfo("Upstream area-map adapter initialized.");
                        }
                        if (map != null)
                        {
                            mapTexture = map.Tick();
                            mapState = map.State;
                        }
                    }
                    catch (Exception ex)
                    {
                        mapDisabled = true;
                        mapState = "error";
                        Logger.LogWarning("Map adapter disabled; keeping render probe: " + ex);
                        ReleaseMap();
                    }
                }
                if (Time.unscaledTime < nextFrame) return;
                nextFrame = Time.unscaledTime + .2f;
                // Synthetic fallback when no owned area map is available. The live map stays on loopback.
                cameraProbe.backgroundColor = new Color(.15f + touchX * .65f, .15f + touchY * .65f,
                    .4f + .3f * Mathf.Sin(Time.unscaledTime));
                var previous = RenderTexture.active;
                try
                {
                    if (mapTexture != null)
                    {
                        RenderTexture.active = mapTexture;
                        mapImage.ReadPixels(new Rect(0, 0, 620, 540), 0, 0, false);
                        mapImage.Apply(false);
                    }
                    else
                    {
                        cameraProbe.Render();
                        RenderTexture.active = target;
                        image.ReadPixels(new Rect(0, 0, 320, 280), 0, 0, false);
                        image.Apply(false);
                    }
                }
                finally { RenderTexture.active = previous; }
                byte[] header = Encoding.ASCII.GetBytes($"SDS1 {token} {++sequence} {touches} {mapState}\n");
                Texture2D output = mapTexture != null ? mapImage : image;
                byte[] jpg = ImageConversion.EncodeToJPG(output, 70);
                if (jpg.Length + header.Length > 60000) jpg = ImageConversion.EncodeToJPG(output, 45);
                if (jpg.Length + header.Length > 60000) jpg = ImageConversion.EncodeToJPG(output, 25);
                if (jpg.Length + header.Length > 60000) return;
                byte[] packet = new byte[header.Length + jpg.Length];
                Buffer.BlockCopy(header, 0, packet, 0, header.Length);
                Buffer.BlockCopy(jpg, 0, packet, header.Length, jpg.Length);
                udp.Send(packet, packet.Length, panel);
                if (sequence == 1) Logger.LogInfo("Sent first rendered probe frame.");
            }
            catch (SocketException) { /* A missing/restarting panel is non-fatal. */ }
            catch (Exception ex) { Fail(ex); }
        }

        private void Fail(Exception ex)
        {
            failed = true;
            enabled = false;
            Logger.LogWarning("Silksong Steam probe stopped: " + ex);
            Release();
        }

        private void ReleaseMap()
        {
            try { map?.Dispose(); } catch (Exception ex) { Logger.LogWarning("Map cleanup: " + ex); }
            map = null;
            if (mapImage != null) { Destroy(mapImage); mapImage = null; }
        }

        private void Release()
        {
            ReleaseMap();
            udp?.Close(); udp = null;
            if (cameraProbe != null) { cameraProbe.targetTexture = null; Destroy(cameraProbe.gameObject); cameraProbe = null; }
            if (target != null) { target.Release(); Destroy(target); target = null; }
            if (image != null) { Destroy(image); image = null; }
        }
        private void OnDestroy() { Release(); }
    }
}
