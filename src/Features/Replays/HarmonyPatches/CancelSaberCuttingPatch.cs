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
            _oldLeft = ReplaySaberAccess.GetLeftSaber(_saberManager).disableCutting;
            _oldRight = ReplaySaberAccess.GetRightSaber(_saberManager).disableCutting;
            ReplaySaberAccess.GetLeftSaber(_saberManager).disableCutting = true;
            ReplaySaberAccess.GetRightSaber(_saberManager).disableCutting = true;
        }

        public void Dispose() {
            if (ReplaySaberAccess.GetLeftSaber(_saberManager) != null) ReplaySaberAccess.GetLeftSaber(_saberManager).disableCutting = _oldLeft;
            if (ReplaySaberAccess.GetRightSaber(_saberManager) != null) ReplaySaberAccess.GetRightSaber(_saberManager).disableCutting = _oldRight;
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

            return !(saber == ReplaySaberAccess.GetLeftSaber(_saberManager) || saber == ReplaySaberAccess.GetRightSaber(_saberManager));
        }
    }
#endif
}
