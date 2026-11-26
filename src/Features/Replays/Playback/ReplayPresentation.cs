using System;
using System.Collections.Generic;
#if LEGATO_BEFORE_MULTIPLAYER
using IPA.Utilities;
#endif
using ScoreSaber.Features.Replays.Compatibility;
using UnityEngine;

namespace ScoreSaber.Features.Replays.Playback {
    internal sealed class ReplayPresentation : IDisposable {
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly PlayerController _player;
        private Camera _ownedDesktopCamera;
        private MainCamera _originalMainCamera;
        private Camera _originalCamera;
        private bool _mainCameraEnabled;
        private bool _mainCameraActive;
        private bool _headWasOverridden;
        private GameObject _frameCapture;
        private int _previousCaptureFramerate;
        private RenderTexture _previousTargetTexture;
#else
        private readonly PlayerVRControllersManager _controllers;
#endif
        private readonly List<AudioListener> _disabledListeners = new List<AudioListener>();
        private readonly Dictionary<Behaviour, bool> _fpfcControllerStates = new Dictionary<Behaviour, bool>();
        private readonly Camera2ReplaySource _camera2Source = new Camera2ReplaySource();
#if !LEGATO_BEFORE_MULTIPLAYER
        private Behaviour _focusCapture;
        private bool _focusCaptureWasEnabled;
        private bool _leftWasAutoplay;
        private bool _rightWasAutoplay;
#endif
        private bool _leftWasActive;
        private bool _rightWasActive;
        private bool _leftWasEnabled;
        private bool _rightWasEnabled;
        private bool _sabersPrepared;
        private AudioListener _replayListener;
        private bool _replayListenerWasEnabled;
        private bool _createdReplayListener;
        private bool _cursorReleased;
        private CursorLockMode _previousCursorLockState;
        private bool _previousCursorVisible;
        private Camera _spectatorCamera;
        private bool _reportedSpectatorRecovery;
        private Legato.XR.CameraPoseTracking _spectatorTracking;

#if LEGATO_BEFORE_MULTIPLAYER
        public ReplayPresentation(PlayerController player) {
            _player = player;
        }

