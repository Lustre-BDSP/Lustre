#if !SWITCH
// PC platform layer: the Field Camera option (PcCameraOptions, Controls page: Original / Free / Free + wide).
// A camera like The Ranchers' (drag to turn it, zoom in and out a little); the default is the original's (The Ranchers = a Cinemachine FreeLook, free yaw in
// world space, one height / zoom axis, pitch ~46-51 degrees, no follow lag, turning eased 0.07 s).
//
// The game's FieldCamera places the camera every frame (Update: pitch / yaw 180 / the area's FOV and range around the lerped follow
// point; LateUpdate: event and animation cameras). Before the frame renders (Application.onBeforeRender, after every LateUpdate)
// this takes the pose the game made, finds its follow point (the camera's forward x the range) and turns the camera around it:
//   yaw      free, all the way round (in world space: it does not follow the player's facing)
//   zoom     one value 0..1 around a closer camera than the original: 0.45 .. 0.8 x the area's range (0.5 = 0.62 x), the pitch
//            4 degrees lower .. higher; a grid of screen rays keeps the view on the map (no void past the area's edges)
//   wide     (Free + wide) The Ranchers' kind of lens: FOV 35 with the camera brought in so the player keeps the size on screen
// The game recomputes its pose every frame, so nothing builds up. Where the game does not (an event camera, a cut-scene camera,
// the room pan camera, a stopped camera) this lets go at once, and puts back the game's own pose if nothing else moved the camera
// since - blended over 0.6 s from the picture on screen, never a cut; talks, signs and plain scripts keep the player's camera.
// Input (PcHid.Sample -> Filter, in free field control only): the right stick (keyboard IJKL) turns / zooms and no longer walks,
// R3 (keyboard H) = back to the original angle, the mouse's middle button dragged turns / zooms, the wheel zooms; the left stick
// (and click-to-walk's) is turned by the yaw so up = away from the camera, the d-pad by the nearest quarter turn.
using System.Reflection;
using nn.hid;
using UnityEngine;

namespace PcPlatform
{
    public static class PcFieldOrbit
    {
        /// <summary>0 Original (nothing of this runs), 1 Free, 2 Free + wide lens (PcCameraOptions).</summary>
        public static int Mode { get; private set; }

        public const float ZoomDefault = 0.5f;
        // the free camera's distance, x the area's own range: zoom 0 .. 1 (0.5 the default, about 0.62 x: e.g. 30 m -> 18.6 m)
        const float NearFactor = 0.45f, FarFactor = 0.8f, NearPitch = -4f, FarPitch = 4f;
        const float WideFov = 35f;
        const float HeadHeight = 1.0f, LiftStep = 4f, ClimbMax = 62f, LiftUpSpeed = 60f, LiftDownSpeed = 25f;   // degrees, degrees / s
        const float BoundsPitchStep = 5f, BoundsPitchMax = 72f, BoundsDistStep = 0.15f, BoundsIn = 0.12f, BoundsOut = 0.6f;
        static float boundsPitch, boundsDist = 1f, boundsYaw = 1f;
        static int boundsMisses;
        static Vector3 lastT = new Vector3(0f, 1f, 1f);
        // what the screen's rays must meet: the map's ground, walls and scenery colliders (not characters, triggers, effects)
        static int BoundsMask => Layer.Ground | Layer.Obstacle | Layer.Field | (1 << Layer.DefaultLayer);
        static readonly float[] FullX = { -0.98f, -0.6f, -0.2f, 0.2f, 0.6f, 0.98f }, FullY = { -0.98f, -0.5f, 0f, 0.5f, 0.98f };
        // phones (Lite): 4 x 3 rays, a coarser march, the search every other frame
        static readonly float[] LiteX = { -0.98f, -0.33f, 0.33f, 0.98f }, LiteY = { -0.98f, 0f, 0.98f };
        static bool Lite => Application.isMobilePlatform || forceLite;
        internal static bool forceLite;                     // (PcTest `orbit lite 1`: the phone settings on a PC)
        static float[] GridX => Lite ? LiteX : FullX;
        static float[] GridY => Lite ? LiteY : FullY;
        static float climb;
        static string lastOccluder = "-";
        static int OccluderMask => Layer.Ground | Layer.Obstacle | Layer.Field | (1 << Layer.DefaultLayer);
        const float YawEase = 0.07f, ZoomEase = 0.15f, BlendTime = 0.35f;
        const float StickYawSpeed = 180f, StickZoomSpeed = 0.9f;      // degrees / s, zoom units / s at full deflection
        const float DragYaw = 0.25f, DragZoom = 0.004f, WheelZoom = 0.12f;   // per 1080p pixel / per notch

