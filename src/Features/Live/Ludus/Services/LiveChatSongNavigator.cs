using IPA.Utilities.Async;
using ScoreSaber.Features.Live.Compete.Domain;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ScoreSaber.Features.Live.Ludus.Services {
    internal sealed class LiveChatSongNavigator {
        internal Task<bool> TryFocusSong(CompeteSongSelection selection, CancellationToken cancellationToken) {
            if (selection?.BeatmapLevel == null) {
                return Task.FromResult(false);
            }

            return UnityMainThreadTaskScheduler.Factory.StartNew(() => TryFocusSongOnMainThread(selection), cancellationToken);
        }

        private static bool TryFocusSongOnMainThread(CompeteSongSelection selection) {
            bool focused = false;

#if !LEGATO_BEFORE_MULTIPLAYER
            foreach (LevelCollectionNavigationController controller in Active<LevelCollectionNavigationController>()) {
                controller.SelectLevel(selection.BeatmapLevel);
                focused = true;
            }
#endif

            foreach (LevelCollectionViewController controller in Active<LevelCollectionViewController>()) {
#if LEGATO_BEFORE_MULTIPLAYER
                var levels = controller._levelCollectionTableView._previewBeatmapLevels;
                var preview = levels?.FirstOrDefault(level => level.levelID == selection.BeatmapLevel.levelID);
                if (preview == null) {
                    continue;
                }
                controller.SelectLevel(preview);
#else
                controller.SelectLevel(selection.BeatmapLevel);
#endif
                focused = true;
            }

            if (focused) {
                Plugin.Log.Info($"Live chat selected linked map: {selection.Name}");
            }

            return focused;
        }

        private static T[] Active<T>() where T : Component {
            return Resources.FindObjectsOfTypeAll<T>()
                .Where(item => item != null && item.gameObject != null && item.gameObject.activeInHierarchy)
                .ToArray();
        }
    }
}
