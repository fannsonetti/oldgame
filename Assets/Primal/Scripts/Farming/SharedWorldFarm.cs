using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Farming in the shared world: guests ask, the host decides and tells everyone what changed.</summary>
    public sealed partial class SharedWorld
    {
        void BindFarm()
        {
            var farm = session.Farm; if (!farm) return;
            if (host) farm.Share = page => { foreach (var id in peers.Keys) if (id.Length > 0) net.Send(id, NetworkLobbyService.FarmState, page); };
            else farm.Request = op => { var json = JsonUtility.ToJson(op); SendAction(NetworkLobbyService.FarmUse, w => w.Write(json)); };
        }

        void UnbindFarm() { if (session && session.Farm) { session.Farm.Share = null; session.Farm.Request = null; } }

        void SendFarm(string to) { if (session.Farm) foreach (var page in session.Farm.Snapshot()) net.Send(to, NetworkLobbyService.FarmState, page); }

        void ReadFarmUse(string from, BinaryReader r)
        {
            if (!session.Farm || !peers.TryGetValue(from, out var farmer) || !farmer.motor || !AcceptAction(farmer, r)) return;
            var op = JsonUtility.FromJson<FarmOp>(r.ReadString());
            if (op == null || farmer.health && farmer.health.IsIncapacitated) return;
            op.tool = farmer.body ? farmer.body.Held : ItemId.None; // the tool the host sees in hand
            foreach (var back in session.Farm.Execute(op, farmer.position))
            {
                var json = JsonUtility.ToJson(back);
                net.Send(from, NetworkLobbyService.FoodGive, w => w.Write(json));
            }
        }
    }
}
