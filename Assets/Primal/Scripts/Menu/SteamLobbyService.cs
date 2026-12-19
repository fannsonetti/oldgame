using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

namespace Primal
{
    /// <summary>
    /// Steam membership, invitations, avatars and delivery (Steam Networking Messages, relayed by Valve).
    /// The app id comes from steam_appid.txt: 480 (Spacewar) until the game has its own.
    /// </summary>
    public sealed class SteamLobbyService : NetworkLobbyService
    {
        /// <summary>PlayerPrefs switch for the offline test lobby (menu PRIMAL/Use Local Test Lobby).</summary>
        public const string LocalTestKey = "Primal.LocalTestLobby";
        // everyone testing with app 480 shares it, so a lobby must name this game and protocol
        const string GameKey = "primal", Protocol = "7", HostKey = "host";

        readonly List<LobbyMember> members = new List<LobbyMember>();
        readonly Dictionary<ulong, Texture2D> avatars = new Dictionary<ulong, Texture2D>();
        readonly HashSet<string> removed = new HashSet<string>();
        readonly List<object> subscriptions = new List<object>(); // keeps Steam callbacks alive
        readonly IntPtr[] inbox = new IntPtr[32];
        CSteamID lobby, joining;
        string hostId;
        int generation;
        bool inviteWhenOpen, ready;

        public override IReadOnlyList<LobbyMember> Members => members.AsReadOnly();
        public override string LocalId => SteamUser.GetSteamID().m_SteamID.ToString();
        public override string LeaderId => lobby.IsValid() ? hostId : LocalId;

        protected override bool SessionJoined => lobby.IsValid() || joining.IsValid();

        /// <summary>Null when Steam is not running or the test lobby was asked for.</summary>
        public static LobbyService TryCreate()
        {
            if (Instance) return Instance;
            if (PlayerPrefs.GetInt(LocalTestKey) != 0) return null;
            try
            {
                if (!SteamAPI.Init()) { Debug.LogWarning("[Primal] Steam is not available; using the local lobby. Start Steam and check steam_appid.txt."); return null; }
            }
            catch (Exception e) { Debug.LogWarning("[Primal] Steam could not start; using the local lobby. " + e.Message); return null; }
            var go = new GameObject("Steam Lobby Service");
            DontDestroyOnLoad(go);
            return go.AddComponent<SteamLobbyService>();
        }

