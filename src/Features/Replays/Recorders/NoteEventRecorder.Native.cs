#if LEGATO_BEFORE_MULTIPLAYER
using System.Collections.Generic;
using ScoreSaber.Features.Replays.Format;
using SiraUtil.Affinity;
using UnityEngine;

namespace ScoreSaber.Features.Replays.Recorders {
    internal partial class NoteEventRecorder {
        private readonly Dictionary<SaberSwingRatingCounter, NoteEvent> _pendingCuts =
            new Dictionary<SaberSwingRatingCounter, NoteEvent>();

        private static NoteID NativeNoteId(NoteData note) => new NoteID {
            Time = note.time,
            LineIndex = note.lineIndex,
            LineLayer = (int)note.noteLineLayer,
            ColorType = ReplayScoringTypes.LegacyNoteColor(note),
            CutDirection = ReplayScoringTypes.LegacyCutDirection(note),
            GameplayType = ReplayScoringTypes.LegacyNoteKind(note),
            ScoringType = ReplayScoringTypes.GetScoringType(note),
            CutDirectionAngleOffset = 0f
        };

        [AffinityPrefix, AffinityPatch(typeof(ScoreController), nameof(ScoreController.HandleNoteWasCutEvent))]
        private void CaptureNativeCut(INoteController noteController, NoteCutInfo noteCutInfo) {
            var note = noteController.noteData;
            if (note.noteType == NoteType.GhostNote) return;

            bool bomb = note.noteType == NoteType.Bomb;
            var kind = bomb ? NoteEventType.Bomb : noteCutInfo.allIsOK ? NoteEventType.GoodCut : NoteEventType.BadCut;
            var cutTime = bomb ? audioTimeSyncController.songTime : note.time - noteCutInfo.timeDeviation;
            var frame = CreateCutEvent(NativeNoteId(note), kind, noteCutInfo, 0f, 0f, cutTime);
            var transform = noteController.noteTransform;
            frame.WorldRotation = noteController.worldRotation.Convert();
            frame.InverseWorldRotation = noteController.inverseWorldRotation.Convert();
            frame.NoteRotation = transform.rotation.Convert();
            frame.NotePosition = transform.position.Convert();
            if (!bomb) {
                var cutDirection = transform.InverseTransformVector(noteCutInfo.saberDir);
                frame.CutAngle = Mathf.Atan2(cutDirection.y, cutDirection.x) * Mathf.Rad2Deg;
            }

            var counter = kind == NoteEventType.GoodCut ? noteCutInfo.swingRatingCounter : null;
            if (counter != null && !counter.didFinish) {
                _pendingCuts.Add(counter, frame);
                counter.didFinishEvent += FinishNativeCut;
            } else {
                RecordNativeCut(frame, counter);
            }
        }

        private void FinishNativeCut(SaberSwingRatingCounter counter) {
            counter.didFinishEvent -= FinishNativeCut;
            if (!_pendingCuts.TryGetValue(counter, out var frame)) return;
            _pendingCuts.Remove(counter);
            RecordNativeCut(frame, counter);
        }

        private void RecordNativeCut(NoteEvent frame, SaberSwingRatingCounter counter) {
            if (counter != null) {
                frame.BeforeCutRating = counter.beforeCutRating;
                frame.AfterCutRating = counter.afterCutRating;
            }
            RecordNativeNote(frame);
        }

        private void RecordNativeMiss(NoteData note, int multiplier) {
            if (note.noteType != NoteType.NoteA && note.noteType != NoteType.NoteB) return;
            RecordNativeNote(new NoteEvent {
                NoteID = NativeNoteId(note),
                EventType = NoteEventType.Miss,
                CutPoint = VRPosition.None(),
                CutNormal = VRPosition.None(),
                SaberDirection = VRPosition.None(),
                SaberType = ReplayScoringTypes.LegacyNoteColor(note),
                Time = audioTimeSyncController.songTime,
                UnityTimescale = Time.timeScale,
                TimeSyncTimescale = audioTimeSyncController.timeScale
            });
        }

        private void RecordNativeNote(NoteEvent frame) {
            _noteKeyframes.Add(frame);
            _liveReplayStreamingService.RecordNote(frame);
        }
    }
}
#endif