        static float yaw, yawTarget, zoom = ZoomDefault, zoomTarget = ZoomDefault, weight;
        static bool applied;
        static Vector3 wrotePos, gamePos;
        static Quaternion wroteRot, gameRot;
        static float gameFov, wroteFov;
        static Vector2 lastMouse;
        static bool dragging;

        public static float Yaw => yaw;
        public static float Zoom => zoom;
        public static float Weight => weight;

        public static void SetMode(int mode)
        {
            mode = Mathf.Clamp(mode, 0, 2);
            if (mode == Mode)
                return;
            Mode = mode;
            if (mode == 0)
                ResetAngle();
            UnityEngine.Debug.Log("[PcPlatform] field camera: " + (mode == 0 ? "Original" : mode == 1 ? "Free" : "Free + wide lens"));
        }

        /// <summary>Back to the original angle and zoom (R3 / H, the option turned off).</summary>
        public static void ResetAngle()
        {
            yawTarget = Mathf.DeltaAngle(0f, yaw);
            yaw = yawTarget;
            yawTarget = 0f;
            zoomTarget = ZoomDefault;
        }

        /// <summary>PcTest's `orbit`: the angle and zoom at once (no easing).</summary>
        public static void SetNow(float yawDegrees, float zoom01)
        {
            boundsPitch = 0f; boundsDist = 1f; boundsYaw = 1f; climb = 0f;
            yaw = yawTarget = Mathf.DeltaAngle(0f, yawDegrees);
            zoom = zoomTarget = Mathf.Clamp01(zoom01);
            if (Allowed(out _) && Mode > 0)
                weight = 1f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            Application.onBeforeRender -= Tick;
            Application.onBeforeRender += Tick;
        }

        // ---- the game's state -------------------------------------------------------------------------------------------------------
        static FieldInfo eventCameraData;

