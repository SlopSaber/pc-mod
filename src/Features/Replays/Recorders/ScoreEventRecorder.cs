using ScoreSaber.Features.Live.Replay;
using ScoreSaber.Features.Replays.Format;
using System;
using System.Collections.Generic;
using Zenject;

namespace ScoreSaber.Features.Replays.Recorders {
    internal class ScoreEventRecorder : TimeSynchronizer, IInitializable, IDisposable {
        private const int InitialScoreEventCapacity = 4096;
        private const int InitialComboEventCapacity = 4096;
        private const int InitialMultiplierEventCapacity = 32;

        private readonly ScoreController _scoreController;
        private readonly List<ScoreEvent> _scoreKeyframes;
        private readonly List<ComboEvent> _comboKeyframes;
#if !LEGATO_BEFORE_MULTIPLAYER
        private readonly IComboController _comboController;
#endif
        private readonly List<MultiplierEvent> _multiplierKeyframes;
        private readonly LiveReplayStreamingService _liveReplayStreamingService;

        public ScoreEventRecorder(ScoreController scoreController, LiveReplayStreamingService liveReplayStreamingService
#if !LEGATO_BEFORE_MULTIPLAYER
            , IComboController comboController
#endif
        ) {

            _scoreController = scoreController;
#if !LEGATO_BEFORE_MULTIPLAYER
            _comboController = comboController;
#endif
            _liveReplayStreamingService = liveReplayStreamingService;
            _scoreKeyframes = new List<ScoreEvent>(InitialScoreEventCapacity);
            _comboKeyframes = new List<ComboEvent>(InitialComboEventCapacity);
            _multiplierKeyframes = new List<MultiplierEvent>(InitialMultiplierEventCapacity);
        }

        public void Initialize() {

#if LEGATO_BEFORE_MULTIPLAYER
            _scoreController.comboDidChangeEvent += ComboController_comboDidChangeEvent;
            _scoreController.immediateMaxPossibleScoreDidChangeEvent += RecordNativeMaximum;
#else
            _comboController.comboDidChangeEvent += ComboController_comboDidChangeEvent;
#endif
            _scoreController.scoreDidChangeEvent += ScoreController_scoreDidChangeEvent;
            _scoreController.multiplierDidChangeEvent += ScoreController_multiplierDidChangeEvent;
        }

        public void Dispose() {

#if LEGATO_BEFORE_MULTIPLAYER
            _scoreController.comboDidChangeEvent -= ComboController_comboDidChangeEvent;
            _scoreController.immediateMaxPossibleScoreDidChangeEvent -= RecordNativeMaximum;
#else
            _comboController.comboDidChangeEvent -= ComboController_comboDidChangeEvent;
#endif
            _scoreController.scoreDidChangeEvent -= ScoreController_scoreDidChangeEvent;
            _scoreController.multiplierDidChangeEvent -= ScoreController_multiplierDidChangeEvent;
        }

        private void ScoreController_scoreDidChangeEvent(int rawScore, int score) =>
#if LEGATO_BEFORE_MULTIPLAYER
            RecordScore(rawScore, _scoreController._immediateMaxPossibleRawScore);

        private void RecordNativeMaximum(int maximum, int modifiedMaximum) =>
            RecordScore(_scoreController.prevFrameRawScore, maximum);
#else
            RecordScore(rawScore, _scoreController._immediateMaxPossibleMultipliedScore);
#endif

        private void RecordScore(int rawScore, int immediateMaximum) {
            var time = audioTimeSyncController.songTime;
#if LEGATO_BEFORE_MULTIPLAYER
            if (_scoreKeyframes.Count > 0) {
                var previous = _scoreKeyframes[_scoreKeyframes.Count - 1];
                if (previous.Time == time && previous.Score == rawScore && previous.ImmediateMaxPossibleScore == immediateMaximum)
                    return;
            }
#endif
            var scoreEvent = new ScoreEvent {
                Score = rawScore,
                Time = time,
                ImmediateMaxPossibleScore = immediateMaximum
            };
            _scoreKeyframes.Add(scoreEvent);
            _liveReplayStreamingService.RecordScore(scoreEvent);
        }

        private void ComboController_comboDidChangeEvent(int combo) {

            var comboEvent = new ComboEvent() { Combo = combo, Time = audioTimeSyncController.songTime };
            _comboKeyframes.Add(comboEvent);
            _liveReplayStreamingService.RecordCombo(comboEvent);
        }

        private void ScoreController_multiplierDidChangeEvent(int multiplier, float nextMultiplierProgress) {

            var multiplierEvent = new MultiplierEvent() {
                Multiplier = multiplier,
                NextMultiplierProgress = nextMultiplierProgress,
                Time = audioTimeSyncController.songTime
            };
            _multiplierKeyframes.Add(multiplierEvent);
            _liveReplayStreamingService.RecordMultiplier(multiplierEvent);
        }

        public List<ScoreEvent> ExportScoreKeyframes() {

            return _scoreKeyframes;
        }

        public List<ComboEvent> ExportComboKeyframes() {

            return _comboKeyframes;
        }

        public List<MultiplierEvent> ExportMultiplierKeyframes() {

            return _multiplierKeyframes;
        }

    }
}
