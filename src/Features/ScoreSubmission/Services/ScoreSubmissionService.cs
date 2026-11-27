#if LEGATO_BEFORE_MULTIPLAYER
using IPA.Utilities;
#endif
using ScoreSaber.Features.Replays;
using System;

namespace ScoreSaber.Features.ScoreSubmission.Services {
    internal class ScoreSubmissionService {
        private readonly ReplayState _replayState;
        private readonly StandardLevelScenesTransitionSetupData _standardTransition;
#if !LEGATO_BEFORE_MULTIPLAYER
        private readonly MultiplayerLevelScenesTransitionSetupData _multiplayerTransition;
        private Action<MultiplayerLevelScenesTransitionSetupData, MultiplayerResultsData> _multiplayerCallback;
#endif
        private bool _enabled = true;
        private Action<StandardLevelScenesTransitionSetupData, LevelCompletionResults> _standardCallback;

#if LEGATO_BEFORE_MULTIPLAYER
        public ScoreSubmissionService(ReplayState replayState, MenuTransitionsHelper menuTransitions) {
            _replayState = replayState;
            _standardTransition = FieldAccessor<MenuTransitionsHelper, StandardLevelScenesTransitionSetupData>
                .Get(menuTransitions, "_standardLevelScenesTransitionSetupData");
#else
        public ScoreSubmissionService(ReplayState replayState, StandardLevelScenesTransitionSetupData standardTransition,
            MultiplayerLevelScenesTransitionSetupData multiplayerTransition) {
            _replayState = replayState;
            _standardTransition = standardTransition;
            _multiplayerTransition = multiplayerTransition;
#endif
            ScoreSubmissionRegistry.Use(this);
        }

        internal void RegisterCallbacks(
            Action<StandardLevelScenesTransitionSetupData, LevelCompletionResults> standardCallback
#if !LEGATO_BEFORE_MULTIPLAYER
            , Action<MultiplayerLevelScenesTransitionSetupData, MultiplayerResultsData> multiplayerCallback
#endif
        ) {
            ClearCallbacks();
            _standardCallback = standardCallback;
#if !LEGATO_BEFORE_MULTIPLAYER
            _multiplayerCallback = multiplayerCallback;
#endif
            ApplyState();
        }

        internal void ClearCallbacks() {
            SetSubscribed(false);
            _standardCallback = null;
#if !LEGATO_BEFORE_MULTIPLAYER
            _multiplayerCallback = null;
#endif
        }

        private void SetSubscribed(bool subscribed) {
            SetStandardSubscribed(subscribed);
#if !LEGATO_BEFORE_MULTIPLAYER
            SetMultiplayerSubscribed(subscribed);
#endif
        }

        internal void SetEnabled(bool enabled) {
            _enabled = enabled;
            ApplyState();
        }

        internal void SuspendForReplay() {
            SetSubscribed(false);
        }

        internal void ResumeAfterReplay() {
            ApplyState();
        }

        private void ApplyState() {
            SetSubscribed(_enabled && !_replayState.IsPlaybackEnabled);
        }

        private void SetStandardSubscribed(bool subscribed) {
            if (_standardCallback == null) {
                return;
            }

            _standardTransition.didFinishEvent -= _standardCallback;
            if (subscribed) {
                _standardTransition.didFinishEvent += _standardCallback;
            }
        }

#if !LEGATO_BEFORE_MULTIPLAYER
        private void SetMultiplayerSubscribed(bool subscribed) {
            if (_multiplayerCallback == null) {
                return;
            }

            _multiplayerTransition.didFinishEvent -= _multiplayerCallback;
            if (subscribed) {
                _multiplayerTransition.didFinishEvent += _multiplayerCallback;
            }
        }
#endif
    }
}
