using ScoreSaber.Features.Replays.Format;
using ScoreSaber.Features.Live.Replay;
using System;
using System.Collections.Generic;
using Zenject;

namespace ScoreSaber.Features.Replays.Recorders {
    internal class WallEventRecorder : TimeSynchronizer, IInitializable, ITickable, IDisposable {
        private const int InitialWallEventCapacity = 16;

        private readonly PlayerHeadAndObstacleInteraction _playerHeadAndObstacleInteraction;
        private readonly IGameEnergyCounter _gameEnergyCounter;
        private readonly LiveReplayStreamingService _liveReplayStreamingService;
        private readonly List<WallEvent> _wallEvents;
        private readonly List<int> _openContactIndexes;
        private bool _headInObstacle;
#if LEGATO_BEFORE_MULTIPLAYER
        private HashSet<ObstacleData> _previousObstacles = new();
        private HashSet<ObstacleData> _currentObstacles = new();
#endif

        public WallEventRecorder([InjectOptional] PlayerHeadAndObstacleInteraction playerHeadAndObstacleInteraction, [InjectOptional] IGameEnergyCounter gameEnergyCounter, LiveReplayStreamingService liveReplayStreamingService) {

            _playerHeadAndObstacleInteraction = playerHeadAndObstacleInteraction;
            _gameEnergyCounter = gameEnergyCounter;
            _liveReplayStreamingService = liveReplayStreamingService;
            _wallEvents = new List<WallEvent>(InitialWallEventCapacity);
            _openContactIndexes = new List<int>(InitialWallEventCapacity);
        }

        public void Initialize() {
#if !LEGATO_BEFORE_MULTIPLAYER
            if (_playerHeadAndObstacleInteraction != null) {
                _headInObstacle = _playerHeadAndObstacleInteraction.playerHeadIsInObstacle;
                _playerHeadAndObstacleInteraction.headDidEnterObstacleEvent += HeadDidEnterObstacleEvent;
            }
#endif
        }

        public void Tick() {

            if (_playerHeadAndObstacleInteraction == null) {
                return;
            }

#if LEGATO_BEFORE_MULTIPLAYER
            var obstacles = _playerHeadAndObstacleInteraction.intersectingObstacles;
            _currentObstacles.Clear();
            foreach (ObstacleController controller in obstacles) {
                if (controller != null && controller.obstacleData != null
                    && _currentObstacles.Add(controller.obstacleData) && !_previousObstacles.Contains(controller.obstacleData)) {
                    HeadDidEnterObstacleEvent(controller);
                }
            }
            (_previousObstacles, _currentObstacles) = (_currentObstacles, _previousObstacles);
            bool headInObstacle = _previousObstacles.Count > 0;
#else
            bool headInObstacle = _playerHeadAndObstacleInteraction.playerHeadIsInObstacle;
#endif
            if (_headInObstacle && !headInObstacle) {
                CloseOpenContacts();
            }
            _headInObstacle = headInObstacle;
        }

        public void Dispose() {
#if !LEGATO_BEFORE_MULTIPLAYER
            if (_playerHeadAndObstacleInteraction != null) {
                _playerHeadAndObstacleInteraction.headDidEnterObstacleEvent -= HeadDidEnterObstacleEvent;
            }
#endif
        }

        public List<WallEvent> Export() {

            CloseOpenContacts();
            return _wallEvents;
        }

        private void HeadDidEnterObstacleEvent(ObstacleController obstacleController) {

            if (obstacleController == null) {
                return;
            }

            ObstacleData obstacle = obstacleController.obstacleData;
#if LEGATO_BEFORE_MULTIPLAYER
            // Match the game's conversion of v2 obstacles to the v3 replay coordinates.
            bool topObstacle = obstacle.obstacleType == ObstacleType.Top;
#endif
            _wallEvents.Add(new WallEvent {
                Time = audioTimeSyncController.songTime,
                ExitTime = audioTimeSyncController.songTime,
                Energy = CurrentEnergy(),
                ObstacleTime = obstacle.time,
                ObstacleDuration = obstacle.duration,
                LineIndex = obstacle.lineIndex,
                Width = obstacle.width,
#if LEGATO_BEFORE_MULTIPLAYER
                LineLayer = topObstacle ? (int)NoteLineLayer.Top : (int)NoteLineLayer.Base,
                Height = topObstacle ? 3 : 5
#else
                LineLayer = (int)obstacle.lineLayer,
                Height = obstacle.height
#endif
            });
            _openContactIndexes.Add(_wallEvents.Count - 1);
            _headInObstacle = true;
        }

        private void CloseOpenContacts() {

            if (_openContactIndexes.Count == 0) {
                return;
            }

            float exitTime = audioTimeSyncController.songTime;
            float energy = CurrentEnergy();
            foreach (int index in _openContactIndexes) {
                WallEvent wallEvent = _wallEvents[index];
                wallEvent.ExitTime = Math.Max(wallEvent.Time, exitTime);
                wallEvent.Energy = energy;
                _wallEvents[index] = wallEvent;
                _liveReplayStreamingService.RecordWall(wallEvent);
            }
            _openContactIndexes.Clear();
        }

        private float CurrentEnergy() => _gameEnergyCounter != null ? _gameEnergyCounter.energy : 0f;
    }
}
