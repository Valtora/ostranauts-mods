using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Ostranauts.InputControl;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TileCounter
{
    /// <summary>
    /// A ship-build planning aid. Press the toggle key (default CTRL+T) to pause the game and open
    /// a tile-measuring overlay. Drag a rectangle over the grid to measure it; SHIFT-drag adds more
    /// boxes to a running, deduplicated total (for L-shaped rooms). The readout shows the current
    /// box's width x height and perimeter, plus the number of built tiles selected.
    ///
    /// Self-contained: no Harmony patches. It reads game state (CrewSim.Paused, the gameplay camera
    /// CrewSim.objInstance.camMain, the selected crew's ship, Ship.GetTileAtWorldCoords1) and, while
    /// the overlay is open, temporarily disables the game's Click/RightClick/Cancel InputActions so
    /// measuring doesn't select crew or open menus (re-enabled on close; config-gated). Every
    /// game-facing call is guarded, so the box and dimensions keep working even if a game API moves.
    /// </summary>
    [BepInPlugin(Guid, "Tile Counter", Version)]
    public class TileCounterPlugin : BaseUnityPlugin
    {
        public const string Guid = "com.taylan.ostranauts.tilecounter";
        public const string Version = "0.2.0";

        // The gameplay plane tiles live on (world Z). Used consistently for mouse->world and
        // world->screen so input and drawing stay aligned.
        private const float PlaneZ = 0f;

        // A tile-snapped selection box, inclusive on all edges (tile coords; 1 world unit == 1 tile).
        private struct Box
        {
            public int minX, minY, maxX, maxY;
            public int W => maxX - minX + 1;
            public int H => maxY - minY + 1;
            public bool Same(Box o) => minX == o.minX && minY == o.minY && maxX == o.maxX && maxY == o.maxY;
        }

        private static ManualLogSource _log;

        // ---- config ----
        private ConfigEntry<KeyboardShortcut> _toggleKey;
        private ConfigEntry<bool> _includeDocked;
        private ConfigEntry<int> _maxCountArea;
        private ConfigEntry<bool> _captureInput;
        private ConfigEntry<bool> _unpauseOnClose;
        private ConfigEntry<bool> _showCorners;

        // ---- reflected game members (these CrewSim members are non-public) ----
        private static MethodInfo _miPausedSet;
        private static MethodInfo _miTypingGet;
        private static FieldInfo _fiBTyping;
        private static FieldInfo _fiCoPlayer;
        private static FieldInfo _fiCamMain;
        private static bool _pauseBindingOk;

        // The gameplay camera. Cached once resolved; only the correct (camMain) camera is cached,
        // never a fallback, and Unity's == handles it going null on a scene change.
        private static Camera _cachedCam;

        // ---- runtime state ----
        private bool _active;
        private bool _dragging;
        private Vector2 _dragStartWorld;
        private Box _live;                                   // box being dragged right now
        private readonly List<Box> _boxes = new List<Box>(); // committed boxes
        private bool _statsDirty;

        // Game InputActions we disabled while the overlay is open (to swallow clicks/Esc).
        private static readonly string[] CapturedCommandNames = { "Click", "RightClick", "Cancel", "Quick Move Item" };
        private readonly List<InputAction> _capturedActions = new List<InputAction>();

        // ---- measurement (recomputed only when the selection changes) ----
        private int _w, _h, _perim;   // current/last box
        private int _unionCells;      // deduplicated cell count across all boxes; -1: over cap
        private int _count;           // built tiles in the union; -1: no ship; -2: error; -3: over cap
        private readonly HashSet<long> _cells = new HashSet<long>();

        // ---- drawing ----
        private Texture2D _tex;
        private GUIStyle _labelStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _miniStyle;
        private bool _stylesReady;

        private void Awake()
        {
            _log = Logger;

            _toggleKey = Config.Bind("General", "ToggleKey",
                new KeyboardShortcut(KeyCode.T, KeyCode.LeftControl),
                "Toggle the Tile Counter overlay. Opening it pauses the game; closing leaves the game "
                + "paused unless UnpauseOnClose is set.");

            _captureInput = Config.Bind("General", "CaptureGameInput", true,
                "While the overlay is open, temporarily disable the game's Click/RightClick/Esc input "
                + "actions so measuring doesn't select crew, open context menus, or open the game menu. "
                + "They are re-enabled the moment the overlay closes.");

            _unpauseOnClose = Config.Bind("General", "UnpauseOnClose", false,
                "Automatically un-pause the game when the overlay closes. Off by default: the tool "
                + "leaves the game paused so you can keep planning.");

            _includeDocked = Config.Bind("Counting", "IncludeDockedShips", true,
                "When counting built tiles, also include tiles on docked/connected ships. Recommended "
                + "for measuring a connected build.");

            _maxCountArea = Config.Bind("Counting", "MaxCountArea", 10000,
                "Safety cap: if the total selected area (all boxes) exceeds this many cells, the "
                + "built-tile count is skipped (dimensions and perimeter still show). Prevents lag on "
                + "very large selections.");

            _showCorners = Config.Bind("Readout", "ShowCorners", false,
                "Append the current box's tile coordinates, e.g. (12,-3)>(18,1), to the readout.");

            CacheReflection();
            if (!_pauseBindingOk)
                _log.LogWarning("Tile Counter: could not bind CrewSim.Paused. The overlay still works, "
                    + "but it won't auto-pause (the game version may differ).");

            _log.LogInfo("Tile Counter " + Version + " loaded. Toggle key: " + _toggleKey.Value.ToString());
        }

        private static void CacheReflection()
        {
            try
            {
                Type t = typeof(CrewSim);
                const BindingFlags F = BindingFlags.Public | BindingFlags.NonPublic
                    | BindingFlags.Static | BindingFlags.Instance;

                PropertyInfo paused = t.GetProperty("Paused", F);
                if (paused != null)
                    _miPausedSet = paused.GetSetMethod(true);

                PropertyInfo typing = t.GetProperty("Typing", F);
                if (typing != null)
                    _miTypingGet = typing.GetGetMethod(true);

                _fiBTyping = t.GetField("bTyping", F);
                _fiCoPlayer = t.GetField("coPlayer", F);
                _fiCamMain = t.GetField("camMain", F);
                _pauseBindingOk = _miPausedSet != null;
            }
            catch (Exception e)
            {
                _log.LogWarning("Tile Counter: reflection setup failed: " + e.Message);
                _pauseBindingOk = false;
            }
        }

        private void Update()
        {
            if (_toggleKey.Value.IsDown())
            {
                if (!IsTyping()) Toggle();
                return;
            }
            if (!_active) return;

            try
            {
                if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
                if (Input.GetMouseButtonDown(1)) { ClearAll(); return; } // right-click clears everything

                Camera cam = GetGameCamera();
                if (cam == null) return;

                if (Input.GetMouseButtonDown(0))
                {
                    if (TryMouseWorld(cam, out Vector2 w))
                    {
                        bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                        if (!additive) _boxes.Clear();
                        _dragStartWorld = w;
                        _live = Snap(w, w);
                        _dragging = true;
                        _statsDirty = true;
                    }
                }
                else if (_dragging && Input.GetMouseButton(0))
                {
                    if (TryMouseWorld(cam, out Vector2 w))
                    {
                        Box b = Snap(_dragStartWorld, w);
                        if (!b.Same(_live)) { _live = b; _statsDirty = true; }
                    }
                }
                else if (_dragging) // button released
                {
                    _boxes.Add(_live);
                    _dragging = false;
                    // Stats unchanged: the live box merely became a committed one.
                }

                if (_statsDirty) { Recompute(); _statsDirty = false; }
            }
            catch (Exception e)
            {
                _log.LogWarning("Tile Counter: update error: " + e.Message);
            }
        }

        private void Toggle() { if (_active) Close(); else Open(); }

        private void Open()
        {
            // Only makes sense during gameplay (not on the main menu).
            if (CrewSim.objInstance == null)
            {
                _log.LogInfo("Tile Counter: no gameplay session active; ignoring toggle.");
                return;
            }
            _active = true;
            _dragging = false;
            _boxes.Clear();
            _cells.Clear();
            _w = _h = _perim = 0; _unionCells = 0; _count = 0;
            _statsDirty = false;
            CaptureGameInput();
            SetPaused(true);
        }

        private void Close()
        {
            _active = false;
            _dragging = false;
            ReleaseGameInput();
            if (_unpauseOnClose.Value) SetPaused(false);
            // Otherwise intentionally stays paused: "pause on open, stay paused on close".
        }

        private void ClearAll()
        {
            _boxes.Clear();
            _dragging = false;
            _cells.Clear();
            _w = _h = _perim = 0; _unionCells = 0; _count = 0;
            _statsDirty = false;
        }

        // -------------------- game input capture --------------------

        private void CaptureGameInput()
        {
            if (!_captureInput.Value) return;
            foreach (string name in CapturedCommandNames)
            {
                try
                {
                    Command cmd = InputManager.GetCommand(name) as Command;
                    InputAction ia = cmd?.InputAction;
                    if (ia != null && ia.enabled)
                    {
                        ia.Disable();
                        _capturedActions.Add(ia);
                    }
                }
                catch (Exception e)
                {
                    _log.LogWarning("Tile Counter: couldn't capture game input '" + name + "': " + e.Message);
                }
            }
        }

        // Must run on every exit path — if these actions stayed disabled the player would lose the mouse.
        private void ReleaseGameInput()
        {
            for (int i = 0; i < _capturedActions.Count; i++)
            {
                try { _capturedActions[i]?.Enable(); } catch { }
            }
            _capturedActions.Clear();
        }

        // -------------------- measurement --------------------

        private static Box Snap(Vector2 a, Vector2 b)
        {
            // 1 world unit == 1 tile (confirmed: Ship.GetTileIndexAtWorldCoords rounds (world - shipPos)/1f).
            int x1 = Mathf.RoundToInt(a.x), y1 = Mathf.RoundToInt(a.y);
            int x2 = Mathf.RoundToInt(b.x), y2 = Mathf.RoundToInt(b.y);
            return new Box
            {
                minX = Mathf.Min(x1, x2),
                maxX = Mathf.Max(x1, x2),
                minY = Mathf.Min(y1, y2),
                maxY = Mathf.Max(y1, y2)
            };
        }

        // Border-tile count: the number of distinct tiles on the rectangle's edge, 2*(w+h) - 4
        // (the 4 corners are shared between two sides, so counted once). This is INTENTIONAL and
        // preferred over the geometric perimeter 2*(w+h): when planning a ship build, the actual
        // count of border tiles you'd place is the useful number, so a 10x10 reads 36, not 40.
        // Do NOT "fix" this to 2*(w+h). A 1-wide selection is all border, so it equals w*h.
        private static int Perimeter(int w, int h)
        {
            if (w <= 0 || h <= 0) return 0;
            if (w == 1 || h == 1) return w * h;
            return 2 * (w + h) - 4;
        }

        private static long CellKey(int x, int y) => ((long)x << 32) | (uint)y;

        private void AddCells(Box b)
        {
            for (int x = b.minX; x <= b.maxX; x++)
                for (int y = b.minY; y <= b.maxY; y++)
                    _cells.Add(CellKey(x, y));
        }

        private void Recompute()
        {
            int n = _boxes.Count + (_dragging ? 1 : 0);
            if (n == 0)
            {
                _w = _h = _perim = 0; _unionCells = 0; _count = 0;
                return;
            }

            Box last = _dragging ? _live : _boxes[_boxes.Count - 1];
            _w = last.W; _h = last.H;
            _perim = Perimeter(_w, _h);

            long sumArea = 0;
            for (int i = 0; i < _boxes.Count; i++) sumArea += (long)_boxes[i].W * _boxes[i].H;
            if (_dragging) sumArea += (long)_live.W * _live.H;
            if (sumArea > _maxCountArea.Value)
            {
                _unionCells = -1;
                _count = -3;
                return;
            }

            _cells.Clear();
            for (int i = 0; i < _boxes.Count; i++) AddCells(_boxes[i]);
            if (_dragging) AddCells(_live);
            _unionCells = _cells.Count;

            _count = CountBuiltTiles();
        }

        private int CountBuiltTiles()
        {
            try
            {
                CondOwner anchor = GetAnchorCO();
                if (anchor == null) return -1;
                Ship ship = anchor.ship;
                if (ship == null) return -1;

                bool docked = _includeDocked.Value;
                int count = 0;
                foreach (long key in _cells)
                {
                    int gx = (int)(key >> 32);
                    int gy = (int)key;
                    Tile t = ship.GetTileAtWorldCoords1(gx, gy, docked);
                    if (t != null && t.bShipTile) count++;
                }
                return count;
            }
            catch (Exception e)
            {
                _log.LogWarning("Tile Counter: tile count failed: " + e.Message);
                return -2;
            }
        }

        private static CondOwner GetAnchorCO()
        {
            CondOwner co = null;
            try { co = CrewSim.GetSelectedCrew(); } catch { }
            if (co == null && _fiCoPlayer != null)
            {
                try { co = _fiCoPlayer.GetValue(null) as CondOwner; } catch { }
            }
            return co;
        }

        private static void SetPaused(bool value)
        {
            if (_miPausedSet == null) return;
            try { _miPausedSet.Invoke(null, new object[] { value }); }
            catch (Exception e) { _log.LogWarning("Tile Counter: set pause failed: " + e.Message); }
        }

        // True while the player is typing into a game text field (same flag the game's own commands check).
        private static bool IsTyping()
        {
            try
            {
                if (_miTypingGet != null) return (bool)_miTypingGet.Invoke(null, null);
                if (_fiBTyping != null) return (bool)_fiBTyping.GetValue(null);
            }
            catch { }
            return false;
        }

        // -------------------- coordinates --------------------

        private static Camera GetGameCamera()
        {
            if (_cachedCam != null) return _cachedCam;

            // The gameplay/tile camera is CrewSim.objInstance.camMain. Camera.main is a DIFFERENT
            // camera (larger orthographic size), which would scale screen<->world coords ~2x and
            // both double the reported dimensions and make the tile count sample empty gaps.
            try
            {
                CrewSim inst = CrewSim.objInstance;
                if (inst != null && _fiCamMain != null && _fiCamMain.GetValue(inst) is Camera cm && cm != null)
                {
                    _cachedCam = cm;
                    return cm;
                }
            }
            catch { }

            // Fallback only (not cached, so we keep retrying for the real camera next frame).
            Camera c = Camera.main;
            if (c == null) c = Camera.current;
            return c;
        }

        // Project the cursor onto the gameplay plane. Works for both orthographic and perspective cameras.
        private static bool TryMouseWorld(Camera cam, out Vector2 world)
        {
            world = default;
            if (cam == null) return false;

            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            Plane plane = new Plane(new Vector3(0f, 0f, 1f), new Vector3(0f, 0f, PlaneZ));
            if (plane.Raycast(ray, out float enter))
            {
                Vector3 p = ray.GetPoint(enter);
                world = new Vector2(p.x, p.y);
                return true;
            }

            // Fallback for the degenerate parallel case (orthographic straight-down never hits it).
            Vector3 wp = cam.ScreenToWorldPoint(new Vector3(Input.mousePosition.x, Input.mousePosition.y, 10f));
            world = new Vector2(wp.x, wp.y);
            return true;
        }

        // Tile-snapped box -> GUI-space rect. Tiles are centered on integer coords and span +/-0.5.
        private static Rect BoxToGuiRect(Camera cam, Box box)
        {
            Vector3 a = cam.WorldToScreenPoint(new Vector3(box.minX - 0.5f, box.minY - 0.5f, PlaneZ));
            Vector3 b = cam.WorldToScreenPoint(new Vector3(box.maxX + 0.5f, box.maxY + 0.5f, PlaneZ));
            float left = Mathf.Min(a.x, b.x);
            float right = Mathf.Max(a.x, b.x);
            float top = Screen.height - Mathf.Max(a.y, b.y);    // GUI y grows downward
            float bottom = Screen.height - Mathf.Min(a.y, b.y);
            return new Rect(left, top, right - left, bottom - top);
        }

        // -------------------- drawing --------------------

        private void OnGUI()
        {
            if (!_active) return;
            try
            {
                EnsureStyles();
                EnsureTex();

                string hint = "TILE COUNTER   —   drag to measure    •    SHIFT-drag adds a box    •    "
                    + "right-click clears    •    " + _toggleKey.Value.ToString() + " / Esc closes";
                Vector2 hs = _hintStyle.CalcSize(new GUIContent(hint));
                Rect hrect = new Rect(12f, 48f, hs.x, hs.y);
                FillRect(hrect, new Color(0f, 0f, 0f, 0.70f));
                GUI.Label(hrect, hint, _hintStyle);

                int n = _boxes.Count + (_dragging ? 1 : 0);
                if (n == 0) return;
                Camera cam = GetGameCamera();
                if (cam == null) return;

                // Committed boxes (slightly dimmer), each with a small centered W×H tag.
                Rect lastRect = default;
                for (int i = 0; i < _boxes.Count; i++)
                {
                    Rect r = BoxToGuiRect(cam, _boxes[i]);
                    FillRect(r, new Color(0.30f, 0.80f, 1f, 0.10f));
                    DrawBorder(r, 2f, new Color(0.35f, 0.90f, 1f, 0.75f));
                    if (r.width >= 46f && r.height >= 22f)
                    {
                        string tag = _boxes[i].W + "×" + _boxes[i].H;
                        Vector2 sz = _miniStyle.CalcSize(new GUIContent(tag));
                        Rect tr = new Rect(r.center.x - sz.x / 2f, r.center.y - sz.y / 2f, sz.x, sz.y);
                        FillRect(tr, new Color(0f, 0f, 0f, 0.55f));
                        GUI.Label(tr, tag, _miniStyle);
                    }
                    lastRect = r;
                }

                // Live box (brighter).
                if (_dragging)
                {
                    Rect r = BoxToGuiRect(cam, _live);
                    FillRect(r, new Color(0.30f, 0.80f, 1f, 0.16f));
                    DrawBorder(r, 2f, new Color(0.40f, 0.95f, 1f, 0.95f));
                    lastRect = r;
                }

                // ---- main readout ----
                string countStr;
                switch (_count)
                {
                    case -1: countStr = "no ship"; break;
                    case -2: countStr = "err"; break;
                    case -3: countStr = "over cap"; break;
                    default: countStr = _count.ToString(); break;
                }

                Box lastBox = _dragging ? _live : _boxes[_boxes.Count - 1];
                string corners = _showCorners.Value
                    ? "    ·    (" + lastBox.minX + "," + lastBox.minY + ")>(" + lastBox.maxX + "," + lastBox.maxY + ")"
                    : "";

                string txt;
                if (n == 1)
                {
                    txt = _w + " × " + _h + "    ·    " + countStr + " tiles    ·    perim " + _perim + corners;
                }
                else
                {
                    string cellsStr = (_unionCells < 0) ? "over cap" : _unionCells.ToString();
                    txt = "box  " + _w + " × " + _h + "    ·    perim " + _perim + corners
                        + "\nΣ " + n + " boxes    ·    " + cellsStr + " cells    ·    " + countStr + " tiles";
                }

                Vector2 ts = _labelStyle.CalcSize(new GUIContent(txt));
                Rect lab;
                if (_dragging)
                {
                    // Follow the cursor while dragging.
                    Vector2 m = Event.current.mousePosition;
                    lab = new Rect(m.x + 18f, m.y + 18f, ts.x, ts.y);
                }
                else
                {
                    // Pinned just below the last box once the drag ends.
                    lab = new Rect(lastRect.xMax + 10f, lastRect.yMax + 10f, ts.x, ts.y);
                }
                lab.x = Mathf.Clamp(lab.x, 4f, Mathf.Max(4f, Screen.width - lab.width - 4f));
                lab.y = Mathf.Clamp(lab.y, 4f, Mathf.Max(4f, Screen.height - lab.height - 4f));

                FillRect(lab, new Color(0f, 0f, 0f, 0.88f));
                DrawBorder(lab, 1.5f, new Color(0.35f, 0.90f, 1f, 0.6f));
                GUI.Label(lab, txt, _labelStyle);
            }
            catch (Exception e)
            {
                _log.LogWarning("Tile Counter: OnGUI error: " + e.Message);
            }
        }

        private void EnsureTex()
        {
            if (_tex != null) return;
            _tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _tex.SetPixel(0, 0, Color.white);
            _tex.Apply();
            _tex.hideFlags = HideFlags.HideAndDontSave;
        }

        private void EnsureStyles()
        {
            if (_stylesReady) return;

            _labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                padding = new RectOffset(14, 14, 10, 10)
            };
            _labelStyle.normal.textColor = new Color(0.93f, 0.98f, 1f, 1f);

            _hintStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 12,
                wordWrap = false,
                padding = new RectOffset(8, 8, 4, 4)
            };
            _hintStyle.normal.textColor = new Color(0.80f, 0.90f, 1f, 1f);

            _miniStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                padding = new RectOffset(6, 6, 2, 2)
            };
            _miniStyle.normal.textColor = new Color(0.85f, 0.97f, 1f, 0.95f);

            _stylesReady = true;
        }

        private void FillRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _tex);
            GUI.color = prev;
        }

        private void DrawBorder(Rect r, float t, Color c)
        {
            FillRect(new Rect(r.x, r.y, r.width, t), c);
            FillRect(new Rect(r.x, r.yMax - t, r.width, t), c);
            FillRect(new Rect(r.x, r.y, t, r.height), c);
            FillRect(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        private void OnDestroy()
        {
            ReleaseGameInput();
            if (_tex != null) Destroy(_tex);
        }
    }
}
