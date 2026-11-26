#if LEGATO_BEFORE_MULTIPLAYER
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScoreSaber.Features.Replays.Playback {
    internal partial class ReplayTimeSyncController {
        private readonly BeatmapObjectCallbackController _nativeCallbacks;
        private readonly BeatmapObjectSpawnController _nativeSpawner;

        public ReplayTimeSyncController(List<IScroller> scrollers, BeatmapObjectManager objectManager,
            NoteCutSoundEffectManager noteSounds, BeatmapObjectCallbackController callbacks, BeatmapObjectSpawnController spawner) {
            _scrollers = scrollers;
            _beatmapObjectManager = objectManager;
            _noteCutSoundEffectManager = noteSounds;
            _nativeCallbacks = callbacks;
            _nativeSpawner = spawner;
            _audioManager = noteSounds._audioManager;
        }

        public void OverrideTime(float time) {
            var audio = audioTimeSyncController;
            if (!audio.isAudioLoaded || audio.state == AudioTimeSyncController.State.Stopped ||
                float.IsNaN(time) || float.IsInfinity(time)) return;
            time = Mathf.Clamp(time, 0f, Mathf.Max(0f, audio.songEndTime - 0.01f));
            if (Mathf.Abs(time - audio.songTime) <= 0.001f) return;

            bool wasPlaying = audio.state == AudioTimeSyncController.State.Playing;
            audio.Pause();
            try {
                CancelAllHitSounds();
                DespawnNativeObjects();
                PracticePlayback.ResetCallbacks(_nativeCallbacks, _nativeSpawner, time, time);
                SeekAudio(time, audio.timeScale);
                RestoreNativeLights(time);
                _nativeCallbacks.LateUpdate();
                UpdateTimes();
            } finally {
                if (wasPlaying) audio.Resume();
            }
        }

        private void SeekAudio(float time, float speed) {
            var audio = audioTimeSyncController;
            var initial = audio._initData;
            audio.StopSong();
            audio._initData = new AudioTimeSyncController.InitData(initial.audioClip, time, initial.songTimeOffset, speed);
            audio.StartSong();
            audio._dspTimeOffset = AudioSettings.dspTime - (audio._audioSource.time / speed);
            audio.Pause();
        }

        public void OverrideTimeScale(float newScale) {
            if (float.IsNaN(newScale) || float.IsInfinity(newScale) || newScale <= 0f) return;
            var audio = audioTimeSyncController;
            if (!audio.isAudioLoaded || audio.state == AudioTimeSyncController.State.Stopped) return;
            var initial = audio._initData;
            float position = audio.songTime;
            CancelAllHitSounds();
            audio._initData = new AudioTimeSyncController.InitData(initial.audioClip, position, initial.songTimeOffset, newScale);
            audio._timeScale = newScale;
            audio._startSongTime = position;
            audio._audioStartTimeOffsetSinceStart = audio.timeSinceStart - (position + audio._songTimeOffset);
            audio._dspTimeOffset = AudioSettings.dspTime - (audio._audioSource.time / newScale);
            audio._fixingAudioSyncError = false;
            audio._playbackLoopIndex = 0;
            audio._prevAudioSamplePos = audio._audioSource.timeSamples;
            audio._audioSource.pitch = newScale;
            _audioManager.musicPitch = 1f / newScale;
        }

        public void CancelAllHitSounds() {
            foreach (var effect in _noteCutSoundEffectManager._noteCutSoundEffectPool.activeItems.ToArray())
                effect.StopPlayingAndFinish();
            _noteCutSoundEffectManager._prevNoteATime = -1f;
            _noteCutSoundEffectManager._prevNoteBTime = -1f;
            _noteCutSoundEffectManager._prevNoteASoundEffect = null;
            _noteCutSoundEffectManager._prevNoteBSoundEffect = null;
        }

        private void DespawnNativeObjects() {
            foreach (var note in _beatmapObjectManager._noteAPool.activeItems.ToArray()) _beatmapObjectManager.Despawn(note);
            foreach (var note in _beatmapObjectManager._noteBPool.activeItems.ToArray()) _beatmapObjectManager.Despawn(note);
            foreach (var bomb in _beatmapObjectManager._bombNotePool.activeItems.ToArray()) _beatmapObjectManager.Despawn(bomb);
            foreach (var obstacle in _beatmapObjectManager._obstaclePool.activeItems.ToArray()) _beatmapObjectManager.Despawn(obstacle);
        }

        private void RestoreNativeLights(float time) {
            var data = _nativeCallbacks._beatmapData;
            if (data == null) return;
            var latest = new Dictionary<BeatmapEventType, BeatmapEventData>();
            foreach (var item in data.beatmapEventData) {
                if (item.time >= time) break;
                latest[item.type] = item;
            }
            foreach (var effect in Resources.FindObjectsOfTypeAll<LightSwitchEventEffect>()) {
                if (effect._beatmapObjectCallbackController != _nativeCallbacks) continue;
                effect._colorBoost = false;
                effect._prevLightSwitchBeatmapEventDataValue = 0;
                effect._lightIsOn = effect._lightOnStart;
                effect._highlightValue = 0f;
                effect._offColor = effect._lightColor0.color.ColorWithAlpha(effect._offColorIntensity);
                effect._afterHighlightColor = effect._lightOnStart ? effect._lightColor0.color : effect._offColor;
                effect.SetColor(effect._afterHighlightColor);
                effect._initialized = true;
                effect.enabled = false;
                if (latest.TryGetValue(effect._event, out var light))
                    effect.HandleBeatmapObjectCallbackControllerBeatmapEventDidTrigger(light);
                if (latest.TryGetValue(effect._colorBoostEvent, out var boost))
                    effect.HandleBeatmapObjectCallbackControllerBeatmapEventDidTrigger(boost);
            }
        }
    }
}
#endif
