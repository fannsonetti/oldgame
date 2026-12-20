using System;
using System.IO;
using Primal.Planet;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Earthworks in the shared world: guests ask, the host decides and tells everyone how the ground now lies. Someone who joins
    /// later has the worked ground in the world they are handed, and is told here of what was lying on it.</summary>
    public sealed partial class SharedWorld
    {
        void BindGround()
        {
            var ground = session.Groundwork; if (!ground) return;
            if (host) ground.Changed += SendGround;
            else ground.Request = op => SendAction(NetworkLobbyService.GroundUse, w => { w.Write((byte)op.work); WritePoint(w, op.position); });
        }

        void UnbindGround() { if (session && session.Groundwork) { session.Groundwork.Changed -= SendGround; session.Groundwork.Request = null; } }

        void SendGround(Action<BinaryWriter> change) { foreach (var id in peers.Keys) if (id.Length > 0) net.Send(id, NetworkLobbyService.GroundState, change); }

        void SendGroundRests(string to)
        {
            if (!session.Groundwork || !session.ResourceNodes) return;
            foreach (var moved in session.ResourceNodes.Moved) net.Send(to, NetworkLobbyService.GroundRest, w => { w.Write(moved.Key); w.Write(moved.Value); });
        }

        void ReadGroundUse(string from, BinaryReader r)
        {
            if (!peers.TryGetValue(from, out var peer) || !peer.motor || !AcceptAction(peer, r)) return;
            var op = new GroundOp { work = (GroundWork)r.ReadByte(), position = ReadVector(r) };
            op.position = World.Current.Receive(op.position, peer.position, out _);
            op.tool = peer.body ? peer.body.Held : ItemId.None; // the tool the host sees in hand
            var move = WeaponMove.For(op.tool); bool ready = session.Groundwork && Time.time >= peer.nextDig && peer.health && !peer.health.IsIncapacitated;
            if (ready) peer.nextDig = Time.time + (move?.interval ?? 1) * .7f; // no faster than it can be swung
            if (ready && session.Groundwork.Execute(op, peer.position, GroundRules.Grace) || !GroundRules.Pays(op.work) || peer.health && peer.health.creative) return;
            var json = JsonUtility.ToJson(Groundwork.Refund); net.Send(from, NetworkLobbyService.FoodGive, w => w.Write(json)); // it went nowhere
        }

        void ReadGroundState(BinaryReader r) { if (session.Groundwork) session.Groundwork.Receive(r); }
        void ReadGroundRest(BinaryReader r) { int id = r.ReadInt32(); float y = Read(r); if (session.ResourceNodes) session.ResourceNodes.Rest(id, y); }
    }
}
