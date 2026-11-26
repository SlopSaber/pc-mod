using IPA.Utilities;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Replays.Format;
#if BSIPA_MODS
using IFPFCSettings = ScoreSaber.Features.Replays.Playback.DesktopSettings;
#else
using SiraUtil.Tools.FPFC;
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.Playback {
    internal class PosePlayer : TimeSynchronizer, IInitializable, ITickable, IScroller, IDisposable {
        private int _nextIndex = 0;
        private readonly MainCamera _mainCamera;
        private readonly SaberManager _saberManager;
        private readonly List<VRPoseGroup> _poses;
        private readonly IFPFCSettings _fpfcSettings;
        private readonly RoomSettings _roomSettings;
        private readonly SettingsService _settings;
        private readonly ReplayPresentation _presentation;
        private readonly IReturnToMenuController _returnToMenuController;
        public event Action<VRPoseGroup> DidUpdatePose;
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly PlayerController _playerTransforms;
#else
        private PlayerTransforms _playerTransforms;
#endif
        private Camera _spectatorCamera;
        private Camera _desktopCamera;
        private bool _saberEnabled = true;
        private Vector3 _spectatorOffset;

#if LEGATO_BEFORE_MULTIPLAYER
        public PosePlayer(ReplayFile file, MainCamera mainCamera, SaberManager saberManager, IReturnToMenuController returnToMenuController,
            IFPFCSettings fpfcSettings, PlayerController playerTransforms, RoomSettings roomSettings, SettingsService settings) {
            _presentation = new ReplayPresentation(playerTransforms);
#else
        public PosePlayer(ReplayFile file, MainCamera mainCamera, SaberManager saberManager, IReturnToMenuController returnToMenuController, IFPFCSettings fpfcSettings, PlayerTransforms playerTransforms, RoomSettings roomSettings, SettingsService settings, PlayerVRControllersManager controllers) {
            _presentation = new ReplayPresentation(controllers);
#endif
            _fpfcSettings = fpfcSettings;

            _mainCamera = mainCamera;
            _saberManager = saberManager;
            _poses = file.poseKeyframes;
            _returnToMenuController = returnToMenuController;
            _spectatorOffset = new Vector3(0f, 0f, -2f);
            _roomSettings = roomSettings;
            _settings = settings;
            _playerTransforms = playerTransforms;
        }

        public void Initialize() {

            SetupCameras();
            _presentation.SuppressFpfcCameraInput(_desktopCamera);
            _presentation.SuppressFpfcCameraInput(_spectatorCamera);
            _presentation.AttachAudioListener(UnityEngine.XR.XRSettings.enabled && !_fpfcSettings.Enabled ? _spectatorCamera : _desktopCamera);
            _presentation.PrepareSabers();
            _presentation.ReleaseFpfcCursor(_fpfcSettings.Enabled);
            _fpfcSettings.AddChangedListener(fpfcSettings_Changed);
        }

        private void fpfcSettings_Changed(IFPFCSettings fpfcSettings) {

            if (fpfcSettings.Enabled) {
#if LEGATO_BEFORE_MULTIPLAYER
                _desktopCamera.transform.localPosition = Vector3.zero;
                _desktopCamera.transform.localRotation = Quaternion.identity;
#else
                _desktopCamera.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
#endif
            } else {
                _desktopCamera.fieldOfView = _settings.Current.replayCameraFOV;

            }
        }

        private void SetupCameras() {

#if LEGATO_BEFORE_MULTIPLAYER
            _desktopCamera = _presentation.CreateDesktopCamera(_mainCamera);
#endif
            _mainCamera.enabled = false;
            _mainCamera.gameObject.SetActive(false);
#if !LEGATO_BEFORE_MULTIPLAYER
            _desktopCamera = Resources.FindObjectsOfTypeAll<Camera>().First(x => (x.name == "RecorderCamera"));
#endif

            _desktopCamera.fieldOfView = _settings.Current.replayCameraFOV;
            _desktopCamera.transform.position = new Vector3(_desktopCamera.transform.position.x, _desktopCamera.transform.position.y, _desktopCamera.transform.position.z);
            _desktopCamera.gameObject.SetActive(true);
            _desktopCamera.tag = "MainCamera";
            _desktopCamera.depth = 1;
            _desktopCamera.stereoTargetEye = StereoTargetEyeMask.None;

            _mainCamera.SetField("_camera", _desktopCamera);

            // camera2 finds these cameras by object path, so keep the names and hierarchy stable
            GameObject spectatorObject = new GameObject("SpectatorParent");
            _spectatorCamera = UnityEngine.Object.Instantiate(_desktopCamera);
            Quaternion rotation = new Quaternion {
                eulerAngles = new Vector3(0.0f, _roomSettings.Rotation, 0.0f)
            };
            spectatorObject.transform.rotation = rotation;
            spectatorObject.transform.position = _roomSettings.Center + rotation * _spectatorOffset;
            _spectatorCamera.stereoTargetEye = StereoTargetEyeMask.Both;
#if !LEGATO_BEFORE_MULTIPLAYER
            _mainCamera.RebuildDepthTextureControllerFor(_spectatorCamera);
#endif

            _spectatorCamera.gameObject.SetActive(true);
            _spectatorCamera.depth = 0;
            _spectatorCamera.transform.SetParent(spectatorObject.transform, false);
            _presentation.PrepareSpectatorCamera(_spectatorCamera);
            _presentation.MaintainSpectatorCamera(_fpfcSettings.Enabled);

            if (_settings.Current.enableReplayFrameRenderer) {
#if LEGATO_BEFORE_MULTIPLAYER
                _presentation.StartFrameCapture(_desktopCamera, _settings.Current.replayFramePath);
#else
                var ss = Resources.FindObjectsOfTypeAll<ScreenshotRecorder>().Last();
                ss.directory = _settings.Current.replayFramePath;
                ss.enabled = true;
                _desktopCamera.depth = 1;
                var gc = Resources.FindObjectsOfTypeAll<DisableGCWhileEnabled>().Last();
                gc.enabled = false;
#endif
            }
        }

        public void Tick() {

            _presentation.MaintainSpectatorCamera(_fpfcSettings.Enabled);
            _presentation.SuppressFpfcCameraInput(_desktopCamera);
            _presentation.SuppressFpfcCameraInput(_spectatorCamera);
            _presentation.ReleaseFpfcCursor(_fpfcSettings.Enabled);

            if (ReachedEnd()) {
                _returnToMenuController.ReturnToMenu();
                return;
            }

            if (Input.GetKeyDown(KeyCode.H))
                _saberEnabled = !_saberEnabled;

            while (audioTimeSyncController.songTime >= _poses[_nextIndex].Time) {
                _nextIndex++;

                if (ReachedEnd())
                    return;
            }
            if (_nextIndex > 0) {
                UpdatePoses(_poses[_nextIndex - 1], _poses[_nextIndex]);
            }
        }

        private void UpdatePoses(VRPoseGroup activePose, VRPoseGroup nextPose) {

            float lerpTime = (audioTimeSyncController.songTime - activePose.Time) / Mathf.Max(0.000001f, nextPose.Time - activePose.Time);


#if LEGATO_BEFORE_MULTIPLAYER
            var originParentTransform = ManualVrControl.PoseOrigin(_playerTransforms);
            ManualVrControl.ApplySaberVisibility(_playerTransforms, _saberEnabled, _saberEnabled);
#else
            var originParentTransform = _playerTransforms._originParentTransform;
#endif

            if (_saberEnabled) {

                ReplaySaberAccess.GetLeftSaber(_saberManager).OverridePositionAndRotation(
                    originParentTransform.TransformPoint(Vector3.Lerp(activePose.Left.Position.Convert(), nextPose.Left.Position.Convert(), lerpTime)),
                    originParentTransform.rotation * Quaternion.Lerp(activePose.Left.Rotation.Convert(), nextPose.Left.Rotation.Convert(), lerpTime)
                );

                ReplaySaberAccess.GetRightSaber(_saberManager).OverridePositionAndRotation(
                    originParentTransform.TransformPoint(Vector3.Lerp(activePose.Right.Position.Convert(), nextPose.Right.Position.Convert(), lerpTime)),
                    originParentTransform.rotation * Quaternion.Lerp(activePose.Right.Rotation.Convert(), nextPose.Right.Rotation.Convert(), lerpTime)
                );
            } else {
                ReplaySaberAccess.GetLeftSaber(_saberManager).OverridePositionAndRotation(Vector3.zero, new Quaternion(0, 0, 0, 0));
                ReplaySaberAccess.GetRightSaber(_saberManager).OverridePositionAndRotation(Vector3.zero, new Quaternion(0, 0, 0, 0));
            }


            var localHeadPosition = Vector3.Lerp(activePose.Head.Position.Convert(), nextPose.Head.Position.Convert(), lerpTime);
            var localHeadRotation = Quaternion.Lerp(activePose.Head.Rotation.Convert(), nextPose.Head.Rotation.Convert(), lerpTime);
            var pos = originParentTransform.TransformPoint(localHeadPosition);
            var rot = originParentTransform.rotation * localHeadRotation;

            _presentation.UpdateCameraPose(originParentTransform, localHeadPosition, localHeadRotation);

#if LEGATO_BEFORE_MULTIPLAYER
            ManualVrControl.ApplyReplayHead(_playerTransforms, originParentTransform, new Pose(localHeadPosition, localHeadRotation));
#else
            _playerTransforms._headTransform.SetPositionAndRotation(pos, rot);
#endif

            var eulerAngles = rot.eulerAngles;
            Vector3 headRotationOffset = new Vector3(_settings.Current.replayCameraXRotation, _settings.Current.replayCameraYRotation, _settings.Current.replayCameraZRotation);
            eulerAngles += headRotationOffset;
            rot.eulerAngles = eulerAngles;

            float t2 = _settings.Current.replayCameraSmoothing ? Time.deltaTime * 6f : 1.0f;
            pos.x += _settings.Current.replayCameraXOffset;
            pos.y += _settings.Current.replayCameraYOffset;
            pos.z += _settings.Current.replayCameraZOffset;

            _desktopCamera.transform.SetPositionAndRotation(Vector3.Lerp(_desktopCamera.transform.position, pos, t2), Quaternion.Lerp(_desktopCamera.transform.rotation, rot, t2));

            DidUpdatePose?.Invoke(activePose);
        }

        private bool ReachedEnd() => _nextIndex >= _poses.Count;

        public void TimeUpdate(float newTime) {

            _nextIndex = ReplayTimeSearch.CountAtOrBefore(_poses, newTime, pose => pose.Time);
            if (!ReachedEnd()) {
                Tick();
            }
        }

        public void SetSpectatorOffset(Vector3 value) {

            _spectatorCamera.transform.parent.position = _roomSettings.Center + _spectatorCamera.transform.parent.rotation * value;

            _spectatorOffset = value;
        }

        public void Dispose() {
            _fpfcSettings.RemoveChangedListener(fpfcSettings_Changed);
            _presentation.Dispose();
        }
    }
}
