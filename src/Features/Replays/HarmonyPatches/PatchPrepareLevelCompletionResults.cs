using HarmonyLib;

namespace ScoreSaber.Features.Replays.HarmonyPatches {
    [HarmonyPatch(typeof(PrepareLevelCompletionResults), nameof(PrepareLevelCompletionResults.FillLevelCompletionResults))]
    internal class PatchPrepareLevelCompletionResults {
        internal static void Prefix(ref LevelCompletionResults.LevelEndStateType levelEndStateType) {
            if (ReplayStateRegistry.IsPlaybackEnabled) {
#if LEGATO_BEFORE_MULTIPLAYER
                levelEndStateType = LevelCompletionResults.LevelEndStateType.None;
#else
                levelEndStateType = LevelCompletionResults.LevelEndStateType.Incomplete;
#endif
            }
        }
    }
}
