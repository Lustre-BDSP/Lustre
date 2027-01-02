// A battle's pictures that lie flat on the screen, on a screen wider than 16:9: the streaks, grass, rocks and waves at the start of every battle
// (wild, legendary, Trainers, raids), and the fills, frames and speed lines of moves. The game draws them through two flat cameras of its own
// (BattleScreenObject) and lays them out for exactly 16:9, so the arena showed at both sides of them. 16:9 and narrower screens stay untouched.
// Every part is widened by what it is:
// - a picture across the whole screen (streaks, colours, fog, waves) is drawn wider: nothing in it has a shape that would show it;
// - a row of grass or rocks that stands there keeps its size and goes on at both sides, mirrored, so it has no seam;
// - small things (leaves, sparks, crystals, speed lines) keep their size and start from the wider screen's edges;
// - whatever belongs to one place on the screen (a hit, a slash) is left alone.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcWideEffects : MonoBehaviour
    {
        const float Laid = 16f / 9f, Edge = 1.4f;       // (the flat cameras see 2 units of height: 16:9 ends at 1.78)
        enum Kind { Picture, Row, Small }
        struct Part
        {
            public ParticleSystem system; public ParticleSystemRenderer look; public Kind kind; public float width; public bool spread, along, across;
            public Vector3 scale, at, size; public ParticleSystem.MinMaxCurve speed;
        }
        readonly List<Part> parts = new List<Part>();
        Camera eye;
        float wide = 1;
        Vector3 drawn;
        static Mesh row;

        /// <summary>An effect was put down at "place", before one of the flat cameras (m282); it does not run yet.</summary>
        internal static void On(GameObject effect, Vector3 place, Camera[] eyes)
        {
            if (effect == null || eyes == null) return;
            Camera eye = null;
            float near = float.MaxValue;
            foreach (var one in eyes)           // (each stands somewhere else: the one it was put before draws it)
            {
                if (one == null || !one.orthographic) continue;
                float away = (one.transform.position - place).sqrMagnitude;
                if (away < near) { near = away; eye = one; }
            }
            if (eye == null) return;
            bool known = effect.TryGetComponent<PcWideEffects>(out var it);
            if (!known)
            {
                if (Wide(eye) <= 1) return;
                it = effect.AddComponent<PcWideEffects>();
            }
            it.eye = eye;
            it.Fit();
        }

        static float Wide(Camera eye)
        {
            if (eye == null || eye.pixelHeight <= 0) return 1;
            float now = (float)eye.pixelWidth / eye.pixelHeight / Laid;
            return now > 1.005f ? now : 1;
        }

        void LateUpdate() => Fit();                     // (the window's size can change meanwhile, and a move sets its effect's size later)
        void OnDisable() { PutBack(); eye = null; }     // (the game keeps effects and may use the same one in the arena next)

        void Fit()
        {
            float now = Wide(eye);
            if (now == wide && (now <= 1 || drawn == transform.localScale)) return;
            PutBack();
            if (now <= 1) return;
            wide = now; drawn = transform.localScale;
            foreach (var one in GetComponentsInChildren<ParticleSystem>(true))
                if (one.transform != transform && one.TryGetComponent<ParticleSystemRenderer>(out var look) && look.enabled && See(one, look, out var part)) { Widen(ref part); parts.Add(part); }
        }

        /// <summary>What a part is, or false: it stays as it is.</summary>
        bool See(ParticleSystem one, ParticleSystemRenderer look, out Part part)
        {
            var main = one.main; var shape = one.shape; var t = one.transform;
            float root = Mathf.Abs(drawn.x), x = Most(main.startSize3D ? main.startSizeX : main.startSize), y = main.startSize3D ? Most(main.startSizeY) : x;
            var grown = one.sizeOverLifetime;
            if (grown.enabled) { float k = Most(grown.separateAxes ? grown.x : grown.size); x *= k; y *= grown.separateAxes ? Most(grown.y) : k; }
            bool flat = look.renderMode == ParticleSystemRenderMode.Billboard, mesh = look.renderMode == ParticleSystemRenderMode.Mesh && look.mesh != null;
            if (mesh) { var b = look.mesh.bounds.size; x *= b.x; y *= Mathf.Max(b.y, b.z); }
            x *= root; y *= Mathf.Abs(drawn.y);
            part = new Part { system = one, look = look, width = x, scale = t.localScale, at = shape.position, size = shape.scale, speed = one.velocityOverLifetime.x };

            float reach = 0;
            if (shape.enabled)
            {
                var turn = Quaternion.Euler(shape.rotation); var half = Half(shape);
                float a = Mathf.Abs((turn * Vector3.right).x), b = Mathf.Abs((turn * Vector3.up).x);
                part.along = a > .7f; part.across = b > .7f;
                reach = (Mathf.Abs(shape.position.x) + a * half.x * Mathf.Abs(shape.scale.x) + b * half.y * Mathf.Abs(shape.scale.y)) * root;
            }
            part.spread = reach >= Edge;
            bool upright = (flat || mesh) && Upright(main.startSize3D || main.startRotation3D ? main.startRotationZ : main.startRotation);
            bool fills = x >= 3.3f && y >= 1.9f && Plain(t.name);        // (one colour over everything, drawn as a square)
            if (upright && (fills || x >= 1.4f * y && (x >= 3.3f || part.spread && x >= 2.2f)))
            {
                bool stands = flat && !part.spread && (t.name.StartsWith("grass_", StringComparison.Ordinal) || t.name.StartsWith("rock_", StringComparison.Ordinal));
                part.kind = stands ? Kind.Row : Kind.Picture;
                return true;
            }
            part.kind = Kind.Small;
            return part.spread;
        }

        void Widen(ref Part part)
        {
            var one = part.system;
            switch (part.kind)
            {
                case Kind.Picture:
                {
                    float more = part.spread ? wide : Mathf.Clamp(4 * wide / part.width, 1, wide);      // (4: the widest of those that are laid out for 16:9)
                    one.transform.localScale = new Vector3(part.scale.x * more, part.scale.y, part.scale.z);
                    break;
                }
                case Kind.Row:
                    if (part.width >= 2 * Laid * wide + .1f) break;                                     // (wide enough by itself)
                    part.look.mesh = row != null ? row : row = Row();
                    part.look.renderMode = ParticleSystemRenderMode.Mesh;
                    part.look.enableGPUInstancing = false;
                    break;
                case Kind.Small:
                {
                    var shape = one.shape; var speed = one.velocityOverLifetime;
                    shape.position = new Vector3(part.at.x * wide, part.at.y, part.at.z);
                    shape.scale = new Vector3(part.along ? part.size.x * wide : part.size.x, part.across ? part.size.y * wide : part.size.y, part.size.z);
                    if (speed.enabled) speed.x = Times(part.speed, wide);
                    break;
                }
            }
        }

        void PutBack()
        {
            foreach (var part in parts)
            {
                if (part.system == null) continue;
                if (part.kind == Kind.Picture) part.system.transform.localScale = part.scale;
                else if (part.kind == Kind.Row) { part.look.renderMode = ParticleSystemRenderMode.Billboard; part.look.mesh = null; }
                else
                {
                    var shape = part.system.shape; var speed = part.system.velocityOverLifetime;
                    shape.position = part.at; shape.scale = part.size;
                    if (speed.enabled) speed.x = part.speed;
                }
            }
            parts.Clear(); wide = 1;
        }

        static Vector2 Half(ParticleSystem.ShapeModule shape)
        {
            switch (shape.shapeType)
            {
                case ParticleSystemShapeType.Box: case ParticleSystemShapeType.BoxShell: case ParticleSystemShapeType.BoxEdge: case ParticleSystemShapeType.Rectangle:
                    return new Vector2(.5f, .5f);
                case ParticleSystemShapeType.SingleSidedEdge: return new Vector2(shape.radius, 0);
                case ParticleSystemShapeType.Mesh: case ParticleSystemShapeType.MeshRenderer: case ParticleSystemShapeType.SkinnedMeshRenderer: return Vector2.zero;
                default: return new Vector2(shape.radius, shape.radius);
            }
        }

        static bool Plain(string name) => name.Contains("screen") || name.Contains("fill") || name.Contains("color") || name.Contains("grad");

        static bool Upright(ParticleSystem.MinMaxCurve turn) =>
            (turn.mode == ParticleSystemCurveMode.Constant || turn.mode == ParticleSystemCurveMode.TwoConstants && turn.constantMin == turn.constantMax)
            && Mathf.Abs(Mathf.DeltaAngle(0, 2 * turn.constant * Mathf.Rad2Deg)) < 20;       // (0 or 180 degrees, a wave leans by 5)

        static float Most(ParticleSystem.MinMaxCurve c)
        {
            if (c.mode == ParticleSystemCurveMode.Constant || c.mode == ParticleSystemCurveMode.TwoConstants) return Mathf.Abs(c.constantMax);
            float most = 0;
            for (int i = 0; i <= 16; i++) most = Mathf.Max(most, Mathf.Abs(c.curveMax.Evaluate(i / 16f)));
            return most * Mathf.Abs(c.curveMultiplier);
        }

        static ParticleSystem.MinMaxCurve Times(ParticleSystem.MinMaxCurve c, float by)
        {
            c.constantMin *= by; c.constantMax *= by; c.curveMultiplier *= by;
            return c;
        }

        /// <summary>The quad of a flat particle three times in a row, the outer two mirrored.</summary>
        static Mesh Row()
        {
            var at = new Vector3[12]; var uv = new Vector2[12]; var n = new Vector3[12]; var t = new int[18]; var c = new Color32[12];
            for (int k = 0; k < 3; k++)
            {
                for (int i = 0; i < 4; i++)
                {
                    float x = i & 1, y = i >> 1;
                    at[4 * k + i] = new Vector3(k - 1.5f + x, y - .5f); uv[4 * k + i] = new Vector2(k == 1 ? x : 1 - x, y); n[4 * k + i] = Vector3.back; c[4 * k + i] = new Color32(255, 255, 255, 255);
                }
                int q = 4 * k, j = 6 * k; t[j] = q; t[j + 1] = q + 2; t[j + 2] = q + 1; t[j + 3] = q + 1; t[j + 4] = q + 2; t[j + 5] = q + 3;
            }
            return new Mesh { name = "Three in a row", hideFlags = HideFlags.DontSave, vertices = at, uv = uv, normals = n, colors32 = c, triangles = t };
        }
    }
}
