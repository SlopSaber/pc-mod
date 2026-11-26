using ScoreSaber.Core.Api;
using ScoreSaber.Core.BeatSaver;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.Leaderboards;
using ScoreSaber.Features.Live;
using ScoreSaber.Features.MainMenu;
using ScoreSaber.Features.Players;
using ScoreSaber.Features.Replays;
using ScoreSaber.Features.ScoreSubmission;
#if !LEGATO_BEFORE_MULTIPLAYER
using ScoreSaber.Features.Multiplayer;
#endif
using Zenject;

namespace ScoreSaber.Core {
    internal partial class MainInstaller : Installer {

        public override void InstallBindings() {
            Container.BindInstance(new object()).WithId("ScoreSaberUIBindings").AsCached();
            Container.Bind<IScoreSaberApiClient>().To<ScoreSaberApiClient>().AsSingle();
            Container.Bind<BeatSaverService>().AsSingle();
            Container.BindInterfacesAndSelfTo<RemoteImageService>().AsSingle();
            InstallGameBindings();
            Container.Install<PlayersFeatureInstaller>();
            Container.Install<ReplayFeatureInstaller>();
            Container.Install<ScoreSubmissionFeatureInstaller>();
            Container.Install<LeaderboardFeatureInstaller>();
            Container.Install<LiveFeatureInstaller>();
            Container.Install<MainMenuFeatureInstaller>();
#if LEGATO_BEFORE_MULTIPLAYER
            Container.Bind<ICoroutineStarter>().To<Legato.Coroutines.SharedCoroutineStarterAdapter>().AsSingle();
#else
            Container.BindInterfacesTo<MultiplayerSessionController>().AsSingle();
            Container.BindInterfacesTo<MultiplayerLeaderboardController>().AsSingle();
#endif
        }

        partial void InstallGameBindings();
    }
}
