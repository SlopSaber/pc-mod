global using Legato;
global using Legato.Beatmaps;
global using Legato.Gameplay;
global using Legato.Gameplay.Controllers;
#if LEGATO_BEFORE_MULTIPLAYER
global using CurvedTextMeshPro = TMPro.TextMeshProUGUI;
global using ImageView = BeatSaberMarkupLanguage.Components.LegacyImageView;
global using ComboController = ScoreController;
global using EnvironmentsListModel = EnvironmentsListSO;
global using IGameEnergyCounter = GameEnergyCounter;
global using UserInfo = Legato.Platform.LegacyPlatformUserInfo;
#else
global using Legato.Gameplay.Movement;
global using Legato.XR.Headset;
global using Legato.XR.InputFocus;
#endif
global using Legato.Leaderboards;
global using Legato.Platform;
global using Legato.Platform.Authentication;
global using Legato.Platform.Friends;
global using Legato.Platform.Users;
global using Legato.Presentation;
global using Legato.Resources;
global using Legato.Rooms;
global using Legato.XR;
