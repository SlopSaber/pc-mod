namespace ScoreSaber.Features.Replays {
    internal static class ReplaySaberAccess {
        internal static Saber GetLeftSaber(SaberManager manager) =>
#if LEGATO_BEFORE_MULTIPLAYER
            Legato.Models.SaberGameplayBindings.LeftSaber(manager);
#else
            manager.leftSaber;
#endif

        internal static Saber GetRightSaber(SaberManager manager) =>
#if LEGATO_BEFORE_MULTIPLAYER
            Legato.Models.SaberGameplayBindings.RightSaber(manager);
#else
            manager.rightSaber;
#endif

        internal static float GetBladeSpeed(Saber saber) =>
#if LEGATO_BEFORE_MULTIPLAYER
            saber.bladeSpeed;
#else
            saber.GetMovementDataForLogic().bladeSpeed;
#endif
    }
}
