using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Steam offscreen counterpart of the Android second-display presentation.
public sealed class DsPresentation : IDisposable
{
    public const int DISPLAY = 0;
    public const int LAYER = 6;
    public static int PanelW => 1240;
    public static int PanelH => 1080;
    private static RectTransform root;
    public static Vector2 LayoutSize =>
        root != null && root.rect.width > 0 && root.rect.height > 0
            ? root.rect.size : new Vector2(PanelW, PanelH);
    public static Camera UiCamera { get; private set; }
    public static bool RenderingFrame { get; private set; } = true;
    public static Vector2 FromSurface(Vector2 p) =>
        new Vector2(p.x * LayoutSize.x, (1f - p.y) * LayoutSize.y);
    public static Vector2 ToLayout(Vector2 p) => new Vector2(p.x, LayoutSize.y-p.y);
    public RectTransform Root => root;
    public RenderTexture Texture { get; private set; }
    private Camera camera;
    private Canvas canvas;
    private readonly HashSet<Camera> stripped = new HashSet<Camera>();
    private float nextSweep;

    public DsPresentation(Transform parent)
    {
        if (!string.IsNullOrEmpty(LayerMask.LayerToName(LAYER)))
            throw new InvalidOperationException("Layer 6 is named; refusing to claim it.");
        try
        {
        Texture = new RenderTexture(PanelW, PanelH, 24, RenderTextureFormat.ARGB32);
        Texture.name = "SilksongSteamUI";
        Texture.Create();
        var cg = new GameObject("SteamDsCamera");
        cg.transform.SetParent(parent,false);
        cg.layer = LAYER;
        camera = cg.AddComponent<Camera>();
        camera.enabled = false;
        camera.targetTexture = Texture;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;
        camera.cullingMask = 1 << LAYER;
        camera.orthographic = true;
        camera.nearClipPlane = -100f;
        camera.farClipPlane = 100f;
        camera.allowHDR = false;
        camera.allowMSAA = false;
        camera.useOcclusionCulling = false;
        // Draw after upstream map cameras (90/91), so their textures are ready.
        camera.depth = 100f;
        UiCamera = camera;

        var go = new GameObject("SteamDsCanvas", typeof(RectTransform));
        go.transform.SetParent(parent,false);
        go.layer = LAYER;
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 1f;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
        scaler.scaleFactor = 1f;

        var child = new GameObject("SteamDsRoot", typeof(RectTransform));
        child.layer = LAYER;
        root = child.GetComponent<RectTransform>();
        root.SetParent(go.transform,false);
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero; root.offsetMax = Vector2.zero;
        Sweep(true);
        camera.enabled = true;
        Canvas.ForceUpdateCanvases();
        Debug.Log("[SteamDs] canvas rect " + root.rect.size);
        }
        catch { Dispose(); throw; }
    }

    public void SetRendering(bool render)
    {
        RenderingFrame = render;
        if (camera != null) camera.enabled = render;
    }

    public void Sweep(bool force = false)
    {
        if (!force && Time.unscaledTime < nextSweep) return;
        nextSweep = Time.unscaledTime + .5f;
        foreach (var c in Camera.allCameras)
        {
            if (c == null || c == camera || (c.cullingMask & (1 << LAYER)) == 0) continue;
            stripped.Add(c);
            c.cullingMask &= ~(1 << LAYER);
        }
    }

