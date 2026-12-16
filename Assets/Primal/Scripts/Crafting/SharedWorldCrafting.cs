
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed partial class SharedWorld
    {
        sealed class RemoteCraft
        {
            public Recipe recipe;
            public CraftPlan plan;
            public BuildingPiece bench;
            public uint id, site;
            public float finishes;
        }

        uint craftAcknowledged;

        void SendCraft(uint id, string recipe, uint site, ulong mask, int target)
        {
            // The ordered inventory snapshot precedes the request. The request itself carries no ingredients or rewards.
            SendSelf();
            SendAction(NetworkLobbyService.Craft, w => { w.Write(id); w.Write(recipe); w.Write(site); w.Write(mask); w.Write(target); });
        }

        void ReceiveCraft(string from, BinaryReader r)
        {
            if (!peers.TryGetValue(from, out var peer) || !AcceptAction(peer, r)) return;
            uint id = r.ReadUInt32();
            var recipe = CraftingCatalog.Find(r.ReadString());
            uint site = r.ReadUInt32();
            ulong mask = r.ReadUInt64();
            int target = r.BaseStream.Position < r.BaseStream.Length ? r.ReadInt32() : -1;
            if (id == 0 || id <= peer.craftCommit || peer.craft != null && id <= peer.craft.id) return;

            var record = SaveSystem.Current?.Find(from);
            string refusal = peer.craft != null ? "Already crafting" : recipe == null ? "Unknown recipe"
                : RemoteContext(peer, record, recipe, site);
            CraftPlan plan = null;
            BuildingPiece bench = null;
            if (refusal == null && Workbench.Is(CraftingCatalog.Required(recipe)) && !Workbench.TryGet(site, peer.position, out bench))
                refusal = "Use a completed workbench";
            if (refusal == null && !CraftPlan.ValidSnapshot(record.inventory)) refusal = "Your pack could not be verified";
            if (refusal == null)
            {
                var check = CraftPlan.Prepare(bench ? Workbench.Slots(bench) : record.inventory,
                    recipe, peer.health.creative, out plan, target, bench, bench ? bench.CraftReservation : 0);
                refusal = check.Reason;
                if (refusal == null && !bench && mask != plan.Mask) refusal = "Your pack changed. Try crafting again";
            }
            if (refusal != null) { SendCraftResult(from, id, refusal); return; }
            if (bench) bench.CraftReservation |= plan.Mask;
            peer.craft = new RemoteCraft { id = id, site = site, recipe = recipe, plan = plan, bench = bench, finishes = Time.time + recipe.seconds };
        }

        static string RemoteContext(Peer peer, Survivor record, Recipe recipe, uint site)
        {
            if (!peer.motor || !peer.heard || record?.inventory == null || record.inventory.Length != Inventory.Size)
                return "Waiting for your survivor to sync";
            bool hauling = record.carryingLog || FoodData.Has(record.carriedCarcass) || peer.motor.Carried
                || peer.motor.TryGetComponent(out PlayerCarry hold) && (hold.Carrying || hold.CarriedBy);
            return CraftingRules.Context(recipe, site, peer.position, peer.health, hauling,
                (record.knowledge ?? new KnowledgeState()).Progress(peer.health.creative)).Reason;
        }

        void TickCrafts()
        {
            foreach (var entry in peers)
            {
                var peer = entry.Value;
                var job = peer.craft;
                if (job == null) continue;
                var record = SaveSystem.Current?.Find(entry.Key);
                string refusal = RemoteContext(peer, record, job.recipe, job.site);
                if (refusal == null && Time.time < job.finishes) continue;
                ReleaseRemoteCraft(peer);
                if (refusal == null && !job.plan.Matches(job.bench ? Workbench.Slots(job.bench) : record.inventory))
                    refusal = "Your reserved supplies changed";
                if (refusal != null) { SendCraftResult(entry.Key, job.id, refusal); continue; }

                if (job.bench) Workbench.Commit(job.bench, job.plan.After, job.plan.Mask);
                else CraftPlan.Apply(record.inventory, job.plan.After, job.plan.Mask);
                // A queued snapshot from before this commit must not restore ingredients or erase the result.
                peer.craftCommit = job.id;
                GainFor(entry.Key, Progression.Craft(job.recipe));
                session.MarkDirty();
                SendCraftResult(entry.Key, job.id, null, job.bench ? 0 : job.plan.Mask, job.plan.After);
            }
        }

        static void ReleaseRemoteCraft(Peer peer)
        {
            var job = peer.craft;
            peer.craft = null;
            if (job != null && job.bench) job.bench.CraftReservation &= ~job.plan.Mask;
        }

        void SendCraftCancel(uint id) => SendAction(NetworkLobbyService.CraftCancel, w => w.Write(id));

        void ReceiveCraftCancel(string from, BinaryReader r)
        {
            if (!peers.TryGetValue(from, out var peer) || !AcceptAction(peer, r)) return;
            uint id = r.ReadUInt32();
            if (peer.craft?.id != id) return;
            ReleaseRemoteCraft(peer);
            SendCraftResult(from, id, "Crafting cancelled");
        }

        void SendBenchTransfer(uint id, uint site, int from, int to, int count, ItemStack source, ItemStack target)
        {
            SendSelf();
            SendAction(NetworkLobbyService.BenchMove, w =>
            {
                w.Write(id);
                w.Write(site);
                w.Write(from);
                w.Write(to);
                w.Write(count);
                w.Write(JsonUtility.ToJson(source));
                w.Write(JsonUtility.ToJson(target));
            });
        }

        void ReceiveBenchTransfer(string fromPlayer, BinaryReader r)
        {
            if (!peers.TryGetValue(fromPlayer, out var peer) || !AcceptAction(peer, r)) return;
            uint id = r.ReadUInt32(), site = r.ReadUInt32();
            int from = r.ReadInt32(), to = r.ReadInt32(), count = r.ReadInt32();
            var expectedSource = r.ReadString();
            var expectedTarget = r.ReadString();
            if (id == 0 || id <= peer.craftCommit) return;
            var player = SaveSystem.Current?.Find(fromPlayer)?.inventory;
            if (peer.craft != null || !peer.motor || !peer.health || peer.health.IsIncapacitated
                || !peer.heard || player?.Length != Inventory.Size || !CraftPlan.ValidSnapshot(player)
                || !Workbench.TryGetStorage(site, peer.position, out var bench, out var research))
            {
                SendCraftResult(fromPlayer, id, "Cannot move items at this station right now");
                return;
            }

            var storage = Workbench.Slots(bench);
            if (!Workbench.Move(player, storage, 0, bench.CraftReservation, from, to, count, false, research, Workbench.IsChest(bench))
                || JsonUtility.ToJson(from >= Inventory.Size ? storage[from - Inventory.Size] : player[from]) != expectedSource
                || JsonUtility.ToJson(to >= Inventory.Size ? storage[to - Inventory.Size] : player[to]) != expectedTarget)
            {
                SendCraftResult(fromPlayer, id, "That slot is in use or its contents changed");
                return;
            }
            var next = (ItemStack[])storage.Clone();
            Workbench.Move(player, next, 0, bench.CraftReservation, from, to, count, true, research, Workbench.IsChest(bench));
            peer.craftCommit = id;
            Workbench.Commit(bench, next, Workbench.MoveMask(from, to, true));
            SendCraftResult(fromPlayer, id, null, Workbench.MoveMask(from, to, false), player);
        }

        void SendCraftResult(string to, uint id, string refusal, ulong mask = 0, ItemStack[] result = null)
        {
            net.Send(to, NetworkLobbyService.CraftResult, w =>
            {
                w.Write(id);
                w.Write(refusal ?? "");
                if (result == null) return;
                w.Write(mask);
                for (int i = 0; i < Inventory.Size; i++)
                    if (CraftPlan.Contains(mask, i)) w.Write(JsonUtility.ToJson(result[i]));
            });
        }

        void ReceiveCraftResult(BinaryReader r)
        {
            if (!me) return;
            var crafting = me.GetComponent<PlayerCrafting>();
            uint id = r.ReadUInt32();
            string refusal = r.ReadString();
            if (!string.IsNullOrEmpty(refusal)) { crafting.Receive(id, refusal, 0, null); return; }
            ulong mask = r.ReadUInt64();
            if (id <= craftAcknowledged || mask >> Inventory.Size != 0) return;
            var result = new ItemStack[Inventory.Size];
            for (int i = 0; i < Inventory.Size; i++)
                if (CraftPlan.Contains(mask, i)) result[i] = ReadStack(r);
            if (!crafting.Receive(id, null, mask, result)) return;
            craftAcknowledged = id;
            SendSelf();
        }
    }
}
