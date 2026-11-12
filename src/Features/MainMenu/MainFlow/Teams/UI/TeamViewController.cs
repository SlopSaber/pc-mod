using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using Newtonsoft.Json;
using ScoreSaber.Core.Presentation;
using ScoreSaber.Features.MainMenu.MainFlow.Teams;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Zenject;

namespace ScoreSaber.Features.MainMenu.MainFlow.Teams.UI {
    [HotReload]
    internal class TeamViewController : BSMLAutomaticViewController {
        private const string TeamUrl = "https://raw.githubusercontent.com/Umbranoxio/ScoreSaber-Team/main/team.json";

        [UIComponent("tab-selector")]
        protected readonly TabSelector _tabSelector = null;

        [UIValue("team-hosts")]
        protected readonly List<object> _teamHosts = new List<object>();

        private Http _http = null;
        private ScoreSaberUIMaterials _materials = null;
        private Task<ScoreSaberTeam> _teamTask;
        private ScoreSaberTeam _team;
        private TextSegmentedControl _selectionPublisher;
        private Action<SegmentedControl, int> _selectionHandler;
        private int _activationRevision;
        private int _parseRevision;
        private int _acknowledgedParseRevision = -1;
        private bool _active;
        private bool _disposed;
        private bool _viewReady;
        private bool _parseFallbackUsed;

        public override string FallbackContent {
            get {
                _parseFallbackUsed = true;
                return base.FallbackContent;
            }
        }

        [Inject]
        internal void Construct(Http http, ScoreSaberUIMaterials materials) {
            _http = http;
            _materials = materials;
        }

        [UIAction("#post-parse")]
        protected void Parsed() {
            if (!OwnsActivation(_activationRevision) || _parseFallbackUsed || _tabSelector == null) return;
            _tabSelector.transform.localScale *= 0.75f;
            _acknowledgedParseRevision = _parseRevision;
        }

        protected override async void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling) {
            if (_disposed) return;
            _active = true;
            int revision = ++_activationRevision;
            DetachSelection();
            try {
                if (_team == null) {
                    var task = _teamTask;
                    if (task == null || task.IsCanceled || task.IsFaulted) {
                        task = GetTeam();
                        if (OwnsActivation(revision)) _teamTask = task;
                    }
                    var team = await task;
                    if (!OwnsActivation(revision)) return;
                    _team = team;
                }

                if (!OwnsActivation(revision)) return;
                bool firstParse = firstActivation || !_viewReady || _tabSelector == null;
                bool needsParse = firstParse || ContentChanged;
                if (needsParse) {
                    var hosts = new List<object>();
                    foreach (KeyValuePair<TeamType, List<TeamMember>> member in _team.TeamMembers) {
                        if (!OwnsActivation(revision)) return;
                        string teamName = member.Key == TeamType.RT ? "Ranking Team" : member.Key.ToString();
                        hosts.Add(TeamToProfileHost(member.Value, teamName));
                    }
                    if (!OwnsActivation(revision)) return;
                    _teamHosts.Clear();
                    _teamHosts.AddRange(hosts);
                    ++_parseRevision;
                }
                _viewReady = false;
                _parseFallbackUsed = false;
                base.DidActivate(firstParse, addedToHierarchy, screenSystemEnabling);
                if (!OwnsActivation(revision)) return;
                if (_parseFallbackUsed || _tabSelector == null || (needsParse && _acknowledgedParseRevision != _parseRevision))
                    throw new InvalidOperationException("The team page did not finish parsing its selector.");

                var publisher = _tabSelector.GetTextSegmentedControl();
                if (publisher == null) throw new InvalidOperationException("The team page selector is unavailable.");
                if (!OwnsActivation(revision)) return;
                _selectionPublisher = publisher;
                _selectionHandler = (control, pos) => DidSelect(control, pos, revision);
                publisher.didSelectCellEvent += _selectionHandler;
                if (_teamHosts.Count > 0) InitializeHost((TeamHost)_teamHosts[0], revision, publisher);
                if (OwnsActivation(revision)) _viewReady = true;
            } catch (Exception error) {
                FailActivation(revision, error);
            }
        }

        protected override void DidDeactivate(bool removedFromHierarchy, bool screenSystemDisabling) {
            _active = false;
            ++_activationRevision;
            DetachSelection();
            base.DidDeactivate(removedFromHierarchy, screenSystemDisabling);
        }

        protected override void OnDestroy() {
            _disposed = true;
            _active = false;
            ++_activationRevision;
            DetachSelection();
            base.OnDestroy();
        }

        private bool OwnsActivation(int revision) =>
            !_disposed && _active && revision == _activationRevision && this != null;

        private void DetachSelection() {
            var publisher = _selectionPublisher;
            var handler = _selectionHandler;
            _selectionPublisher = null;
            _selectionHandler = null;
            if (!ReferenceEquals(publisher, null) && handler != null)
                publisher.didSelectCellEvent -= handler;
        }

        private void DidSelect(SegmentedControl segmentedControl, int pos, int revision) {
            if (!OwnsActivation(revision) || !_viewReady || !ReferenceEquals(segmentedControl, _selectionPublisher) ||
                pos < 0 || pos >= _teamHosts.Count || !(_teamHosts[pos] is TeamHost host)) return;
            try { InitializeHost(host, revision, _selectionPublisher); }
            catch (Exception error) { FailActivation(revision, error); }
        }

        private void InitializeHost(TeamHost host, int revision, TextSegmentedControl publisher) {
            if (!OwnsActivation(revision) || !ReferenceEquals(_selectionPublisher, publisher)) return;
            host.Init();
            foreach (TeamUserInfo profile in host.profiles) {
                if (!OwnsActivation(revision) || !ReferenceEquals(_selectionPublisher, publisher)) return;
                profile.LoadImage();
            }
        }

        private void FailActivation(int revision, Exception error) {
            if (!OwnsActivation(revision)) return;
            _viewReady = false;
            DetachSelection();
            try {
                string reason = error is HttpErrorException http ? $"HTTP {http.statusCode}" : error.GetType().Name;
                Plugin.Log.Warn($"Unable to load the ScoreSaber team page ({reason}). Reopen the page to retry.");
                Plugin.Log.Debug(error);
            } catch { }
        }

        private TeamHost TeamToProfileHost(List<TeamMember> team, string teamName) {

            List<TeamUserInfo> host = new List<TeamUserInfo>();
            foreach (TeamMember member in team) {
                host.Add(new TeamUserInfo(_materials, member.ProfilePicture, member.Name, member.Discord, member.GitHub, member.Twitch, member.Twitter, member.YouTube));
            }
            return new TeamHost(teamName, host);
        }

        private async Task<ScoreSaberTeam> GetTeam() {
            string response = await _http.GetRawAsync(TeamUrl);
            var team = JsonConvert.DeserializeObject<ScoreSaberTeam>(response);
            if (team == null || team.TeamMembers == null)
                throw new JsonSerializationException("The team response has no member dictionary.");
            foreach (var group in team.TeamMembers) {
                if (group.Value == null) throw new JsonSerializationException("The team response has a null member list.");
                foreach (var member in group.Value) {
                    if (member == null) throw new JsonSerializationException("The team response has a null member.");
                }
            }
            return team;
        }
    }
}
