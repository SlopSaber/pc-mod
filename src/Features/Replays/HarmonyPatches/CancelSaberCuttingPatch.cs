using SiraUtil.Affinity;

#if LEGATO_BEFORE_MULTIPLAYER
using System;
using Zenject;
#endif

namespace ScoreSaber.Features.Replays.HarmonyPatches {
#if LEGATO_BEFORE_MULTIPLAYER
    internal sealed class CancelSaberCuttingPatch : IInitializable, IDisposable {
        private readonly SaberManager _saberManager;
        private bool _oldLeft;
        private bool _oldRight;

        public CancelSaberCuttingPatch(SaberManager saberManager) {
            _saberManager = saberManager;
        }

        public void Initialize() {
            _oldLeft = _saberManager.leftSaber.disableCutting;
            _oldRight = _saberManager.rightSaber.disableCutting;
            _saberManager.leftSaber.disableCutting = true;
            _saberManager.rightSaber.disableCutting = true;
        }

        public void Dispose() {
            if (_saberManager.leftSaber != null) _saberManager.leftSaber.disableCutting = _oldLeft;
            if (_saberManager.rightSaber != null) _saberManager.rightSaber.disableCutting = _oldRight;
        }
    }
#else
    internal class CancelSaberCuttingPatch : IAffinity {

        private readonly SaberManager _saberManager;

        public CancelSaberCuttingPatch(SaberManager saberManager) {

            _saberManager = saberManager;
        }

        [AffinityPrefix, AffinityPatch(typeof(NoteCutter), nameof(NoteCutter.Cut))]
        private bool CancelCut(Saber saber) {

            return !(saber == _saberManager.leftSaber || saber == _saberManager.rightSaber);
        }
    }
#endif
}
