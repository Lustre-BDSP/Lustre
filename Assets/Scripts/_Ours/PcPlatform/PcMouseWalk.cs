#if !SWITCH
// PC platform layer: click-to-walk in the field. NOT shipped code (the Switch game has no pointer in the field).
//
// In free field control a left click on the ground walks the player there: the click is cast from the field camera onto the
// ground at the player's height, the grid cell it hits is the goal, and the game's own route search (FieldObjectRoute, A* over
// the zone's attribute matrix - as the test walker PcTest.goto) gives the way; the player is steered along it with the left
// stick, camera-relative as a pad would. Holding the button (or a finger) walks the player on toward the point under the
// pointer for as long as it is held - straight at it while nothing is in the way, else along the route search - and letting
// go stops the player (Steer below). A click on the cell right in front of the
// player presses A instead (talk, examine). A click on a person or an object picks its cell by its drawn shape (a tall one
// covers the ground behind it). A cell that cannot be entered (a person, an object, a sign, water) is walked up to - the nearest
// enterable neighbour, or (the middle of a pond) the first reachable cell on the line back to the player - then the player turns
// to it and presses A: talk, read, and the game's own prompts (Surf at water, Cut, Rock Smash, Strength). Surfing, the route
// search runs on water, and a click on land steers onto it from the nearest water. The walk ends at the goal, when anything takes control (an event, a menu, a
// battle), when the keyboard or a pad moves the player, or when the player is stuck. The right button is B (run) in the field.
// Not over the Pokétch: there the left button is its touch screen (PcMouseTouch).
using nn.hid;
using System.Linq;
using UnityEngine;

namespace PcPlatform
{
    public static class PcMouseWalk
    {
        static Vector3[] route;
        static int next;
        static float stuck, retarget;
        static Vector3 lastPos;
        static Vector2Int goal;
        static Vector2Int faceCell;     // after the walk, turn to this cell (a clicked NPC / sign); x = int.MinValue: none
        static float aPulse;            // the end of an A press (talk / examine): 0.08 s, in time as a pad's quick press
        enum Finish { None, A, StepIn }
        static Finish finish;           // what follows facing the clicked cell: A (talk, read, Surf / Cut / Strength prompts), or
                                        // while surfing a step onto the land
        static int finishDelay;         // samples until then (the turn plays first)
        static bool following;          // the left button held since a press in the field
        // Holding: after SteerAfter seconds the press steers the player at the point under the pointer every sample, until it
        // is let go (then the player stops). A press on a person / sign / water held still keeps its walk up + A after release;
        // it steers once the pointer moves SteerMovePx (1080p pixels) away.
        const float SteerAfter = 0.25f, SteerMovePx = 40f;
        static bool steering;
        static float pressTime;
        static Vector2 pressPoint;

        public static bool Walking => route != null;

        static FieldPlayerEntity Player => EntityManager.activeFieldPlayer;

        static Vector2Int Grid(Vector3 p) { return new Vector2Int((int)(0.5f - p.x), (int)(p.z + 0.5f)); }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>Control left the field with the button / finger still down: the walk and any pending A stop, the hold stays
        /// (steering goes on at once when the field is back, while it is still held).</summary>
        internal static void Pause()
        {
            if (!following)
            {
                Cancel();
                return;
            }
            bool wasSteering = steering, wasPaused = paused;
            Cancel();
            following = true;
            steering = wasSteering;
            if (!wasPaused && PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] click-to-walk: held through a change of control (paused)");
            paused = true;
        }

        static bool paused;

        internal static void Cancel()
        {
            paused = false;
            route = null;
            following = false;
            steering = false;
            faceCell = new Vector2Int(int.MinValue, 0);
            finish = Finish.None;
            finishDelay = 0;
            // (the rest of an A press: its first frame may already have opened the dialogue - this runs while it is up - and the
            // remaining frames, kept until the field came back, opened it again after it was closed)
            aPulse = 0f;
            failedCell = new Vector2Int(int.MinValue, 0);
            turnUntil = 0f;     // (a pending turn or step onto land: not added to the stick once walking is given up)
        }

