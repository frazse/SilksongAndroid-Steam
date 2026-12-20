using System;
using System.Globalization;
using System.Collections;
using System.Threading;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
using System.Net;
using System.Net.Sockets;
using System.Text;
using BepInEx;
using UnityEngine;

namespace SilksongSteam
{
    [BepInPlugin("io.github.frazse.silksongandroidsteam.probe", "Silksong Steam dual-screen companion", "0.4.0")]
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
        private ShellAdapter shell;
        private RenderTexture shellSmall;
        private Texture2D shellImage;
        private bool asyncAvailable, readbackPending;
        private int frameBusy, targetFps=15, workerError, deliveredFrames;
        private byte[] rgba;
        private RenderTexture retiredReadback;
        private float nextReport;
        private bool flipRows;
        private bool shellStarted, shellFailed;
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
                asyncAvailable = SystemInfo.supportsAsyncGPUReadback && Environment.GetEnvironmentVariable("SILKSCREEN_ASYNC") != "0";
                if (int.TryParse(Environment.GetEnvironmentVariable("SILKSCREEN_FPS"), out int fps))
                    targetFps=Mathf.Clamp(fps,5,30);
                flipRows=Environment.GetEnvironmentVariable("SILKSCREEN_FLIP")=="1";
                rgba=new byte[930*810*4];
                nextFrame = Time.unscaledTime + 1.5f;
                nextReport=Time.unscaledTime+10f;
                Logger.LogInfo($"Shell transport: async={asyncAvailable}, target {targetFps} FPS (fallback 5 FPS).");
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
                    if (parts.Length == 5 && parts[0] == "POINT1" && parts[1] == token)
                    {
                        if (int.TryParse(parts[2], out int phase) && phase >= 0 && phase <= 3 &&
                            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float px) &&
                            float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float py) &&
                            px >= 0 && px <= 1 && py >= 0 && py <= 1 && shell != null)
                            DsTouch.Push(phase,px,py);
                        continue;
                    }
                    if (parts.Length != 4 || parts[0] != "TOUCH1" || parts[1] != token) continue;
                    if (!float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                        || !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                        || !(x >= 0 && x <= 1 && y >= 0 && y <= 1)) continue;
                    touchX = x; touchY = y; ++touches;
                }
                bool captureDue = Time.unscaledTime >= nextFrame && Volatile.Read(ref frameBusy)==0;
                RenderTexture shellTexture = null;
                if (Environment.GetEnvironmentVariable("SILKSCREEN_MAP") != "0" &&
                    Environment.GetEnvironmentVariable("SILKSCREEN_UI") != "0" && !shellFailed)
                {
                    try
                    {
                        if (!shellStarted && Time.unscaledTime >= nextFrame)
                        {
                            shellStarted = true;
                            shell = new ShellAdapter(transform);
                            shellSmall = new RenderTexture(930,810,0,RenderTextureFormat.ARGB32);
                            shellSmall.Create();
                            shellImage = new Texture2D(930,810,TextureFormat.RGBA32,false);
                            Logger.LogInfo("Upstream dual-screen shell initialized.");
                        }
                        if (shell != null) shellTexture = shell.Tick(captureDue);
                    }
                    catch (Exception ex)
                    {
                        shellFailed = true;
                        Logger.LogWarning("Shell preview disabled; falling back to area map: " + ex);
                        ReleaseShell();
                    }
                }
                if (shellTexture != null)
                {
                    if (Time.unscaledTime >= nextReport)
                    {
                        Logger.LogInfo($"Shell transport: {Interlocked.Exchange(ref deliveredFrames,0)} frames in last 10s; async={asyncAvailable}");
                        nextReport=Time.unscaledTime+10f;
                    }
                    if (Interlocked.Exchange(ref workerError,0)!=0) Logger.LogWarning("Shell background encoder/send failed; skipped frame.");
                    if (captureDue && Interlocked.CompareExchange(ref frameBusy,1,0)==0)
                    {
                        nextFrame=Time.unscaledTime+1f/(asyncAvailable?targetFps:5);
                        StartCoroutine(CaptureShell(shellTexture));
                    }
                    return;
                }
                RenderTexture mapTexture = null;
                if (shellTexture == null && Environment.GetEnvironmentVariable("SILKSCREEN_MAP") != "0" && !mapDisabled)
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

        // The game renders normally. Only scheduled frames enable the offscreen
        // cameras; read back the completed frame after Unity draws all cameras.
        private IEnumerator CaptureShell(RenderTexture source)
        {
            yield return new WaitForEndOfFrame();
            if (shell == null || shellSmall == null || source == null || udp == null)
            { Interlocked.Exchange(ref frameBusy,0); yield break; }
            try
            {
                Graphics.Blit(source,shellSmall);
                if (asyncAvailable)
                {
                    readbackPending=true;
                    AsyncGPUReadback.Request(shellSmall,0,TextureFormat.RGBA32,OnReadback);
                }
                else
                {
                    // Compatibility fallback. Copy CPU bytes without uploading
                    // them back to the GPU; JPEG encoding still runs off-thread.
                    var previous=RenderTexture.active;
                    try
                    {
                        RenderTexture.active=shellSmall;
                        shellImage.ReadPixels(new Rect(0,0,930,810),0,0,false);
                        shellImage.GetRawTextureData<byte>().CopyTo(rgba);
                    }
                    finally { RenderTexture.active=previous; }
                    QueueEncode();
                }
            }
            catch (Exception ex)
            {
                readbackPending=false;
                asyncAvailable=false;
                Interlocked.Exchange(ref frameBusy,0);
                Logger.LogWarning("Shell capture failed, using 5 FPS compatibility readback: "+ex.Message);
            }
        }

        private void OnReadback(AsyncGPUReadbackRequest req)
        {
            readbackPending=false;
            try
            {
                if (req.hasError)
                {
                    asyncAvailable=false;
                    Interlocked.Exchange(ref frameBusy,0);
                    Logger.LogWarning("Async GPU readback failed; using 5 FPS compatibility mode.");
                    return;
                }
                if (shell == null || udp == null)
                { Interlocked.Exchange(ref frameBusy,0); return; }
                var data=req.GetData<byte>();
                if (data.Length!=rgba.Length) throw new InvalidOperationException("Unexpected RGBA readback size");
                data.CopyTo(rgba);
                QueueEncode();
            }
            catch (Exception ex)
            {
                asyncAvailable=false;
                Interlocked.Exchange(ref frameBusy,0);
                Logger.LogWarning("Async frame copy failed: "+ex.Message);
            }
            finally
            {
                if (retiredReadback != null)
                {
                    retiredReadback.Release();
                    Destroy(retiredReadback);
                    retiredReadback=null;
                }
            }
        }

        private void QueueEncode()
        {
            // The one-frame gate keeps the reusable RGBA buffer exclusively
            // owned by this worker until encoding and UDP send both finish.
            Socket socket=udp.Client;
            var endpoint=panel;
            string launchToken=token;
            int seq=++sequence, nTouches=touches;
            byte[] pixels=rgba;
            bool flip=flipRows;
            if (!ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    if (flip)
                    {
                        const int stride=930*4;
                        byte[] row=new byte[stride];
                        for(int y=0;y<405;y++)
                        {
                            int a=y*stride,b=(809-y)*stride;
                            Buffer.BlockCopy(pixels,a,row,0,stride);
                            Buffer.BlockCopy(pixels,b,pixels,a,stride);
                            Buffer.BlockCopy(row,0,pixels,b,stride);
                        }
                    }
                    // Unity documents EncodeArrayToJPG as thread-safe. No
                    // Unity objects or textures are touched from this worker.
                    byte[] jpg=ImageConversion.EncodeArrayToJPG(pixels,GraphicsFormat.R8G8B8A8_UNorm,930,810,0,72);
                    const int chunkSize=16000, maximum=chunkSize*32;
                    if (jpg.Length>maximum) jpg=ImageConversion.EncodeArrayToJPG(pixels,GraphicsFormat.R8G8B8A8_UNorm,930,810,0,45);
                    if (jpg.Length>maximum) return;
                    int count=(jpg.Length+chunkSize-1)/chunkSize;
                    for (int i=0;i<count;i++)
                    {
                        int len=Math.Min(chunkSize,jpg.Length-i*chunkSize);
                        byte[] header=Encoding.ASCII.GetBytes($"SDS2 {launchToken} {seq} {nTouches} shell {i} {count}\n");
                        byte[] packet=new byte[header.Length+len];
                        Buffer.BlockCopy(header,0,packet,0,header.Length);
                        Buffer.BlockCopy(jpg,i*chunkSize,packet,header.Length,len);
                        socket.SendTo(packet,endpoint);
                    }
                    Interlocked.Increment(ref deliveredFrames);
                }
                catch (Exception) { Interlocked.Exchange(ref workerError,1); }
                finally { Interlocked.Exchange(ref frameBusy,0); }
            })) Interlocked.Exchange(ref frameBusy,0);
        }

        private void ReleaseShell()
        {
            try { shell?.Dispose(); } catch (Exception ex) { Logger.LogWarning("Shell cleanup: " + ex); }
            shell=null;
            if (shellSmall != null)
            {
                if (readbackPending) retiredReadback=shellSmall;
                else { shellSmall.Release(); Destroy(shellSmall); }
                shellSmall=null;
            }
            if (shellImage != null) { Destroy(shellImage); shellImage=null; }
        }

        private void ReleaseMap()
        {
            try { map?.Dispose(); } catch (Exception ex) { Logger.LogWarning("Map cleanup: " + ex); }
            map = null;
            if (mapImage != null) { Destroy(mapImage); mapImage = null; }
        }

        private void Release()
        {
            ReleaseShell();
            ReleaseMap();
            udp?.Close(); udp = null;
            if (cameraProbe != null) { cameraProbe.targetTexture = null; Destroy(cameraProbe.gameObject); cameraProbe = null; }
            if (target != null) { target.Release(); Destroy(target); target = null; }
            if (image != null) { Destroy(image); image = null; }
        }
        private void OnDestroy() { Release(); }
    }
}
