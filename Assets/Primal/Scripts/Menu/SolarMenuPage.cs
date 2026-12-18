using System;
using System.Collections;
using System.Collections.Generic;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    public sealed class SolarMenuPage : MenuPage
    {
        const int Limit = 8;
        static readonly int[] Sizes = { 4, 16, 64, 128 };
        static readonly string[] Presets = { "Temperate", "Shattered Isles", "Frost Peaks", "Dry Highlands" };
        readonly List<MenuTextAction> rows = new List<MenuTextAction>();
        List<SaveData> saves;
        SolarOrbits sky;
        RectTransform column;
        InputField title, seed;
        Text heading;
        int preset, size = 1, difficulty = 1, selected = -1, page;
        float zoom, formation = 1;
        bool flying, editing, pickingDelete;
        SaveData deleting;
        public override bool CanGoBack => !flying && !editing && !pickingDelete && deleting == null;

        public static void Enter(MenuController controller)
        {
            if (!controller.pages.TryGetValue(typeof(SolarMenuPage), out var solar))
            {
                solar = UIFactory.Stretch(controller.Canvas, "Solar system").gameObject.AddComponent<SolarMenuPage>();
                controller.pages.Add(typeof(SolarMenuPage), solar);
                solar.Init(controller);
            }
            controller.Open(solar);
        }

        protected override void Build()
        {
            column = UIFactory.Rect(root, "Planets", new Vector2(0,.5f), new Vector2(0,.5f),
                new Vector2(52,0), new Vector2(420,700));
            heading = UIFactory.Label(column, "", Theme.Navigation, 32, Theme.Text, TextAnchor.MiddleCenter, 5);
            Place(heading.rectTransform, Vector2.zero, new Vector2(420,64));
        }

        protected override void OnShown()
        {
            column.gameObject.SetActive(true);
            flying = false;
            zoom = 0;
            formation = 1;
            Reload();
        }

        protected override void OnHidden()
        {
            StopAllCoroutines();
            sky?.Dispose();
            sky = null;
        }

        void OnDestroy() => sky?.Dispose();

        void Reload()
        {
            saves = SaveSystem.ListSaves();
            saves.RemoveAll(s => s.remote);
            saves.Sort((a,b) => a.createdTicks != b.createdTicks ? a.createdTicks.CompareTo(b.createdTicks)
                : string.CompareOrdinal(a.id,b.id));
            page = Mathf.Clamp(page,0,Mathf.Max(0,(saves.Count-1)/Limit));
            selected = -1;
            sky?.Dispose();
            sky = new SolarOrbits(root);
            column.SetAsLastSibling();
            for (int i = page*Limit; i < Mathf.Min(saves.Count,(page+1)*Limit); i++)
            {
                int slot = i;
                sky.Add(saves[i], () => Visit(slot,false));
            }
            Browse();
        }

        void Clear(string caption)
        {
            foreach (var control in navOrder)
            {
                control.gameObject.SetActive(false);
                Destroy(control.gameObject);
            }
            rows.Clear();
            navOrder.Clear();
            heading.text = caption;
        }

        MenuTextAction Link(string label, int y, Action click, bool primary = false)
        {
            var r = MenuTextAction.Create(column,label,primary ? Theme.Navigation : Theme.Sans,
                primary ? 23 : 17,2,new Vector2(420,44),click);
            Place((RectTransform)r.transform,new Vector2(0,-y),new Vector2(420,44));
            r.GetComponentInChildren<Text>().supportRichText = false;
            navOrder.Add(r);
            return r;
        }

        protected override Selectable FirstSelection() => navOrder.Count > 0 ? navOrder[0] : null;
        void Focus() { RefreshNav(); SelectDefault(); }

        void Browse() => ListPlanets(false);

        void ListPlanets(bool removing)
        {
            pickingDelete = removing;
            editing = false;
            deleting = null;
            Clear(removing ? "DELETE WHICH?" : "PLANETS   " + saves.Count + " / " + Limit);
            for (int i = page*Limit; i < Mathf.Min(saves.Count,(page+1)*Limit); i++)
            {
                int slot = i;
                var row = Link(saves[i].worldName,82+rows.Count*48,() => Visit(slot,false),true);
                var label = row.GetComponentInChildren<Text>();
                label.supportRichText = false;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 12;
                rows.Add(row);
            }
            if (removing)
            {
                Link("Cancel",556,Browse);
                Focus();
                return;
            }
            if (saves.Count < Limit) Link("Create planet",496,CreateForm,true);
            if (saves.Count > Limit) Link("Next system",496,() => { page = (page+1)%((saves.Count+7)/8); Reload(); });
            if (rows.Count > 0) Link("Delete planet",556,() => ListPlanets(true));
            Link("Back",620,Back).backSound = true;
            Focus();
        }

        void AskDelete(int slot)
        {
            selected = slot%Limit;
            deleting = saves[slot];
            Clear("DELETE PLANET?");
            Link("Keep " + deleting.worldName,210,Browse,true);
            Link("Permanently delete " + deleting.worldName,310,() =>
            {
                try { SaveSystem.Delete(deleting); Reload(); }
                catch (Exception e) { menu.ShowStatus(e.Message); Reload(); }
            });
            Focus();
        }

        InputField Field(string label, string value, int y)
        {
            var f = UIFactory.Field(column,label,value,22,null,420);
            Place((RectTransform)f.transform,new Vector2(0,-y),new Vector2(420,54));
            navOrder.Add(f);
            return f;
        }

        void CreateForm()
        {
            editing = true;
            Clear("NEW PLANET");
            title = Field("Name","Planet " + (saves.Count+1),95);
            seed = Field("Seed",Guid.NewGuid().ToString("N").Substring(0,10),165);
            Cycle(260,() => "Climate   /   " + Presets[preset],() => preset = (preset+1)%Presets.Length);
            Cycle(330,() => "Area   /   " + Sizes[size] + " km²",() => size = (size+1)%Sizes.Length);
            Cycle(400,() => "Survival   /   " + Difficulty.All[difficulty].name,() => difficulty = (difficulty+1)%Difficulty.All.Length);
            Link("Form planet",520,CreatePlanet,true);
            Link("Cancel",610,Browse);
            Focus();
        }

        void Cycle(int y, Func<string> label, Action advance)
        {
            MenuTextAction button = null;
            button = Link(label(),y,() =>
            {
                advance();
                button.GetComponentInChildren<Text>().text = label().ToUpperInvariant();
            });
        }

        internal static WorldSettings Settings(int seed, int preset, int area)
        {
            var rng = new System.Random(seed);
            var s = WorldSettings.ProceduralPlanet();
            s.sizeKm2 = area;
            s.sea = rng.Next(44,52);
            s.continentScale = rng.Next(25,45);
            s.mountains = rng.Next(42,71);
            s.temperatureOffset = rng.Next(-5,6);
            s.moistureOffset = rng.Next(-10,11);
            switch (preset)
            {
                case 1:
                    s.sea = rng.Next(54,62); s.fragmentation = rng.Next(88,101);
                    s.continentScale = rng.Next(50,70); s.moistureOffset = rng.Next(12,28);
                    break;
                case 2:
                    s.mountains = rng.Next(75,96); s.temperatureOffset = rng.Next(-19,-10);
                    s.roughness = rng.Next(55,80);
                    break;
                case 3:
                    s.sea = rng.Next(34,44); s.moistureOffset = rng.Next(-38,-20);
                    s.temperatureOffset = rng.Next(7,16); s.vegetation = rng.Next(28,54);
                    break;
            }
            return s.Clamped();
        }

        void CreatePlanet()
        {
            if (flying || !menu.CanManageWorlds) return;
            if (string.IsNullOrWhiteSpace(title.text)) { menu.ShowStatus("Name your planet."); return; }
            string key = seed.text.Trim();
            if (key.Length == 0) key = Guid.NewGuid().ToString("N").Substring(0,10);
            if (SaveSystem.ListSaves().FindAll(s => !s.remote).Count >= Limit)
            { menu.ShowStatus("All eight slots are in use."); Reload(); return; }
            try
            {
                var save = SaveSystem.Create(title.text,key,difficulty,Settings(SaveSystem.SeedToInt(key),preset,Sizes[size]));
                saves.Add(save);
                sky.Add(save, () => Visit(saves.IndexOf(save),false));
                editing = false;
                Visit(saves.Count-1,true);
            }
            catch (Exception e) { menu.ShowStatus(e.Message); }
        }

        void Visit(int slot, bool fresh)
        {
            if (flying || editing || deleting != null || !menu.CanManageWorlds) return;
            if (pickingDelete) { AskDelete(slot); return; }
            var save = saves[slot];
            if (save.Unplayable != null) { menu.ShowStatus(save.Unplayable); return; }
            selected = slot%Limit;
            flying = true;
            column.gameObject.SetActive(false);
            StartCoroutine(Approach(save,fresh));
        }

        IEnumerator Approach(SaveData save, bool fresh)
        {
            formation = fresh ? 0 : 1;
            if (fresh)
            {
                while (sky.Waiting(selected))
                {
                    formation = .065f + .025f * Mathf.Sin(Time.unscaledTime * 3);
                    zoom = Mathf.MoveTowards(zoom,.28f,Time.unscaledDeltaTime * .18f);
                    yield return null;
                }
                float initialZoom = zoom;
                for (float t=0; t<1; t+=Time.unscaledDeltaTime/2.8f)
                {
                    formation = t;
                    zoom = Mathf.SmoothStep(initialZoom,.55f,t*2);
                    yield return null;
                }
                formation = 1;
            }
            float start = zoom;
            for (float t=0; t<1; t+=Time.unscaledDeltaTime/1.5f)
            {
                zoom = Mathf.SmoothStep(start,1,t);
                yield return null;
            }
            zoom = 1;
            menu.lobby.World = save;
            menu.Open<SoulLobbyPage>();
        }

        void LateUpdate()
        {
            if (sky == null) return;
            if (IsOpen && !flying && (editing || pickingDelete) && Input.GetButtonDown("Cancel")
                && (!editing || (!title.isFocused && !seed.isFocused))) Browse();
            column.localScale = Vector3.one * Mathf.Min(1,root.rect.height/760);
            if (IsOpen && !flying && !editing && deleting == null)
                for (int i=0; i<rows.Count; i++)
                    if (EventSystem.current.currentSelectedGameObject == rows[i].gameObject) selected = i;
            sky.Draw(selected,zoom,formation);
        }
    }
}
