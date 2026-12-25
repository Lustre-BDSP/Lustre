namespace Dpr.DigFossil
{
    public partial class DigStoneBoxResult
    {
        // Moves the scene to a step and starts what belongs to it.
        private void ChangeStep(global::Dpr.DigFossil.DigStoneBoxResult.Step step)
        {
            // Set first: what is started below reports back by changing the field again.
            this.step = step;

            switch (step)
            {
                // Loading
                case Step.IdleStatueLoding:
                    statueLoadWaitCount = 0;
                    break;

                // Box and picture
                case Step.FadeIn:
                    UncoverPicture(global::UnityEngine.Color.black, context.directionParam.blackIn.y, Step.ShowBoxGetMessage);
                    break;
                case Step.BoxOpenDirection:
                    stoneBoxDirection.BoxOpen(context.boxPos.position, RevealStatue);
                    break;

                // Messages: the box first, then the statue. Each waits for the button once its text stands there.
                case Step.ShowBoxGetMessage:
                    context.message.ShowResultStoneBoxMessage(context.boxData.RawData.boxId, WaitIn(Step.IdleBoxGetMessage), null);
                    break;
                case Step.ShowBoxOpenMessage:
                    context.message.ShowStoneBoxOpenMessage(WaitIn(Step.IdleBoxOpenMessage), null);
                    break;
                case Step.ShowStatueGetMessage:
                    context.message.ShowStatueGetMessage(statueData.MSLabelId, WaitIn(Step.IdleStatueGetMessage), null);
                    break;
                case Step.ShowStatueMaxMessage:
                    context.message.ShowUgItemMaxMessage(WaitIn(Step.IdleStatueMaxMessage), null);
                    break;
            }
        }

        // For a message to call when its text is complete: from then on the scene waits for the button.
        // The waiting steps start nothing, so setting the field is all there is to do.
        private global::System.Action WaitIn(global::Dpr.DigFossil.DigStoneBoxResult.Step waitingStep)
        {
            return () => step = waitingStep;
        }

        // The box is open and the screen white: behind the white the statue takes the place of the box.
        private void RevealStatue()
        {
            // Before the fade, so that one that ends at once still moves the scene on.
            ChangeStep(Step.ShowStatueWhbiteIn);

            context.cameraSelector.SwitchBoxCamera(false);
            statueModel.SetActive(true);
            global::ExtensionMethods.SetActive(stoneBoxDirection, false);
            UncoverPicture(global::UnityEngine.Color.white, context.directionParam.whiteIn.y, Step.ShowStatueGetMessage);
        }

        // Takes a colour that covers the picture away, then goes on to the next step.
        private void UncoverPicture(global::UnityEngine.Color cover, float seconds, global::Dpr.DigFossil.DigStoneBoxResult.Step nextStep)
        {
            // Only the alpha goes to 0; the colour stays, or the picture would change its tint on the way.
            var transparent = cover;
            transparent.a = 0f;
            context.fade.FadeStart(global::Dpr.DigFossil.DigFade.Type.OverEffect, cover, transparent, seconds, () => ChangeStep(nextStep));
        }
    }
}