        protected override void Awake()
        {
            base.Awake();
            Application.runInBackground = true; // an alt-tabbed host must keep serving the world
            SteamNetworkingUtils.InitRelayNetworkAccess();
            subscriptions.Add(Callback<GameLobbyJoinRequested_t>.Create(e => Accept(e.m_steamIDLobby)));
            subscriptions.Add(Callback<LobbyEnter_t>.Create(OnEntered));
            subscriptions.Add(Callback<LobbyChatUpdate_t>.Create(e => OnLobbyUpdate(e.m_ulSteamIDLobby)));
            subscriptions.Add(Callback<LobbyDataUpdate_t>.Create(e => OnLobbyUpdate(e.m_ulSteamIDLobby)));
            subscriptions.Add(Callback<AvatarImageLoaded_t>.Create(e => { if (Find(e.m_steamID.m_SteamID.ToString()) != null) Rebuild(); }));
            subscriptions.Add(Callback<PersonaStateChange_t>.Create(e => { if (Find(e.m_ulSteamID.ToString()) != null) Rebuild(); }));
            subscriptions.Add(Callback<SteamNetworkingMessagesSessionRequest_t>.Create(e =>
            {
                var identity = e.m_identityRemote;
                if (Find(identity.GetSteamID().m_SteamID.ToString()) != null) SteamNetworkingMessages.AcceptSessionWithUser(ref identity);
            }));
            Rebuild();
            // an invitation accepted while the game was closed
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out var id)) Accept(new CSteamID(id));
        }

        // ------------------------------------------------------------------ hosting and joining
        protected override void OpenSession()
        {
            int mine = ++generation;
            var result = CallResult<LobbyCreated_t>.Create((e, failed) =>
            {
                var created = new CSteamID(e.m_ulSteamIDLobby);
                bool ok = !failed && e.m_eResult == EResult.k_EResultOK;
                if (mine != generation) { if (ok) SteamMatchmaking.LeaveLobby(created); return; } // left before Steam answered
                if (!ok) { inviteWhenOpen = false; Fail("Steam could not create a lobby. Invite again to retry."); return; }
                lobby = created; hostId = LocalId;
                SteamMatchmaking.SetLobbyData(lobby, GameKey, Protocol);
                SteamMatchmaking.SetLobbyData(lobby, HostKey, hostId);
                PublishSelf();
                if (inviteWhenOpen) { inviteWhenOpen = false; Invite(); }
            });
            result.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, Mathf.Clamp(capacity, 1, 5)));
            subscriptions.Add(result);
        }

        void Accept(CSteamID invited)
        {
            if (invited == lobby || invited == joining) return;
            WhenAtMenu(() => { Leave(); joining = invited; SteamMatchmaking.JoinLobby(invited); });
        }

        void OnEntered(LobbyEnter_t e)
        {
            var entered = new CSteamID(e.m_ulSteamIDLobby);
            if (entered != joining) return; // our own new lobby, or a join that was abandoned
            joining = default;
            if (e.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess) { End("Could not join: the lobby is full, closed or no longer exists."); return; }
            string host = SteamMatchmaking.GetLobbyData(entered, HostKey);
            if (SteamMatchmaking.GetLobbyData(entered, GameKey) != Protocol || host != SteamMatchmaking.GetLobbyOwner(entered).m_SteamID.ToString())
            { SteamMatchmaking.LeaveLobby(entered); End("That lobby belongs to a different game or version."); return; }
            lobby = entered; hostId = host;
            capacity = Mathf.Clamp(SteamMatchmaking.GetLobbyMemberLimit(lobby), 1, 5);
            PublishSelf();
            BeginGuest();
        }

        protected override void CloseSession()
        {
            generation++; inviteWhenOpen = false; ready = false; joining = default; removed.Clear();
            if (lobby.IsValid()) SteamMatchmaking.LeaveLobby(lobby);
            lobby = default; hostId = null; capacity = 5;
            Rebuild();
        }


        void OnLobbyUpdate(ulong id)
        {
            if (!lobby.IsValid() || id != lobby.m_SteamID) return;
            // Steam hands a lobby to another member when its owner leaves; the world left with the host
            if (!IsLeader && SteamMatchmaking.GetLobbyOwner(lobby).m_SteamID.ToString() != hostId) { End("The host left the lobby."); return; }
            Rebuild();
        }

        // ------------------------------------------------------------------ members
        void Rebuild()
        {
            members.Clear();
            if (!lobby.IsValid()) members.Add(Member(SteamUser.GetSteamID(), PlayerPrefs.GetInt("Primal.Character", 0).ToString(), ready));
            else
                for (int i = 0, n = SteamMatchmaking.GetNumLobbyMembers(lobby); i < n; i++)
                {
                    var id = SteamMatchmaking.GetLobbyMemberByIndex(lobby, i);
                    if (removed.Contains(id.m_SteamID.ToString())) continue;
                    members.Add(Member(id, SteamMatchmaking.GetLobbyMemberData(lobby, id, "character"), SteamMatchmaking.GetLobbyMemberData(lobby, id, "ready") == "1"));
                }
            Publish();
        }

        LobbyMember Member(CSteamID id, string character, bool isReady)
        {
            string key = id.m_SteamID.ToString();
            var kind = int.TryParse(character, out var c) && Enum.IsDefined(typeof(CharacterKind), c) ? (CharacterKind)c : CharacterKind.Caveman;
            var saved = World?.Find(key); // returning survivors keep their saved character
            return new LobbyMember
            {
                id = key,
                username = id == SteamUser.GetSteamID() ? SteamFriends.GetPersonaName() : SteamFriends.GetFriendPersonaName(id),
                avatar = Avatar(id), character = saved?.character ?? kind, ready = isReady,
                survivor = id == SteamUser.GetSteamID() ? PlayerPrefs.GetString("Primal.Survivor", "") : lobby.IsValid() ? SteamMatchmaking.GetLobbyMemberData(lobby, id, "survivor") : "",
                appearance = saved?.appearance ?? (id == SteamUser.GetSteamID() ? CharacterAppearance.Preference : CharacterAppearance.FromCode(int.TryParse(SteamMatchmaking.GetLobbyMemberData(lobby, id, "appearance"), out var code) ? code : 0)),
            };
        }

        Texture2D Avatar(CSteamID id)
        {
            if (avatars.TryGetValue(id.m_SteamID, out var cached)) return cached;
            int image = SteamFriends.GetMediumFriendAvatar(id);
            if (image <= 0 || !SteamUtils.GetImageSize(image, out var width, out var height)) return null; // still loading
            var pixels = new byte[width * height * 4];
            if (!SteamUtils.GetImageRGBA(image, pixels, pixels.Length)) return null;
            var flipped = new byte[pixels.Length]; int row = (int)width * 4;
            for (int y = 0; y < height; y++) Buffer.BlockCopy(pixels, y * row, flipped, ((int)height - 1 - y) * row, row);
            var texture = new Texture2D((int)width, (int)height, TextureFormat.RGBA32, false);
            texture.LoadRawTextureData(flipped); texture.Apply();
            return avatars[id.m_SteamID] = texture;
        }

        void PublishSelf()
        {
            if (lobby.IsValid())
            {
                SteamMatchmaking.SetLobbyMemberData(lobby, "character", PlayerPrefs.GetInt("Primal.Character", 0).ToString());
                SteamMatchmaking.SetLobbyMemberData(lobby, "survivor", PlayerPrefs.GetString("Primal.Survivor", ""));
                SteamMatchmaking.SetLobbyMemberData(lobby, "ready", ready ? "1" : "0");
                SteamMatchmaking.SetLobbyMemberData(lobby, "appearance", CharacterAppearance.Preference.Code.ToString());
            }
            Rebuild();
        }

        public override void SetAppearance(CharacterKind character)
        {
            if (!Enum.IsDefined(typeof(CharacterKind), character)) return;
            PlayerPrefs.SetInt("Primal.Character", (int)character); PlayerPrefs.Save(); PublishSelf();
        }

        public override void SetReady(bool value) { ready = value; PublishSelf(); }

        public override void Remove(string id)
        {
            if (!IsLeader || id == LocalId || Find(id) == null) return;
            Send(id, Kick); removed.Add(id); Rebuild(); // Steam has no kick; the guest leaves when told and is ignored meanwhile
        }

        // ------------------------------------------------------------------ invitations
        public override void Invite()
        {
            if (!IsLeader) return;
            if (!lobby.IsValid())
            {
                if (World == null && !partyOpen) return;
                inviteWhenOpen = true; OpenSession(); Fail("Opening a Steam lobby…"); return;
            }
            if (SteamUtils.IsOverlayEnabled()) { SteamFriends.ActivateGameOverlayInviteDialog(lobby); return; }
            var friends = new List<(string id, string name, int rank)>();
            for (int i = 0, n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate); i < n; i++)
            {
                var id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (SteamFriends.GetFriendPersonaState(id) == EPersonaState.k_EPersonaStateOffline || Find(id.m_SteamID.ToString()) != null) continue;
                bool here = SteamFriends.GetFriendGamePlayed(id, out var game) && game.m_gameID.AppID() == SteamUtils.GetAppID();
                friends.Add((id.m_SteamID.ToString(), SteamFriends.GetFriendPersonaName(id), here ? 0 : 1));
            }
            friends.Sort((a, b) => a.rank != b.rank ? a.rank - b.rank : string.Compare(a.name, b.name, StringComparison.CurrentCultureIgnoreCase));
            OfferFriends(friends.ConvertAll(f => (f.id, f.name)));
        }

        public override void InviteFriend(string id)
        {
            if (!lobby.IsValid() || !ulong.TryParse(id, out var friend)) return;
            removed.Remove(id);
            Fail(SteamMatchmaking.InviteUserToLobby(lobby, new CSteamID(friend)) ? "Invitation sent." : "Steam could not send the invitation.");
            Rebuild();
        }

        // ------------------------------------------------------------------ transport
        protected override void Transmit(string to, byte[] data, bool reliable)
        {
            if (!ulong.TryParse(to, out var steamId)) return;
            var identity = new SteamNetworkingIdentity(); identity.SetSteamID64(steamId);
            int flags = (reliable ? Constants.k_nSteamNetworkingSend_Reliable : Constants.k_nSteamNetworkingSend_UnreliableNoDelay) | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession;
            var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                var result = SteamNetworkingMessages.SendMessageToUser(ref identity, pin.AddrOfPinnedObject(), (uint)data.Length, flags, 0);
                if (reliable && result != EResult.k_EResultOK) Debug.LogWarning($"[Primal] Steam send to {to} failed: {result}");
            }
            finally { pin.Free(); }
        }

        protected override void Update()
        {
            SteamAPI.RunCallbacks();
            int count;
            do
            {
                count = SteamNetworkingMessages.ReceiveMessagesOnChannel(0, inbox, inbox.Length);
                for (int i = 0; i < count; i++)
                {
                    var message = SteamNetworkingMessage_t.FromIntPtr(inbox[i]);
                    var data = new byte[message.m_cbSize];
                    Marshal.Copy(message.m_pData, data, 0, data.Length);
                    var from = message.m_identityPeer.GetSteamID().m_SteamID.ToString();
                    SteamNetworkingMessage_t.Release(inbox[i]);
                    Receive(from, data);
                }
            } while (count == inbox.Length);
            base.Update();
        }

        void OnDestroy()
        {
            if (lobby.IsValid()) SteamMatchmaking.LeaveLobby(lobby);
            foreach (var texture in avatars.Values) Destroy(texture);
            SteamAPI.Shutdown();
        }
    }
}
