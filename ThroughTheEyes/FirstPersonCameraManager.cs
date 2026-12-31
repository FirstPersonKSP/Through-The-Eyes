using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;

namespace FirstPerson
{
	/// <summary>
	/// Description of FirstPersonCameraManager.
	/// </summary>
	public class FirstPersonCameraManager
	{
		public bool isFirstPerson = false;
		public KerbalEVA currentfpeva = null;
		
		private bool showSightAngle;
		private const float MAX_LATITUDE = 45.0F; // Don't allow further motion than these (degrees)
		private const float MAX_AZIMUTH = 60.0F;
		private FPGUI fpgui;

		private Vector3 eyeOffset = Vector3.forward * -0.1F; // move the eye slightly backwards so that we don't have as many near-plane issues
		private Vector3 headLocation = Vector3.up * .31f; // Where the centre of the head is

		public delegate void delEvtEVA(KerbalEVA eva);
		public event delEvtEVA OnEnterFirstPerson;
		public event delEvtEVA OnExitFirstPerson;

		private static FieldInfo InternalCamera_currentRot = typeof(InternalCamera).GetField("currentRot", BindingFlags.Instance | BindingFlags.NonPublic);
		private static FieldInfo InternalCamera_currentPitch = typeof(InternalCamera).GetField("currentPitch", BindingFlags.Instance | BindingFlags.NonPublic);
		private static FieldInfo FlightCamera_FoRlerp = typeof(FlightCamera).GetField("FoRlerp", BindingFlags.Instance | BindingFlags.NonPublic);
		private static MethodInfo FlightCamera_GetChaseFoR = typeof(FlightCamera).GetMethod("GetChaseFoR", BindingFlags.Instance | BindingFlags.NonPublic);

		private float savedFoV = 0f; // 0 when not in first person

		private FirstPersonCameraManager(){	}
		
		public static FirstPersonCameraManager initialize(bool showSightAngle = true) {
			FirstPersonCameraManager instance = new FirstPersonCameraManager();
			instance.showSightAngle = showSightAngle;

			return instance;
		}

		public void CheckAndSetFirstPerson(Vessel pVessel)
		{
			var kerbalEVA = ThroughTheEyes.GetKerbalEVAFromVessel(pVessel);

			if (kerbalEVA != null)
			{
				if (!isFirstPerson
				    && !pVessel.packed //this prevents altering camera until EVA is unpacked or else various weird effects are possible
				   )
				{
					currentfpeva = kerbalEVA;
					SetFirstPersonCameraSettings (currentfpeva);

					//Enter first person
					FirstPersonEVA.instance.state.Reset (currentfpeva);

					if (OnEnterFirstPerson != null)
						OnEnterFirstPerson (currentfpeva);
				}

				KeyDisabler.instance.disableKey (KeyDisabler.eKeyCommand.CAMERA_NEXT, KeyDisabler.eDisableLockSource.FirstPersonEVA);
			}
			else
			{
				if (isFirstPerson)
				{
					resetCamera(null);
				}

				KeyDisabler.instance.restoreKey (KeyDisabler.eKeyCommand.CAMERA_NEXT, KeyDisabler.eDisableLockSource.FirstPersonEVA);
			}
		}

		Transform GetOrCreateEyeTransform(KerbalEVA eva)
		{
			Transform result = eva.transform.Find("eyeTransform");
			if (result != null) return result;

			result = new GameObject("eyeTransform").transform;
			result.localPosition = getFPCameraPosition(eva);
			result.localRotation = Quaternion.identity;
			result.SetParent(eva.transform, false);

			return result;
		}

		public void SetFirstPersonCameraSettings(KerbalEVA eva)
		{
			FlightCamera flightCam = FlightCamera.fetch;
			InternalCamera internalCam = InternalCamera.Instance;

			// Zooming in first person changes the field of view of the flight camera.
			// This also runs when returning from the map, so don't overwrite the original value.
			if (savedFoV <= 0f)
				savedFoV = flightCam.FieldOfView;

			enableRenderers(eva.transform, false);

			Transform eyeTransform = GetOrCreateEyeTransform(eva);

			flightCam.EnableCamera();
			flightCam.DeactivateUpdate();
			flightCam.transform.parent = eyeTransform;

			internalCam.SetTransform(eyeTransform, true);
			internalCam.EnableCamera();
			internalCam.maxRot = MAX_LATITUDE;
			internalCam.maxPitch = MAX_AZIMUTH;
			internalCam.minPitch = -MAX_AZIMUTH;
			internalCam.minZoom = 1.0f;
			internalCam.enabled = false;

			isFirstPerson = true;
			if (showSightAngle) {
				fpgui = flightCam.gameObject.AddOrGetComponent<FPGUI>();
			}
			
			viewToNeutral();
		}
		
