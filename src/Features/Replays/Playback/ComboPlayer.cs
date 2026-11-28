using IPA.Utilities;
using ScoreSaber.Features.Replays.Format;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ScoreSaber.Features.Replays.Playback {
    internal class ComboPlayer : TimeSynchronizer, IScroller {
        private ComboController _comboController;
        private ComboUIController _comboUIController;
        private readonly List<ComboEvent> _comboEvents;
        private readonly float[] _scoringNoteEventTimes;
        private readonly float[] _comboLossTimes;
#if LEGATO_BEFORE_MULTIPLAYER
        private const string FullComboLostClipName = "ComboLost";
        private AnimationClip _comboLostClip;
        private bool _comboHudResolved;
#else
        private const string FullComboLostClipName = "FullComboLost";
        private readonly AnimationClip _comboLostClip;
#endif

        public ComboPlayer(ReplayFile file, ComboController comboController
#if !LEGATO_BEFORE_MULTIPLAYER
            , ComboUIController comboUIController
#endif
        ) {

            _comboController = comboController;
#if !LEGATO_BEFORE_MULTIPLAYER
            _comboUIController = comboUIController;
#endif
            _comboEvents = file.comboKeyframes;
            _scoringNoteEventTimes = file.noteKeyframes
                .Where(ReplayTimeSearch.IsScoringNoteEvent)
                .Select(ne => ne.Time)
                .OrderBy(time => time)
                .ToArray();
            _comboLossTimes = file.comboKeyframes
                .Where(ce => ce.Combo == 0)
                .Select(ce => ce.Time)
                .OrderBy(time => time)
                .ToArray();
#if !LEGATO_BEFORE_MULTIPLAYER
            _comboLostClip = comboUIController._animator.runtimeAnimatorController?.animationClips.FirstOrDefault(ac => ac.name == FullComboLostClipName);
#endif
        }

        public void TimeUpdate(float newTime) {

            int nextIndex = ReplayTimeSearch.CountAtOrBefore(_comboEvents, newTime, comboEvent => comboEvent.Time);
            int combo = nextIndex > 0 ? _comboEvents[nextIndex - 1].Combo : 0;
            UpdateCombo(newTime, combo, nextIndex);
        }

        private void UpdateCombo(float time, int combo, int nextIndex) {

            int cutOrMissRecorded = ReplayTimeSearch.CountBefore(_scoringNoteEventTimes, time);

#if LEGATO_BEFORE_MULTIPLAYER
            int maximumCombo = 0;
            for (int index = 0; index < nextIndex; index++)
                maximumCombo = Math.Max(maximumCombo, _comboEvents[index].Combo);
            LegacyReplayGameplay.ApplyRecordedCombo(_comboController, combo, maximumCombo);
            if (!_comboHudResolved) {
                _comboHudResolved = true;
                _comboUIController = UnityEngine.Object.FindObjectsOfType<ComboUIController>()
                    .FirstOrDefault(panel => panel._scoreController == _comboController);
                _comboLostClip = _comboUIController?._animator?.runtimeAnimatorController?.animationClips
                    .FirstOrDefault(clip => clip.name == FullComboLostClipName);
            }
            if (_comboUIController == null || _comboUIController._animator == null) {
                return;
            }
#else
            _comboController._combo = combo;
            _comboController._maxCombo = cutOrMissRecorded;
            FieldAccessor<ComboController, Action<int>>.Get(ref _comboController, "comboDidChangeEvent").Invoke(combo);
#endif

            bool didLoseCombo = ReplayTimeSearch.CountBefore(_comboLossTimes, time) > 0;
            var animator = _comboUIController._animator;
#if LEGATO_BEFORE_MULTIPLAYER
            int comboLostId = _comboUIController._comboLostID;
            ref bool comboLost = ref _comboUIController._comboLost;
#else
            int comboLostId = _comboUIController._comboLostId;
            ref bool comboLost = ref _comboUIController._fullComboLost;
#endif
            if ((combo == 0 && cutOrMissRecorded == 0) || !didLoseCombo) {
                if (comboLost || !animator.enabled) {
                    animator.enabled = true;
                    animator.Rebind();
                }
                comboLost = false;
            } else {
                if (!comboLost || animator.enabled) {
                    animator.ResetTrigger(comboLostId);
                    animator.enabled = false;
                    if (_comboLostClip != null) {
                        _comboLostClip.SampleAnimation(animator.gameObject, Mathf.Max(0f, _comboLostClip.length - Mathf.Epsilon));
                    }
                }
                comboLost = true;
            }
        }
    }
}
