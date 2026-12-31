namespace Dpr.DigFossil
{
    public partial class DigFossilController
    {
        /// <summary>Drives the digging minigame: called once per frame, does the work of the current state.</summary>
        public void OnUpdate(float deltaTime)
        {
            // Ours: the pointer, and the picture beyond the Switch's screen edge.
            global::PcPlatform.PcDigPage.Keep(this);

            switch (gameState)
            {
                // Some part of the scene is running and only gets its frame.
                case global::Dpr.DigFossil.DigFossilController.GameState.Dig:
                    // The tool goes first, so that a dig in the same frame already uses the new one.
                    toolSwitch.OnUpdate();
                    if (cursor != null)
                    {
                        cursor.OnUpdate();
                    }
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.FirstEvent:
                    // Nobody else updates the script engine while the minigame is running.
                    global::Dpr.EvScript.EvDataManager.Instanse.m_Update(deltaTime);
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.EndMessageShow:
                    fallBoradDirection.OnUpdate();
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.ResultStoneBox:
                    stoneBoxResult.OnUpdate();
                    break;

                // The game moves on from here.
                case global::Dpr.DigFossil.DigFossilController.GameState.FadeIn:
                    OpenGame();
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.EndDirection:
                    FinishDigging();
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.MessageWait:
                    CloseMessageOnPress();
                    break;

                case global::Dpr.DigFossil.DigFossilController.GameState.ResultCommonItem:
                    BeginResults();
                    break;
            }
        }

        /// <summary>Begins with the start message as soon as the screen opens; a first-time player gets the rules before.</summary>
        private void OpenGame()
        {
            if (!global::SmartPoint.Components.Fader.isBusy)
            {
                if (!global::FlagWork.GetFlag(global::Dpr.EvScript.EvWork.FLAG_INDEX.FE_DONE_KASEKIHORI))
                {
                    ExplainToFirstTimer();
                }

                return;
            }

            StartCoroutine(ShowStartMessage());
        }

        /// <summary>Runs the event script with the explanation, the start message follows when it has ended.</summary>
        private void ExplainToFirstTimer()
        {
            SetState(global::Dpr.DigFossil.DigFossilController.GameState.FirstEvent);
            global::Dpr.EvScript.EvDataManager.Instanse.JumpLabel(
                global::PcPlatform.PcGameText.Lit(12131),
                () => StartCoroutine(ShowStartMessage()));
        }

        /// <summary>Digging is over: the wall comes down and the result message appears.</summary>
        private void FinishDigging()
        {
            // Leave the old state first, the coroutine must be started only once.
            SetState(global::Dpr.DigFossil.DigFossilController.GameState.EndMessageShow);
            StartCoroutine(ResultDirection());
        }

        /// <summary>Closes the finished message once the player presses the button.</summary>
        private void CloseMessageOnPress()
        {
            if (!global::Dpr.DigFossil.DigInput.Dig)
            {
                return;
            }

            audioManager.PlaySe(global::Dpr.DigFossil.DigAudioManager.SeId.Decide);

            // Closing brings the next state, so ours has to be in place before.
            SetState(global::Dpr.DigFossil.DigFossilController.GameState.MessageCloseWait);
            message.Close();
        }

        /// <summary>Makes sure the screen is black and shows the finds after a pause, or leaves when there are none.</summary>
        private void BeginResults()
        {
            // Leave the old state first: the results start once, and leaving the game may set its own state.
            SetState(global::Dpr.DigFossil.DigFossilController.GameState.ResultCommonItemWait);

            void PauseThenShow() => StartCoroutine(WaitForSeconds(toResultBlackIn.x, ShowFinds));

            if (board.IsCheckDigOutAll())
            {
                // The wall did not come down, so nothing has darkened the screen yet.
                var black = global::UnityEngine.Color.black;
                fade.FadeStart(
                    global::Dpr.DigFossil.DigFade.Type.OverUI,
                    new global::UnityEngine.Color(black.r, black.g, black.b, 0f),
                    black,
                    toResultBlackOut.y,
                    PauseThenShow);
            }
            else if (board.IsCheckDigOut())
            {
                PauseThenShow();
            }
            else
            {
                ExitDigFossil(false);
            }
        }

        /// <summary>On the black screen: the items if there are any, then the stone box if it was found.</summary>
        private void ShowFinds()
        {
            if (board.GetDigOutItemCount() <= 0)
            {
                // Something was found and it was no item, which leaves only the box.
                ShowStoneBox();
                return;
            }

            bool hasStoneBox = stoneBoxData != null && stoneBoxData.dugOutOrder > 0;
            if (hasStoneBox)
            {
                ShowItems(ShowStoneBox);
            }
            else
            {
                ShowItems(LeaveWithFinds);
            }
        }

        private void ShowItems(global::System.Action onFinished)
        {
            SetUIAndCamera(global::Dpr.DigFossil.DigCameraManager.CameraSet.ItemResult);

            var black = global::UnityEngine.Color.black;
            fade.FadeStart(
                global::Dpr.DigFossil.DigFade.Type.OverEffect,
                black,
                new global::UnityEngine.Color(black.r, black.g, black.b, 0f),
                toResultBlackIn.y,
                () => StartCoroutine(itemResult.ResultCommonItems(toBoxResultBlackOut, onFinished)));
        }

        private void ShowStoneBox()
        {
            SetState(global::Dpr.DigFossil.DigFossilController.GameState.ResultStoneBox);
            SetUIAndCamera(global::Dpr.DigFossil.DigCameraManager.CameraSet.BoxResult);
            environmentController.SetLight(resultEnvironmentSettings, global::PeriodOfDay.Daytime, 0f, 0f);

            // Comes last: it picks its own camera in this view and may call back at once.
            stoneBoxResult.Start(LeaveWithFinds);
        }

        private void LeaveWithFinds()
        {
            ExitDigFossil(true);
        }
    }
}
