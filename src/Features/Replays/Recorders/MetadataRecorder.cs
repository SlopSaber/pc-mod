using System;
using ScoreSaber.Core;
using ScoreSaber.Core.Gameplay;
using ScoreSaber.Features.Replays.Format;
using Zenject;

namespace ScoreSaber.Features.Replays.Recorders {
    internal class MetadataRecorder : TimeSynchronizer, IInitializable, IDisposable {
        BeatmapObjectSpawnController.InitData _beatmapObjectSpawnControllerInitData;
        private readonly GameplayCoreSceneSetupData _gameplayCoreSceneSetupData;
        private readonly RoomSettings _roomSettings;
        private readonly IGameEnergyCounter _gameEnergyCounter;
        private readonly ScoreSaberRuntimeInfo _runtimeInfo;
        private readonly AudioTimeSyncController.InitData _audioTimeSyncInitData;
        private readonly GameplayMetadataProvider _metadataProvider;
#if LEGATO_BEFORE_MULTIPLAYER
        private readonly ColorManager _colorManager;
#endif
        private float _failTime;

        public MetadataRecorder(GameplayCoreSceneSetupData gameplayCoreSceneSetupData, BeatmapObjectSpawnController.InitData beatmapObjectSpawnControllerInitData, IGameEnergyCounter gameEnergyCounter, RoomSettings roomSettings, ScoreSaberRuntimeInfo runtimeInfo, GameplayMetadataProvider metadataProvider, [InjectOptional] AudioTimeSyncController.InitData audioTimeSyncInitData
#if LEGATO_BEFORE_MULTIPLAYER
            , ColorManager colorManager
#endif
        ) {

            _beatmapObjectSpawnControllerInitData = beatmapObjectSpawnControllerInitData;
            _gameEnergyCounter = gameEnergyCounter;
            _gameplayCoreSceneSetupData = gameplayCoreSceneSetupData;
            _roomSettings = roomSettings;
            _runtimeInfo = runtimeInfo;
            _metadataProvider = metadataProvider;
            _audioTimeSyncInitData = audioTimeSyncInitData;
#if LEGATO_BEFORE_MULTIPLAYER
            _colorManager = colorManager;
#endif
        }

        public void Initialize() => _gameEnergyCounter.gameEnergyDidReach0Event += GameEnergyCounter_gameEnergyDidReach0Event;

        public void Dispose() => _gameEnergyCounter.gameEnergyDidReach0Event -= GameEnergyCounter_gameEnergyDidReach0Event;

        private void GameEnergyCounter_gameEnergyDidReach0Event() => _failTime = audioTimeSyncController.songTime;

