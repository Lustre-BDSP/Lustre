// Clean-room implementation of TransitionAnimation.AgEntityTransitionAnimationStop(FieldCharacterEntity, float, float, bool,
// Action, bool) with its height check as a C# local function, written only from
// the clean-room batch 10 spec, its interface
// and its interface. Round 2: all character accesses after the start use targetChara.

public static partial class TransitionAnimation
{
    /// <summary>
    /// Underground "hole" warp of a field character: the hole opens, the character (optionally spinning) rises out of or falls
    /// into it, lands, the hole closes, player input and the camera target are restored and <paramref name="OnComplete"/> runs.
    /// </summary>
    public static global::System.Collections.IEnumerator AgEntityTransitionAnimationStop(global::FieldCharacterEntity targetEntity,
        float height, float angle, bool isRising, global::System.Action OnComplete, bool isGuruGuru = true)
    {
        // ---- Start ----
        // The parameter is used only for this store; every later access goes through the static targetChara as it is at
        // that moment (shipped: another coroutine changing targetChara mid-warp redirects all later steps).
        targetChara = targetEntity;
        targetChara.isLanding = false;

        if (isGuruGuru)
        {
            global::SmartPoint.AssetAssistant.Sequencer.update += PlayerGuruguru;
        }
        if (isRising)
        {
            global::SmartPoint.AssetAssistant.Sequencer.update += PlayerRising;
        }

        int endCount = 5;
        int frameCount = 0;

        global::Audio.AudioManager.Instance.PlaySe(
            isRising ? global::AK.EVENTS.S_UND001_HYOTA : global::AK.EVENTS.S_UND001, null);

        global::FieldManager.Instance.UG_Hole.transform.localPosition = new global::UnityEngine.Vector3(0f, 0.1f, 2f);
        global::FieldManager.Instance.UG_Hole.transform.localScale = global::UnityEngine.Vector3.zero;
        global::FieldManager.Instance.UG_Hole.SetActive(true);
        global::ExtensionMethods.SetLocalRotationEuler(global::FieldManager.Instance.UG_Hole.transform, new global::UnityEngine.Vector3(0f, 0f, 0f));

        // ---- Hole opening ----
        while (frameCount < endCount)
        {
            float scale = global::FieldManager.Instance.UG_Hole.transform.localScale.x;
#if PC_UNLOCKED_FPS
            frameCount += global::PcPlatform.PcFrameClock.Ticks; // Ours: counts 30 Hz ticks. Departs from shipped.
#else
            frameCount++;
#endif
            float opened = global::UnityEngine.Mathf.Min(scale + global::UnityEngine.Time.deltaTime * 30f, 2f);
            global::FieldManager.Instance.UG_Hole.transform.localScale = new global::UnityEngine.Vector3(opened, opened, opened);
            yield return null;
        }

        if (!isRising)
        {
            yield return new global::UnityEngine.WaitForSeconds(0.5f);
            global::SmartPoint.AssetAssistant.Sequencer.update += PlayerFall;
        }

        // ---- Vertical move ----
        frameCount = 0;
        global::AnimationPlayer animationPlayer = targetChara.GetAnimationPlayer();
        bool landingStarted = false;
        bool reached;
        do
        {
            if (!isRising && !landingStarted)
            {
                if (targetChara.worldPosition.y - height <= 0.5f)
                {
                    animationPlayer.Play(12, 0.2f);
                    landingStarted = true;
                }
                else
                {
                    animationPlayer.Play(21, 0.2f); // repeated every pass while high (shipped)
                }
            }

            reached = CheckHeight();
            if (reached)
            {
                global::SmartPoint.AssetAssistant.Sequencer.update -= PlayerRising;
                global::SmartPoint.AssetAssistant.Sequencer.update -= PlayerFall;
            }

            yield return null;
        }
        while (!reached);

        // ---- Spin stop ----
        if (isGuruGuru)
        {
            angle += 360f;
            float windowMin = angle - 20f;
            float windowMax = angle + 20f;
            bool inside;
            do
            {
                float yaw = targetChara.yawAngle;
                inside = windowMin <= yaw && yaw <= windowMax;
                yield return null;
            }
            while (!inside);

            targetChara.yawAngle = angle;
            // Shipped quirk: PlayerGuruguru is NOT removed from Sequencer.update here.
        }

        if (!isRising)
        {
            yield return new global::UnityEngine.WaitForSeconds(0.2f);
        }

        // ---- Landing ----
        animationPlayer.Play(0, 0.2f);
        targetChara.worldPosition = new global::UnityEngine.Vector3(targetChara.worldPosition.x, height, targetChara.worldPosition.z);
        targetChara.isLanding = true;
        global::Audio.AudioManager.Instance.PlaySe(global::AK.EVENTS.S_UND002_HYOTA, null);

        // ---- Hole closing (frameCount is still 0 from the vertical-move reset) ----
        while (frameCount < endCount)
        {
            float scale = global::FieldManager.Instance.UG_Hole.transform.localScale.x;
#if PC_UNLOCKED_FPS
            frameCount += global::PcPlatform.PcFrameClock.Ticks; // Ours: counts 30 Hz ticks. Departs from shipped.
#else
            frameCount++;
#endif
            float closed = global::UnityEngine.Mathf.Max(scale - global::UnityEngine.Time.deltaTime * 20f, 0f);
            global::FieldManager.Instance.UG_Hole.transform.localScale = new global::UnityEngine.Vector3(closed, closed, closed);
            yield return null;
        }

        // ---- End ----
        global::ExtensionMethods.SetLocalRotationEuler(global::FieldManager.Instance.UG_Hole.transform, new global::UnityEngine.Vector3(0f, 0f, 0f));
        global::ExtensionMethods.SetLocalPosition(global::FieldManager.Instance.UG_Hole.transform, new global::UnityEngine.Vector3(0f, 0.1f, 0f));
        global::FieldManager.Instance.UG_Hole.SetActive(false);
        global::PlayerWork.isPlayerInputActive = true;
        // The camera target is always the active player, even when another entity was moved.
        global::GameManager.fieldCamera.Target = global::EntityManager.activeFieldPlayer.transform;

        if (OnComplete != null)
        {
            OnComplete();
        }

        // Height check (shipped local function CheckHeight): works on the static targetChara, clamps only worldPosition.y.
        bool CheckHeight()
        {
            if (isRising)
            {
                if (targetChara.worldPosition.y > height)
                {
                    targetChara.worldPosition.y = height;
                }
                return height <= targetChara.worldPosition.y;
            }

            if (targetChara.worldPosition.y < height)
            {
                targetChara.worldPosition.y = height;
            }
            return targetChara.worldPosition.y <= height;
        }
    }
}