        // per pad sample in free field control (PcMouseUi.Apply); lx / ly hold the keyboard / pad stick so far
        internal static void Apply(ref NpadButton buttons, ref int lx, ref int ly, Vector2 pointer, bool leftPressed, bool leftHeld)
        {
            var p = Player;
            if (p == null)
            {
                Cancel();
                return;
            }
            if (Time.unscaledTime < aPulse)
            {
                buttons |= NpadButton.A;
            }
            // the keyboard / a pad moves the player: the walk gives way
            if (lx != 0 || ly != 0 || (buttons & (NpadButton.Up | NpadButton.Down | NpadButton.Left | NpadButton.Right)) != 0)
            {
                if (Walking)
                    UnityEngine.Debug.Log("[PcPlatform] click-to-walk: the keyboard / a pad took over at " + Grid(p.worldPosition));
                Cancel();
                return;
            }
            bool overPoketch = global::Dpr.UI.PoketchWindow.Instance != null && global::Dpr.UI.PoketchWindow.Instance.PcContainsScreenPoint(pointer);
            if (leftPressed && PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] click-to-walk: press at " + pointer + (overPoketch ? " (over the Pokétch " + global::Dpr.UI.PoketchWindow.Instance.PcScreenRect() + ")" : ""));
            if (!leftHeld)
            {
                if (steering)
                {
                    // let go after steering: the player stops where it is
                    if (PcInput.Scripted)
                        UnityEngine.Debug.Log("[PcPlatform] click-to-walk: let go at " + Grid(p.worldPosition) + ", stopped");
                    Cancel();
                }
                following = false;
            }
            if (paused)
            {
                paused = false;
                if (following && PcInput.Scripted)
                    UnityEngine.Debug.Log("[PcPlatform] click-to-walk: the field is back, still held - going on at " + Grid(p.worldPosition));
            }
            if (leftPressed && !overPoketch)
            {
                following = true;
                steering = false;
                pressTime = Time.unscaledTime;
                pressPoint = pointer;
                Target(p, pointer, true);
            }
            else if (following && !overPoketch)
            {
                // held since a press in the field: steer at the pointer
                // (an interaction waiting: a walk up to a person / sign / water, or its turn + A)
                bool interaction = faceCell.x != int.MinValue || finish != Finish.None;
                if (!steering && Time.unscaledTime - pressTime >= SteerAfter && (!interaction
                    || (pointer - pressPoint).magnitude > SteerMovePx * Mathf.Max(Screen.height, 1) / 1080f))
                {
                    steering = true;
                    route = null;
                    faceCell = new Vector2Int(int.MinValue, 0);
                    finish = Finish.None;
                    if (PcInput.Scripted)
                        UnityEngine.Debug.Log("[PcPlatform] click-to-walk: held, steering at the pointer from " + Grid(p.worldPosition));
                }
                if (steering)
                {
                    SteerHeld(p, pointer, ref lx, ref ly);
                    if ((lx != 0 || ly != 0) && PcTouchControls.RunOn)
                        buttons |= NpadButton.B;
                    return;
                }
            }
            if (Walking)
            {
                Step(p, ref lx, ref ly);
                // the touch controls' Run (the minimal field's drop-down): B held while walking
                if (Walking && PcTouchControls.RunOn)
                    buttons |= NpadButton.B;
            }
            else if (finish != Finish.None)
                Finishing(p);
        }

