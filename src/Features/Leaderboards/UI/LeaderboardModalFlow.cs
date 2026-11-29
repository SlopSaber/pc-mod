using BeatSaberMarkupLanguage.Parser;
using HMUI;
using ScoreSaber.Features.Replays.Services;
using ScoreSaber.Features.Leaderboards.Domain;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Core;
using ScoreSaber.Features.Leaderboards.UI.ScoreDetails;
using ScoreSaber.Features.Players.Profile;
using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using IPA.Utilities;
using UnityEngine;

namespace ScoreSaber.Features.Leaderboards.UI {
    internal class LeaderboardModalFlow : IDisposable {
#if !LEGATO_BEFORE_MULTIPLAYER
        private static readonly FieldAccessor<ModalView, bool>.Accessor AnimateParentCanvas =
            FieldAccessor<ModalView, bool>.GetAccessor("_animateParentCanvas");
#endif
        private static readonly FieldAccessor<ModalView, bool>.Accessor ViewIsValid =
            FieldAccessor<ModalView, bool>.GetAccessor("_viewIsValid");
        private static readonly FieldAccessor<ModalView, CanvasGroup>.Accessor ParentCanvasGroup =
            FieldAccessor<ModalView, CanvasGroup>.GetAccessor("_parentCanvasGroup");
#if LEGATO_BEFORE_MULTIPLAYER
        private static readonly MethodInfo SetupView = AccessTools.Method(typeof(ModalView), "SetupView", Type.EmptyTypes);
#else
        private static readonly MethodInfo SetupView = AccessTools.Method(typeof(ModalView), "SetupView");
        private static readonly MethodInfo GetModalRootTransform = AccessTools.Method(typeof(ModalView), "GetModalRootTransform");
#endif

        private Transform _dimmedRoot;

        private readonly PanelView _panelView;
        private readonly ReplayLoader _replayLoader;
        private readonly ReplayQueryService _replayQueryService;
        private readonly LeaderboardScreenSession _leaderboardSession;
        private readonly GameSessionService _gameSessionService;

        private BSMLParserParams _parserParams;
        private Action _ensureModalsParsed;
        private ProfileDetailView _profileDetailView;
        private bool _replayDownloading;

        internal ScoreDetailView ScoreDetailView { get; }

        public LeaderboardModalFlow(
            PanelView panelView,
            ReplayLoader replayLoader,
            ReplayQueryService replayQueryService,
            LeaderboardScreenSession leaderboardSession,
            GameSessionService gameSessionService) {

            _panelView = panelView;
            _replayLoader = replayLoader;
            _replayQueryService = replayQueryService;
            _leaderboardSession = leaderboardSession;
            _gameSessionService = gameSessionService;
            ScoreDetailView = new ScoreDetailView();
            ScoreDetailView.showProfile += ShowProfile;
            ScoreDetailView.startReplay += StartReplay;
        }

        internal void Bind(Action ensureModalsParsed, Transform dimmedRoot) {
            _ensureModalsParsed = ensureModalsParsed;
            _dimmedRoot = dimmedRoot;
            _parserParams = null;
            _profileDetailView = null;
        }

        internal void BindModals(BSMLParserParams parserParams, ProfileDetailView profileDetailView) {
            _parserParams = parserParams;
            _profileDetailView = profileDetailView;
        }

