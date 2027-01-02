#if !SWITCH
// PC platform layer: what makes a visible wild Pokemon (PcRoaming) walk by itself: its controller, its model and the manager of all of
// them. They are built on the game's own walkers of the Grand Underground (UgPokeController / UgWalkingAIManager), an arrangement
// taken over from uDPRE 0.5.15. What the Pokemon does is in PcRoamWander (strolls, notices the player) and PcRoamFound (runs at
// the player); both share PcRoamState.
using System.Collections.Generic;
using Dpr.Field.Walking;
using UnityEngine;

namespace PcPlatform
{
	// The controller PcRoamWalking adds to each visible wild Pokemon: the Underground symbol's controller with the roaming states.
	public class PcRoamController : UgPokeController
	{
		public override void AISetting()
		{
			AI.AddState<PcRoamWander>();
			AI.AddState<PcRoamFound>();
		}

		public override AIModel CreateAIModel()
		{
			return new PcRoamModel(this);
		}

		public override void MyLateUpdate(float deltaTime)
		{
			model.collisionModel.LateUpdate(deltaTime);
		}

		public override void CheckAttribute() { }

		public PcRoamController() { }
	}

	// Where it lives and how it behaves (PcRoaming.SetUpRoaming).
	public class PcRoamModel : AIModel
	{
		public List<Vector3> entrancePosition = new List<Vector3>();
		public Vector3 InitPos;
		public bool chases = true;      // may notice the player and run at them (PcRoamFound)
		public float noticeAfter;       // Time.unscaledTime before which it does not notice them
		public bool water;
		public bool frozen;             // stands still
		public float sight = 5f;        // how far, and how far to a side (degrees), it notices the player; an Alpha sees more
		public float sightAngle = 30f;
		public float chaseReach = 3f;   // how far past its home range it runs after them
		public System.Action noticed;   // it noticed them (PcRoamFound begins)
		public bool after;              // ... and runs after them now
		public int prey = -1;           // ... after whom: -1 this player, else another one of the session (its slot)
		public bool rounds;             // it walks round what stands in its way while it chases (an Alpha), instead of stopping there
		public float side = 1f;         // ... by which side, and until when it keeps to that
		public float sideUntil;
		public PcLivelyField.Life life;	// rests, eats, sleeps, looks at the player (option "lively"); null while that is off
		public System.Func<PcLivelyField.Life> newLife;	// makes it; asked again when the option is switched
		public int lifeOf;				// the PcLivelyField.Switched it was asked for

		/// <summary>It sleeps: whatever notices the player asks this first (a sleeping one stays asleep).
		/// Always false while the option is off.</summary>
		public bool Asleep { get { return life != null && PcLivelyField.On && life.Asleep; } }

		public global::Ug.MoveType moveType { get { return water ? global::Ug.MoveType.Water : global::Ug.MoveType.Ground; } }

		public PcRoamModel(WalkingCharacterController controller) : base(controller) { }

		public override void Destroy()
		{
			base.Destroy();
			life = null;
			entrancePosition.Clear();
		}
	}

	// The walking manager of the visible wild Pokemon: UgWalkingAIManager with PcRoamController.
	public class PcRoamWalking : UgWalkingAIManager
	{
		protected override WalkingCharacterController AddController(GameObject go)
		{
			return go.AddComponent<PcRoamController>();
		}

		public PcRoamWalking() { }
	}
}
#endif
