using System;
using System.Collections.Generic;
using System.Linq;
using Zenject;
#if BSIPA_MODS
using IFPFCSettings = ScoreSaber.Features.Replays.Playback.DesktopSettings;
#else
using SiraUtil.Tools.FPFC;
#endif
using UnityEngine;
using IPA.Utilities;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Replays.Playback;

namespace ScoreSaber.Features.Replays.Legacy {

    internal class LegacyReplayPlayer : IInitializable, ITickable, IDisposable {

        private ScoreController _scoreController;
        private readonly ScoreUIController _scoreUIController;
#if !LEGATO_BEFORE_MULTIPLAYER
        private readonly RelativeScoreAndImmediateRankCounter _relativeScoreAndImmediateRankCounter;
#endif
        private readonly AudioTimeSyncController _audioTimeSyncController;
        private readonly MainCamera _mainCamera;
        private readonly SaberManager _saberManager;
        private readonly RoomSettings _roomSettings;
        private readonly SettingsService _settings;
        private readonly ReplayPresentation _presentation;
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly PlayerController _playerTransforms;
#else
        private PlayerTransforms _playerTransforms;
#endif
        private readonly IFPFCSettings _fpfcSettings;
        private ComboController _comboController;

        private Camera _spectatorCamera;
        private Camera _desktopCamera;

