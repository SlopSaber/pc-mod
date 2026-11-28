using IPA.Utilities.Async;
using ScoreSaber.Core.Configuration;
using IPA.Loader;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.ScoreSubmission.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization.Formatters.Binary;
using System.Threading.Tasks;
using UnityEngine;
using Zenject;

namespace ScoreSaber.Features.Replays {
    internal class ReplayLoader {

        private readonly PlayerDataModel _playerDataModel;
        private readonly MenuTransitionsHelper _menuTransitionsHelper;
        private readonly ReplayFileCodec _replayFileCodec;
        private readonly EnvironmentsListModel _environmentsListModel;
        private readonly ReplayState _replayState;
        private readonly ScoreSubmissionService _scoreSubmissionService;
        private readonly SettingsService _settings;
        private readonly DiContainer _container;

        public ReplayLoader(PlayerDataModel playerDataModel, MenuTransitionsHelper menuTransitionsHelper, EnvironmentsListModel environmentsListModel, ReplayState replayState, ReplayFileCodec replayFileCodec, ScoreSubmissionService scoreSubmissionService, SettingsService settings, DiContainer container) {

            _playerDataModel = playerDataModel;
            _menuTransitionsHelper = menuTransitionsHelper;
            _replayFileCodec = replayFileCodec;
            _environmentsListModel = environmentsListModel;
            _replayState = replayState;
            _scoreSubmissionService = scoreSubmissionService;
            _settings = settings;
            _container = container;
        }

        public async Task Load(byte[] replay, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, GameplayModifiers modifiers, string playerName) {
            if (replay == null || replay.Length < 4) {
                throw new ArgumentException("Replay data is empty", nameof(replay));
            }

            _replayState.BeginReplay(beatmapLevel, beatmapKey, modifiers, playerName);
            if (replay[0] == 93 && replay[1] == 0 && replay[2] == 0 && replay[3] == 128) {
                await LoadLegacyReplay(replay, beatmapLevel, beatmapKey, modifiers);
            } else {
                ReplayFile replayFile = await LoadReplay(replay);
                await StartReplay(replayFile, beatmapLevel, beatmapKey);
            }
        }

        private async Task LoadLegacyReplay(byte[] replay, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey, GameplayModifiers gameplayModifiers) {
            List<Z.Keyframe> keyframes = await Task.Run(() => {
                byte[] decompressed = SevenZip.Compression.LZMA.SevenZipHelper.Decompress(replay);
                return AddFrames(DeserializeLegacyReplay(decompressed));
            });

            await IPA.Utilities.UnityGame.SwitchToMainThreadAsync();

            PlayerData playerData = _playerDataModel.playerData;
            PlayerSpecificSettings playerSettings = playerData.playerSpecificSettings;
            if (gameplayModifiers == null) {
                gameplayModifiers = new GameplayModifiers();
            }

            ColorScheme colorScheme = SelectedOverrideColorScheme(playerData);
            StartReplayLevel(beatmapLevel, beatmapKey, playerData.overrideEnvironmentSettings, colorScheme,
#if LEGATO_BEFORE_MULTIPLAYER
                false,
#else
                colorScheme != null ? colorScheme.ShouldOverrideLightshowColors() : playerData.colorSchemesSettings.ShouldOverrideLightshowColors(),
#endif
                gameplayModifiers, playerSettings, () => {
                    _replayState.LoadLegacyReplay(keyframes);
                    _scoreSubmissionService.SuspendForReplay();
                });
        }

        private static Z.SavedData DeserializeLegacyReplay(byte[] decompressed) {
            BinaryFormatter formatter = new BinaryFormatter();
            try {
                using (var dataStream = new MemoryStream(decompressed)) {
                    return (Z.SavedData)formatter.Deserialize(dataStream);
                }
            } catch (Exception ex) {
                throw new Exception("Failed to deserialize replay!", ex);
            }
        }