        // HMUI dims the first active view controller under the modal's screen, chosen and cached on the first
        // show. Next to LeaderboardCore and other leaderboard views that is not necessarily this leaderboard,
        // so the modal is set up explicitly to dim the ScoreSaber view behind it.
        private void PrepareDim(ModalView modal) {
            if (modal == null || _dimmedRoot == null) {
                return;
            }

            if (!ViewIsValid(ref modal) && modal.transform.parent != null) {
#if LEGATO_BEFORE_MULTIPLAYER
                SetupView?.Invoke(modal, null);
#else
                var arguments = new object[] { modal.transform.parent, null, null };
                var modalRoot = GetModalRootTransform?.Invoke(null, arguments) as Transform;
                if (modalRoot != null && SetupView != null) {
                    SetupView.Invoke(modal, new object[] { modalRoot });
                }
#endif
            }

            CanvasGroup previous = ParentCanvasGroup(ref modal);
            if (!_dimmedRoot.TryGetComponent(out CanvasGroup dimmed)) {
                dimmed = _dimmedRoot.gameObject.AddComponent<CanvasGroup>();
            }
            if (previous != dimmed) {
                Plugin.Log.Debug($"Leaderboard modal dims '{dimmed.name}' instead of '{(previous != null ? previous.name : "nothing")}'");
                ParentCanvasGroup(ref modal) = dimmed;
            }
#if !LEGATO_BEFORE_MULTIPLAYER
            AnimateParentCanvas(ref modal) = true;
#endif
        }

        internal void ShowScore(ScoreMap score) {
            if (score == null) {
                return;
            }
            _ensureModalsParsed?.Invoke();
            if (_parserParams == null) {
                return;
            }

            PrepareDim(ScoreDetailView.detailModalRoot);
            _parserParams.EmitEvent("present-score-info");
            ScoreDetailView.SetScoreInfo(score, _replayDownloading);
        }

        internal void AllowReplayWatching(bool value) => ScoreDetailView.AllowReplayWatching(value);

        internal void HideModals() {
            if (ScoreDetailView.detailModalRoot != null && _profileDetailView?.profileModalRoot != null) {
                ScoreDetailView.detailModalRoot.gameObject.SetActive(false);
                _profileDetailView.profileModalRoot.gameObject.SetActive(false);
#if !LEGATO_BEFORE_MULTIPLAYER
                AnimateParentCanvas(ref ScoreDetailView.detailModalRoot) = true;
                AnimateParentCanvas(ref _profileDetailView.profileModalRoot) = true;
#endif
            }
        }

        internal void OpenCurrentLeaderboard() {
            LeaderboardMap leaderboard = _leaderboardSession.CurrentState?.Leaderboard;
            if (leaderboard == null) {
                return;
            }

            CloseModals();
            Application.OpenURL(ScoreSaberEndpoints.Leaderboard(leaderboard.LeaderboardInfo.Leaderboard.Id));
        }

        internal void ShowLocalPlayerProfile() {
            if (_gameSessionService.LocalPlayerInfo == null) {
                return;
            }

            ShowProfile(_gameSessionService.LocalPlayerInfo.playerId);
        }

        private void ShowProfile(string playerId) {
            _ensureModalsParsed?.Invoke();
            if (_profileDetailView == null || _parserParams == null) {
                return;
            }

            CloseModals();
            PrepareDim(_profileDetailView.profileModalRoot);
            _parserParams.EmitEvent("show-profile");
            _profileDetailView.ShowProfile(playerId).RunTask();
        }

        private void StartReplay(ScoreMap score) => StartReplayAsync(score).RunTask();

        private async Task StartReplayAsync(ScoreMap score) {
            CloseModals();
            _replayDownloading = true;

            try {
                _panelView.SetPromptInfo("Downloading Replay...", true);
                byte[] replay = await _replayQueryService.GetReplayData(score);
                _panelView.SetPromptInfo("Replay downloaded! Unpacking...", true);
                await _replayLoader.Load(replay, score.Parent.BeatmapLevel, score.Parent.BeatmapKey, score.GameplayModifiers, score.Score.Player.Name);
                _panelView.ClearPrompt();
            } catch (ReplayVersionException ex) {
                _panelView.SetPromptError("Unsupported replay version", false);
                Plugin.Log.Error($"Failed to start replay (unsupported version): {ex}");
            } catch (Exception ex) {
                _panelView.SetPromptError("Failed to start replay! Error written to log.", false);
                Plugin.Log.Error($"Failed to start replay: {ex}");
            }

            _replayDownloading = false;
        }

        private void CloseModals() => _parserParams?.EmitEvent("close-modals");

        public void Dispose() {
            ScoreDetailView.startReplay -= StartReplay;
            ScoreDetailView.showProfile -= ShowProfile;
        }
    }
}
