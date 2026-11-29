using LeaderboardCore.Interfaces;
using ScoreSaber.Features.Leaderboards.Adapters.LeaderboardCore;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Leaderboards.UI;
using ScoreSaber.Features.Leaderboards.UI.Avatars;
using ScoreSaber.Features.Players.Services;
using System;
using Zenject;

namespace ScoreSaber.Features.Leaderboards {
    internal partial class LeaderboardBeatmapController : INotifyLeaderboardSet, IInitializable, IDisposable {
        private readonly ScoreSaberLeaderboardCoreViewController _view;
        private readonly ScoreSaberLeaderboardOverlayController _overlayController;
        private readonly LeaderboardAvatarHost _avatarHost;
        private readonly GameSessionService _gameSessionService;
        private readonly LeaderboardScreenSession _leaderboardSession;
        private readonly ICoroutineStarter _coroutineStarter;

        public LeaderboardBeatmapController(
            ScoreSaberLeaderboardCoreViewController view,
            ScoreSaberLeaderboardOverlayController overlayController,
            LeaderboardAvatarHost avatarHost,
            GameSessionService gameSessionService,
            LeaderboardScreenSession leaderboardSession,
            ICoroutineStarter coroutineStarter) {
            _view = view;
            _overlayController = overlayController;
            _avatarHost = avatarHost;
            _gameSessionService = gameSessionService;
            _leaderboardSession = leaderboardSession;
            _coroutineStarter = coroutineStarter;
        }

        private BeatmapKey _pendingBeatmapKey;
        private bool _visible;
        private bool _refreshScheduled;
        private bool _disposed;

        public void Initialize() {
            _view.VisibilityChanged += OnVisibilityChanged;
            if (_view.isActivated) {
                OnVisibilityChanged(true);
            }
        }

        public void Dispose() {
            _disposed = true;
            _view.VisibilityChanged -= OnVisibilityChanged;
            _leaderboardSession.SetVisible(false);
        }

#if LEGATO_BEFORE_MULTIPLAYER
        public void OnLeaderboardSet(IDifficultyBeatmap difficultyBeatmap) => OnLeaderboardSet(new BeatmapKey(difficultyBeatmap));
#endif

        public void OnLeaderboardSet(BeatmapKey beatmapKey) {
            _pendingBeatmapKey = beatmapKey;
            if (!ScoreSaberBeatmapKey.IsSupported(beatmapKey)) {
                _leaderboardSession.ClearBeatmap();
                return;
            }
            _leaderboardSession.SetBeatmap(beatmapKey);
            if (!_visible && !_gameSessionService.HasAuthenticatedSession && !ScoreSaberBeatmapKey.IsWip(beatmapKey)) {
                ScheduleRefresh();
            }
        }

        private void OnVisibilityChanged(bool visible) {
            _visible = visible;
            if (visible) {
                if (_overlayController.IsParsed) {
                    _leaderboardSession.SetVisible(true);
                } else {
                    ScheduleRefresh();
                }
            } else {
                _leaderboardSession.SetVisible(false);
            }
        }

        private void ScheduleRefresh() {
            if (_refreshScheduled) {
                return;
            }
            if (_coroutineStarter == null) {
                Refresh();
                return;
            }
            _refreshScheduled = true;
            _coroutineStarter.StartCoroutine(RefreshAfterSelectionFrame());
        }

        private System.Collections.IEnumerator RefreshAfterSelectionFrame() {
            yield return null;
            yield return null;
            _refreshScheduled = false;
            if (!_disposed) {
                Refresh();
            }
        }

        private void Refresh() {
            if (_visible) {
                if (!_overlayController.IsParsed) {
                    _overlayController.EnsureParsed();
                    _avatarHost.ClearAvatars();
                }
                _leaderboardSession.SetVisible(true);
            } else if (ScoreSaberBeatmapKey.IsSupported(_pendingBeatmapKey) &&
                       !ScoreSaberBeatmapKey.IsWip(_pendingBeatmapKey)) {
                _gameSessionService.EnsureAuthenticated();
            }
        }
    }
}