        private static List<Z.Keyframe> AddFrames(Z.SavedData replayData) {
            if (replayData == null || replayData._keyframes == null) {
                return new List<Z.Keyframe>();
            }

            List<Z.Keyframe> keyframes = new List<Z.Keyframe>(replayData._keyframes.Length);
            for (int i = 0; i < replayData._keyframes.Length; i++) {
                Z.SavedData.KeyframeSerializable ks = replayData._keyframes[i];
                Z.Keyframe k = new Z.Keyframe {
                    _pos1 = new Vector3(ks._xPos1, ks._yPos1, ks._zPos1),
                    _pos2 = new Vector3(ks._xPos2, ks._yPos2, ks._zPos2),
                    _pos3 = new Vector3(ks._xPos3, ks._yPos3, ks._zPos3),
                    _rot1 = new Quaternion(ks._xRot1, ks._yRot1, ks._zRot1, ks._wRot1),
                    _rot2 = new Quaternion(ks._xRot2, ks._yRot2, ks._zRot2, ks._wRot2),
                    _rot3 = new Quaternion(ks._xRot3, ks._yRot3, ks._zRot3, ks._wRot3),
                    _time = ks._time,
                    score = ks.score,
                    combo = ks.combo
                };
                keyframes.Add(k);
            }

            return keyframes;
        }

        private Task<ReplayFile> LoadReplay(byte[] replay) => _replayFileCodec.Read(replay);

        private async Task StartReplay(ReplayFile replay, BeatmapLevel beatmapLevel, BeatmapKey beatmapKey) {
            await IPA.Utilities.UnityGame.SwitchToMainThreadAsync();

            PlayerData playerData = _playerDataModel.playerData;
            PlayerSpecificSettings localPlayerSettings = playerData.playerSpecificSettings;
            if (_settings.Current.replayOverrideHandedness && replay.metadata.LeftHanded != localPlayerSettings.leftHanded) {
                replay.Mirror();
            }

            bool useRecordedPlayerSettings = _settings.Current.useRecordedPlayerSettings && replay.metadata.HasPlaySettingsExtension;
#if LEGATO_BEFORE_MULTIPLAYER
            var playerSettings = new PlayerSpecificSettings {
                leftHanded = replay.metadata.LeftHanded,
                playerHeight = replay.metadata.InitialHeight,
                automaticPlayerHeight = replay.heightKeyframes.Count > 0,
                staticLights = useRecordedPlayerSettings
                    ? ReplayUsesStaticLights(replay.metadata, beatmapKey)
                    : localPlayerSettings.staticLights,
                sfxVolume = localPlayerSettings.sfxVolume,
                reduceDebris = localPlayerSettings.reduceDebris,
                noTextsAndHuds = useRecordedPlayerSettings ? replay.metadata.NoTextsAndHuds : localPlayerSettings.noTextsAndHuds,
                noFailEffects = localPlayerSettings.noFailEffects,
                advancedHud = localPlayerSettings.advancedHud,
                saberTrailIntensity = useRecordedPlayerSettings ? replay.metadata.SaberTrailIntensity : localPlayerSettings.saberTrailIntensity
            };
#else
            PlayerSpecificSettings playerSettings = PlayerSpecificSettingsFactory.Create(localPlayerSettings,
                replay.metadata.LeftHanded,
                replay.metadata.InitialHeight,
                replay.heightKeyframes.Count > 0,
                useRecordedPlayerSettings,
                replay.metadata.NoTextsAndHuds,
                replay.metadata.SaberTrailIntensity,
                replay.metadata.HideNoteSpawnEffect,
                replay.metadata.ArcsHapticFeedback,
                replay.metadata.ArcVisibility,
                replay.metadata.EnvironmentEffectsFilterDefaultPreset,
                replay.metadata.EnvironmentEffectsFilterExpertPlusPreset);
#endif
            ColorScheme replayColorScheme = useRecordedPlayerSettings
                ? ColorSchemeFactory.Create(
                    playerData,
                    replay.metadata.LeftSaberColor,
                    replay.metadata.RightSaberColor,
                    replay.metadata.ObstacleColor,
                    replay.metadata.EnvironmentColor0,
                    replay.metadata.EnvironmentColor1,
                    replay.metadata.EnvironmentColorW,
                    replay.metadata.EnvironmentColor0Boost,
                    replay.metadata.EnvironmentColor1Boost,
                    replay.metadata.EnvironmentColorWBoost,
                    replay.metadata.SupportsEnvironmentColorBoost)
                : null;
#if LEGATO_BEFORE_MULTIPLAYER
            OverrideEnvironmentSettings replayEnvironmentSettings = RecordedEnvironmentSettings(
                beatmapKey, replay.metadata.Environment, useRecordedPlayerSettings);
            PracticeSettings practiceSettings = replay.metadata.Modifiers.Contains("SF")
                ? new PracticeSettings(0f, 1.5f) { startInAdvanceAndClearNotes = false }
                : null;
#else
            OverrideEnvironmentSettings replayEnvironmentSettings = OverrideEnvironmentSettingsFactory.Create(
                playerData,
                _environmentsListModel,
                replay.metadata.Environment,
                useRecordedPlayerSettings);
            PracticeSettings practiceSettings = null;
#endif
            ColorScheme playerColorScheme = replayColorScheme ?? SelectedOverrideColorScheme(playerData);

            StartReplayLevel(beatmapLevel, beatmapKey, replayEnvironmentSettings ?? playerData.overrideEnvironmentSettings,
                playerColorScheme,
#if LEGATO_BEFORE_MULTIPLAYER
                false,
#else
                replayColorScheme != null ? replayColorScheme.ShouldOverrideLightshowColors() : playerData.colorSchemesSettings.ShouldOverrideLightshowColors(),
#endif
                ScoreSaberGameplayModifiers.FromCodes(replay.metadata.Modifiers, false).GameplayModifiers,
                playerSettings, () => {
                    _replayState.LoadReplay(replay);
                    _scoreSubmissionService.SuspendForReplay();
                }, practiceSettings);
        }

