// MANUAL (edit layer): keep the normal command dispatch, including Luminescent's extra commands.
// The PC keyboard can answer after the command returned. Consume that answer on the next poll.
namespace Dpr.EvScript {
internal partial class patch_EvDataManager : global::Dpr.EvScript.EvDataManager
{
	// Only one modal keyboard can be open. Track the event manager that actually started it.
	static EvDataManager s_naming__m043;

	public static bool UpdateEvdata__m043(global::Dpr.EvScript.EvDataManager __recv, int cmd)
	{
		var command = (EvCmdID.NAME)cmd;
		bool naming = command == EvCmdID.NAME._NAMEIN_POKE;
		if (object.ReferenceEquals(s_naming__m043, __recv))
		{
			if (naming && __recv._softwareKeyboardSubState != 0) return false;
			s_naming__m043 = null;
			// The callback already wrote the result (including cancellation). Dispatching
			// the same command again at state zero would open another keyboard.
			if (naming) return true;
		}

		bool starting = naming && __recv._softwareKeyboardSubState == 0;
		bool done = global::Lumi.LumiMode.On ? global::Lumi.EvCmd.RunEvCmdExtended(__recv, command) : __recv.RunEvCmd(cmd);
		if (starting && !done && __recv._softwareKeyboardSubState != 0)
			s_naming__m043 = __recv;
		return done;
	}
}
}
