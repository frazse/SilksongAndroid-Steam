using System;
using UnityEngine;

// Narrow compatibility shims for the upstream components. Do not load
// Android settings or activity. Keep the primary HUD visible for this preview.
public static class DsConfig
{
    public static bool Bool(string key, bool fallback) =>
        key == "hud_show_top" ? true : key == "map_diag" ? Environment.GetEnvironmentVariable("SILKSCREEN_MAP_DIAG") == "1" : fallback;
    public static int Int(string key, int fallback) => fallback;
    public static string Str(string key, string fallback) => fallback;
}
namespace SilksongPatches
{
    public static class Settings
    {
        public static bool GetBool(string key, bool fallback) => key == "dualscreen_show_top_hud" ? true : fallback;
    }
}

namespace SilksongSteam
{
    // One map camera rig, using the existing MIT upstream map camera logic.
    // It neither equips items nor places markers; it does temporarily activate
    // the game's owned-map display objects, as the upstream renderer does.
    internal sealed class MapAdapter
    {
        private DsMapView view;
        private int readyFrames;
        private bool active;
        private float nextPoll;
        internal string State { get; private set; } = "menu";

        internal MapAdapter(Transform parent)
        {
            view = new DsMapView(parent);
            view.Build(620, 540);
        }

        internal RenderTexture Tick()
        {
            if (!DsGameData.InGame)
            {
                Suspend();
                State = "menu";
                return null;
            }

            // Do the expensive/native state checks at a bounded rate. The
            // upstream rig itself handles scene transitions and camera settling.
            if (Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + .10f;
                bool bound = view.Poll();
                if (!bound || !view.HasMapHere)
                {
                    Suspend();
                    State = bound ? "nomap" : "waiting";
                    return null;
                }
                active = true;
                if (!view.Drive())
                {
                    Suspend();
                    State = "waiting";
                    return null;
                }
                view.SetVisible(true);
            }
            if (!active || !view.SteamFrameReady)
            {
                readyFrames = 0;
                State = "waiting";
                return null;
            }
            // Read only after the enabled map cameras have had a chance to
            // render; reading in Update sees the previous completed frame.
            if (++readyFrames < 3)
            {
                State = "waiting";
                return null;
            }
            State = "map";
            return view.Texture;
        }

        internal void Suspend()
        {
            if (active) view.SuspendSteam();
            active = false;
            readyFrames = 0;
        }

        internal void Dispose()
        {
            if (view == null) return;
            Suspend();
            view.Destroy();
            view = null;
        }
    }
}