        private static ColorScheme SelectedOverrideColorScheme(PlayerData playerData) {
#if LEGATO_BEFORE_MULTIPLAYER
            var schemes = playerData.colorSchemesSettings;
            return schemes.overrideDefaultColors ? schemes.GetSelectedColorScheme() : null;
#else
            return playerData.colorSchemesSettings.GetOverrideColorScheme();
#endif
        }

#if LEGATO_BEFORE_MULTIPLAYER
        private static bool ReplayUsesStaticLights(Metadata metadata, BeatmapKey key) {
            const int noEffects = 10;
            int preset = key.difficulty == BeatmapDifficulty.ExpertPlus
                ? metadata.EnvironmentEffectsFilterExpertPlusPreset : metadata.EnvironmentEffectsFilterDefaultPreset;
            return preset == noEffects;
        }

        private OverrideEnvironmentSettings RecordedEnvironmentSettings(BeatmapKey key, string environmentName, bool useRecordedSettings) {
            if (!useRecordedSettings || string.IsNullOrEmpty(environmentName)) {
                return null;
            }
            EnvironmentInfoSO environment = _environmentsListModel.GetEnviromentInfoBySerializedName(environmentName);
            var environmentType = key.difficultyBeatmap.GetEnvironmentInfo().environmentType;
            if (environment == null || environment.environmentType != environmentType) {
                return null;
            }
            var settings = new OverrideEnvironmentSettings { overrideEnvironments = true };
            settings.SetEnvironmentInfoForType(environmentType, environment);
            return settings;
        }
#endif

        private void StartReplayLevel(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey,
            OverrideEnvironmentSettings environmentSettings, ColorScheme colorScheme, bool overrideLightshowColors,
            GameplayModifiers gameplayModifiers, PlayerSpecificSettings playerSettings, Action beforeSceneSwitch,
            PracticeSettings practiceSettings = null) {
            if (TryStartWithHeck(beatmapLevel, beatmapKey, environmentSettings, colorScheme,
                overrideLightshowColors, gameplayModifiers, playerSettings, beforeSceneSwitch, practiceSettings)) return;

#if LEGATO_BEFORE_MULTIPLAYER
            _menuTransitionsHelper.StartStandardLevel(beatmapKey.difficultyBeatmap, environmentSettings,
                colorScheme, gameplayModifiers, playerSettings, practiceSettings, "Exit Replay", false,
                beforeSceneSwitch, ReplayEnd);
#else
            _menuTransitionsHelper.StartStandardLevel(
                GameModes.Replay, beatmapKey, beatmapLevel, environmentSettings, colorScheme, overrideLightshowColors,
                gameplayModifiers, playerSettings, null, _environmentsListModel,
                new GameplayAdditionalInformation("Exit Replay"), beforeSceneSwitch, null, ReplayEnd, null);
#endif
        }

