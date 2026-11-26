using BeatSaberMarkupLanguage;
using HMUI;
using ScoreSaber.Core.Configuration;
using ScoreSaber.Features.Players.Services;
using ScoreSaber.Features.Leaderboards.Services;
using ScoreSaber.Features.MainMenu.Settings.ViewControllers;
using Zenject;

namespace ScoreSaber.Features.MainMenu.Settings {
    internal class ScoreSaberSettingsFlowCoordinator : FlowCoordinator, IInitializable, IScoreSaberFlowCoordinator {

        private FlowCoordinator _lastFlowCoordinator;
        private MainSettingsViewController _mainSettingsHandlerViewController;
        private LeaderboardScreenSession _leaderboardSession;
        private LocalPlayerPanelSession _localPlayerPanelSession;
        private SettingsService _settings;
        FlowCoordinator IScoreSaberFlowCoordinator.FlowCoordinator => this;

#if LEGATO_HMUI_ACTIVATION_ENUMS
        protected override void DidActivate(bool firstActivation, ActivationType activationType) {
#else
        protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
#endif

            if (firstActivation) {
#if LEGATO_HMUI_ACTIVATION_ENUMS
                title = "ScoreSaber Settings";
#else
                SetTitle("ScoreSaber Settings");
#endif
                showBackButton = true;
                ProvideInitialViewControllers(_mainSettingsHandlerViewController);
            }
        }

        [Inject]
        internal void Construct(MainSettingsViewController mainSettingsViewController, LeaderboardScreenSession leaderboardSession, LocalPlayerPanelSession localPlayerPanelSession, SettingsService settings) {

            _mainSettingsHandlerViewController = mainSettingsViewController;
            _leaderboardSession = leaderboardSession;
            _localPlayerPanelSession = localPlayerPanelSession;
            _settings = settings;
            Plugin.Log.Debug("ScoreSaberSettingsFlowCoordinator Setup");
        }

        protected override void BackButtonWasPressed(ViewController topViewController) {

#if LEGATO_HMUI_ACTIVATION_ENUMS
            SetLeftScreenViewController(null, true);
            SetRightScreenViewController(null, true);
#else
            SetLeftScreenViewController(null, ViewController.AnimationType.None);
            SetRightScreenViewController(null, ViewController.AnimationType.None);
#endif
            _settings.Save();
            _lastFlowCoordinator.DismissFlowCoordinator(this);
            _leaderboardSession.RefreshFromFirstPage();
            _localPlayerPanelSession.ApplyCurrentSettings();
        }

        public void SetPresentingFlowCoordinator(FlowCoordinator flowCoordinator) => _lastFlowCoordinator = flowCoordinator;

        public void Initialize() { }
    }
}
