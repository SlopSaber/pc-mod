using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Legato.Platform {
    public sealed class LegacyPlatformUserInfo {
        public enum Platform { Test, Steam, Oculus }

        public Platform platform { get; }
        public string platformUserId { get; }
        public string userName { get; }

        internal LegacyPlatformUserInfo(Platform platform, string id, string name) {
            this.platform = platform;
            platformUserId = id;
            userName = name;
        }
    }

    internal sealed class GamePlatformAdapter : IPlatformUserProvider, IPlatformAuthenticationProvider, IPlatformFriendsProvider, IDisposable {
        private readonly PlatformUserModelSO _platform;
        private readonly PlatformAuthentication _authentication;
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private Task<string> _steamTicketTask;
        private SteamWebTicket _steamTicket;
        private bool _disposed;

        public GamePlatformAdapter(PlatformUserModelSO platform) {
            _platform = platform;
            _authentication = new PlatformAuthentication(platform);
        }

        public async Task<UserInfo> GetUserInfo(CancellationToken cancellationToken) {
            var identity = await _authentication.GetIdentity(cancellationToken);
            var platform = identity.Platform switch {
                AuthenticationPlatform.Steam => UserInfo.Platform.Steam,
                AuthenticationPlatform.Meta => UserInfo.Platform.Oculus,
                _ => UserInfo.Platform.Test
            };
            return new UserInfo(platform, identity.UserId, identity.DisplayName);
        }

        public Task<string> GetAuthToken() {
            var token = _lifetime.Token;
            token.ThrowIfCancellationRequested();
            if (_platform.platformInfo.platform != PlatformInfo.Platform.Steam)
                return _authentication.GetLegacyToken(token);

            if (_steamTicketTask == null || _steamTicketTask.IsFaulted || _steamTicketTask.IsCanceled)
                _steamTicketTask = RequestSteamTicket(token);
            return _steamTicketTask;
        }

        private async Task<string> RequestSteamTicket(CancellationToken token) {
            var ticket = await SteamWebTicket.Create(string.Empty, TimeSpan.FromSeconds(15), token);
            if (token.IsCancellationRequested) {
                ticket.Dispose();
                token.ThrowIfCancellationRequested();
            }
            _steamTicket = ticket;
            return ticket.Token;
        }

        public async Task<string> GetCrossPlatformAccessToken(CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            var completion = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = Oculus.Platform.Users.GetAccessToken();
            if (request == null) return string.Empty;
            request.OnComplete(message => completion.TrySetResult(message.IsError ? string.Empty : message.Data));
            using var registration = cancellationToken.Register(() => completion.TrySetCanceled());
            return await completion.Task;
        }

        public async Task<IReadOnlyList<string>> GetFriendUserIds() {
            var token = _lifetime.Token;
            token.ThrowIfCancellationRequested();
            var completion = new TaskCompletionSource<IReadOnlyList<string>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var request = _platform.GetUserFriendsUserIds(false, (result, ids) => completion.TrySetResult(
                result == PlatformUserModelSO.GetUserFriendsUserIdsResult.OK && ids != null ? ids : Array.Empty<string>()));
            using var registration = token.Register(() => completion.TrySetCanceled());
            try {
                return await completion.Task;
            } catch (OperationCanceledException) when (token.IsCancellationRequested) {
                request?.Cancel();
                throw;
            }
        }

        public void Dispose() {
            if (_disposed) return;
            _disposed = true;
            _lifetime.Cancel();
            _steamTicket?.Dispose();
            _lifetime.Dispose();
        }
    }
}
