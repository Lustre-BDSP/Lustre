// Clean-room implementation of Dpr.EvScript.EvDataManager.EvCmd_HIT_DOOR_ANIME_WAIT() and EvCmd_DOOR_ENABLE_SET(), written only from
// the clean-room batch 2 spec,
// the clean-room batch 2 spec and its interface.

namespace Dpr.EvScript
{
    public partial class EvDataManager
    {
        /// <summary>Waits for the used door's animation; true = done, false = call again next frame.</summary>
        private bool EvCmd_HIT_DOOR_ANIME_WAIT()
        {
            // Unity-alive selected door object.
            if (_selectDoorObject != null)
            {
                return _selectDoorObject.isCompleted;
            }

            // Warp door entity missing or destroyed (Unity == test).
            if (_worpEventData.Entity == null)
            {
                return true;
            }

            return _worpEventData.Entity.isCompleted;
        }

        /// <summary>Enables (flag != 0) or disables a named door; always completes at once.</summary>
        private bool EvCmd_DOOR_ENABLE_SET()
        {
            // Name, then flag, then the lookup; fewer than 3 arguments throws IndexOutOfRangeException.
            string name = GetArgString(_evData, _evArg[1]);
            int flag = GetArgInt(_evArg[2]);

            // Door type (or subclass) and Unity-alive.
            global::FieldEventDoorEntity door = FindEventEntity(name) as global::FieldEventDoorEntity;
            if (door != null)
            {
                door.doorEnable = flag != 0;
            }

            return true;
        }
    }
}