        static bool EventCameraBusy(FieldCamera fc)
        {
            var ev = fc.EventCamera;
            if (ev == null)
                return false;
            if (eventCameraData == null)
                eventCameraData = typeof(EventCamera).GetField("cameraData", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            return eventCameraData != null && eventCameraData.GetValue(ev) != null;
        }

        enum Take { Free, Soft, Hard, None }

        /// <summary>Who places the field camera this frame. Free: the game's follow camera (ours to turn). Soft: the follow camera
        /// still, but a script moves it (_CAMERA_OFFSET ...), the Distortion World's upside-down view or a zone change - ease back to
        /// the game's pose. Hard: an event camera, a cut-scene camera, the room pan camera or a stopped camera - the game does not
        /// recompute the follow pose; blend over to theirs. None: no field camera / a battle.</summary>
        static Take State()
        {
            var fc = GameManager.fieldCamera;
            if (fc == null || !fc.isActiveAndEnabled)
                return Take.None;
            var cam = fc.GetCamera();
            if (cam == null || !cam.enabled || PlayerWork.isBattling)
                return Take.None;
            if (fc.IsUpdateStop || fc.GetPanCameraFlag() || (FieldAnimeCamera.instance != null && FieldAnimeCamera.instance.IsPlay())
                || EventCameraBusy(fc))
                return Take.Hard;
            if (fc.offset != Vector3.zero || fc.offsetAngle != Vector3.zero)
                return Take.Soft;
            float roll = Mathf.Abs(Mathf.DeltaAngle(0f, cam.transform.eulerAngles.z));
            if (roll > 1f)
                return Take.Soft;
            if (PlayerWork.transitionZoneID != ZoneID.UNKNOWN || FieldConnector.IsSetupOperationRunning)
                return Take.Soft;
            return Take.Free;
        }

        static bool Allowed(out bool hard)
        {
            var st = State();
            hard = st == Take.Hard;
            return st == Take.Free;
        }

        // ---- every frame, after LateUpdate --------------------------------------------------------------------------------------------
        static void Tick()
        {
            if (Mode == 0 && weight <= 0f && !applied)
                return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var fc = GameManager.fieldCamera;
            var cam = fc != null ? fc.GetCamera() : null;
            var st = cam != null ? State() : Take.None;
            if (st == Take.None)
            {
                applied = takeover = false;
                weight = 0f;
                return;
            }
            if (st == Take.Hard)
            {
                HandOver(cam, dt);
                return;
            }
            if (takeover)
            {
                // (the other camera let go before the blend ended: start again from the game's own pose)
                takeover = false;
                applied = false;
                weight = 0f;
            }
            // talks, signs and plain scripts keep the player's camera (no snap back for conversations); a script
            // moving the camera itself, the reversed view and zone changes ease back to the game's pose
            bool want = Mode > 0 && st == Take.Free;
            weight = Mathf.MoveTowards(weight, want ? 1f : 0f, dt / BlendTime);
            yaw = Mathf.LerpAngle(yaw, yawTarget, 1f - Mathf.Exp(-dt / YawEase));
            zoom = Mathf.Lerp(zoom, zoomTarget, 1f - Mathf.Exp(-dt / ZoomEase));
            if (weight <= 0f)
            {
                applied = false;
                return;
            }
            float w = weight * weight * (3f - 2f * weight);

            var t = cam.transform;
            gamePos = t.position;
            gameRot = t.rotation;
            float range = fc.TargetRange + fc.TargetRangeOffset.CurrentValue;
            Vector3 pivot = gamePos + gameRot * Vector3.forward * range;
            Vector3 e = gameRot.eulerAngles;

            // the free camera's own distance: closer than the original (near the player it can
            // turn more freely), a small zoom around it
            float factor = Mathf.Lerp(NearFactor, FarFactor, zoom);
            float pitchOff = Mathf.Lerp(NearPitch, FarPitch, zoom);
            float fov = cam.fieldOfView;
            gameFov = fov;
            float lens = 1f;
            float viewFov = fov;
            if (Mode == 2 && fov > 1f && fov < WideFov)
            {
                viewFov = Mathf.Lerp(fov, WideFov, w);
                lens = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) / Mathf.Tan(viewFov * 0.5f * Mathf.Deg2Rad);
                SetFov(cam, viewFov);
            }
            float dist = range * Mathf.Lerp(1f, factor, w) * lens;
            float yawOff = Mathf.DeltaAngle(0f, yaw) * w;
            float pitch = e.x + pitchOff * w;

            // keep the view inside the map (no black areas past the map's edges):
            // a grid of rays through the screen must all meet the map's geometry within the far clip. Where one does not, the
            // smallest change that clears it is found - first the camera tips down (more top-down), then it comes closer, then the
            // turn gives way toward the original direction - and the camera eases there (fast in, slow back out)
            float far = cam.farClipPlane, aspect = cam.aspect;
            float tPitch = 0f, tDist = 1f, tYaw = 1f;
            EnsureCoverage(cam);
            groundY = (fc.Target != null ? fc.Target.position.y : pivot.y - 0.5f) - 0.5f;
            bool search = !Lite || (Time.frameCount & 1) == 0;
            if (search)
                boundsMisses = Misses(pivot, pitch, e.y + yawOff, e.z, dist, viewFov, aspect, far);
            else
            {
                tPitch = lastT.x; tDist = lastT.y; tYaw = lastT.z;
            }
            if (search && boundsMisses > 0 && w > 0.01f && BoundsOn)
            {
                // candidates in order of preference: tip down, then closer (tipped down), then less turned; the first that clears
                // wins, else the one that misses least
                int best = boundsMisses;
                for (int c = 1; c <= 11 && best > 0; c++)
                {
                    float cp = 0f, cd = 1f, cy = 1f;
                    if (c <= 3) cp = c * BoundsPitchStep;                                                     // tip down 5 .. 15
                    else if (c <= 5) { cp = 3 * BoundsPitchStep; cd = 1f - (c - 3) * BoundsDistStep; }      // closer x0.85, x0.7
                    else if (c <= 9) { cp = 3 * BoundsPitchStep; cd = 0.7f; cy = 1f - (c - 5) * 0.25f; }   // the turn gives way
                    else { cp = 4 * BoundsPitchStep; cd = 0.7f - (c - 9) * BoundsDistStep; cy = 0f; }      // the original's own void
                    int m = Misses(pivot, Mathf.Min(pitch + cp, BoundsPitchMax), e.y + yawOff * cy, e.z, dist * cd, viewFov, aspect, far);
                    if (m < best)
                    {
                        best = m;
                        tPitch = cp;
                        tDist = cd;
                        tYaw = cy;
                    }
                }
            }
            lastT = new Vector3(tPitch, tDist, tYaw);
            boundsPitch = Ease(boundsPitch, tPitch, tPitch > boundsPitch);
            boundsDist = Ease(boundsDist, tDist, tDist < boundsDist);
            boundsYaw = Ease(boundsYaw, tYaw, tYaw < boundsYaw);
            pitch = Mathf.Min(pitch + boundsPitch * w, BoundsPitchMax);
            dist *= Mathf.Lerp(1f, boundsDist, w);
            float yawW = e.y + yawOff * Mathf.Lerp(1f, boundsYaw, w);

            // something between the player and the camera (a building, a tree wall, a cliff - the maps were framed so that nothing
            // stands south of the player in view): the camera climbs over it, up to ClimbMax, and comes back down when clear
            float need = 0f;
            var target = fc.Target;
            if (target != null && Mathf.Abs(yawOff) > 1f && ClimbOn)
            {
                Vector3 head = target.position + Vector3.up * HeadHeight;
                for (float lift = 0f; ; lift += LiftStep)
                {
                    float p = Mathf.Min(pitch + lift, ClimbMax);
                    var cand = pivot - Quaternion.Euler(p, yawW, e.z) * Vector3.forward * dist;
                    bool hit = Physics.Linecast(head, cand, out RaycastHit h, OccluderMask, QueryTriggerInteraction.Ignore);
                    if (lift == 0f)
                        lastOccluder = hit ? h.collider.name + " (layer " + LayerMask.LayerToName(h.collider.gameObject.layer) + ")" : "-";
                    need = lift;
                    if (!hit || p >= ClimbMax)
                        break;
                }
            }
            climb = Mathf.MoveTowards(climb, need, (need > climb ? LiftUpSpeed : LiftDownSpeed) * dt);
            pitch = Mathf.Max(pitch, Mathf.Min(pitch + climb * w, ClimbMax));
            var rot = Quaternion.Euler(pitch, yawW, e.z);
            var pos = pivot - rot * Vector3.forward * dist;
            t.SetPositionAndRotation(pos, rot);
            wrotePos = t.position;
            wroteRot = t.rotation;
            wroteFov = cam.fieldOfView;
            applied = true;
        }

