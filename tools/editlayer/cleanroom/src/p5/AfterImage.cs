// Clean-room implementation (pilot 5, batch 5). Spec: specs/AfterImage.spec.md
// URP only: the shipped OnRenderImage work is an image-effect entry of the host's after-stack runner (no OnRenderImage,
// no Graphics.Blit). Registered from OnEnable until OnDestroy.
using System;
using UnityEngine;
using UnityEngine.Rendering;

public partial class AfterImage : MonoBehaviour, SmartPoint.AssetAssistant.IViewportChangeHandler,
    UnityEngine.EventSystems.IEventSystemHandler
{
    private Action<Action<CommandBuffer>> _imageEffect;
    private CommandBuffer _buffer;

    private void OnEnable()
    {
        Cleanup();

        // Ours: (re)register the after-image entry.
        if (_imageEffect != null)
        {
            global::PcPlatform.PcUrpCameras.RemoveAfterStack(_imageEffect);
        }
        if (_imageEffect == null)
        {
            _imageEffect = new Action<Action<CommandBuffer>>(RunAfterImage);
        }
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

    private void RunAfterImage(Action<CommandBuffer> execute)
    {
        if (!isActiveAndEnabled)
        {
            return;
        }

        if (materialInstance == null)
        {
            return;
        }

        Camera target = global::PcPlatform.PcUrpCameras.PostTarget(GetComponent<Camera>());
        if (target == null)
        {
            return;
        }
        RenderTexture picture = target.targetTexture;
        if (picture == null)
        {
            return;
        }

        materialInstance.SetFloat(AngleID, angle * Mathf.Deg2Rad);
        materialInstance.SetFloat(ReciprocalScaleID, 1f / Mathf.Max(scale, 0.01f));
        float blendWeight;
        if (copyOnce)
        {
            blendWeight = 1f;
            copyOnce = false;
        }
        else
        {
            blendWeight = 0.2f;
        }
        materialInstance.SetFloat(BlendWeightID, blendWeight);

        if (_buffer == null)
        {
            _buffer = new CommandBuffer();
            _buffer.name = "AfterImage";
        }
        _buffer.Clear();

        int temporaryId = Shader.PropertyToID("_AfterImageTemporary");
        RenderTargetIdentifier pictureId = new RenderTargetIdentifier(picture);
        RenderTargetIdentifier temporary = new RenderTargetIdentifier(temporaryId);

        // a.
        _buffer.GetTemporaryRT(temporaryId, picture.width, picture.height, 0, FilterMode.Bilinear, picture.format);
        // b.
        _buffer.Blit(pictureId, temporary);
        // c. (the temporary becomes the material's _MainTex)
        _buffer.Blit(temporary, pictureId, materialInstance);
        // d.
        _buffer.Blit(pictureId, new RenderTargetIdentifier(_renderTexture));
        // e.
        _buffer.ReleaseTemporaryRT(temporaryId);

        execute(_buffer);
    }
}