        private bool TryStartWithHeck(BeatmapLevel beatmapLevel, BeatmapKey beatmapKey,
            OverrideEnvironmentSettings environmentSettings, ColorScheme colorScheme, bool overrideLightshowColors,
            GameplayModifiers gameplayModifiers, PlayerSpecificSettings playerSettings, Action beforeSceneSwitch,
            PracticeSettings practiceSettings) {
            var assembly = PluginManager.GetPluginFromId("Heck")?.Assembly;
            if (assembly == null) return false;
            try {
                var parametersType = assembly.GetType("Heck.PlayView.StartStandardLevelParameters", true);
                var managerType = assembly.GetType("Heck.PlayView.PlayViewManager", true);
                var constructor = parametersType.GetConstructors().Single(method => method.GetParameters().FirstOrDefault()?.Name == "gameMode");
                var arguments = constructor.GetParameters().Select(parameter => parameter.Name switch {
                    "gameMode" => (object)GameModes.ReplayName,
#if LEGATO_BEFORE_MULTIPLAYER
                    "difficultyBeatmap" => beatmapKey.difficultyBeatmap,
                    "previewBeatmapLevel" => beatmapLevel.previewBeatmapLevel,
#else
                    "beatmapKey" or "difficultyBeatmap" => Legato.Beatmaps.ReplayLaunchValues.Key(beatmapKey),
                    "beatmapLevel" or "previewBeatmapLevel" => Legato.Beatmaps.ReplayLaunchValues.Level(beatmapLevel),
#endif
                    "overrideEnvironmentSettings" => environmentSettings,
                    "overrideColorScheme" or "beatmapOverrideColorScheme" => colorScheme,
                    "playerOverrideLightshowColors" => overrideLightshowColors,
                    "gameplayModifiers" => gameplayModifiers,
                    "playerSpecificSettings" => playerSettings,
                    "environmentsListModel" => _environmentsListModel,
#if !LEGATO_BEFORE_MULTIPLAYER
                    "gameplayAdditionalInformation" => new GameplayAdditionalInformation("Exit Replay"),
#endif
                    "backButtonText" => "Exit Replay",
                    "useTestNoteCutSoundEffects" or "startPaused" => false,
                    "beforeSceneSwitchToGameplayCallback" or "beforeSceneSwitchCallback" => beforeSceneSwitch,
                    "levelFinishedCallback" => (Action<StandardLevelScenesTransitionSetupData, LevelCompletionResults>)ReplayEnd,
                    "practiceSettings" => practiceSettings,
                    "afterSceneSwitchToGameplayCallback" or "afterSceneSwitchCallback"
                        or "levelRestartedCallback" or "beatmapLevelData" or "recordingToolData" => null,
                    _ when parameter.HasDefaultValue => parameter.DefaultValue,
                    _ => throw new NotSupportedException($"Unsupported Heck replay launch parameter: {parameter.Name}")
                }).ToArray();
                var startParameters = constructor.Invoke(arguments);
                var manager = _container.Resolve(managerType);
                var init = managerType.GetMethod("Init", BindingFlags.Instance | BindingFlags.NonPublic);
#if LEGATO_BEFORE_MULTIPLAYER
                var flowCoordinator = _container.Resolve<MainFlowCoordinator>().YoungestChildFlowCoordinatorOrSelf();
                init.Invoke(manager, new object[] { startParameters, flowCoordinator, false });
#else
                init.Invoke(manager, new object[] { startParameters, false });
#endif
                Plugin.Log.Info("Replay launch routed through Heck play views");
                return true;
            } catch (Exception ex) {
                Plugin.Log.Warn($"Heck replay settings unavailable: {ex}");
                return false;
            }
        }

        private void ReplayEnd(StandardLevelScenesTransitionSetupData standardLevelSceneSetupData, LevelCompletionResults levelCompletionResults) {

            _replayState.EndPlayback();
            _scoreSubmissionService.ResumeAfterReplay();
        }
    }
}