		private void enableRenderers(Transform transform, bool enable) {
			Component[] renderers = transform.GetComponentsInChildren(typeof(Renderer));
			for (int i = 0; i < renderers.Length; i++) {
				Renderer renderer = (Renderer)renderers[i];
				if (renderer.name.Contains("headMesh") ||
				    renderer.name.Contains("eyeball") ||
				    renderer.name.Contains("upTeeth") ||
				    renderer.name.Contains("downTeeth") ||
				    renderer.name.Contains("pupil") ||
					renderer.name.Contains("kerbalGirl_mesh") //Females
				   ) {
					renderer.enabled = enable;
				}
				else if (renderer.sharedMaterial.name.StartsWith("Deferred/DummyForwardShader"))
				{
					// Deferred adds a dummy mesh here to force certain render passes to happen
					// https://github.com/LGhassen/Deferred/blob/328104c6ef9f579594c7c9829a16cf91e65444d5/DeferredKSP/Utils/ForwardRenderingCompatibility.cs
					// https://github.com/LGhassen/Scatterer/issues/238
				}
				else
				{
					const int LAYER_EVA = 17;
					const int LAYER_IVA = 20;
					renderer.gameObject.layer = enable ? LAYER_EVA : LAYER_IVA;
				}
			}
		}

		public void resetCamera(Vessel previousVessel) {
			ReflectedMembers.Initialize ();

			GameObject.Destroy(fpgui);

			if (!isFirstPerson) {
				return;
			}

			Vessel pVessel = FlightGlobals.ActiveVessel;
			FlightCamera flightCam = FlightCamera.fetch;
			InternalCamera internalCam = InternalCamera.Instance;

			internalCam.DisableCamera();
			internalCam.maxRot = 60f;
			internalCam.maxPitch = 60f;
			internalCam.minPitch = -30f;
			internalCam.minZoom = 2.0f;
			internalCam.enabled = true;

			flightCam.ActivateUpdate();
			flightCam.transform.SetParent(flightCam.GetPivot());
			if (savedFoV > 0f) {
				flightCam.SetFoV(savedFoV);
				// KSP stores this when opening the map, and applies it again when it returns to the flight camera.
				if (CameraManager.Instance != null && CameraManager.Instance.existingFlightFoV > 0f)
					CameraManager.Instance.existingFlightFoV = savedFoV;
				savedFoV = 0f;
			}

			// Put the camera back behind the kerbal at once, instead of letting it move there from inside the head.
			// While KSP is still blending to another camera mode it derives the distance and heading from the position
			// of the camera, which would leave it inside the kerbal, so finish that as well.
			flightCam.SetDistanceImmediate(flightCam.Distance);
			flightCam.transform.localRotation = Quaternion.identity;
			if (FlightCamera_FoRlerp != null)
				FlightCamera_FoRlerp.SetValue(flightCam, 1f);
			if (currentfpeva != null && pVessel != null && currentfpeva.vessel == pVessel)
				turnCameraBehind(flightCam, currentfpeva);

			isFirstPerson = false;
			
			KerbalEVA previousEVA = ThroughTheEyes.GetKerbalEVAFromVessel(previousVessel);

			if (previousEVA != null)
			{
				enableRenderers(previousEVA.transform, true);
			}

			//Exit first person

			if (OnExitFirstPerson != null)
				OnExitFirstPerson (currentfpeva);
			currentfpeva = null;

			//Restore stuff that changed in the evacontroller
			if (previousEVA != null) {
				//Axis control settings
				ReflectedMembers.eva_manualAxisControl.SetValue (previousEVA, false);
				ReflectedMembers.eva_cmdRot.SetValue (previousEVA, Vector3.zero);

				//Pack power (from fine controls)
				previousEVA.rotPower = 1f;
				previousEVA.linPower = 0.3f;
			}

			KeyDisabler.instance.restoreAllKeys (KeyDisabler.eDisableLockSource.FirstPersonEVA);
		}

