using UnityEngine;

namespace Dpr.UI
{
    public partial class ZukanMovingSoundWave
    {
        public void OnUpdate(float deltaTime, global::Audio.AudioInstance audioInstance)
        {
            // Ours: one shipped step per whole 30 Hz tick of this rendered frame.
            int ticks = global::PcPlatform.PcFrameClock.Ticks;
            for (int n = 0; n < ticks; n++)
            {
                float decibel = audioInstance != null
                    ? GetRTPCValue(audioInstance, global::AK.GAME_PARAMETERS.POKEDEXWAVE)
                    : _minDecibel;
                float height = Mathf.Lerp(0f, _maxHeight, ToLevelValue(decibel));
                float speed = _speed;

                foreach (Point point in _pointQueue)
                {
                    point.pos.x = point.pos.x - speed;
                }

                while (_pointQueue.Count > 0 && _pointQueue.Peek().pos.x < 0f)
                {
                    _pointQueue.Dequeue();
                }

                float interval = speed / 3f;
                if (height > 0f)
                {
                    Point p0 = new Point();
                    p0.pos = new Vector2(interval * 0f + 1280f, 0f);
                    _pointQueue.Enqueue(p0);
                    Point p1 = new Point();
                    p1.pos = new Vector2(interval * 1f + 1280f, height);
                    _pointQueue.Enqueue(p1);
                    Point p2 = new Point();
                    p2.pos = new Vector2(interval * 2f + 1280f, -height);
                    _pointQueue.Enqueue(p2);
                }
                else
                {
                    Point p = new Point();
                    p.pos = new Vector2(interval * 2f + 1280f, 0f);
                    _pointQueue.Enqueue(p);
                }
            }
        }
    }
}
