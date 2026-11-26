using System;
using System.Linq;
using ScoreSaber.Core.Configuration;
#if LEGATO_BEFORE_MULTIPLAYER
using EaseType = Legato.Presentation.LegacyMenuEase;
using SpectatorNote = UnityEngine.Transform;
using Tween = Legato.Presentation.LegacyMenuTween;
using Vector3Tween = Legato.Presentation.LegacyVectorTween;
#else
using Tweening;
using SpectatorNote = GameNoteController;
#endif
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.UI {
    internal class SpectateAreaController : ITickable, IDisposable {
        private static readonly int _colorID = Shader.PropertyToID("_Color");
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly BeatmapObjectManager _objectManager;
#else
        private readonly TimeTweeningManager _timeTweeningManager;
        private readonly GameNoteController.Pool _gameNoteControllerPool;
#endif
        private readonly SettingsService _settings;
        public event Action<Vector3, Quaternion> DidUpdatePlayerSpectatorPose;

        private SpectatorNote _activeNote = null;
        private Tween _movementTween = null;
        private Tween _statusTween = null;
        private bool _despawned = false;

#if LEGATO_BEFORE_MULTIPLAYER
        public SpectateAreaController(BeatmapObjectManager objectManager, SettingsService settings) {
            _objectManager = objectManager;
#else
        public SpectateAreaController(DiContainer diContainer, TimeTweeningManager timeTweeningManager, SettingsService settings) {

            _timeTweeningManager = timeTweeningManager;
            _gameNoteControllerPool = diContainer.ResolveId<GameNoteController.Pool>(NoteData.GameplayType.Normal);
#endif
            _settings = settings;
        }

        public void AnimateTo(string poseID) {

            if (!TryGetPose(poseID, out Settings.SpectatorPoseRoot pose))
                return;

            _statusTween?.Kill();
            if (_activeNote == null) {
#if LEGATO_BEFORE_MULTIPLAYER
                _activeNote = CreateNativeMarker();
                _activeNote.localScale = Vector3.zero;
                _activeNote.localPosition = pose.spectatorPose.ToVector3();
#else
                _activeNote = _gameNoteControllerPool.Spawn();
                _activeNote.enabled = false;
                _activeNote.transform.localScale = Vector3.zero;
                _activeNote.transform.SetLocalPositionAndRotation(pose.spectatorPose.ToVector3(), Quaternion.identity);
                _activeNote.noteTransform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(45f, 45f, 45f));

                ColorNoteVisuals visuals = _activeNote.GetComponent<ColorNoteVisuals>();
                visuals.showCircle = false;
                visuals.showArrow = false;
                var color = visuals._noteColor = Color.cyan.ColorWithAlpha(3f);

                foreach (var block in visuals._materialPropertyBlockControllers) {
                    block.materialPropertyBlock.SetColor(_colorID, color);
                    block.ApplyChanges();
                }
#endif

                _despawned = true;
            }

            if (_despawned) {
                _activeNote.gameObject.SetActive(true);
                _statusTween = new Vector3Tween(Vector3.zero, Vector3.one, UpdateNoteScale, 0.5f, EaseType.OutElastic);
                StartTween(_statusTween);
                _despawned = false;
            }

            _movementTween?.Kill();
            _activeNote.gameObject.SetActive(true);
            _movementTween = new Vector3Tween(_activeNote.transform.localPosition, pose.spectatorPose.ToVector3(),
                val => { _activeNote.transform.localPosition = val; }, 0.75f, EaseType.OutQuart);
            StartTween(_movementTween);
        }

        public void JumpToCallback(string poseID) {

            if (TryGetPose(poseID, out Settings.SpectatorPoseRoot pose)) {
                DidUpdatePlayerSpectatorPose?.Invoke(pose.spectatorPose.ToVector3(), Quaternion.identity);
            }
        }

        public void Dismiss() {

            if (_activeNote == null)
                return;

            _despawned = true;
            _statusTween?.Kill();
            _movementTween?.Kill();
            _statusTween = new Vector3Tween(Vector3.one, Vector3.zero, UpdateNoteScale, 0.5f, EaseType.OutQuart) {
                onCompleted = DespawnActiveNote
            };
            StartTween(_statusTween);
        }

        public void Tick() {

            if (_activeNote != null) {
                _activeNote.transform.Rotate(Vector3.up * 0.5f);
            }
        }

        private void UpdateNoteScale(Vector3 scale) {

            if (_activeNote != null) {
                _activeNote.transform.localScale = scale;
            }
        }

        private void DespawnActiveNote() {

            _despawned = true;
            _statusTween?.Kill();
            _movementTween?.Kill();
            _activeNote.gameObject.SetActive(false);
        }

        private bool TryGetPose(string poseID, out Settings.SpectatorPoseRoot pose) {

            pose = _settings.Current.spectatorPositions.FirstOrDefault(sp => sp.name == poseID);
            return pose.name != null;
        }

        private void StartTween(Tween tween) {
#if LEGATO_BEFORE_MULTIPLAYER
            tween.Start(_activeNote);
#else
            _timeTweeningManager.AddTween(tween, _activeNote);
#endif
        }

#if LEGATO_BEFORE_MULTIPLAYER
        private Transform CreateNativeMarker() {
            var marker = new GameObject("Spectator Note").transform;
            marker.gameObject.SetActive(false);
            var template = _objectManager._noteAPool.Spawn();
            try {
                var visuals = template.GetComponent<ColorNoteVisuals>();
                var color = new MaterialPropertyBlock();
                color.SetColor(_colorID, Color.cyan.ColorWithAlpha(3f));
                foreach (var source in template.GetComponentsInChildren<MeshRenderer>(true)) {
                    if (source == visuals?._arrowMeshRenderer) continue;
                    var mesh = source.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh == null) continue;
                    var model = new GameObject(source.name);
                    model.transform.SetParent(marker, false);
                    model.transform.localPosition = template.transform.InverseTransformPoint(source.transform.position);
                    model.transform.localRotation = Quaternion.Euler(45f, 45f, 45f) *
                        (Quaternion.Inverse(template.transform.rotation) * source.transform.rotation);
                    model.transform.localScale = source.transform.localScale;
                    model.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = model.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = source.sharedMaterials;
                    renderer.SetPropertyBlock(color);
                }
            } finally {
                _objectManager._noteAPool.Despawn(template);
            }
            return marker;
        }
#endif

        public void Dispose() {

            if (_activeNote != null) {
#if LEGATO_BEFORE_MULTIPLAYER
                _statusTween?.Kill();
                _movementTween?.Kill();
                UnityEngine.Object.Destroy(_activeNote.gameObject);
#else
                _timeTweeningManager.KillAllTweens(_activeNote);
#endif
            }
        }
    }
}