		// Turns the camera to look in the direction of the kerbal, but keeps its height. Walking follows the direction
		// of the camera, so otherwise the kerbal would turn back to where the camera was before entering first person.
		private void turnCameraBehind(FlightCamera flightCam, KerbalEVA eva) {
			// The one that the camera has stored wasn't updated in first person.
			Quaternion frame = flightCam.mode == FlightCamera.Modes.CHASE && FlightCamera_GetChaseFoR != null
				? (Quaternion)FlightCamera_GetChaseFoR.Invoke(flightCam, new object[] { eva.vessel })
				: flightCam.GetCameraFoR(flightCam.FoRMode);

			Vector3 forward = Quaternion.Inverse(frame) * eva.transform.forward;
			if (forward.x * forward.x + forward.z * forward.z < 0.01f)
				return; // Facing straight up or down, such as while floating

			flightCam.camHdg = Mathf.Atan2(forward.x, forward.z);
			flightCam.GetPivot().rotation = frame * Quaternion.AngleAxis(flightCam.camHdg * Mathf.Rad2Deg, Vector3.up)
				* Quaternion.AngleAxis(flightCam.camPitch * Mathf.Rad2Deg, Vector3.right);
		}

		public bool isCameraProperlyPositioned(FlightCamera flightCam) {
			//Not a particularly elegant way to determine if camera isn't crapped by some background stock logic or change view attempts:
			// return Vector3.Distance(flightCam.transform.localPosition, getFPCameraPosition(getFPCameraRotation(), currentfpeva)) < 0.001f;
			return true;
		}
		
		public void update() {
			if (isFirstPerson && fpgui != null) {
				fpgui.yawAngle = (float)InternalCamera_currentRot.GetValue(InternalCamera.Instance);
				fpgui.pitchAngle = -(float)InternalCamera_currentPitch.GetValue(InternalCamera.Instance);
			}

			// the InternalCamera's update function will set the FlightCamera's transform according to InternalSpace rotations
			// But we're actually using InternalCamera in world space, so run the update manually here and then fix the flightcamera transform
			if (isFirstPerson)
			{
				// horrible hack - if right-clicking, force the camera mouse look to true so that the right-click will be interpreted as *unlocking* the mouse
				if (Input.GetMouseButtonDown(1) && !CameraMouseLook.MouseLocked)
				{
					var mouseLocked = typeof(CameraMouseLook).GetField("mouseLocked", BindingFlags.Static | BindingFlags.NonPublic);
					mouseLocked.SetValue(null, true);

					// the flight camera's nearplane is so far away that the normal game logic won't hit the kerbal.  Try to open the PAW here.
					if (!EventSystem.current.IsPointerOverGameObject())
					{
						Ray internalRay = InternalCamera.Instance.GetComponent<Camera>().ScreenPointToRay(Input.mousePosition);
						if (Physics.Raycast(internalRay, out var hoveredPartHitInfo, 2.0f, Part.layerMask.value))
						{
							Part hoveredPart = FlightGlobals.GetPartUpwardsCached(hoveredPartHitInfo.collider.gameObject);

							if (hoveredPart != null && hoveredPart.vessel == FlightGlobals.ActiveVessel)
							{
								UIPartActionController.Instance.SpawnPartActionWindow(hoveredPart);
							}
						}
					}
				}

				InternalCamera.Instance.Update();

				FlightCamera.fetch.transform.localPosition = Vector3.zero;
				FlightCamera.fetch.transform.localRotation = InternalCamera.Instance.transform.localRotation;
			}
		}
		
		public void viewToNeutral() {
			InternalCamera.Instance.ManualReset(true);
		}
		
		private Vector3 getFPCameraPosition(KerbalEVA eva) {
			Vector3 ret = headLocation + eyeOffset;
			if ((eva != null) && (eva.part != null)) {
				List<ProtoCrewMember> c = eva.part.protoModuleCrew;
				if (c != null && c.Count > 0) {
					if (c [0].gender == ProtoCrewMember.Gender.Female) {
						ret += new Vector3 (0, GameSettings.FEMALE_EYE_OFFSET_Y, 0);
						//Female
					}
				}
			}
			return ret;
		}
	}
}