    public void Dispose()
    {
        if (camera != null) { camera.enabled = false; camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
        if (canvas != null) { canvas.enabled = false; UnityEngine.Object.Destroy(canvas.gameObject); }
        foreach (var c in stripped) if (c != null) c.cullingMask |= 1 << LAYER;
        stripped.Clear();
        if (Texture != null) { Texture.Release(); UnityEngine.Object.Destroy(Texture); Texture = null; }
        root = null; UiCamera = null; RenderingFrame = true;
    }
}

public static class DsTouch
{
    public struct Point { public int FingerId; public TouchPhase Phase; public Vector2 Position; public double Time; }
    private static readonly List<Point> pending = new List<Point>();
    public static bool Ready { get; private set; }
    public static long Generation { get; private set; }
    public static Vector2 SurfaceSize => DsPresentation.LayoutSize;
    public static bool Begin() { Ready = true; pending.Clear(); Generation++; return true; }
    public static void Stop() { Ready = false; pending.Clear(); Generation++; }
    public static void Push(int phase, float x, float y)
    {
        if (!Ready) return;
        if (pending.Count >= 128) { pending.Clear(); Generation++; }
        TouchPhase p = phase == 0 ? TouchPhase.Began : phase == 1 ? TouchPhase.Moved :
            phase == 2 ? TouchPhase.Ended : TouchPhase.Canceled;
        pending.Add(new Point { FingerId=0, Phase=p, Position=DsPresentation.FromSurface(new Vector2(x,y)),
            Time=Time.realtimeSinceStartupAsDouble });
    }
    public static void CollectSecondScreen(List<Point> into) { into.Clear(); into.AddRange(pending); pending.Clear(); }
    public static Vector2 MapToCanvas(Vector2 n, Vector2 size, float height) =>
        new Vector2(n.x*size.x,height-n.y*size.y);
}

namespace SilksongSteam
{
    internal sealed class ShellAdapter : IDisposable
    {
        private DsPresentation presentation;
        private DsShell shell;
        private DsInput input = new DsInput();
        private bool fontReady;
        private bool everInGame;
        private float nextFont, idleSince = -1;
        public ShellAdapter(Transform parent)
        {
            try
            {
                DsTouch.Begin();
                presentation = new DsPresentation(parent);
                Build("map");
                fontReady = DsTheme.HasFont;
            }
            catch { Dispose(); throw; }
        }
        private void Build(string preferred)
        {
            shell = new DsShell(presentation.Root);
            shell.Register(new DsInventoryScreen(), InventoryPaneList.PaneTypes.Inv);
            shell.Register(new DsLoadoutScreen(), InventoryPaneList.PaneTypes.Tools);
            shell.Register(new DsTasksScreen(), InventoryPaneList.PaneTypes.Quests);
            shell.Register(new DsJournalScreen(), InventoryPaneList.PaneTypes.Journal);
            shell.Register(new DsMapScreen(), InventoryPaneList.PaneTypes.Map);
            shell.Finish(preferred);
            shell.SetVisible(true);
        }
        private void Rebuild()
        {
            string preferred = shell.ActiveId ?? "map";
            shell.SetIdle(true); shell.Dispose();
            var root = presentation.Root;
            for (int i = root.childCount - 1; i >= 0; --i)
            {
                var go = root.GetChild(i).gameObject;
                go.SetActive(false); UnityEngine.Object.Destroy(go);
            }
            input.Cancel();
            Build(preferred);
        }
        public RenderTexture Tick(bool render)
        {
            presentation.SetRendering(render);
            presentation.Sweep();
            if (shell.LayoutChanged) Rebuild();
            if (!fontReady && Time.unscaledTime >= nextFont)
            {
                nextFont = Time.unscaledTime + 2f;
                DsTheme.ForgetFont();
                if (DsTheme.HasFont) { fontReady = true; Rebuild(); }
            }
            bool inGame = DsGameData.InGame;
            if (inGame) { idleSince=-1; everInGame=true; }
            else if (idleSince<0) idleSince=Time.unscaledTime;
            shell.SetIdle(!inGame && (!everInGame || Time.unscaledTime-idleSince>=.75f));
            input.Poll();
            foreach (var g in input.Gestures) shell.OnGesture(g);
            shell.Tick(Time.unscaledDeltaTime);
            return presentation.Texture;
        }
        public void Dispose()
        {
            DsTouch.Stop();
            try { if (shell != null) { shell.SetIdle(true); shell.Dispose(); } }
            finally { shell=null; presentation?.Dispose(); presentation=null; }
        }
    }
}
