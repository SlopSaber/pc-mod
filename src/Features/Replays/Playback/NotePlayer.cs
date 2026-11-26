using IPA.Utilities;
using ScoreSaber.Features.Replays.Format;
using SiraUtil.Affinity;
using SiraUtil.Logging;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays.Playback {
    internal class NotePlayer : TimeSynchronizer, ITickable, IScroller, IAffinity {
        private int _nextIndex = 0;
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly BeatmapObjectManager _nativeObjectManager;
#else
        private readonly SiraLog _siraLog;
        private readonly SaberManager _saberManager;
        private readonly MemoryPoolContainer<GameNoteController> _gameNotePool;
        private readonly MemoryPoolContainer<GameNoteController> _burstSliderHeadNotePool;
        private readonly MemoryPoolContainer<BurstSliderGameNoteController> _burstSliderNotePool;
        private readonly MemoryPoolContainer<BombNoteController> _bombNotePool;

        private readonly Dictionary<NoteCutInfo, NoteEvent> _recognizedNoteCutInfos = new Dictionary<NoteCutInfo, NoteEvent>();
#endif
        private readonly NoteEvent[] _sortedNoteEvents;
        private readonly ReplayFile _replayFile;

#if LEGATO_BEFORE_MULTIPLAYER
        public NotePlayer(ReplayFile file, BeatmapObjectManager objectManager) {
            _nativeObjectManager = objectManager;
#else
        public NotePlayer(SiraLog siraLog, ReplayFile file, SaberManager saberManager, BasicBeatmapObjectManager basicBeatmapObjectManager) {

            _siraLog = siraLog;
            _saberManager = saberManager;
            _gameNotePool = basicBeatmapObjectManager._basicGameNotePoolContainer;
            _burstSliderHeadNotePool = basicBeatmapObjectManager._burstSliderHeadGameNotePoolContainer;
            _burstSliderNotePool = basicBeatmapObjectManager._burstSliderGameNotePoolContainer;
            _bombNotePool = basicBeatmapObjectManager._bombNotePoolContainer;
#endif
            _sortedNoteEvents = file.noteKeyframes.OrderBy(nk => nk.Time).ToArray();
            _replayFile = file;
        }

        public void Tick() {

            while (_nextIndex < _sortedNoteEvents.Length && audioTimeSyncController.songTime >= _sortedNoteEvents[_nextIndex].Time) {

                NoteEvent activeEvent = _sortedNoteEvents[_nextIndex++];
                ProcessEvent(activeEvent);
            }
        }

        private void ProcessEvent(NoteEvent activeEvent) {
#if LEGATO_BEFORE_MULTIPLAYER
            if (activeEvent.EventType == NoteEventType.Bomb) {
                HandleActiveEvent(activeEvent, _nativeObjectManager._bombNotePool.activeItems);
                return;
            }

            if (activeEvent.EventType == NoteEventType.Miss) {
                if (!HandleMissEvent(activeEvent, _nativeObjectManager._noteAPool.activeItems))
                    HandleMissEvent(activeEvent, _nativeObjectManager._noteBPool.activeItems);
            } else if ((activeEvent.EventType == NoteEventType.GoodCut || activeEvent.EventType == NoteEventType.BadCut) &&
                !HandleActiveEvent(activeEvent, _nativeObjectManager._noteAPool.activeItems)) {
                HandleActiveEvent(activeEvent, _nativeObjectManager._noteBPool.activeItems);
            }
#else

            if (activeEvent.EventType == NoteEventType.GoodCut || activeEvent.EventType == NoteEventType.BadCut) {
                if (HandleActiveEvent(activeEvent, _gameNotePool.activeItems) ||
                    HandleActiveEvent(activeEvent, _burstSliderHeadNotePool.activeItems) ||
                    HandleActiveEvent(activeEvent, _burstSliderNotePool.activeItems)) {
                    return;
                }
            } else if (activeEvent.EventType == NoteEventType.Miss) {
                if (HandleMissEvent(activeEvent, _gameNotePool.activeItems) ||
                    HandleMissEvent(activeEvent, _burstSliderHeadNotePool.activeItems) ||
                    HandleMissEvent(activeEvent, _burstSliderNotePool.activeItems)) {
                    return;
                }
            } else if (activeEvent.EventType == NoteEventType.Bomb) {
                HandleActiveEvent(activeEvent, _bombNotePool.activeItems);
            }
#endif
        }

        private bool HandleActiveEvent<T>(NoteEvent activeEvent, IEnumerable<T> controllers) where T : NoteController {
            foreach (T controller in controllers) {
                if (HandleEvent(activeEvent, controller)) {
                    return true;
                }
            }

            return false;
        }

        private bool HandleMissEvent<T>(NoteEvent activeEvent, IEnumerable<T> controllers) where T : NoteController {
            foreach (T controller in controllers) {
                if (DoesNoteMatchID(activeEvent.NoteID, controller.noteData)) {
                    HarmonyPatches.ReplayNoteMissEventGuard.Allow(controller);
                    try {
                        controller.InvokeMethod<object, NoteController>("SendNoteWasMissedEvent");
                    } finally {
                        HarmonyPatches.ReplayNoteMissEventGuard.Clear(controller);
                    }
                    return true;
                }
            }

            return false;
        }

        private bool HandleEvent(NoteEvent activeEvent, NoteController noteController) {

            if (DoesNoteMatchID(activeEvent.NoteID, noteController.noteData)) {
#if LEGATO_BEFORE_MULTIPLAYER
                var note = noteController.noteData;
                bool goodCut = activeEvent.EventType == NoteEventType.GoodCut;
                bool bomb = activeEvent.EventType == NoteEventType.Bomb;
                bool speedOk = goodCut || activeEvent.SaberSpeed > 2f;
                bool directionOk = goodCut || activeEvent.DirectionOK;
                bool saberOk = goodCut || (!bomb && activeEvent.SaberType == ReplayScoringTypes.LegacyNoteColor(note));
                bool tooSoon = activeEvent.EventType == NoteEventType.BadCut && speedOk && directionOk && saberOk;
                var cutTemplate = new NoteCutInfo(speedOk, directionOk, saberOk, tooSoon, activeEvent.SaberSpeed,
                    activeEvent.SaberDirection.Convert(), (SaberType)activeEvent.SaberType, note.time - activeEvent.Time,
                    activeEvent.CutDirectionDeviation, activeEvent.CutPoint.Convert(), activeEvent.CutNormal.Convert(),
                    null, activeEvent.CutDistanceToCenter);
                var cut = LegacyReplayGameplay.CopyCut(cutTemplate, goodCut, activeEvent.BeforeCutRating, activeEvent.AfterCutRating);
                noteController.InvokeMethod<object, NoteController>("SendNoteWasCutEvent", cut);
                LegacyReplayGameplay.FinishCut(cut);
#else
                Saber correctSaber = noteController.noteData.colorType == ColorType.ColorA ? _saberManager.leftSaber : _saberManager.rightSaber;
                var noteTransform = noteController.noteTransform;

                NoteCutInfo noteCutInfo = new NoteCutInfo(noteController.noteData,
                    activeEvent.SaberSpeed > 2f,
                    activeEvent.DirectionOK,
                    activeEvent.SaberType == (int)correctSaber.saberType,
                    false,
                    activeEvent.SaberSpeed,
                    activeEvent.SaberDirection.Convert(),
                    noteController.noteData.colorType == ColorType.ColorA ? SaberType.SaberA : SaberType.SaberB,
                    noteController.noteData.time - activeEvent.Time,
                    activeEvent.CutDirectionDeviation,
                    activeEvent.CutPoint.Convert(),
                    activeEvent.CutNormal.Convert(),
                    activeEvent.CutDistanceToCenter,
                    activeEvent.CutAngle,

                    noteController.worldRotation,
                    noteController.inverseWorldRotation,
                    noteTransform.rotation,
                    noteTransform.position,

                    correctSaber.GetMovementDataForLogic()
                );

                _recognizedNoteCutInfos.Add(noteCutInfo, activeEvent);
                noteController.InvokeMethod<object, NoteController>("SendNoteWasCutEvent", noteCutInfo);
#endif
                return true;
            }
            return false;
        }

        bool DoesNoteMatchID(NoteID id, NoteData noteData) {

#if LEGATO_BEFORE_MULTIPLAYER
            if (!Mathf.Approximately(id.Time, noteData.time) || id.LineIndex != noteData.lineIndex ||
                id.LineLayer != (int)noteData.noteLineLayer || id.ColorType != ReplayScoringTypes.LegacyNoteColor(noteData))
                return false;

            if (id.CutDirection != ReplayScoringTypes.LegacyCutDirection(noteData) &&
                (noteData.noteType != NoteType.Bomb || id.CutDirection != (int)NoteCutDirection.Any))
                return false;

            if (id.GameplayType is int gameplayType && gameplayType != ReplayScoringTypes.LegacyNoteKind(noteData))
                return false;
            if (!id.MatchesScoringType(ReplayScoringTypes.GetScoringType(noteData), _replayFile.metadata.GameVersion))
                return false;
            if (id.CutDirectionAngleOffset is float angleOffset && !Mathf.Approximately(angleOffset, 0f))
                return false;
#else
            if (!Mathf.Approximately(id.Time, noteData.time) || id.LineIndex != noteData.lineIndex || id.LineLayer != (int)noteData.noteLineLayer || id.ColorType != (int)noteData.colorType || id.CutDirection != (int)noteData.cutDirection)
                return false;

            if (id.GameplayType is int gameplayType && gameplayType != (int)noteData.gameplayType)
                return false;

            if (!id.MatchesScoringType(ReplayScoringTypes.GetScoringType(noteData), _replayFile.metadata.GameVersion))
                return false;

            if (id.CutDirectionAngleOffset is float cutDirectionAngleOffset && !Mathf.Approximately(cutDirectionAngleOffset, noteData.cutDirectionAngleOffset))
                return false;
#endif

            return true;
        }

#if !LEGATO_BEFORE_MULTIPLAYER
        [AffinityPostfix, AffinityPatch(typeof(GoodCutScoringElement), nameof(GoodCutScoringElement.Init))]
        protected void ForceCompleteGoodScoringElements(GoodCutScoringElement __instance, NoteCutInfo noteCutInfo, CutScoreBuffer ____cutScoreBuffer) {

            // Just in case someone else is creating their own scoring elements, we want to ensure that we're only force completing ones we know we've created
            if (!_recognizedNoteCutInfos.TryGetValue(noteCutInfo, out var activeEvent))
                return;

            _recognizedNoteCutInfos.Remove(noteCutInfo);

            if (!__instance.isFinished) {

                var ratingCounter = ____cutScoreBuffer._saberSwingRatingCounter;

                // Supply the rating counter with the proper cut ratings
                ratingCounter._afterCutRating = activeEvent.AfterCutRating;
                ratingCounter._beforeCutRating = activeEvent.BeforeCutRating;

                // Then immediately finish it
                ____cutScoreBuffer.HandleSaberSwingRatingCounterDidFinish(ratingCounter);

                __instance.isFinished = true;
            }
        }

#endif
        public void TimeUpdate(float newTime) {

            _nextIndex = ReplayTimeSearch.CountAtOrBefore(_sortedNoteEvents, newTime, noteEvent => noteEvent.Time);
        }
    }
}
