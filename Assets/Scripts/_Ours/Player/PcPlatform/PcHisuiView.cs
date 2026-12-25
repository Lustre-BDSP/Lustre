// PC platform layer: the view of a Legends Arceus move (PcConvert.HisuiFraming has the rule).
#if !SWITCH
using System.Collections.Generic;
using System.Linq;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        const int HisuiViewBlend=15;
        (Vector3 eye,Quaternion rotation)? hisuiView;

        // The move opens and ends in BDSP's own view, half a second either side.
        void HisuiCamera()
        {
            SourceCamera(0,0,default,default,0);
            var opening=sourceView;
            bool measured=false;
            sourceView=camera=>{
                if (!measured && camera==battleCamera)
                {
                    measured=true;
                    var view=saved[camera];
                    hisuiView=FrameHisui(view.position,view.rotation,view.fov);
                }
                if (hisuiView is not {} framed) { opening(camera); return; }
                var normal=saved[camera];
                float t=Mathf.Clamp01(Mathf.Min(moveFrame,moveTrack.Duration-moveFrame)/(float)HisuiViewBlend);
                t=t*t*(3-2*t);
                var position=Vector3.Lerp(normal.position,framed.eye,t);
                var rotation=Quaternion.Slerp(normal.rotation,framed.rotation,t);
                camera.transform.SetPositionAndRotation(position,rotation);
                camera.fieldOfView=normal.fov;
                lastView[camera]=(position,rotation,normal.fov);
            };
        }

        (Vector3 eye,Quaternion rotation)? FrameHisui(Vector3 eye,Quaternion rotation,float fov)
        {
            if (!attacker || !defender || attacker==defender || battleCamera.orthographic || fov<=0) return null;
            var bodies=new[]{HisuiBody(attacker),HisuiBody(defender)};
            if (bodies.Any(b=>b.Count==0)) return null;
            float slope=Mathf.Tan(fov*Mathf.Deg2Rad*.5f),aspect=battleCamera.aspect;
            var centres=bodies.Select(b=>{
                var box=new Bounds(b[0],Vector3.zero);
                foreach (var point in b) box.Encapsulate(point);
                return box.center;
            }).ToArray();
            var forward=rotation*Vector3.forward;
            int near=Vector3.Dot(centres[0]-eye,forward)<=Vector3.Dot(centres[1]-eye,forward) ? 0 : 1;
            HisuiFraming.Box Picture(int body,Vector3 from,Quaternion look)
            {
                var inverse=Quaternion.Inverse(look);
                var box=default(HisuiFraming.Box);
                foreach (var point in bodies[body])
                {
                    var p=inverse*(point-from);
                    box.Add(p.x,p.y,p.z,slope,aspect);
                }
                return box;
            }
            bool Covered(Vector3 from,Quaternion look)=>Picture(near,from,look).Hides(Picture(1-near,from,look));
            var first=Picture(near,eye,rotation);
            float distance=Vector3.Dot(centres[near]-eye,forward),wanted=HisuiFraming.Distance(slope);
            bool covered=first.Hides(Picture(1-near,eye,rotation));
            Debug.Log($"[Hisui move] opening view: lens {fov:0.#}, nearer battler {distance:0.0} m away ({(first.Right-first.Left)*50:0}% x {(first.Top-first.Bottom)*50:0}% of the picture), source distance {wanted:0.0} m, covers the other: {covered}");
            if (!first.Large && !covered) return null;
            var stood=eye-forward*Mathf.Max(0,wanted-distance);
            // A view that looks up would back out under the floor.
            float ground=Mathf.Min(attacker.position.y,defender.position.y)+battleCamera.nearClipPlane+.1f;
            if (stood.y<ground) stood.y=ground;
            var pivot=(centres[0]+centres[1])*.5f;
            var turned=(eye:stood,rotation);
            // Walk around the pair to whichever side clears the other battler first.
            for (int step=1;step<=30 && Covered(turned.eye,turned.rotation);step++)
                foreach (int side in new[]{1,-1})
                {
                    var turn=Quaternion.AngleAxis(2*step*side,Vector3.up);
                    var next=(eye:pivot+turn*(stood-pivot),rotation:turn*rotation);
                    if (Covered(next.eye,next.rotation)) continue;
                    turned=next;
                    break;
                }
            moveAction("hisui_view",0);
            Debug.Log($"[Hisui move] stepped back to {turned.eye}, turned {Quaternion.Angle(rotation,turned.rotation):0} degrees");
            return turned;
        }

        static List<Vector3> HisuiBody(Transform actor)
        {
            var points=new List<Vector3>();
            var model=actor.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled && m.ActiveSkin);
            var skins=model ? new[]{model.ActiveSkin} : actor.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var skin in skins)
            {
                if (!skin || !skin.enabled || skin.forceRenderingOff || !skin.sharedMesh) continue;
                var mesh=new Mesh();
                skin.BakeMesh(mesh,true);
                var vertices=new List<Vector3>();
                mesh.GetVertices(vertices);
                Destroy(mesh);
                var world=skin.localToWorldMatrix;
                foreach (var vertex in vertices) points.Add(world.MultiplyPoint3x4(vertex));
            }
            return points;
        }
    }
}
#endif
