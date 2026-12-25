// Clean-room implementation (pilot 5, batch 1). Spec: specs/SmartPoint.Components.RenderPriorityController.OnPreCull.spec.md
// The camera message OnPreCull no longer exists; the work runs in a URP beginCameraRendering handler.
using System;
using System.Collections.Generic;
using SmartPoint.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace SmartPoint.Components
{
    public partial class RenderPriorityController : MonoBehaviour
    {
        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _camera)
            {
                return;
            }

            Bounds bounds = new Bounds();
            bounds.extents = new Vector3(1000f, 1000f, 1000f);

            // (no null test of _camera, as in the game)
            Vector3 c = _camera.transform.position;

            foreach (KeyValuePair<Transform, List<ValueTuple<Transform, SkinnedMeshRenderer[]>>> pair in _clusterAndTransforms)
            {
                List<ValueTuple<Transform, SkinnedMeshRenderer[]>> list = pair.Value;

                // a. Selection exchange, farthest first.
                for (int i = 0; i < list.Count - 1; i++)
                {
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        float di = (list[i].Item1.position - c).sqrMagnitude;
                        float dj = (list[j].Item1.position - c).sqrMagnitude;
                        if (di < dj)
                        {
                            ValueTuple<Transform, SkinnedMeshRenderer[]> tmp = list[i];
                            list[i] = list[j];
                            list[j] = tmp;
                        }
                    }
                }

                // b.
                Vector3 basePosition = list[0].Item1.position;
                Vector3 dir = c - basePosition;
                Vector3Ext.FastNormalize(ref dir);

                // c.
                int order = 0;
                for (int e = 0; e < list.Count; e++)
                {
                    SkinnedMeshRenderer[] renderers = list[e].Item2;
                    for (int k = 0; k < renderers.Length; k++)
                    {
                        SkinnedMeshRenderer renderer = renderers[k];
                        float t = (float)(order + k) * 0.001f;
                        bounds.center = renderer.rootBone.InverseTransformPoint(basePosition + dir * t);
                        renderer.localBounds = bounds;
                    }
                    order += renderers.Length;
                }
            }
        }
    }
}
