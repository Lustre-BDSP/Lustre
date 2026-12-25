// MANUAL (edit layer, ours): the train stands exactly at the platform at any frame rate. The game reckons the time it runs at top speed
// in steps of 1/30 s; here the real frame time is used (uDPR has the same correction). FieldEventTrainEntity.OnUpdate, where the
// speeding up ends: an entry hook keeps deltaTime (wrap hooks get no method arguments); MoveTime#1/4 starts the running phase and gets
// our time, MoveTime#2/4 starts the wait for the arrival, which follows from it.
public static class patch_FieldEventTrainEntity_m106
{
	[global::System.ThreadStatic] static float s_dt;
	[global::System.ThreadStatic] static float s_moveTime;

	public static void Entry__m106(global::FieldEventTrainEntity self, float deltaTime) { s_dt = deltaTime; }

	static float CommonParam(int row) => global::GameData.DataManager.FieldCommonParam[row].param;   // 147 deceleration time, 148 top speed

	/// <summary>
	/// Starts the train's run at top speed. How long it runs is reckoned with the real frame time, so that the brakes
	/// bring it to a stand exactly at the platform at any frame rate.
	/// </summary>
	public static void MoveRate__m106(global::Dpr.FieldFloatMove __recv, float target, float time, global::FieldEventTrainEntity self)
	{
		float brakeTime = CommonParam(147);
		float topSpeed = CommonParam(148);
		if (topSpeed > 0f)
		{
			const float gameStep = 1f / 30f;
			float step = gameStep * global::PcPlatform.PcFrameClock.FramesOf(s_dt > 0f ? s_dt : gameStep);
			float platform = self.ToWorldValue(self.TrainPosListZ[self.NextPosIndex]);
			float wayToGo = global::System.Math.Abs(platform - self.worldPosition.z);
			time = global::System.Math.Max(0f, (wayToGo - BrakingDistance(topSpeed, brakeTime, step)) / topSpeed + step);
		}
		s_moveTime = time;
		__recv.MoveTime(target, time);
	}

	// While braking the speed falls evenly to 0, but the train moves once per step: the way is a sum, not an integral.
	static float BrakingDistance(float topSpeed, float brakeTime, float step)
	{
		if (brakeTime <= 0f || step <= 0f)
			return 0f;
		const double tolerance = 0.0001;    // 2 s in steps of 1/30 s are 60 steps, whatever the division says
		double steps = (double)brakeTime / step;
		double whole = global::System.Math.Floor(steps + tolerance);
		double begun = global::System.Math.Ceiling(steps - tolerance);
		return (float)(topSpeed * step * (whole * (whole + 1) / 2 / steps + (begun - whole)));
	}

	public static void WaitArrival__m106(global::Dpr.FieldFloatMove __recv, float target, float time, global::FieldEventTrainEntity self)
	{
		float decTime = CommonParam(147);
		__recv.MoveTime(target, global::UnityEngine.Mathf.Max(0f, decTime + s_moveTime + -1.5f));
	}
}