        public Camera CreateDesktopCamera(MainCamera source) {
            _originalMainCamera = source;
            _originalCamera = source.camera;
            _mainCameraEnabled = source.enabled;
            _mainCameraActive = source.gameObject.activeSelf;
            var cameraObject = new GameObject("RecorderCamera");
            cameraObject.transform.SetParent(source.transform.parent, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.CopyFrom(source.camera);
            UnityEngine.XR.XRDevice.DisableAutoXRCameraTracking(camera, true);
            _ownedDesktopCamera = camera;
            return camera;
        }

        public void StartFrameCapture(Camera camera, string outputPath) {
            _previousCaptureFramerate = Time.captureFramerate;
            _previousTargetTexture = camera.targetTexture;
            _frameCapture = new GameObject("Replay Frame Capture");
            _frameCapture.SetActive(false);
            _frameCapture.transform.SetParent(camera.transform, false);
            var recorder = _frameCapture.AddComponent<ScreenshotRecorder>();
            recorder.SetField("_camera", camera);
            recorder.SetField("_folder", outputPath);
            recorder.SetField("_recordingType", ScreenshotRecorder.RecordingType.Sequence);
            _frameCapture.SetActive(true);
        }

        private VRController LeftController => _player.leftSaber._vrController;
        private VRController RightController => _player.rightSaber._vrController;
#else
        public ReplayPresentation(PlayerVRControllersManager controllers) {
            _controllers = controllers;
        }

        private VRController LeftController => _controllers.leftHandVRController;
        private VRController RightController => _controllers.rightHandVRController;
#endif

        public void PrepareSpectatorCamera(Camera camera) {
            _spectatorCamera = camera;
            camera.stereoTargetEye = StereoTargetEyeMask.Both;
            camera.targetTexture = null;
            _spectatorTracking = new Legato.XR.CameraPoseTracking(camera);
            Plugin.Log.Info($"Replay spectator: camera={camera.name}, xrEnabled={UnityEngine.XR.XRSettings.enabled}, offset={camera.transform.parent.position}");
        }

        public void MaintainSpectatorCamera(bool fpfcEnabled) {
            if (_spectatorCamera == null || fpfcEnabled || !UnityEngine.XR.XRSettings.enabled) return;

            // A transient XR display stop must not permanently disable the replay's headset view.
            if (!_spectatorCamera.enabled) {
                _spectatorCamera.enabled = true;
                if (!_reportedSpectatorRecovery) {
                    _reportedSpectatorRecovery = true;
                    Plugin.Log.Info("Restored VR replay spectator camera after it was disabled");
                }
            }
            _spectatorTracking?.EnsureEnabled();
        }

        public void PrepareSabers() {
            var left = LeftController;
            var right = RightController;
#if LEGATO_BEFORE_MULTIPLAYER
            _leftWasActive = _player.leftSaber.gameObject.activeSelf;
            _rightWasActive = _player.rightSaber.gameObject.activeSelf;
#else
            _leftWasActive = left.gameObject.activeSelf;
            _rightWasActive = right.gameObject.activeSelf;
#endif
            _leftWasEnabled = left.enabled;
            _rightWasEnabled = right.enabled;
#if LEGATO_BEFORE_MULTIPLAYER
            left.enabled = false;
            right.enabled = false;
            _headWasOverridden = _player._overrideHeadPos;
            Legato.XR.ManualVrControl.ApplySaberVisibility(_player, true, true);
#else
            _leftWasAutoplay = Legato.XR.ManualVrControl.Autoplay(left);
            _rightWasAutoplay = Legato.XR.ManualVrControl.Autoplay(right);

            _focusCapture = Legato.XR.ManualVrControl.FocusCapture(_controllers);
            if (_focusCapture != null) {
                _focusCaptureWasEnabled = _focusCapture.enabled;
                _focusCapture.enabled = false;
            }

            Legato.XR.ManualVrControl.Prepare(_controllers);
            left.gameObject.SetActive(true);
            right.gameObject.SetActive(true);
#endif
            _sabersPrepared = true;
            Plugin.Log.Info($"Replay saber controllers: left={left.gameObject.activeInHierarchy}, right={right.gameObject.activeInHierarchy}");
        }

        public void AttachAudioListener(Camera replayCamera) {
            foreach (var listener in Resources.FindObjectsOfTypeAll<AudioListener>()) {
                if (listener != null && listener.isActiveAndEnabled && listener.gameObject != replayCamera.gameObject) {
                    _disabledListeners.Add(listener);
                    listener.enabled = false;
                }
            }

            _replayListener = replayCamera.GetComponent<AudioListener>();
            if (_replayListener == null) {
                _replayListener = replayCamera.gameObject.AddComponent<AudioListener>();
                _createdReplayListener = true;
            } else {
                _replayListenerWasEnabled = _replayListener.enabled;
            }
            _replayListener.enabled = true;
            Plugin.Log.Info($"Replay audio listener: {_replayListener.name}");
        }

        public void SuppressFpfcCameraInput(Camera camera) {
            if (camera == null) return;
#if BSIPA_MODS
            var flight = DesktopSettings.Flight;
            if (flight != null) {
                if (!_fpfcControllerStates.ContainsKey(flight)) {
                    _fpfcControllerStates.Add(flight, flight.enabled);
                    foreach (var pointer in Resources.FindObjectsOfTypeAll<UnityEngine.EventSystems.BaseInputModule>()) {
                        if (pointer == null || pointer.GetType().FullName != "IPA.Desktop.DesktopPointerInput") continue;
                        _fpfcControllerStates.Add(pointer, pointer.enabled);
                        pointer.enabled = false;
                    }
                }
                flight.enabled = false;
            }
#endif
            foreach (var component in camera.GetComponents<MonoBehaviour>()) {
                if (component == null) continue;
                var typeName = component.GetType().FullName;
                if (typeName != "SiraUtil.Tools.FPFC.SimpleCameraController" && typeName != "FirstPersonFlyingController") continue;
                var controller = (Behaviour)component;
                if (!_fpfcControllerStates.ContainsKey(controller)) {
                    _fpfcControllerStates.Add(controller, controller.enabled);
                    Plugin.Log.Info($"Suppressing FPFC camera input on {camera.name}");
                }
                if (controller.enabled) controller.enabled = false;
            }
        }

        public void UpdateCameraPose(Transform origin, Vector3 localPosition, Quaternion localRotation) =>
            _camera2Source.UpdateFromOrigin(origin, localPosition, localRotation);

        public void UpdateCameraWorldPose(Vector3 position, Quaternion rotation) =>
            _camera2Source.UpdateWorld(position, rotation);

        public void ReleaseFpfcCursor(bool fpfcEnabled) {
            if (!fpfcEnabled) return;
            if (!_cursorReleased) {
                _previousCursorLockState = Cursor.lockState;
                _previousCursorVisible = Cursor.visible;
                _cursorReleased = true;
            }
            if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
            if (!Cursor.visible) Cursor.visible = true;
        }

        public void Dispose() {
            if (_cursorReleased) {
                Cursor.lockState = _previousCursorLockState;
                Cursor.visible = _previousCursorVisible;
            }
            _camera2Source.Dispose();
            foreach (var pair in _fpfcControllerStates) {
                if (pair.Key != null) pair.Key.enabled = pair.Value;
            }
            _fpfcControllerStates.Clear();
            if (_replayListener != null) {
                if (_createdReplayListener) UnityEngine.Object.Destroy(_replayListener);
                else _replayListener.enabled = _replayListenerWasEnabled;
            }
            foreach (var listener in _disabledListeners) {
                if (listener != null) listener.enabled = true;
            }
            _disabledListeners.Clear();

#if LEGATO_BEFORE_MULTIPLAYER
            if (_frameCapture != null) {
                _frameCapture.SetActive(false);
                if (_ownedDesktopCamera != null) _ownedDesktopCamera.targetTexture = _previousTargetTexture;
                Time.captureFramerate = _previousCaptureFramerate;
                UnityEngine.Object.Destroy(_frameCapture);
            }
            if (_originalMainCamera != null) {
                _originalMainCamera._camera = _originalCamera;
                _originalMainCamera.enabled = _mainCameraEnabled;
                _originalMainCamera.gameObject.SetActive(_mainCameraActive);
            }
            if (_ownedDesktopCamera != null) UnityEngine.Object.Destroy(_ownedDesktopCamera.gameObject);
            if (_spectatorCamera != null) UnityEngine.Object.Destroy(_spectatorCamera.transform.parent.gameObject);
            if (!_sabersPrepared || _player == null) return;
#else
            if (!_sabersPrepared || _controllers == null) return;
#endif
            var left = LeftController;
            var right = RightController;
            if (left != null) {
#if !LEGATO_BEFORE_MULTIPLAYER
                Legato.XR.ManualVrControl.SetAutoplay(left, _leftWasAutoplay);
#endif
                left.enabled = _leftWasEnabled;
#if !LEGATO_BEFORE_MULTIPLAYER
                left.gameObject.SetActive(_leftWasActive);
#endif
            }
            if (right != null) {
#if !LEGATO_BEFORE_MULTIPLAYER
                Legato.XR.ManualVrControl.SetAutoplay(right, _rightWasAutoplay);
#endif
                right.enabled = _rightWasEnabled;
#if !LEGATO_BEFORE_MULTIPLAYER
                right.gameObject.SetActive(_rightWasActive);
#endif
            }
#if LEGATO_BEFORE_MULTIPLAYER
            _player._overrideHeadPos = _headWasOverridden;
            if (_player.leftSaber != null) _player.leftSaber.gameObject.SetActive(_leftWasActive);
            if (_player.rightSaber != null) _player.rightSaber.gameObject.SetActive(_rightWasActive);
#else
            if (_focusCapture != null) _focusCapture.enabled = _focusCaptureWasEnabled;
#endif
        }
    }
}
