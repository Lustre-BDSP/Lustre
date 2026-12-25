// Clean-room implementation (pilot 5, batch 5). Spec: specs/FieldWazaCutInCapture.spec.md
// URP only: the shipped OnRenderImage capture is an image-effect entry of the host's after-stack runner; the picture is not
// touched. Registered from OnEnable until OnDestroy.
using System;
using UnityEngine;
using UnityEngine.Rendering;

public partial class FieldWazaCutInCapture : MonoBehaviour
{
    private Action<Action<CommandBuffer>> _imageEffect;
    private CommandBuffer _buffer;

    private void OnEnable()
    {
        if (_imageEffect != null)
        {
            global::PcPlatform.PcUrpCameras.RemoveAfterStack(_imageEffect);
        }
        if (_imageEffect == null)
        {
            _imageEffect = new Action<Action<CommandBuffer>>(RunCapture);
        }
        // A null camera registers nothing (the host ignores it).
        global::PcPlatform.PcUrpCameras.AfterStackImageEffect(
            global::PcPlatform.PcUrpCameras.PostTarget(GetComponent<Camera>()), _imageEffect);
    }

    private void OnDestroy()
    {
        if (_imageEffect != null)
        {
            global::PcPlatform.PcUrpCameras.RemoveAfterStack(_imageEffect);
        }
        if (_buffer != null)
        {
            _buffer.Release();
            _buffer = null;
        }
    }

    private void RunCapture(Action<CommandBuffer> execute)
    {
        if (!isActiveAndEnabled || !isCapture)
        {
            return;
        }

        // No picture: the capture stays armed.
        Camera target = global::PcPlatform.PcUrpCameras.PostTarget(GetComponent<Camera>());
        if (target == null)
        {
            return;
        }
        UnityEngine.RenderTexture picture = target.targetTexture;
        if (picture == null)
        {
            return;
        }

        if (this.RenderTexture == null)
        {
            this.RenderTexture = new UnityEngine.RenderTexture(
                global::PcPlatform.PcRenderScale.Px(1280f, global::PcPlatform.PcRenderScale.Factor),
                global::PcPlatform.PcRenderScale.Px(720f, global::PcPlatform.PcRenderScale.Factor),
                0,
                RenderTextureFormat.ARGB32);
        }

        // Ours: the texture must exist before the result is reported.
        if (!this.RenderTexture.IsCreated())
        {
            this.RenderTexture.Create();
        }

        // Plain copy, stretched to the capture texture's size.
        if (_buffer == null)
        {
            _buffer = new CommandBuffer();
            _buffer.name = "FieldWazaCutInCapture";
        }
        _buffer.Clear();
        _buffer.Blit(new RenderTargetIdentifier(picture), new RenderTargetIdentifier(this.RenderTexture));
        execute(_buffer);

        isCapture = false;

        ResultFunc(this.RenderTexture.IsCreated());
        ResultFunc = null;

        // The registration stays.
        enabled = false;
    }
}
