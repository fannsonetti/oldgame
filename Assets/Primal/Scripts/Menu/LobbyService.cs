using System;
using System.Collections.Generic;
using UnityEngine;

namespace Primal
{
    [Serializable]
    public sealed class LobbyMember
    {
        public string id, username;
        public Texture2D avatar;
        public CharacterKind character;
        public CharacterAppearance appearance;
        public bool ready;
        /// <summary>The id of the survivor this player has formed; empty while they are still an unformed soul.</summary>
        public string survivor = "";
    }

    // Steam adapters own callbacks, authentication, avatar loading and authoritative membership.
    // UI and campsite consume the same snapshot; neither component owns networking.
    public abstract class LobbyService : MonoBehaviour
    {
        [Range(1, 5)] public int capacity = 5;
        void OnValidate() => capacity = Mathf.Clamp(capacity, 1, 5);
        public abstract IReadOnlyList<LobbyMember> Members { get; }
        public abstract string LocalId { get; }
        public abstract string LeaderId { get; }
        public abstract bool IsLocalTest { get; }
        public bool IsLeader => LocalId == LeaderId;
        /// <summary>The world this lobby is gathering for; returning players take their saved character from it.</summary>
        public virtual SaveData World { get; set; }
        public LobbyMember Find(string id) { foreach (var m in Members) if (m.id == id) return m; return null; }
        public LobbyMember Local => Find(LocalId);
        public int ReadyGuests { get { int n = 0; foreach (var m in Members) if (m.id != LeaderId && m.ready) n++; return n; } }
        /// <summary>The host needs no ready flag, so a solo player can always start.</summary>
        public bool PartyReady => ReadyGuests == Members.Count - 1;
        public event Action Changed;
        public event Action<string> Error;
        protected void Publish() => Changed?.Invoke();
        protected void Fail(string message) => Error?.Invoke(message);
        /// <summary>Opens a private party that has no world yet (the soul lobby). Idempotent; a no-op where there is no network.</summary>
        public virtual void OpenParty() { }
        /// <summary>True once a party exists, hosted or joined, or is being opened or joined.</summary>
        public virtual bool InParty => true;
        public abstract void Invite();
        /// <summary>Raised when the platform cannot show its own invite dialog; the lobby panel lists these friends instead.</summary>
        public event Action<List<(string id, string name)>> FriendPicker;
        protected void OfferFriends(List<(string id, string name)> friends) => FriendPicker?.Invoke(friends);
        public virtual void InviteFriend(string id) { }
        public abstract void Leave();
        public abstract void Remove(string id);
        public abstract void SetAppearance(CharacterKind character);
        /// <summary>Shows this player as the given survivor (null or empty: an unformed soul) to everyone in the party.</summary>
        public void SetSurvivor(string id, CharacterKind character, CharacterAppearance appearance)
        { PlayerPrefs.SetString("Primal.Survivor", id ?? ""); SetAppearance(character, appearance); }
        public void SetAppearance(CharacterKind character, CharacterAppearance appearance)
        { appearance.Valid.SavePreference(); SetAppearance(character); }
        public abstract void SetReady(bool ready);
        // Online adapters perform an acknowledged shared-world handoff; false with a reason until it completes.
        public abstract bool PrepareWorld(SaveData save, out string error);
    }

    public sealed class LocalLobbyService : LobbyService
    {
        readonly List<LobbyMember> members = new List<LobbyMember>();
        public override IReadOnlyList<LobbyMember> Members => members.AsReadOnly();
        public override string LocalId => "local";
        public override string LeaderId => LocalId;
        public override bool IsLocalTest => true;

        void Awake() => members.Add(new LobbyMember { id = LocalId, username = "You", character = (CharacterKind)PlayerPrefs.GetInt("Primal.Character", 0), appearance = CharacterAppearance.Preference, survivor = PlayerPrefs.GetString("Primal.Survivor", "") });

        public override void Invite() => Fail("Steam is not available (is it running?). No invitation was sent. F8 opens local lobby testing.");
        public override void Leave() { members.RemoveAll(m => m.id != LocalId); members[0].ready = false; Publish(); }
        public override void Remove(string id) { if (id != LocalId && members.RemoveAll(m => m.id == id) > 0) Publish(); }
        public override void SetAppearance(CharacterKind character)
        {
            if (!Enum.IsDefined(typeof(CharacterKind), character)) return;
            members[0].character = character; members[0].appearance = CharacterAppearance.Preference; members[0].survivor = PlayerPrefs.GetString("Primal.Survivor", "");
            PlayerPrefs.SetInt("Primal.Character", (int)character); PlayerPrefs.Save(); Publish();
        }
        public override void SetReady(bool ready) { members[0].ready = ready; Publish(); }

        public bool AddTestPlayer()
        {
            if (members.Count >= Mathf.Clamp(capacity, 1, 5)) { Fail("Lobby is full."); return false; }
            // lowest free number, so a "returning" test player gets their saved identity back
            int n = 1; while (Find("test-" + n) != null) n++;
            var saved = World?.Find("test-" + n);
            members.Add(new LobbyMember { id = "test-" + n, username = "Test player " + n, character = saved?.character ?? (CharacterKind)(n % 2), appearance = saved?.appearance ?? default, survivor = "test-" + n });
            Publish(); return true;
        }

        /// <summary>Stands in for the newest guest choosing a character on their own machine.</summary>
        public void CycleTestCharacter()
        {
            if (members.Count < 2) return;
            var m = members[members.Count - 1];
            if (World?.Find(m.id) != null) { Fail(m.username + " is returning and keeps their saved character."); return; }
            m.character = m.character == CharacterKind.Caveman ? CharacterKind.Cavewoman : CharacterKind.Caveman; Publish();
        }

        public void ToggleTestReady()
        {
            bool ready = !PartyReady;
            for (int i = 1; i < members.Count; i++) members[i].ready = ready;
            Publish();
        }

        public override bool PrepareWorld(SaveData save, out string error)
        {
            error = members.Count > 1 ? "These are local test players. Shared-world launch requires a networking transport." : null;
            return error == null;
        }
    }
}
