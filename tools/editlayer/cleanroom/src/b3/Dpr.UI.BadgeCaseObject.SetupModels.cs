// LUSTRE: the game's texts of this clean-room file are read from the user's own metadata at run time
// (global::PcPlatform.PcGameText.Lit(<string literal index>), tools/editlayer/gametext) - otherwise as written.
// Clean-room implementation of the coroutine Dpr.UI.BadgeCaseObject.SetupModels(), written only from
// the clean-room batch 3 spec and its interface.
// A C# iterator: the compiler generates its own state machine (replaces the original <SetupModels>d__71).

namespace Dpr.UI
{
    public partial class BadgeCaseObject
    {
        /// <summary>Colours the case, adds click colliders, builds the badge objects and marks the case ready.</summary>
        private System.Collections.IEnumerator SetupModels()
        {
            // Unity null tests; IsReady stays as it is.
            if (badgeCaseTransform == null || badgeTransform == null)
            {
                yield break;
            }

            // One frame.
            yield return null;

            // Badge names, index j = 0..7.
            string[] badgeNames = new string[] { global::PcPlatform.PcGameText.Lit(17539), global::PcPlatform.PcGameText.Lit(17540), global::PcPlatform.PcGameText.Lit(17541), global::PcPlatform.PcGameText.Lit(17542), global::PcPlatform.PcGameText.Lit(17543), global::PcPlatform.PcGameText.Lit(17544), global::PcPlatform.PcGameText.Lit(17545), global::PcPlatform.PcGameText.Lit(17546) };

            // Case colours by game version (DPR_B = 48: Brilliant Diamond).
            UnityEngine.Color caseColor;
            UnityEngine.Color titleColor;
            UnityEngine.Color gymleaderFrameColor;
            UnityEngine.Color buttonFrameColor;
            if (global::PlayerWork.cassetVersion == 48)
            {
                caseColor = diamondCaseColor;
                titleColor = diamondCaseTitleColor;
                gymleaderFrameColor = diamondGymleaderFrameColor;
                buttonFrameColor = diamondCaseButtonFrameColor;
            }
            else
            {
                caseColor = pearlCaseColor;
                titleColor = pearlCaseTitleColor;
                gymleaderFrameColor = pearlGymleaderFrameColor;
                buttonFrameColor = pearlCaseButtonFrameColor;
            }

            UnityEngine.SkinnedMeshRenderer caseRenderer = badgeCaseTransform.GetComponentInChildren<UnityEngine.SkinnedMeshRenderer>();
            foreach (UnityEngine.Material material in caseRenderer.materials)
            {
                if (material.name.StartsWith(global::PcPlatform.PcGameText.Lit(17547)))
                {
                    material.SetColor(global::PcPlatform.PcGameText.Lit(5362), gymleaderFrameColor);
                }
                else if (material.name.StartsWith(global::PcPlatform.PcGameText.Lit(17548)))
                {
                    material.SetColor(global::PcPlatform.PcGameText.Lit(5363), titleColor);
                    material.SetColor(global::PcPlatform.PcGameText.Lit(5364), buttonFrameColor);
                    material.SetColor(global::PcPlatform.PcGameText.Lit(5362), caseColor);
                }
            }

            // Case button collider.
            buttonTransform = badgeCaseTransform.Find(global::PcPlatform.PcGameText.Lit(12978)).Find(global::PcPlatform.PcGameText.Lit(17549)).Find(global::PcPlatform.PcGameText.Lit(11968));
            UnityEngine.BoxCollider buttonCollider = buttonTransform.gameObject.AddComponent<UnityEngine.BoxCollider>();
            buttonCollider.size = new UnityEngine.Vector3(0.02f, 0.04f, 0.06f);

            // Badge slots: first badge name contained in the lower-cased child name; later children override.
            UnityEngine.Transform[] badgeSlots = new UnityEngine.Transform[badgeNames.Length];
            UnityEngine.Transform slotRoot = badgeTransform.Find(global::PcPlatform.PcGameText.Lit(12978)).Find(global::PcPlatform.PcGameText.Lit(17549));
            for (int c = 0; c < slotRoot.childCount; c++)
            {
                UnityEngine.Transform child = slotRoot.GetChild(c);
                string lowerName = child.name.ToLower();
                for (int j = 0; j < badgeNames.Length; j++)
                {
                    if (lowerName.Contains(badgeNames[j]))
                    {
                        badgeSlots[j] = child;
                        break;
                    }
                }
            }

            // Badge objects from the (active) skinned renderers; case-sensitive name match.
            badgeObjects = new global::Dpr.UI.BadgeObject[badgeNames.Length];
            UnityEngine.SkinnedMeshRenderer[] renderers = badgeTransform.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>();
            foreach (UnityEngine.SkinnedMeshRenderer renderer in renderers)
            {
                string rendererName = renderer.gameObject.name;
                for (int j = 0; j < badgeNames.Length; j++)
                {
                    if (!rendererName.Contains(badgeNames[j]))
                    {
                        continue;
                    }

                    badgeObjects[j] = new global::Dpr.UI.BadgeObject(j, renderer.gameObject, badgeSlots[j]);
                    if (badgeObjects[j].IsVisible)
                    {
                        // Earned: collider sized from the mesh bounds with x and y swapped.
                        UnityEngine.BoxCollider badgeCollider = badgeSlots[j].gameObject.AddComponent<UnityEngine.BoxCollider>();
                        UnityEngine.Vector3 size = renderer.sharedMesh.bounds.size;
                        badgeCollider.size = new UnityEngine.Vector3(size.y, size.x, size.z);
                    }

                    break;
                }
            }

            animator.Rebind();
            IsReady = true;
        }
    }
}