        // ---- another camera takes over (event / cut-scene / pan / stopped): a smooth blend from the picture on screen to theirs ----
        static bool takeover;
        static float takeT;
        static Vector3 fromPos, theirPos;
        static Quaternion fromRot, theirRot;
        static float fromFov, theirFov;
        const float HandOverTime = 0.6f;

        static void HandOver(Camera cam, float dt)
        {
            var t = cam.transform;
            if (!applied && !takeover)
                return;                                  // (the original was on screen already: nothing to blend)
            bool moved = t.position != wrotePos || t.rotation != wroteRot;
            if (!takeover)
            {
                takeover = true;
                takeT = 0f;
                fromPos = wrotePos;
                fromRot = wroteRot;
                fromFov = wroteFov;
                // theirs: what the other camera wrote this frame, else (a stopped camera) the game's last own pose
                theirPos = moved ? t.position : gamePos;
                theirRot = moved ? t.rotation : gameRot;
                theirFov = cam.fieldOfView != wroteFov ? cam.fieldOfView : gameFov;
            }
            else if (moved)
            {
                theirPos = t.position;
                theirRot = t.rotation;
                if (cam.fieldOfView != wroteFov)
                    theirFov = cam.fieldOfView;
            }
            takeT += dt;
            float k = Mathf.Clamp01(takeT / HandOverTime);
            k = k * k * (3f - 2f * k);
            t.SetPositionAndRotation(Vector3.Lerp(fromPos, theirPos, k), Quaternion.Slerp(fromRot, theirRot, k));
            SetFov(cam, Mathf.Lerp(fromFov, theirFov, k));
            wrotePos = t.position;
            wroteRot = t.rotation;
            wroteFov = cam.fieldOfView;
            if (k >= 1f)
            {
                takeover = false;
                applied = false;
                weight = 0f;
            }
            else
                applied = true;
        }

        /// <summary>PcTest `orbit bounds 0|1` / `orbit climb 0|1`: the bounds limiter and the climb-over on / off (comparison shots).</summary>
        public static bool BoundsOn = true, ClimbOn = true;

        static float Ease(float cur, float target, bool fast)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            return Mathf.Lerp(cur, target, 1f - Mathf.Exp(-dt / (fast ? BoundsIn : BoundsOut)));
        }

