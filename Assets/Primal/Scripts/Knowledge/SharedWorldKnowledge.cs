using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Research in a shared world. The host owns every survivor's knowledge (in their Survivor record) and every research table.
    /// A guest asks to run an experiment, learn an engram or teach; the host checks the table, the sample, the instruments and
    /// the guest's own record, applies the result and sends the guest its record back.
    /// </summary>
    public sealed partial class SharedWorld
    {
        sealed class RemoteExperiment
        {
            public uint id, site; public int sample;
            public Experiment experiment; public BuildingPiece table; public CraftPlan plan; public List<ItemStack> left;
            public float finishes;
        }

        readonly Dictionary<string, RemoteExperiment> experiments = new Dictionary<string, RemoteExperiment>();

        void BindKnowledge(PlayerKnowledge knowledge, PlayerResearch research)
        {
            knowledge.Teach = SendTeach;
            if (host) knowledge.Share = xp => { if (me) Share(net.LocalId, me.transform.position, xp); };
            if (host) { knowledge.ShowEaten = strain => ShareMeal(net.LocalId, me ? me.transform.position : Vector3.zero, strain); return; }
            knowledge.RequestEaten = strain => SendAction(NetworkLobbyService.MushroomEaten, w => w.Write(JsonUtility.ToJson(strain)));
            knowledge.RequestName = (strain, name) => SendAction(NetworkLobbyService.MushroomName, w => { w.Write(strain); w.Write(name); });
            knowledge.RequestLearn = id => SendAction(NetworkLobbyService.Learn, w => w.Write(id));
            research.Send = (id, experiment, site, sample) =>
                SendAction(NetworkLobbyService.Experiment, w => { w.Write(id); w.Write(experiment); w.Write(site); w.Write(sample); });
            research.SendCancel = id => SendAction(NetworkLobbyService.ExperimentCancel, w => w.Write(id));
        }

        /// <summary>Host: a guest's knowledge record, sent whole whenever it changes, with an optional line for their screen.</summary>
        /// <summary>Host: survivors close enough to see <paramref name="eater"/> eat a mushroom record what they saw.</summary>
        void ShareMeal(string eater, Vector3 at, MushroomStrain strain)
        {
            float reach = MushroomResearch.Rules.observeReach;
            string who = net.Find(eater)?.username ?? "another survivor";
            if (eater != net.LocalId && me && (me.transform.position - at).sqrMagnitude <= reach * reach)
                me.GetComponent<PlayerKnowledge>()?.Watched(strain, who);
            foreach (var pair in peers)
            {
                if (pair.Key == eater || !pair.Value.motor || (pair.Value.position - at).sqrMagnitude > reach * reach) continue;
                var record = SaveSystem.Current?.Find(pair.Key);
                if (record == null) continue;
                MushroomResearch.Observed(record.knowledge ??= new KnowledgeState(), strain, who, SaveSystem.Current.daysSurvived);
                SyncKnowledge(pair.Key, "You watched " + who + " eat a mushroom");
            }
        }

        /// <summary>Host: experience a guest earned by gathering or crafting.</summary>
        void GainFor(string guest, double amount, bool share = true, string notice = null)
        {
            var record = SaveSystem.Current?.Find(guest);
            if (record == null || amount <= 0) return;
            (record.knowledge ??= new KnowledgeState()).Gain(amount);
            SyncKnowledge(guest, notice);
            if (share && peers.TryGetValue(guest, out var earner) && earner.motor) Share(guest, earner.position, amount);
        }

        /// <summary>Host: everyone near the earner gets a share. Shares are not shared on again.</summary>
        void Share(string earner, Vector3 at, double amount)
        {
            float reach = Progression.Rules.shareRadius;
            double part = amount * Progression.Rules.shareFraction;
            if (earner != net.LocalId && me && (me.transform.position - at).sqrMagnitude <= reach * reach)
                me.GetComponent<PlayerKnowledge>()?.Gain(part, false);
            foreach (var pair in peers)
                if (pair.Key != earner && pair.Key != "" && pair.Value.motor && (pair.Value.position - at).sqrMagnitude <= reach * reach)
                    GainFor(pair.Key, part, false);
        }

        void OnGuestBuilt(BuildingPiece piece, string actor) { if (!string.IsNullOrEmpty(actor)) GainFor(actor, Progression.Build(piece.def)); }
        void OnGuestKill(Animal animal) { if (animal.hunter != null) GainFor(animal.hunter, Progression.Kill(animal)); }

        float nextExplore;
        void TickExploration()
        {
            if (Time.time < nextExplore) return;
            nextExplore = Time.time + 1;
            var landmarks = session.ResourceNodes ? session.ResourceNodes.Landmarks : null;
            foreach (var pair in peers)
            {
                if (pair.Key == "" || !pair.Value.motor) continue;
                var record = SaveSystem.Current?.Find(pair.Key);
                if (record == null) continue;
                var state = record.knowledge ??= new KnowledgeState();
                state.found ??= new List<int>();
                double xp = Progression.Discover(state, pair.Value.position, landmarks, out var name);
                if (xp > 0) GainFor(pair.Key, xp, false, $"Discovered {name} · {xp:0.#} XP");
            }
        }

        void SyncKnowledge(string to, string notice = null)
        {
            var record = SaveSystem.Current?.Find(to);
            if (record == null) return;
            var json = JsonUtility.ToJson(record.knowledge ?? new KnowledgeState());
            net.Send(to, NetworkLobbyService.KnowledgeSync, w => { w.Write(json); w.Write(notice ?? ""); });
            session.MarkDirty();
        }

        /// <summary>Host console: <c>research</c> on a guest changes the record the host keeps for them.</summary>
        public string ResearchCommand(int slot, string word)
        {
            if (!host || slot < 0 || slot >= party.Length || string.IsNullOrEmpty(party[slot])) return null;
            var record = SaveSystem.Current?.Find(party[slot]);
            if (record == null) return null;
            record.knowledge ??= new KnowledgeState();
            string result = record.knowledge.Command(word);
            SyncKnowledge(party[slot]);
            return result;
        }

        // ------------------------------------------------------------------ teaching
        void SendTeach(string engram)
        {
            if (host) { ShareLesson(net.LocalId, me.transform.position, engram); return; }
            SendAction(NetworkLobbyService.Teach, w => w.Write(engram));
        }

        void ShareLesson(string teacher, Vector3 at, string id)
        {
            var engram = KnowledgeCatalog.Engram(id);
            var concept = KnowledgeCatalog.Discovery(id);
            if (engram == null && (concept == null || concept.kind != "concept")) return;
            string name = net.Find(teacher)?.username ?? "A survivor";
            float reach = PlayerKnowledge.TeachReach * PlayerKnowledge.TeachReach;
            foreach (var pair in peers)
            {
                if (pair.Key == teacher || pair.Key == "" || !pair.Value.motor || (pair.Value.position - at).sqrMagnitude > reach) continue;
                var record = SaveSystem.Current?.Find(pair.Key);
                if (record == null) continue;
                record.knowledge ??= new KnowledgeState();
                if (concept != null && concept.kind == "concept")
                {
                    if (!record.knowledge.Discovered(id))
                    {
                        record.knowledge.discovered.Add(id);
                        SyncKnowledge(pair.Key, $"{name} taught you {concept.name}");
                    }
                    continue;
                }
                // a teacher never stands in for what the lesson builds on
                bool ready = !record.knowledge.Knows(id) && record.knowledge.LockReason(engram) == null;
                if (ready) record.knowledge.learned.Add(id);
                if (!record.knowledge.Knows(id) || ready)
                    SyncKnowledge(pair.Key, ready ? $"{name} taught you {engram.name}" : $"{name} explained {engram.name}, but you cannot unlock it yet");
            }
            if (teacher != net.LocalId && me && (me.transform.position - at).sqrMagnitude <= reach)
            {
                var mind = me.GetComponent<PlayerKnowledge>();
                if (concept != null && concept.kind == "concept")
                {
                    if (!mind.State.Discovered(id)) { mind.Discover(id); mind.Say($"{name} taught you {concept.name}"); }
                }
                else mind.Taught(id, name);
            }
        }

        // ------------------------------------------------------------------ messages
        bool ReceiveKnowledge(string from, byte type, BinaryReader r)
        {
            if (type == NetworkLobbyService.Teach)
            {
                if (host && peers.TryGetValue(from, out var peer) && peer.motor && AcceptAction(peer, r))
                {
                    string id = r.ReadString();
                    var state = SaveSystem.Current?.Find(from)?.knowledge;
                    var concept = KnowledgeCatalog.Discovery(id);
                    if (state != null && (state.learned.Contains(id) || concept != null && concept.kind == "concept" && state.Discovered(id)))
                        ShareLesson(from, peer.position, id);
                }
                return true;
            }
            if (type == NetworkLobbyService.Learn)
            {
                if (host && peers.TryGetValue(from, out var peer) && peer.motor && AcceptAction(peer, r)) ReceiveLearn(from, peer, r.ReadString());
                return true;
            }
            if (type == NetworkLobbyService.Experiment)
            {
                if (host) ReceiveExperiment(from, r);
                return true;
            }
            if (type == NetworkLobbyService.MushroomEaten)
            {
                if (host && peers.TryGetValue(from, out var peer) && peer.motor && AcceptAction(peer, r))
                {
                    MushroomStrain strain = null;
                    try { strain = JsonUtility.FromJson<MushroomStrain>(r.ReadString()); } catch (System.ArgumentException) { }
                    var record = SaveSystem.Current?.Find(from);
                    if (strain != null && strain.Valid && record != null)
                    {
                        MushroomResearch.Consumed(record.knowledge ??= new KnowledgeState(), strain, SaveSystem.Current.daysSurvived);
                        SyncKnowledge(from, "Mushroom eaten · experience recorded");
                        ShareMeal(from, peer.position, strain);
                    }
                }
                return true;
            }
            if (type == NetworkLobbyService.MushroomName)
            {
                if (host && peers.TryGetValue(from, out var peer) && AcceptAction(peer, r))
                {
                    string strain = r.ReadString(), name = r.ReadString();
                    var record = SaveSystem.Current?.Find(from);
                    if (record?.knowledge != null && MushroomResearch.Evidence(record.knowledge, strain)?.examinedExterior == true
                        && MushroomResearch.Name(record.knowledge, strain, name)) SyncKnowledge(from);
                }
                return true;
            }
            if (type == NetworkLobbyService.ExperimentCancel)
            {
                if (host && peers.TryGetValue(from, out var peer) && AcceptAction(peer, r))
                {
                    uint id = r.ReadUInt32();
                    if (experiments.TryGetValue(from, out var job) && job.id == id) { ReleaseExperiment(from); SendExperimentResult(from, id, "Experiment abandoned"); }
                }
                return true;
            }
            if (type == NetworkLobbyService.ExperimentResult)
            {
                if (!host && from == party[0] && me) me.GetComponent<PlayerResearch>().Receive(r.ReadUInt32(), Refusal(r.ReadString()), ReadLeft(r));
                return true;
            }
            if (type == NetworkLobbyService.KnowledgeSync)
            {
                if (host || from != party[0] || !me) return true;
                var state = JsonUtility.FromJson<KnowledgeState>(r.ReadString());
                string notice = r.ReadString();
                var mind = me.GetComponent<PlayerKnowledge>();
                if (state != null) mind.Replace(state);
                if (notice.Length > 0) mind.Say(notice);
                return true;
            }
            return type == NetworkLobbyService.Taught; // no longer sent: lessons arrive as a knowledge sync
        }

        static string Refusal(string text) => string.IsNullOrEmpty(text) ? null : text;

        void ReceiveLearn(string from, Peer peer, string id)
        {
            var record = SaveSystem.Current?.Find(from);
            if (record == null) return;
            record.knowledge ??= new KnowledgeState();
            var engram = KnowledgeCatalog.Engram(id);
            string refusal = !peer.heard ? "Waiting for your survivor to sync"
                : PlayerKnowledge.LearnRefusal(record.knowledge, engram, peer.health && peer.health.creative);
            if (refusal == null) record.knowledge.learned.Add(id);
            SyncKnowledge(from, refusal);
        }

        void ReceiveExperiment(string from, BinaryReader r)
        {
            if (!peers.TryGetValue(from, out var peer) || !AcceptAction(peer, r)) return;
            uint id = r.ReadUInt32();
            var experiment = KnowledgeCatalog.Experiment(r.ReadString());
            uint site = r.ReadUInt32();
            int sample = r.ReadInt32();
            var record = SaveSystem.Current?.Find(from);
            string refusal = experiments.ContainsKey(from) ? "Already experimenting" : experiment == null ? "Unknown experiment"
                : ExperimentContext(peer, record, site, out _, out _);
            CraftPlan plan = null; List<ItemStack> left = null;
            BuildingPiece table = null;
            if (refusal == null)
            {
                ResearchTable.TryGet(site, peer.position, out table, out var station);
                refusal = ResearchRules.Prepare(experiment, table, station, sample, record.knowledge ??= new KnowledgeState(), table.CraftReservation, out plan, out left);
            }
            if (refusal != null) { SendExperimentResult(from, id, refusal); return; }
            table.CraftReservation |= plan.Mask;
            experiments[from] = new RemoteExperiment { id = id, site = site, sample = sample, experiment = experiment, table = table, plan = plan, left = left, finishes = Time.time + experiment.seconds };
        }

        static string ExperimentContext(Peer peer, Survivor record, uint site, out BuildingPiece table, out ResearchStation station)
        {
            table = null; station = null;
            if (!peer.motor || !peer.heard || record == null) return "Waiting for your survivor to sync";
            bool hauling = record.carryingLog || FoodData.Has(record.carriedCarcass) || peer.motor.Carried
                || peer.motor.TryGetComponent(out PlayerCarry hold) && (hold.Carrying || hold.CarriedBy);
            return ResearchRules.Context(peer.health, hauling)
                ?? (ResearchTable.TryGet(site, peer.position, out table, out station) ? null : "Use a completed research table");
        }

        void TickExperiments()
        {
            if (experiments.Count == 0) return;
            foreach (var from in new List<string>(experiments.Keys))
            {
                var job = experiments[from];
                if (!peers.TryGetValue(from, out var peer) || !job.table) { ReleaseExperiment(from); continue; }
                var record = SaveSystem.Current?.Find(from);
                string refusal = ExperimentContext(peer, record, job.site, out var table, out _);
                if (refusal == null && table != job.table) refusal = "You moved away from the table";
                if (refusal == null && Time.time < job.finishes) continue;
                ReleaseExperiment(from);
                if (refusal == null && !job.plan.Matches(Workbench.Slots(job.table))) refusal = "The table changed during the experiment";
                if (refusal != null) { SendExperimentResult(from, job.id, refusal); continue; }

                var strain = Workbench.Slots(job.table)[ResearchTable.First].mushroom;
                Workbench.Commit(job.table, job.plan.After, job.plan.Mask);
                PlayerResearch.Effects(job.experiment, job.table);
                string line = (record.knowledge ??= new KnowledgeState()).Study(job.experiment, strain);
                SendExperimentResult(from, job.id, null, job.left);
                SyncKnowledge(from, line);
            }
        }

        void ReleaseExperiment(string from)
        {
            if (!experiments.TryGetValue(from, out var job)) return;
            experiments.Remove(from);
            if (job.table) job.table.CraftReservation &= ~job.plan.Mask;
        }

        // what is left of the sample goes to the guest's own pack, once, with the answer to the request it belongs to
        void SendExperimentResult(string to, uint id, string refusal, List<ItemStack> left = null) =>
            net.Send(to, NetworkLobbyService.ExperimentResult, w =>
            {
                w.Write(id); w.Write(refusal ?? ""); w.Write((byte)(left?.Count ?? 0));
                if (left != null) foreach (var s in left) { w.Write((int)s.item); w.Write((byte)s.count); w.Write(s.tint); }
            });

        static List<ItemStack> ReadLeft(BinaryReader r)
        {
            var left = new List<ItemStack>();
            for (int n = r.ReadByte(); n > 0; n--) left.Add(new ItemStack { item = (ItemId)r.ReadInt32(), count = r.ReadByte(), tint = r.ReadInt32() });
            left.RemoveAll(s => !Items.Known(s.item) || s.count <= 0);
            return left;
        }
    }
}