        static void Target(FieldPlayerEntity p, Vector2 pointer, bool click)
        {
            retarget = 0.3f;
            // a click on a person or an object (its drawn shape - a tall one reaches above the cells behind it) picks its cell
            var picked = click ? PickObject(p, pointer) : null;
            Vector2Int cell;
            bool obstacle = false;
            if (picked != null)
                cell = picked.gridPosition;
            else if (!GroundCell(p, pointer, out cell, out obstacle))
                return;
            Vector3 pos = p.worldPosition;
            Vector2Int here = Grid(pos);
            Vector2Int front = Grid(pos + Flat(p.transform.forward).normalized);
            bool swim = PlayerWork.IsFormSwim();
            if (click && cell == front && !swim)
            {
                // the cell in front: talk / examine
                Cancel();
                aPulse = Time.unscaledTime + 0.08f;
                Log(here, cell, "the cell in front: A");
                return;
            }
            if (cell == here || (!click && cell == goal && Walking))
                return;
            // The player moves against physics colliders, the route search reads the attribute matrix: a cell with an obstacle
            // collider (a mailbox, a wall) or a person is walked up to, never into - except a door (a click on it walks in).
            bool door = picked == null && Door(ref cell, obstacle);
            bool enterable = picked == null && (door || (!obstacle && !Blocked(cell, pos.y)));
            if (enterable && Plan(pos, cell))
            {
                goal = cell;
                faceCell = new Vector2Int(int.MinValue, 0);
                finish = Finish.None;
                if (click)
                    Log(here, cell, (door ? "a door, " : "") + "route of " + route.Length);
                return;
            }
            if (!click)
                return;
            // not enterable (an NPC, a sign, water ...): the nearest neighbour with a route, then turn to the cell
            Vector2Int best = here;
            float bestLen = float.MaxValue;
            Vector3[] bestRoute = null;
            foreach (var d in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
            {
                Vector2Int n = cell + d;
                if (n == here)
                {
                    best = n;
                    bestRoute = new Vector3[0];
                    break;
                }
                if (!Blocked(n, pos.y) && Plan(pos, n) && route.Length < bestLen)
                {
                    bestLen = route.Length;
                    best = n;
                    bestRoute = route;
                }
            }
            Vector2Int face = cell;
            if (bestRoute == null)
                bestRoute = AlongLine(pos, here, cell, out best, out face);
            if (bestRoute == null)
            {
                // (a held button keeps following: the pointer may move on to where there is a way)
                bool keep = following;
                Cancel();
                following = keep;
                Log(here, cell, "no way there");
                return;
            }
            Log(here, cell, (picked != null ? picked.name : obstacle ? "an obstacle" : "not enterable") + ": to " + best + ", route of "
                + bestRoute.Length + ", then face " + face + (swim ? " and step onto it" : " and press A"));
            route = bestRoute.Length > 0 ? bestRoute : null;
            next = 0;
            goal = best;
            faceCell = face;
            finishKind = swim ? Finish.StepIn : Finish.A;
            if (route == null)
                Arrive(p);
        }

        static Finish finishKind;

        // the clicked cell can be neither entered nor reached beside it (the middle of a pond): the cells on the straight line from
        // it back to the player, the first that can be reached - the shore - and the cell after it toward the click, to face
        static Vector3[] AlongLine(Vector3 pos, Vector2Int here, Vector2Int to, out Vector2Int stand, out Vector2Int face)
        {
            stand = here;
            face = to;
            Vector2Int d = here - to;
            int steps = Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y));
            if (steps < 2 || steps > 48)
                return null;
            for (int i = 1; i <= steps; i++)
            {
                var c = new Vector2Int(to.x + Mathf.RoundToInt(d.x * (float)i / steps), to.y + Mathf.RoundToInt(d.y * (float)i / steps));
                // face along the main axis toward the click
                Vector2Int toward = to - c;
                Vector2Int f = c + (Mathf.Abs(toward.x) >= Mathf.Abs(toward.y) ? new Vector2Int(System.Math.Sign(toward.x), 0) : new Vector2Int(0, System.Math.Sign(toward.y)));
                if (c == here)
                {
                    stand = c;
                    face = f;
                    return new Vector3[0];
                }
                if (!Blocked(c, pos.y) && Plan(pos, c))
                {
                    stand = c;
                    face = f;
                    return route;
                }
            }
            return null;
        }

        // at the cell beside the clicked one: turn to it, then (once the player faces it and stands still) A or a step onto it
        static Vector2Int finishCell;
        static void Arrive(FieldPlayerEntity p)
        {
            if (faceCell.x == int.MinValue)
                return;
            finishCell = faceCell;
            Face(p, faceCell);
            finish = finishKind;
            finishDelay = 0;
        }

