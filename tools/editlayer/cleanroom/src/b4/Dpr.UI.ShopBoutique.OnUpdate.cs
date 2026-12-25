namespace Dpr.UI
{
    public partial class ShopBoutique
    {
        protected void OnUpdate(float deltaTime)
        {
            // Before the buttons: one of them may close the window, and no model may be loaded after that.
            UpdateModelView(deltaTime);

            if (global::Dpr.UI.UIManager.Instance.GetCurrentUIWindow<global::Dpr.UI.UIWindow>() != this)
            {
                return;
            }

            // The model can be turned under a message too, so it comes before the message check.
            bool isTurningModel = _modelView.OnUpdate(deltaTime, _input);
            if (isTurningModel || IsActiveMessageWindow())
            {
                return;
            }

            if (IsPushButton(global::Dpr.UI.UIManager.ButtonPlusMinus))
            {
                SwitchModelLook();
            }
            else if (IsPushButton(global::Dpr.UI.UIManager.ButtonB))
            {
                OnCancel();
            }
            else if (IsPushButton(global::Dpr.UI.UIManager.ButtonA))
            {
                OnDecidedSelectItem();
            }
            else
            {
                UpdateSelect(deltaTime, 10, false);
            }
        }

        // Changes the model between its field and its battle look.
        private void SwitchModelLook()
        {
            _modelType = _modelType == global::Dpr.UI.CharacterModelView.Param.ModelType.Field
                ? global::Dpr.UI.CharacterModelView.Param.ModelType.Battle
                : global::Dpr.UI.CharacterModelView.Param.ModelType.Field;

            // Off before loading starts: the model may be there at once, which turns it on again.
            _input.inputEnabled = false;
            SetupModelView(() => _input.inputEnabled = true);
        }
    }
}
