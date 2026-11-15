namespace ScoreSaber.Core.Gameplay {
    internal static class CompletionResultsCompatibility {
        internal static int GetModifiedScore(LevelCompletionResults results) => Legato.Gameplay.CompletionResultsAdapter.GetModifiedScore(results);
        internal static int GetMultipliedScore(LevelCompletionResults results) => Legato.Gameplay.CompletionResultsAdapter.GetMultipliedScore(results);
        internal static int GetMissedCount(LevelCompletionResults results) => Legato.Gameplay.CompletionResultsAdapter.GetMissedCount(results);
    }
}