        // (in seconds, not samples: a test run's frames are 2 ms, a phone's 16 ms)
        static float finishStart, stillSince, timeoutStart;
        static Vector2Int failedCell = new Vector2Int(int.MinValue, 0);     // (SteerHeld: the cell the last search found no way to)
        static void Finishing(FieldPlayerEntity p)
        {
            float now = Time.unscaledTime;
            if (finishDelay == 0)
            {
                finishStart = stillSince = timeoutStart = now;
                finishDelay = 1;
            }
            if (following)
                timeoutStart = now;     // (the 1.5 s to give up count from the let-go: time held is not the turn failing)
            Vector3 d = AxisToward(Grid(p.worldPosition), finishCell);
            bool facing = d.sqrMagnitude < 1e-4f || Facing(p, d);
            bool still = Flat(p.worldPosition - lastPos).sqrMagnitude < 1e-6f;
            lastPos = p.worldPosition;
            // (a held button / finger follows the pointer: no A until it lets go)
            if (!facing || !still || Turning || following)
                stillSince = now;
            // facing it and standing still for a moment (the turn has played): A, or the step onto the land
            if (now - stillSince >= 0.2f)
            {
                if (PcInput.Scripted)
                    UnityEngine.Debug.Log("[PcPlatform] click-to-walk: " + finish + " at " + Grid(p.worldPosition) + " facing " + p.GetDir() + " (forward "
                        + Flat(p.transform.forward).normalized + ") toward " + finishCell + " after " + (now - finishStart).ToString("0.00") + " s");
                if (finish == Finish.A)
                    aPulse = Time.unscaledTime + 0.08f;
                else
                {
                    turnDir = d;
                    turnUntil = now + 0.3f;   // steer onto the land
                }
                finish = Finish.None;
                return;
            }
            if (!facing && !Turning && now - finishStart > 0.3f * finishDelay)
            {
                finishDelay++;
                Face(p, finishCell);     // the turn did not take: again
            }
            if (now - timeoutStart > 1.5f && !following)
            {
                UnityEngine.Debug.Log("[PcPlatform] click-to-walk: could not turn to " + finishCell + ", no A");
                finish = Finish.None;
            }
        }

        // Steering while held: the point under the pointer (the ground, an obstacle's face, else the player's height) - straight
        // at it while the way is clear, else along the route search to its cell (re-planned every 0.3 s as the point moves; a
        // stretch with no route steers straight anyway and slides along what is in the way, as the stick does); near it the
        // player stands.
        static void SteerHeld(FieldPlayerEntity p, Vector2 pointer, ref int lx, ref int ly)
        {
            Vector3 pos = p.worldPosition;
            if (!GroundPoint(p, pointer, out Vector3 point))
                return;
            Vector3 d = Flat(point - pos);
            float dist = d.magnitude;
            if (dist < 0.35f)
            {
                route = null;
                return;
            }
            Vector3 dir = d / dist;
            // the way ahead (up to 1.2 m) clear of obstacle colliders at the player's height
            bool clear = !Physics.SphereCast(pos + Vector3.up * 0.5f, 0.25f, dir, out _, Mathf.Min(dist, 1.2f), Layer.Obstacle,
                QueryTriggerInteraction.Ignore);
            if (clear)
            {
                route = null;
                Steer(dir, ref lx, ref ly);
                return;
            }
            retarget -= Time.unscaledDeltaTime;
            Vector2Int cell = Grid(point);
            // (a search that found no way to this cell waits for the interval too, as a found route does)
            if ((route == null && cell != failedCell) || retarget <= 0f)
            {
                retarget = 0.3f;
                if (cell == Grid(pos) || Blocked(cell, pos.y) || !Plan(pos, cell))
                {
                    route = null;
                    failedCell = cell;
                }
                else
                    failedCell = new Vector2Int(int.MinValue, 0);
            }
            if (route != null)
            {
                while (next < route.Length && Flat(route[next] - pos).sqrMagnitude < 0.04f)
                    next++;
                if (next < route.Length)
                {
                    Steer(route[next] - pos, ref lx, ref ly);
                    return;
                }
                route = null;
            }
            Steer(dir, ref lx, ref ly);
        }

