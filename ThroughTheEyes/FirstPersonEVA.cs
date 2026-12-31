using System;
using System.Collections.Generic;
using UnityEngine;

namespace FirstPerson
{
	//TODO place the camera at correct position of a ragdolled kerbal (depend on helmet transform position?)
    
	[KSPAddon(KSPAddon.Startup.Flight, false)]
	public class FirstPersonEVA : MonoBehaviour
	{
		public static FirstPersonEVA instance = null;

		public FirstPersonCameraManager fpCameraManager;
		public FPNavBall fpNavBall;
		public FPStateFloating fpStateFloating;
		public FPStateWalkRun fpStateWalkRun;

		internal event EventHandler OnUpdate;
		internal event EventHandler OnFixedUpdate;
		internal event EventHandler OnLateUpdate;
    	
		bool forceEVA;
		KeyCode toggleFirstPersonKey;
		KeyBinding resetivacamerabinding;
		Vessel lastHookedVessel = null;

		private const float mouseViewSensitivity = 3000f; //TODO take into account in-game mouse view sensitivity
		public EVAIVAState state = new EVAIVAState();

		private bool needCamReset = false;
		private bool stopTouchingCamera = false;

		//The keys to open construction mode, while they are taken away from KSP.
		private KeyCodeExtended savedConstructionPrimary;
		private KeyCodeExtended savedConstructionSecondary;
		private bool constructionKeyBlocked = false;

		public FirstPersonEVA() { } 
		
		private void onVesselDestroy(Vessel v) {
			if (FlightGlobals.fetch == null)
				return;
			
			if (v != null && v == FlightGlobals.ActiveVessel && fpCameraManager.isFirstPerson) {
				fpCameraManager.resetCamera (v);
			}

			KeyDisabler.instance.restoreAllKeys (KeyDisabler.eDisableLockSource.FirstPersonEVA);
		}
		
		private void onVesselSwitching(Vessel from, Vessel to) {
			fpCameraManager.resetCamera((Vessel)from);
			lastHookedVessel = null;

			if (to != null && ThroughTheEyes.GetKerbalEVAFromVessel(to) != null) {
				CameraManager.Instance.SetCameraFlight();
			}

			KeyDisabler.instance.restoreAllKeys (KeyDisabler.eDisableLockSource.FirstPersonEVA);
		}
			
		private void onMapExited() {
			//When exitting map view an attempt to set 1st person camera in the same update cycle is overridden with some stock camera handling
			//so we have to set flag to reset 1st person camera a bit later
			needCamReset = true; 
		}

		private void onSceneLoadRequested(GameScenes scene) {
			//This is needed to avoid fighting stock camera during "Revert to launch" as that causes NullRefences in Unity breaking the revert process
			stopTouchingCamera = true;
			if (fpCameraManager != null && fpCameraManager.isFirstPerson)
			{
				KSPLog.print ("TTE: Resetting because of scene change.");
				fpCameraManager.resetCamera (fpCameraManager.currentfpeva.vessel);
			}

			KeyDisabler.instance.restoreAllKeys (KeyDisabler.eDisableLockSource.FirstPersonEVA);
		}
		
		void Start()
		{
			instance = this;
			OnUpdate = null;
			OnFixedUpdate = null;
			OnLateUpdate = null;
			lastHookedVessel = null;

			forceEVA = ConfigUtil.ForceEVA();
			toggleFirstPersonKey = ConfigUtil.ToggleFirstPersonKey(KeyDisabler.instance.GetSavedKeyCodes(KeyDisabler.eKeyCommand.CAMERA_MODE)[0]);

			stopTouchingCamera = false;
			
			fpCameraManager = FirstPersonCameraManager.initialize(ConfigUtil.ShowSightAngle());
			fpNavBall = new FPNavBall (this);
			fpStateFloating = new FPStateFloating (this);
			fpStateWalkRun = new FPStateWalkRun (this);
 			
			//We unbind the main one, so this allows us to still read the key state.
			resetivacamerabinding = new KeyBinding ();
			KeyCode[] resetcameracodes = KeyDisabler.instance.GetSavedKeyCodes (KeyDisabler.eKeyCommand.CAMERA_NEXT);
			resetivacamerabinding.primary = new KeyCodeExtended(resetcameracodes [0]);
			resetivacamerabinding.secondary = new KeyCodeExtended(resetcameracodes [1]);

			GameEvents.onVesselDestroy.Add(onVesselDestroy);
			/*GameEvents.onCrewKilled.Add((v) => {
           		fpCameraManager.resetCamera(null);
			});*/

			GameEvents.onVesselSwitching.Add(onVesselSwitching);
			GameEvents.OnMapExited.Add(onMapExited);
			GameEvents.onGameSceneLoadRequested.Add(onSceneLoadRequested);
		}

		//KSP uses the same key (I) to open construction mode as this mod to go down with the jetpack.
		//Only take it away while the key is held, so that it can't end up in the settings file.
		void updateConstructionKey()
		{
			KeyBinding binding = GameSettings.EVA_CONSTRUCTION_MODE_TOGGLE;

			if (constructionKeyBlocked) {
				//KSP reacts to releasing the key, so wait until the frame after that.
				if (!isHeldOrReleased (savedConstructionPrimary) && !isHeldOrReleased (savedConstructionSecondary))
					restoreConstructionKey ();
				return;
			}

			if (!fpCameraManager.isFirstPerson || fpCameraManager.currentfpeva == null || !fpCameraManager.currentfpeva.JetpackDeployed)
				return;
			if ((ExtendedInput.GetKey (binding.primary) && isJetpackKey (binding.primary))
			    || (ExtendedInput.GetKey (binding.secondary) && isJetpackKey (binding.secondary))) {
				savedConstructionPrimary = binding.primary;
				savedConstructionSecondary = binding.secondary;
				binding.primary = new KeyCodeExtended (KeyCode.None);
				binding.secondary = new KeyCodeExtended (KeyCode.None);
				constructionKeyBlocked = true;
			}
		}