        public Metadata Export() {

            VRPosition roomCenter = new VRPosition() {
                X = _roomSettings.Center.x,
                Y = _roomSettings.Center.y,
                Z = _roomSettings.Center.z
            };

            var playerSettings = _gameplayCoreSceneSetupData.playerSpecificSettings;
#if LEGATO_BEFORE_MULTIPLAYER
            var colors = _colorManager._colorScheme ?? _colorManager._defaultColorScheme.colorScheme;
            const int allEnvironmentEffects = 0;
            const int noEnvironmentEffects = 10;
            int effectsPreset = playerSettings.staticLights ? noEnvironmentEffects : allEnvironmentEffects;
#else
            var colors = _gameplayCoreSceneSetupData.colorScheme;
#endif
            return new Metadata() {
                Version = new Version("3.1.0"),
                LevelID = _gameplayCoreSceneSetupData.GetBeatmapLevel().levelID,
                Difficulty = BeatmapDifficultyMethods.DefaultRating(_gameplayCoreSceneSetupData.GetBeatmapKey().difficulty),
                Characteristic = _gameplayCoreSceneSetupData.GetBeatmapKey().CharacteristicSerializedName(),
                Environment = _gameplayCoreSceneSetupData.GetEnvironmentSerializedName(),
                Modifiers = GetModifierList(_gameplayCoreSceneSetupData.gameplayModifiers),
#if LEGATO_BEFORE_MULTIPLAYER
                NoteSpawnOffset = _beatmapObjectSpawnControllerInitData.noteJumpStartBeatOffset,
#else
                NoteSpawnOffset = _beatmapObjectSpawnControllerInitData.noteJumpValue,
#endif
                LeftHanded = _gameplayCoreSceneSetupData.playerSpecificSettings.leftHanded,
                InitialHeight = _gameplayCoreSceneSetupData.playerSpecificSettings.playerHeight,
                RoomRotation = _roomSettings.Rotation,
                RoomCenter = roomCenter,
                FailTime = _failTime,
                GameVersion = _runtimeInfo.GameVersion,
                PluginVersion = _runtimeInfo.PluginVersion,
                Platform = "PC",
                HasPlaySettingsExtension = true,
                SongSpeed = SongSpeed(),
                JumpDistance = _metadataProvider.JumpDistance(_beatmapObjectSpawnControllerInitData),
                LeftSaberColor = colors?.saberAColor,
                RightSaberColor = colors?.saberBColor,
                ObstacleColor = colors?.obstaclesColor,
                EnvironmentColor0 = colors?.environmentColor0,
                EnvironmentColor1 = colors?.environmentColor1,
                EnvironmentColor0Boost = colors?.environmentColor0Boost,
                EnvironmentColor1Boost = colors?.environmentColor1Boost,
                SupportsEnvironmentColorBoost = colors?.supportsEnvironmentColorBoost ?? false,
#if LEGATO_BEFORE_MULTIPLAYER
                EnvironmentEffectsFilterDefaultPreset = effectsPreset,
                EnvironmentEffectsFilterExpertPlusPreset = effectsPreset,
                EnvironmentEffectsFilterPreset = effectsPreset,
#else
                EnvironmentColorW = colors?.environmentColorW,
                EnvironmentColorWBoost = colors?.environmentColorWBoost,
                EnvironmentEffectsFilterDefaultPreset = (int)playerSettings.environmentEffectsFilterDefaultPreset,
                EnvironmentEffectsFilterExpertPlusPreset = (int)playerSettings.environmentEffectsFilterExpertPlusPreset,
                EnvironmentEffectsFilterPreset = CurrentEnvironmentEffectsFilterPreset(),
                HideNoteSpawnEffect = playerSettings.hideNoteSpawnEffect,
                ArcsHapticFeedback = playerSettings.arcsHapticFeedback,
#endif
                NoTextsAndHuds = playerSettings.noTextsAndHuds,
                SaberTrailIntensity = playerSettings.saberTrailIntensity,
                ArcVisibility = _metadataProvider.ArcVisibility(playerSettings),
                ControllerOffsets = ReplayControllerOffsets(_metadataProvider.ControllerPoses()),
            };

        }

        public string[] GetModifierList(GameplayModifiers modifiers) => ScoreSaberGameplayModifiers.ToCodeList(modifiers, true).ToArray();

        private float SongSpeed() {
            if (_audioTimeSyncInitData != null && _audioTimeSyncInitData.timeScale > 0f) {
                return _audioTimeSyncInitData.timeScale;
            }

            return audioTimeSyncController != null ? audioTimeSyncController.timeScale : 1f;
        }

#if !LEGATO_BEFORE_MULTIPLAYER
        private int CurrentEnvironmentEffectsFilterPreset() {
            if (_gameplayCoreSceneSetupData.GetBeatmapKey().difficulty == BeatmapDifficulty.ExpertPlus) {
                return (int)_gameplayCoreSceneSetupData.playerSpecificSettings.environmentEffectsFilterExpertPlusPreset;
            }

            return (int)_gameplayCoreSceneSetupData.playerSpecificSettings.environmentEffectsFilterDefaultPreset;
        }
#endif

        private static ReplayControllerOffsets? ReplayControllerOffsets(ControllerPoseSet? controllerPoses) {
            if (!controllerPoses.HasValue) {
                return null;
            }

            ControllerPoseSet poses = controllerPoses.Value;
            return new ReplayControllerOffsets {
                Shared = ReplayControllerOffset(poses.Shared),
                Left = ReplayControllerOffset(poses.Left),
                Right = ReplayControllerOffset(poses.Right)
            };
        }

        private static ReplayControllerOffset? ReplayControllerOffset(ControllerPose? controllerPose) {
            if (!controllerPose.HasValue) {
                return null;
            }

            ControllerPose pose = controllerPose.Value;
            return new ReplayControllerOffset {
                Position = new VRPosition { X = pose.Position.x, Y = pose.Position.y, Z = pose.Position.z },
                Rotation = new VRPosition { X = pose.Rotation.x, Y = pose.Rotation.y, Z = pose.Rotation.z }
            };
        }

    }
}