        public int cutOrMissedNotes;
        private int _lastKeyframeIndex;
        private int _cursorIndex;
        private int _multiplier = 1;
        private int _multiplierIncreaseProgress;
        private int _multiplierIncreaseMaxProgress = 2;
        private int _playbackPreviousCombo;
        private int _playbackPreviousScore;
        private List<Z.Keyframe> _keyframes;

#if LEGATO_BEFORE_MULTIPLAYER
        internal LegacyReplayPlayer(List<Z.Keyframe> keyframes, ScoreController scoreController, AudioTimeSyncController audioTimeSyncController,
            MainCamera mainCamera, SaberManager saberManager, PlayerController playerTransforms, IFPFCSettings fpfcSettings, RoomSettings roomSettings, SettingsService settings) {
            _comboController = scoreController;
            _presentation = new ReplayPresentation(playerTransforms);
#else
        internal LegacyReplayPlayer(List<Z.Keyframe> keyframes, ScoreController scoreController,
            RelativeScoreAndImmediateRankCounter relativeScoreAndImmediateRankCounter, AudioTimeSyncController audioTimeSyncController,
            MainCamera mainCamera, SaberManager saberManager, PlayerTransforms playerTransforms, IFPFCSettings fpfcSettings, ComboController comboController, RoomSettings roomSettings, SettingsService settings, PlayerVRControllersManager controllers) {

            _comboController = comboController;
            _presentation = new ReplayPresentation(controllers);
            _relativeScoreAndImmediateRankCounter = relativeScoreAndImmediateRankCounter;
#endif
            _fpfcSettings = fpfcSettings;

            _keyframes = keyframes;
            _scoreController = scoreController;

            _audioTimeSyncController = audioTimeSyncController;
            _mainCamera = mainCamera;
            _saberManager = saberManager;
            _playerTransforms = playerTransforms;
            _roomSettings = roomSettings;
            _settings = settings;
            _scoreUIController = Resources.FindObjectsOfTypeAll<ScoreUIController>().FirstOrDefault();
        }

        public void Initialize() {
            SetupCameras();
            _presentation.SuppressFpfcCameraInput(_desktopCamera);
            _presentation.SuppressFpfcCameraInput(_spectatorCamera);
            _presentation.AttachAudioListener(UnityEngine.XR.XRSettings.enabled && !_fpfcSettings.Enabled ? _spectatorCamera : _desktopCamera);
            _presentation.PrepareSabers();
            _presentation.ReleaseFpfcCursor(_fpfcSettings.Enabled);
            _fpfcSettings.AddChangedListener(fpfcSettings_Changed);
#if LEGATO_BEFORE_MULTIPLAYER
            if (_scoreUIController != null)
                _scoreUIController._initData = new ScoreUIController.InitData(ScoreUIController.ScoreDisplayType.RawScore);
#else
            ScoreUIController.InitData data = new ScoreUIController.InitData(scoreDisplayType: ScoreUIController.ScoreDisplayType.MultipliedScore);
            _scoreUIController.SetField("_initData", data);
#endif
        }

        private void fpfcSettings_Changed(IFPFCSettings fpfcSettings) {

            if (fpfcSettings.Enabled) {
#if LEGATO_BEFORE_MULTIPLAYER
                _desktopCamera.transform.localPosition = Vector3.zero;
                _desktopCamera.transform.localRotation = Quaternion.identity;
#else
                _desktopCamera.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
#endif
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
            spectatorObject.transform.position = _roomSettings.Center + rotation * new Vector3(0f, 0f, -2f);
            _spectatorCamera.stereoTargetEye = StereoTargetEyeMask.Both;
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

            if (_keyframes.Count < 2) {
                return;
            }

            float time = _audioTimeSyncController.songTime;
            int keyframeIndex = _cursorIndex;

            if (keyframeIndex > 0 && time < _keyframes[keyframeIndex]._time) {
                keyframeIndex = 0;
            }

            while (keyframeIndex < (_keyframes.Count - 2) && _keyframes[keyframeIndex + 1]._time < time) {
                keyframeIndex++;
            }

            _cursorIndex = keyframeIndex;

            Z.Keyframe keyframe1 = _keyframes[keyframeIndex];
            Z.Keyframe keyframe2 = _keyframes[keyframeIndex + 1];

            if (keyframe1 == null || keyframe2 == null) { return; }
            float t = (time - keyframe1._time) / Mathf.Max(0.000001f, keyframe2._time - keyframe1._time);

            ReplaySaberAccess.GetRightSaber(_saberManager).OverridePositionAndRotation(
                  Vector3.Lerp(keyframe1._pos1, keyframe2._pos1, t),
                  Quaternion.Lerp(keyframe1._rot1, keyframe2._rot1, t)
              );

            ReplaySaberAccess.GetLeftSaber(_saberManager).OverridePositionAndRotation(
                Vector3.Lerp(keyframe1._pos2, keyframe2._pos2, t),
              Quaternion.Lerp(keyframe1._rot2, keyframe2._rot2, t)
            );

            var pos = Vector3.Lerp(keyframe1._pos3, keyframe2._pos3, t);
            Quaternion rot = Quaternion.Lerp(keyframe1._rot3, keyframe2._rot3, t);
            _presentation.UpdateCameraWorldPose(pos, rot);
#if LEGATO_BEFORE_MULTIPLAYER
            var origin = ManualVrControl.PoseOrigin(_playerTransforms);
            ManualVrControl.ApplyReplayHead(_playerTransforms, origin,
                new Pose(origin.InverseTransformPoint(pos), Quaternion.Inverse(origin.rotation) * rot));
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

            if (_scoreController != null && cutOrMissedNotes >= 1) {
                UpdatePlaybackScore(keyframe1);
                _lastKeyframeIndex = keyframeIndex;
            }
        }

        private void UpdatePlaybackScore(Z.Keyframe keyframe) {

#if LEGATO_BEFORE_MULTIPLAYER
            if (_playbackPreviousScore != keyframe.score) {
                int maximum = ScoreSaberScoreModel.OldMaxRawScoreForNumberOfNotes(cutOrMissedNotes);
                LegacyReplayGameplay.ApplyRecordedScore(_scoreController, keyframe.score, maximum);
            }
            if (_playbackPreviousCombo != keyframe.combo) {
                LegacyReplayGameplay.ApplyRecordedCombo(_comboController, keyframe.combo, Math.Max(_comboController.maxCombo, keyframe.combo));
                UpdateNativeMultiplier(keyframe.combo);
            }
            _playbackPreviousCombo = keyframe.combo;
            _playbackPreviousScore = keyframe.score;
#else
            bool comboChanged = false;
            bool multiplierChanged = false;

            if (_playbackPreviousCombo != keyframe.combo) {
                comboChanged = true;
                _comboController._combo = keyframe.combo;
            }

            if (_playbackPreviousScore != keyframe.score) {

                int maxPossibleRawScore = ScoreSaberScoreModel.OldMaxRawScoreForNumberOfNotes(cutOrMissedNotes);

                _relativeScoreAndImmediateRankCounter.UpdateRelativeScoreAndImmediateRank(keyframe.score, keyframe.score, maxPossibleRawScore, maxPossibleRawScore);
                _scoreUIController.UpdateScore(keyframe.score, keyframe.score);

            }

            PlaybackMultiplierCheck(keyframe, comboChanged, ref multiplierChanged);

            _playbackPreviousCombo = keyframe.combo;
            _playbackPreviousScore = keyframe.score;

            if (comboChanged) {
                FieldAccessor<ScoreController, Action<int, int>>.Get(_scoreController, "scoreDidChangeEvent").Invoke(keyframe.score,
                    ScoreModel.GetModifiedScoreForGameplayModifiersScoreMultiplier(keyframe.score, _scoreController._prevMultiplierFromModifiers));
            }

            if (multiplierChanged) {

                FieldAccessor<ScoreController, Action<int, float>>.Get(_scoreController, "multiplierDidChangeEvent").Invoke(_multiplier, _multiplierIncreaseProgress);
            }
#endif
        }

#if LEGATO_BEFORE_MULTIPLAYER
        private void UpdateNativeMultiplier(int nextCombo) {
            if (nextCombo < _playbackPreviousCombo) {
                _multiplierIncreaseProgress = 0;
                _multiplier = Math.Max(1, _multiplier / 2);
                _multiplierIncreaseMaxProgress = _multiplier * 2;
            } else if (_multiplier < 8) {
                if (++_multiplierIncreaseProgress >= _multiplierIncreaseMaxProgress) {
                    _multiplier *= 2;
                    _multiplierIncreaseProgress = 0;
                    _multiplierIncreaseMaxProgress = _multiplier * 2;
                }
            }
            LegacyReplayGameplay.ApplyRecordedMultiplier(_scoreController, _multiplier,
                (float)_multiplierIncreaseProgress / _multiplierIncreaseMaxProgress);
        }
#else
        private void PlaybackMultiplierCheck(Z.Keyframe keyframe, bool comboChanged, ref bool multiplierChanged) {

            if (keyframe.combo > _playbackPreviousCombo) {
                if (_multiplier < 8) {

                    var counter = _scoreController._scoreMultiplierCounter;

                    if (_multiplierIncreaseProgress < _multiplierIncreaseMaxProgress) {
                        _multiplierIncreaseProgress++;

                        counter._multiplierIncreaseProgress = _multiplierIncreaseProgress;
                        multiplierChanged = true;
                    }
                    if (_multiplierIncreaseProgress >= _multiplierIncreaseMaxProgress) {
                        _multiplier *= 2;
                        _multiplierIncreaseProgress = 0;
                        _multiplierIncreaseMaxProgress = _multiplier * 2;

                        counter._multiplier = _multiplier;
                        counter._multiplierIncreaseProgress = _multiplierIncreaseProgress;
                        counter._multiplierIncreaseMaxProgress = _multiplierIncreaseMaxProgress;

                        multiplierChanged = true;
                    }
                }
            } else if (keyframe.combo < _playbackPreviousCombo) {
                if (_multiplierIncreaseProgress > 0) {
                    _multiplierIncreaseProgress = 0;
                    multiplierChanged = true;
                }
                if (_multiplier > 1) {
                    _multiplier /= 2;
                    _multiplierIncreaseMaxProgress = _multiplier * 2;
                    multiplierChanged = true;
                }

                var counter = _scoreController._scoreMultiplierCounter;
                counter.ProcessMultiplierEvent(ScoreMultiplierCounter.MultiplierEventType.Negative);
                FieldAccessor<ScoreController, Action<int, float>>.Get(_scoreController, "multiplierDidChangeEvent").Invoke(_multiplier, _multiplierIncreaseProgress);
            }
        }

#endif
        public bool IsRealMiss() {

            int lastCombo = _keyframes[Math.Max(_lastKeyframeIndex - 10, 0)].combo;

            for (int i = Math.Max(_lastKeyframeIndex - 10, 0); i < Math.Min(_lastKeyframeIndex + 10, _keyframes.Count); i++) {
                if (_keyframes[i].combo < lastCombo) {
                    return true;
                }
                lastCombo = _keyframes[i].combo;
            }
            return false;
        }

        public void Dispose() {
            _fpfcSettings.RemoveChangedListener(fpfcSettings_Changed);
            _presentation.Dispose();
        }
    }
}