		void restoreConstructionKey()
		{
			if (!constructionKeyBlocked)
				return;
			GameSettings.EVA_CONSTRUCTION_MODE_TOGGLE.primary = savedConstructionPrimary;
			GameSettings.EVA_CONSTRUCTION_MODE_TOGGLE.secondary = savedConstructionSecondary;
			constructionKeyBlocked = false;
		}

		static bool isHeldOrReleased(KeyCodeExtended key)
		{
			return ExtendedInput.GetKey (key) || ExtendedInput.GetKeyUp (key);
		}

		static bool isJetpackKey(KeyCodeExtended key)
		{
			KeyBinding[] bindings = {
				GameSettings.TRANSLATE_UP, GameSettings.TRANSLATE_DOWN, GameSettings.TRANSLATE_LEFT,
				GameSettings.TRANSLATE_RIGHT, GameSettings.TRANSLATE_FWD, GameSettings.TRANSLATE_BACK,
				GameSettings.PITCH_UP, GameSettings.PITCH_DOWN, GameSettings.YAW_LEFT,
				GameSettings.YAW_RIGHT, GameSettings.ROLL_LEFT, GameSettings.ROLL_RIGHT
			};
			for (int i = 0; i < bindings.Length; ++i) {
				if (bindings [i].primary.code == key.code || bindings [i].secondary.code == key.code)
					return key.code != KeyCode.None;
			}
			return false;
		}

		//Construction mode uses the same key (C) for angle snap.
		static bool isConstructionModeOpen()
		{
			EVAConstructionModeController controller = EVAConstructionModeController.Instance;
			return controller != null && controller.IsOpen && controller.panelMode == EVAConstructionModeController.PanelMode.Construction;
		}

		//KSP also reacts to the camera key in construction mode, and starts moving its own camera again.
		//That can't work while the camera is attached to the kerbal, so take the key away as long as both are active.
		void updateCameraModeKey()
		{
			if (fpCameraManager.isFirstPerson && isConstructionModeOpen ())
				KeyDisabler.instance.disableKey (KeyDisabler.eKeyCommand.CAMERA_MODE, KeyDisabler.eDisableLockSource.FirstPersonEVA);
			else
				KeyDisabler.instance.restoreKey (KeyDisabler.eKeyCommand.CAMERA_MODE, KeyDisabler.eDisableLockSource.FirstPersonEVA);
		}

		void OnDestroy()
        {
			restoreConstructionKey ();

			GameEvents.onVesselDestroy.Remove(onVesselDestroy);
			/*GameEvents.onCrewKilled.Add((v) => {
           		fpCameraManager.resetCamera(null);
			});*/

			GameEvents.onVesselSwitching.Remove(onVesselSwitching);
			GameEvents.OnMapExited.Remove(onMapExited);
			GameEvents.onGameSceneLoadRequested.Remove(onSceneLoadRequested);

		}

		void Update()
		{
			Vessel pVessel = FlightGlobals.ActiveVessel;
			FlightCamera flightCam = FlightCamera.fetch;

			updateConstructionKey ();
			updateCameraModeKey ();

			if (pVessel == null)
				return;

			if (!pVessel.packed && pVessel.loaded && pVessel != lastHookedVessel) {
				lastHookedVessel = pVessel;

				

				//KSPLog.print (string.Format("{0} switched to, hooking vessel for general hooks.", pVessel.GetName()));
				EVABoundFix.Hook (ThroughTheEyes.GetKerbalEVAFromVessel(pVessel));
			}

			if (fpCameraManager.isFirstPerson && needCamReset) {
				fpCameraManager.isFirstPerson = false;
				fpCameraManager.CheckAndSetFirstPerson(pVessel);
			}
			needCamReset = false;

			if (HighLogic.LoadedSceneIsFlight && pVessel != null && pVessel.isActiveVessel && pVessel.state != Vessel.State.DEAD && !stopTouchingCamera) {
				if (forceEVA || fpCameraManager.isFirstPerson) {
					if (!fpCameraManager.isCameraProperlyPositioned(flightCam)) {
						fpCameraManager.isFirstPerson = false;
					}
					fpCameraManager.CheckAndSetFirstPerson(pVessel);
				} 
                if (!ThroughTheEyes.CheckControlLocks() && !forceEVA) {
					if (Input.GetKeyDown(toggleFirstPersonKey) && !isConstructionModeOpen()) {
						if (!fpCameraManager.isFirstPerson) {
							fpCameraManager.CheckAndSetFirstPerson(pVessel);
						} else {
							fpCameraManager.resetCamera(pVessel);
						}
					}
				}

				fpCameraManager.update();
			}

			if (fpCameraManager.isFirstPerson && resetivacamerabinding.GetKeyDown ()) {
				fpCameraManager.viewToNeutral ();
			}

			if (OnUpdate != null)
				OnUpdate (this, null);
		}

		void FixedUpdate()
		{
			if (OnFixedUpdate != null)
				OnFixedUpdate (this, null);
		}

		void LateUpdate()
		{
			if (OnLateUpdate != null)
				OnLateUpdate (this, null);
		}
	}
    
}