        // how many of the screen's grid rays, from the camera at this pose, meet no map geometry within the far clip
        static int Misses(Vector3 pivot, float pitch, float yawDeg, float roll, float dist, float vfov, float aspect, float far)
        {
            var rot = Quaternion.Euler(pitch, yawDeg, roll);
            Vector3 pos = pivot - rot * Vector3.forward * dist;
            float ty = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad), tx = ty * aspect;
            int n = 0;
            foreach (float gy in GridY)
                foreach (float gx in GridX)
                    if (!OnMap(pos, rot * new Vector3(gx * tx, gy * ty, 1f).normalized, far, out _))
                        n++;
            return n;
        }

        // a ray from the camera shows the map: it meets a collider of the map (ground, walls, scenery) within the far clip, or it
        // comes down onto the ground's level at a point some map model covers (the coverage grid: decorative ground such as forest
        // floor has no collider). Else it shows the void past the area's edge.
        static bool OnMap(Vector3 pos, Vector3 d, float far, out string what)
        {
            // march the ray through the coverage grid: it shows the map where it passes inside a cell's models (between their lowest
            // and highest point); below every model of the area it has gone past the map into the void. (Colliders are not asked:
            // the maps' invisible wall boxes reach past the drawn edges, and decorative ground has none.)
            if (cov == null)
            {
                what = "no grid";
                return true;
            }
            float Step = Lite ? 1f : 0.5f;
            float prevY = float.NaN;
            for (float t = Step; t <= far; t += Step)
            {
                Vector3 p = pos + d * t;
                // the heights the ray passed since the last sample (a steep ray steps over a thin band - flat ground's is 0.3 deep)
                float lowY = float.IsNaN(prevY) ? p.y : Mathf.Min(prevY, p.y), highY = float.IsNaN(prevY) ? p.y : Mathf.Max(prevY, p.y);
                bool first = float.IsNaN(prevY);
                prevY = p.y;
                if (highY < covMinY - 1f)       // (the step that went below is still tested against its cell first)
                {
                    what = "VOID " + p.x.ToString("F0") + "," + p.z.ToString("F0") + " t " + t.ToString("F0");
                    return false;
                }
                int i = Mathf.FloorToInt((p.x - covX0) / Cell), j = Mathf.FloorToInt((p.z - covZ0) / Cell);
                if (i < 0 || j < 0 || i >= covW || j >= covH)
                    continue;
                int k = j * covW + i;
                if (!first)
                {
                    // only the part of the step inside this cell (seen from above): a height from the previous cell does not count
                    float t0 = t - Step, t1 = t;
                    Clip(pos.x, d.x, covX0 + i * Cell, ref t0, ref t1);
                    Clip(pos.z, d.z, covZ0 + j * Cell, ref t0, ref t1);
                    if (t0 > t1) t0 = t1;
                    float y0 = pos.y + d.y * t0, y1 = pos.y + d.y * t1;
                    lowY = Mathf.Min(y0, y1);
                    highY = Mathf.Max(y0, y1);
                }
                if (Inner(i, j) && lowY <= covTop[k] - 0.2f && highY >= covBottom[k] - 0.5f)
                {
                    what = "map " + p.x.ToString("F0") + "," + p.y.ToString("F0") + "," + p.z.ToString("F0") + " t " + t.ToString("F0");
                    return true;
                }
            }
            what = "far";
            return false;
        }

        // narrows [t0, t1] to where o + v t lies in [lo, lo + Cell] (one axis of a cell)
        static void Clip(float o, float v, float lo, ref float t0, ref float t1)
        {
            if (Mathf.Abs(v) < 1e-6f)
                return;                         // (parallel: the sample is in the cell, so the whole step is)
            float a = (lo - o) / v, b = (lo + Cell - o) / v;
            if (a > b) { float x = a; a = b; b = x; }
            t0 = Mathf.Max(t0, a);
            t1 = Mathf.Min(t1, b);
        }

        // ---- the coverage grid: where the area's models stand (their XZ bounds, 1-unit cells), built when the area changes --------
        const float Cell = 1f;
        static bool[] cov;
        static float[] covTop, covBottom;
        static float covMinY;
        static int covW, covH, covZone = int.MinValue, covCount;
        static float covX0, covZ0, covBuiltAt, groundY;
        static bool covSecond;

        // a covered cell with covered cells all round it (Erode cells): a model's bounds reach a little past what it draws, so the
        // edge cells of the coverage do not count as map
        const int Erode = 2;
        static bool Inner(int i, int j)
        {
            for (int dj = -Erode; dj <= Erode; dj += Erode)
                for (int di = -Erode; di <= Erode; di += Erode)
                {
                    int a = i + di, b = j + dj;
                    if (a < 0 || b < 0 || a >= covW || b >= covH || !cov[b * covW + a])
                        return false;
                }
            return true;
        }

        static bool Covered(float x, float z)
        {
            if (cov == null)
                return true;                             // (no grid: trust the colliders alone)
            int i = Mathf.FloorToInt((x - covX0) / Cell), j = Mathf.FloorToInt((z - covZ0) / Cell);
            return i >= 0 && j >= 0 && i < covW && j < covH && cov[j * covW + i];
        }

        static void EnsureCoverage(Camera cam)
        {
            int zone;
            try { zone = (int)GameManager.mapInfo[(int)PlayerWork.zoneID].AreaID; }     // (one grid per loaded area: the outdoor
            catch (System.Exception) { zone = -1 - (int)PlayerWork.zoneID; }            // routes and towns share one)
            bool due = zone != covZone || (!covSecond && Time.unscaledTime - covBuiltAt > 3f);
            if (!due)
                return;
            if (zone != covZone)
                covSecond = false;
            else
                covSecond = true;                        // (a second pass 3 s later: models placed after the zone change)
            covZone = zone;
            covBuiltAt = Time.unscaledTime;
            int skip = Layer.Character | Layer.UI | (1 << Layer.UIModelLayer);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var rs = UnityEngine.Object.FindObjectsByType<MeshRenderer>();
            var list = new System.Collections.Generic.List<Bounds>(rs.Length);
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            var camT = cam.transform;
            foreach (var r in rs)
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || ((1 << r.gameObject.layer) & skip) != 0 || r.transform.IsChildOf(camT))
                    continue;
                var b = r.bounds;
                if (b.size.x > 3000f || b.size.z > 3000f || b.size.x <= 0f && b.size.z <= 0f)
                    continue;
                list.Add(b);
                x0 = Mathf.Min(x0, b.min.x); z0 = Mathf.Min(z0, b.min.z);
                x1 = Mathf.Max(x1, b.max.x); z1 = Mathf.Max(z1, b.max.z);
            }
            if (list.Count == 0)
            {
                cov = null;
                return;
            }
            covX0 = x0; covZ0 = z0;
            covW = Mathf.Clamp(Mathf.CeilToInt((x1 - x0) / Cell) + 1, 1, 8192);
            covH = Mathf.Clamp(Mathf.CeilToInt((z1 - z0) / Cell) + 1, 1, 8192);
            cov = new bool[covW * covH];
            covTop = new float[covW * covH];
            covBottom = new float[covW * covH];
            covMinY = float.MaxValue;
            foreach (var b in list)
            {
                covMinY = Mathf.Min(covMinY, b.min.y);
                // (cells whose middle lies inside the model's bounds: the drawn edge is not widened by a cell)
                int i0 = Mathf.Clamp(Mathf.CeilToInt((b.min.x - x0) / Cell - 0.5f), 0, covW - 1), i1 = Mathf.Clamp(Mathf.FloorToInt((b.max.x - x0) / Cell - 0.5f), 0, covW - 1);
                int j0 = Mathf.Clamp(Mathf.CeilToInt((b.min.z - z0) / Cell - 0.5f), 0, covH - 1), j1 = Mathf.Clamp(Mathf.FloorToInt((b.max.z - z0) / Cell - 0.5f), 0, covH - 1);
                if (i1 < i0 || j1 < j0)
                    continue;
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int k = j * covW + i;
                        if (!cov[k])
                        {
                            cov[k] = true;
                            covTop[k] = b.max.y;
                            covBottom[k] = b.min.y;
                        }
                        else
                        {
                            covTop[k] = Mathf.Max(covTop[k], b.max.y);
                            covBottom[k] = Mathf.Min(covBottom[k], b.min.y);
                        }
                    }
            }
            covCount = list.Count;
            list.Sort((p, q) => (q.size.x * q.size.z).CompareTo(p.size.x * p.size.z));
            var big = new System.Text.StringBuilder();
            for (int n = 0; n < Mathf.Min(6, list.Count); n++)
                big.Append(" [" + list[n].center.ToString("F0") + " size " + list[n].size.ToString("F0") + "]");
            UnityEngine.Debug.Log("[PcPlatform] field camera: map coverage (zone " + PlayerWork.zoneID + ", " + sw.ElapsedMilliseconds + " ms): " + list.Count + " models, "
                + covW + " x " + covH + " cells from (" + x0.ToString("F0") + ", " + z0.ToString("F0") + "), lowest " + covMinY.ToString("F1") + "; largest:" + big);
        }

        /// <summary>PcTest `orbit probe`: every grid ray of the camera as it is now - what it meets (layer, collider, distance).</summary>
        public static string Probe()
        {
            var cam = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : null;
            if (cam == null)
                return "no field camera";
            var sb = new System.Text.StringBuilder();
            var rot = cam.transform.rotation;
            float ty = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tx = ty * cam.aspect;
            foreach (float gy in GridY)
            {
                sb.Append("\n  row " + gy.ToString("F2") + ":");
                foreach (float gx in GridX)
                {
                    Vector3 d = rot * new Vector3(gx * tx, gy * ty, 1f).normalized;
                    OnMap(cam.transform.position, d, cam.farClipPlane, out string what);
                    sb.Append(" [" + what + "]");
                }
            }
            return sb.ToString();
        }

        // click-to-walk (PcMouseUi.Apply, inside PcHid.Sample) casts the pointer through Camera.main and steers relative to it: it
        // must see the picture on screen (the last pose written here), not a pose the game may already have recomputed this frame
        static bool pointerSwapped;
        static Vector3 pointerPos;
        static Quaternion pointerRot;

        internal static void PointerBegin()
        {
            pointerSwapped = false;
            if (!applied || Mode == 0)
                return;
            var fc = GameManager.fieldCamera;
            var cam = fc != null ? fc.GetCamera() : null;
            if (cam == null)
                return;
            var t = cam.transform;
            if (t.position == wrotePos && t.rotation == wroteRot)
                return;
            pointerPos = t.position;
            pointerRot = t.rotation;
            t.SetPositionAndRotation(wrotePos, wroteRot);
            pointerSwapped = true;
        }

        internal static void PointerEnd()
        {
            if (!pointerSwapped)
                return;
            pointerSwapped = false;
            var fc = GameManager.fieldCamera;
            var cam = fc != null ? fc.GetCamera() : null;
            if (cam != null)
                cam.transform.SetPositionAndRotation(pointerPos, pointerRot);
        }

        // the field camera and the layer cameras under it (the compositor copies the FOV in its own update, before this)
        static void SetFov(Camera cam, float fov)
        {
            foreach (var c in cam.GetComponentsInChildren<Camera>())
                c.fieldOfView = fov;
        }

        // ---- input (PcHid.Sample, after the mouse) ------------------------------------------------------------------------------------
        /// <summary>The frame's pad / keyboard / mouse input: in free field control with the option on, the right stick, R3, the
        /// middle mouse button and the wheel go to the camera, and the left stick / d-pad turn with it.</summary>
        internal static void Filter(ref NpadButton b, ref int lx, ref int ly, ref int rx, ref int ry)
        {
            if (Mode == 0)
                return;
            if (!PcMouseUi.FieldControl || !Allowed(out _))
            {
                dragging = false;
                return;
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // the right stick: turn / zoom; it no longer moves the player (easy input) while the camera is free
            float sx = rx / 32767f, sy = ry / 32767f;
            if (Mathf.Abs(sx) > 0.2f)
                yawTarget += sx * StickYawSpeed * dt;
            if (Mathf.Abs(sy) > 0.2f)
                zoomTarget = Mathf.Clamp01(zoomTarget - sy * StickZoomSpeed * dt);
            rx = ry = 0;
            if ((b & NpadButton.StickR) != 0)
            {
                ResetAngle();
                b &= ~NpadButton.StickR;
            }
            // the mouse: the middle button dragged turns (x) and zooms (y); the wheel zooms (it does nothing else in the field)
            if (!PcInput.Scripted)
            {
                Vector2 m = Input.mousePosition;
                float px = 1080f / Mathf.Max(Screen.height, 1);
                if (PcMouseButtons.Held(2))
                {
                    if (dragging)
                    {
                        Vector2 d = (m - lastMouse) * px;
                        yawTarget += d.x * DragYaw;
                        zoomTarget = Mathf.Clamp01(zoomTarget - d.y * DragZoom);
                    }
                    dragging = true;
                }
                else
                    dragging = false;
                lastMouse = m;
                float wheel = Input.mouseScrollDelta.y;
                if (wheel != 0f)
                    zoomTarget = Mathf.Clamp01(zoomTarget - wheel * WheelZoom);
            }
            if (weight <= 0f)
                return;
            // the left stick (pad, keys, click-to-walk's steering - all relative to the camera on screen) into the game's frame; the
            // turn on screen is the one Tick rendered, after the bounds limiter gave part of it back
            float sw = Smooth(weight);
            float y = Mathf.DeltaAngle(0f, yaw) * sw * Mathf.Lerp(1f, boundsYaw, sw);
            if (Mathf.Abs(y) < 0.5f)
                return;
            if (lx != 0 || ly != 0)
            {
                Turn(lx / 32767f, ly / 32767f, y, out float gx, out float gy);
                // (keep the stick's own length: a full push stays full in the new direction)
                float len = Mathf.Sqrt(lx * (float)lx + ly * (float)ly), glen = Mathf.Sqrt(gx * gx + gy * gy);
                if (glen > 1e-5f)
                {
                    lx = Mathf.RoundToInt(gx / glen * len);
                    ly = Mathf.RoundToInt(gy / glen * len);
                }
            }
            // the d-pad: the nearest quarter turn (grid steps stay on the grid)
            const NpadButton Dirs = NpadButton.Up | NpadButton.Down | NpadButton.Left | NpadButton.Right;
            if ((b & Dirs) != 0)
            {
                float q = Mathf.Round(y / 90f) * 90f;
                if (Mathf.Abs(q) > 1f)
                {
                    float dx = ((b & NpadButton.Right) != 0 ? 1f : 0f) - ((b & NpadButton.Left) != 0 ? 1f : 0f);
                    float dy = ((b & NpadButton.Up) != 0 ? 1f : 0f) - ((b & NpadButton.Down) != 0 ? 1f : 0f);
                    Turn(dx, dy, q, out float gx, out float gy);
                    b &= ~Dirs;
                    if (gx > 0.5f) b |= NpadButton.Right;
                    if (gx < -0.5f) b |= NpadButton.Left;
                    if (gy > 0.5f) b |= NpadButton.Up;
                    if (gy < -0.5f) b |= NpadButton.Down;
                }
            }
        }

        /// <summary>Touch (PcTouchControls): two fingers may drive the camera now - Free on, free field control, and the game not
        /// holding the camera (the pad's and mouse's gate in Filter).</summary>
        public static bool TouchCamera => Mode > 0 && PcMouseUi.FieldControl && Allowed(out _);

        const float TouchYaw = 0.3f, TouchZoom = 1.2f;     // degrees per 1080p pixel of the fingers' middle; zoom per ln(spread)

        /// <summary>A two-finger sample: the middle moved dx (1080p pixels) sideways, the fingers' spread changed by `spread` x.</summary>
        internal static void TouchGesture(float dx, float spread)
        {
            if (!TouchCamera)
                return;
            yawTarget += dx * TouchYaw;
            if (spread > 0f)
                zoomTarget = Mathf.Clamp01(zoomTarget - Mathf.Log(spread) * TouchZoom);
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);

        // a stick direction meant relative to the camera turned by `yawDeg` -> the same world direction relative to the game's own
        // camera (yaw 180: stick right = world -x, up = world -z)
        static void Turn(float sx, float sy, float yawDeg, out float gx, out float gy)
        {
            Vector3 right0 = new Vector3(-1f, 0f, 0f), up0 = new Vector3(0f, 0f, -1f);
            var q = Quaternion.Euler(0f, yawDeg, 0f);
            Vector3 d = sx * (q * right0) + sy * (q * up0);
            gx = Vector3.Dot(d, right0);
            gy = Vector3.Dot(d, up0);
        }

        /// <summary>PcTest `where`-style line.</summary>
        public static string Describe()
        {
            var cam = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : null;
            return "mode " + Mode + " yaw " + yaw.ToString("F1") + " zoom " + zoom.ToString("F2") + " weight " + weight.ToString("F2")
                + (cam != null ? " cam " + cam.transform.position.ToString("F1") + " euler " + cam.transform.eulerAngles.ToString("F1")
                + " fov " + cam.fieldOfView.ToString("F1") + " climb " + climb.ToString("F0") + " occluder " + lastOccluder
                + " bounds misses " + boundsMisses + " pitch+" + boundsPitch.ToString("F1") + " dist x" + boundsDist.ToString("F2") + " yaw x" + boundsYaw.ToString("F2") : " (no field camera)");
        }
    }
}
#endif