        // the world point under the pointer: the ground or obstacle collider the field camera's ray hits, else the plane at the
        // player's height
        static bool GroundPoint(FieldPlayerEntity p, Vector2 pointer, out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            if (cam == null)
                return false;
            Ray ray = cam.ScreenPointToRay(new Vector3(pointer.x, pointer.y, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, 300f, Layer.Ground | Layer.Obstacle, QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                return true;
            }
            var plane = new Plane(Vector3.up, new Vector3(0f, p.worldPosition.y, 0f));
            if (!plane.Raycast(ray, out float t) || t > 200f)
                return false;
            point = ray.GetPoint(t);
            return true;
        }

        static void Log(Vector2Int from, Vector2Int cell, string what)
        {
            UnityEngine.Debug.Log("[PcPlatform] click-to-walk: " + from + " -> click " + cell + ": " + what);
        }

        // the person or object (FieldObjectEntity, not the player) whose drawn shape is under the pointer, the nearest to the camera
        static FieldObjectEntity PickObject(FieldPlayerEntity p, Vector2 pointer)
        {
            var cam = Camera.main;
            var all = EntityManager.fieldObjects;
            if (cam == null || all == null)
                return null;
            FieldObjectEntity best = null;
            float bestDepth = float.MaxValue;
            foreach (var o in all)
            {
                if (o == null || o == p || !o.isActiveAndEnabled || (o.transform.position - p.worldPosition).sqrMagnitude > 900f)
                    continue;
                bool any = PcBattleFraming.Box(o.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r is not ParticleSystemRenderer), out var b);
                // (nothing drawn, or bigger than a few cells: a trigger, a building part)
                if (!any || b.size.x > 3f || b.size.z > 3f)
                    continue;
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue, depth = float.MaxValue;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = new Vector3((i & 1) != 0 ? b.max.x : b.min.x, (i & 2) != 0 ? b.max.y : b.min.y, (i & 4) != 0 ? b.max.z : b.min.z);
                    Vector3 sp = cam.WorldToScreenPoint(c);
                    if (sp.z <= 0f)
                        continue;
                    minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                    minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
                    depth = Mathf.Min(depth, sp.z);
                }
                if (pointer.x >= minX && pointer.x <= maxX && pointer.y >= minY && pointer.y <= maxY && depth < bestDepth)
                {
                    bestDepth = depth;
                    best = o;
                }
            }
            return best;
        }

        // the grid cell the pointer shows: the ground or obstacle collider the field camera's ray hits (an obstacle: the cell just
        // inside its surface), else the plane at the player's height
        static bool GroundCell(FieldPlayerEntity p, Vector2 pointer, out Vector2Int cell, out bool obstacle)
        {
            cell = default;
            obstacle = false;
            var cam = Camera.main;
            if (cam == null)
                return false;
            Ray ray = cam.ScreenPointToRay(new Vector3(pointer.x, pointer.y, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, 300f, Layer.Ground | Layer.Obstacle, QueryTriggerInteraction.Ignore))
            {
                obstacle = hit.collider.gameObject.layer == Layer.ObstacleLayer;
                cell = Grid(obstacle ? hit.point - hit.normal * 0.25f : hit.point);
                return true;
            }
            var plane = new Plane(Vector3.up, new Vector3(0f, p.worldPosition.y, 0f));
            if (!plane.Raycast(ray, out float dist) || dist > 200f)
                return false;
            cell = Grid(ray.GetPoint(dist));
            return true;
        }

        // an obstacle collider in the cell (at the player's height)
        static bool Blocked(Vector2Int cell, float y)
        {
            return Physics.CheckBox(new Vector3(-cell.x, y + 0.6f, cell.y), new Vector3(0.3f, 0.4f, 0.3f), Quaternion.identity,
                Layer.Obstacle, QueryTriggerInteraction.Ignore);
        }

        // a door in the cell, or (a click on a wall) next to it above or below: the door's cell
        static bool Door(ref Vector2Int cell, bool obstacle)
        {
            var doors = EntityManager.fieldDoorObjects;
            if (doors == null)
                return false;
            foreach (var d in doors)
            {
                if (d == null || !d.isActiveAndEnabled)
                    continue;
                Vector2Int g = d.gridPosition;
                if (g == cell || (obstacle && g.x == cell.x && Mathf.Abs(g.y - cell.y) == 1))
                {
                    cell = g;
                    return true;
                }
            }
            return false;
        }

        // the game's route search (A*) in a box big enough for the trip
        static bool Plan(Vector3 start, Vector2Int to)
        {
            Vector2Int s0 = Grid(start);
            int w = Mathf.Clamp(Mathf.Abs(to.x - s0.x) * 2 + 24, 32, 256), h = Mathf.Clamp(Mathf.Abs(to.y - s0.y) * 2 + 24, 32, 256);
            var nd = global::Dpr.RouteSearch.FieldObjectRoute.CreateNodeData(w, h);
            Vector3 goalPos = new Vector3(-to.x, start.y, to.y);
            var type = PlayerWork.IsFormSwim() ? global::Dpr.RouteSearch.ObjectType.WATER : global::Dpr.RouteSearch.ObjectType.LAND;
            var found = global::Dpr.RouteSearch.FieldObjectRoute.Search(type, start, goalPos,
                GameManager.GetMapAttributeMattrix(), nd);
            if (found == null || found.Length == 0)
                return false;
            route = found;
            next = 0;
            stuck = 0f;
            lastPos = start;
            return true;
        }

        static void Step(FieldPlayerEntity p, ref int lx, ref int ly)
        {
            Vector3 pos = p.worldPosition;
            while (next < route.Length && Flat(route[next] - pos).sqrMagnitude < 0.04f)
                next++;
            if (next >= route.Length)
            {
                route = null;
                Arrive(p);
                return;
            }
            if (Flat(pos - lastPos).sqrMagnitude < 0.0001f)
                stuck += Time.unscaledDeltaTime;
            else
                stuck = 0f;
            lastPos = pos;
            if (stuck > 0.6f)
            {
                UnityEngine.Debug.Log("[PcPlatform] click-to-walk: stuck at " + Grid(pos) + ", stopped");
                Cancel();     // blocked (an NPC stepped in, a sign the matrix does not know): stop rather than push
                return;
            }
            Steer(route[next] - pos, ref lx, ref ly);
        }

        // turn to a neighbouring cell: a short stick tap along the grid axis toward it (the game turns before it steps; 0.06 s, as
        // a pad's quick tap - shorter taps left the player partly turned, and the game's checks in front of the player then missed)
        static void Face(FieldPlayerEntity p, Vector2Int cell)
        {
            if (PcInput.Scripted)
                UnityEngine.Debug.Log("[PcPlatform] click-to-walk: face " + cell + " from " + Grid(p.worldPosition) + ", facing " + p.GetDir());
            faceCell = new Vector2Int(int.MinValue, 0);
            Vector3 d = AxisToward(Grid(p.worldPosition), cell);
            if (d.sqrMagnitude < 1e-4f)
                return;
            turnDir = d;
            if (Facing(p, d))
                return;
            turnUntil = Time.unscaledTime + 0.06f;
        }

        // the world direction of the main grid axis from one cell to another (grid x runs along world -x, grid y along world z)
        static Vector3 AxisToward(Vector2Int from, Vector2Int to)
        {
            Vector2Int g = to - from;
            if (g == Vector2Int.zero)
                return Vector3.zero;
            return Mathf.Abs(g.x) >= Mathf.Abs(g.y) ? new Vector3(-System.Math.Sign(g.x), 0f, 0f) : new Vector3(0f, 0f, System.Math.Sign(g.y));
        }

        // facing that way squarely (within about 6 degrees)
        static bool Facing(FieldPlayerEntity p, Vector3 d)
        {
            return Vector3.Dot(Flat(p.transform.forward).normalized, d) > 0.995f;
        }

        static Vector3 turnDir;
        static float turnUntil;
        static bool Turning => Time.unscaledTime < turnUntil;

        // (the turn tap / the step onto land, from PcMouseUi after Apply)
        internal static void ApplyTurn(ref int lx, ref int ly)
        {
            if (!Turning)
                return;
            Steer(turnDir, ref lx, ref ly);
        }

        // stick for a world-space move relative to the field camera (stick right = the camera's right, up = its forward)
        static void Steer(Vector3 d, ref int lx, ref int ly)
        {
            d.y = 0f;
            if (d.sqrMagnitude < 1e-6f)
                return;
            d.Normalize();
            Vector3 right = new Vector3(-1f, 0f, 0f), up = new Vector3(0f, 0f, -1f);
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 r = cam.transform.right; r.y = 0f;
                Vector3 f = cam.transform.forward; f.y = 0f;
                if (f.sqrMagnitude < 1e-4f) { f = cam.transform.up; f.y = 0f; }
                if (r.sqrMagnitude > 1e-4f && f.sqrMagnitude > 1e-4f) { right = r.normalized; up = f.normalized; }
            }
            float sx = Vector3.Dot(d, right), sy = Vector3.Dot(d, up);
            float m = Mathf.Max(Mathf.Abs(sx), Mathf.Abs(sy));
            if (m > 0f) { sx /= m; sy /= m; }
            lx += (int)(Mathf.Clamp(sx, -1f, 1f) * 32767f);
            ly += (int)(Mathf.Clamp(sy, -1f, 1f) * 32767f);
        }
    }
}
#endif
