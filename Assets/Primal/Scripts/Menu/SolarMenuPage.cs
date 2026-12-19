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
        CanvasGroup controls;
        InputField title, seed;
        Text heading;
        int preset, selected = -1, page;
        MenuSlider area, temperature, ocean, ruggedness;
        SoulStage destination;
        readonly List<GameObject> explanations = new List<GameObject>();
        const float TravelSeconds = 3.35f;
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
            controls = column.gameObject.AddComponent<CanvasGroup>();
            heading = UIFactory.Label(column, "", Theme.Navigation, 32, Theme.Text, TextAnchor.MiddleCenter, 5);
            Place(heading.rectTransform, Vector2.zero, new Vector2(420,64));
        }

        protected override void OnShown()
        {
            if (destination && sky != null && sky.Docked)
            {
                StartCoroutine(ReturnFlight());
                return;
            }
            controls.alpha = 1;
            controls.interactable = controls.blocksRaycasts = true;
            flying = false;
            Reload();
        }

        protected override void OnHidden()
        {
            StopAllCoroutines();
            if (destination && sky != null && sky.Docked)
            {
                if (menu.Current is SoulLobbyPage) return;
                sky.Disconnect(destination.Camera);
                destination.Exit();
                destination = null;
                menu.lobby.World = null;
                menu.lobby.Leave();
            }
            sky?.Dispose();
            sky = null;
        }

        void OnDestroy() => sky?.Dispose();

        internal SurvivorProfile Resident(SaveData save) => menu.Page<SoulLobbyPage>().Assigned(save);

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
            foreach (var line in explanations) Destroy(line);
            explanations.Clear();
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
            foreach (var text in new[] { f.textComponent, (Text)f.placeholder })
            {
                var r = text.rectTransform;
                r.anchoredPosition = new Vector2(140,0);
                r.sizeDelta = new Vector2(260,32);
                text.supportRichText = false;
            }
            var underline = (RectTransform)f.transform.Find("Underline");
            if (underline)
            {
                underline.anchoredPosition = new Vector2(138,-16);
                underline.sizeDelta = new Vector2(264,1);
            }
            navOrder.Add(f);
            return f;
        }

        void CreateForm()
        {
            editing = true;
            Clear("NEW PLANET");
            title = Field("Name","Planet " + (saves.Count+1),65);
            seed = Field("Seed",Guid.NewGuid().ToString("N").Substring(0,10),126);
            MenuTextAction choice = null;
            choice = Link("Preset   ·   " + Presets[preset],190,() =>
            {
                preset = (preset+1)%Presets.Length;
                choice.GetComponentInChildren<Text>().text = "PRESET   ·   " + Presets[preset].ToUpperInvariant();
                ApplyPreset();
            });
            area = Setting(248,"World area",0,Sizes.Length-1,x => Sizes[(int)x]+" km²",
                "Total surface area, including oceans.");
            temperature = Setting(332,"Temperature",-25,25,x => x.ToString("+0;-0;0")+" °C",
                "Warms or cools every region relative to its climate.");
            ocean = Setting(416,"Sea level",25,70,x => x.ToString("0")+" / 100",
                "Higher seas flood lowlands. Ocean coverage varies by seed.");
            ruggedness = Setting(500,"Ruggedness",0,100,x => x.ToString("0")+"%",
                "From gentle slopes to broken ridges and steep ground.");
            Link("Form planet",595,CreatePlanet,true);
            Link("Cancel",650,Browse);
            ApplyPreset();
            seed.onEndEdit.AddListener(_ => UpdateClimate(false));
            Focus();
        }

        MenuSlider Setting(int top, string label, int min, int max, Func<float,string> format, string help)
        {
            var slider = UIFactory.Slider(column,label,min,min,max,1,null,format);
            Place((RectTransform)slider.transform,new Vector2(0,-top),new Vector2(420,48));
            slider.track.anchoredPosition = new Vector2(167,0);
            slider.track.sizeDelta = new Vector2(145,2);
            var value = slider.valueText.rectTransform;
            value.anchoredPosition = new Vector2(320,0);
            value.sizeDelta = new Vector2(82,36);
            slider.valueText.alignment = TextAnchor.MiddleRight;
            slider.valueText.resizeTextForBestFit = true;
            slider.valueText.resizeTextMinSize = 13;
            var visual = slider.GetComponent<RowVisual>();
            if (visual)
            {
                visual.label.fontSize = 18;
                visual.cinematic = true;
                visual.shift = 0;
                if (visual.bar) visual.bar.gameObject.SetActive(false);
                MenuTextAction.AnimateLabel(slider,visual.label);
            }
            var hint = UIFactory.Label(column,help,Theme.Sans,15,Theme.Muted,TextAnchor.UpperLeft);
            Place(hint.rectTransform,new Vector2(12,-top-48),new Vector2(412,36));
            hint.raycastTarget = false;
            explanations.Add(hint.gameObject);
            navOrder.Add(slider);
            return slider;
        }

        WorldSettings previousDefaults;

        void ApplyPreset()
        {
            area.SetValue(preset==1 || preset==3 ? 2 : 1,false);
            UpdateClimate(true);
        }

        void UpdateClimate(bool reset)
        {
            var defaults = Settings(SaveSystem.SeedToInt(seed.text.Trim()),preset,16);
            if (reset || temperature.value == previousDefaults.temperatureOffset)
                temperature.SetValue(defaults.temperatureOffset,false);
            if (reset || ocean.value == previousDefaults.sea) ocean.SetValue(defaults.sea,false);
            if (reset || ruggedness.value == previousDefaults.roughness) ruggedness.SetValue(defaults.roughness,false);
            previousDefaults = defaults;
        }

        internal static WorldSettings Settings(int seed, int preset, int area)
        {
            var rng = new System.Random(seed);
            var s = WorldSettings.ProceduralPlanet();
            s.sizeKm2 = area;
            s.sea = rng.Next(44,52);
            s.continentScale = rng.Next(25,45);
            s.mountains = rng.Next(42,71);
            s.roughness = rng.Next(30,54);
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
                var settings = Settings(SaveSystem.SeedToInt(key),preset,Sizes[(int)area.value]);
                settings.temperatureOffset = (int)temperature.value;
                settings.sea = (int)ocean.value;
                settings.roughness = (int)ruggedness.value;
                var save = SaveSystem.Create(title.text,key,1,settings);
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
            controls.interactable = controls.blocksRaycasts = false;
            StartCoroutine(Approach(save,fresh));
        }

        IEnumerator Approach(SaveData save, bool fresh)
        {
            menu.lobby.World = save;
            sky.Approach(selected,PanelWidth);
            sky.Formation = fresh ? 0 : 1;
            destination = SoulStage.Prepare(menu,sky);
            var page = menu.Page<SoulLobbyPage>();
            var returning = page.Assigned(save);
            float duration = fresh ? TravelSeconds+1.6f : TravelSeconds;
            destination.Arrive(returning,duration);
            for (float elapsed=0; elapsed<duration; elapsed+=SolarOrbits.Step)
            {
                float t = elapsed/duration;
                controls.alpha = 1-Mathf.SmoothStep(0,1,elapsed/.34f);
                sky.Flight = FlightCurve(t);
                if (fresh) sky.Formation = Mathf.SmoothStep(0,1,t/.61f);
                yield return null;
            }
            sky.Flight = sky.Formation = 1;
            page.Receive(destination);
            menu.Open(page);
        }

        // Quintic easing gives zero velocity and acceleration at both ends.
        static float FlightCurve(float t) => t*t*t*(10+t*(-15+6*t));

        IEnumerator ReturnFlight()
        {
            Browse();
            for (float elapsed=0; elapsed<TravelSeconds; elapsed+=SolarOrbits.Step)
            {
                controls.alpha = Mathf.SmoothStep(0,1,Mathf.InverseLerp(TravelSeconds-.46f,TravelSeconds,elapsed));
                sky.Flight = FlightCurve(1-elapsed/TravelSeconds);
                yield return null;
            }
            sky.Flight = 0;
            destination.Park();
            sky.Disconnect(destination.Camera);
            destination = null;
            controls.alpha = 1;
            controls.interactable = controls.blocksRaycasts = true;
            flying = false;
            RefreshNav();
            if (selected >= 0 && selected < rows.Count) Nav.Select(rows[selected].gameObject);
            else SelectDefault();
        }

        float PanelWidth => Mathf.Min(.55f,(52+420*column.localScale.x)/root.rect.width);

        void LateUpdate()
        {
            if (sky == null) return;
            if (IsOpen && !flying && (editing || pickingDelete) && Input.GetButtonDown("Cancel")
                && (!editing || (!title.isFocused && !seed.isFocused))) Browse();
            column.localScale = Vector3.one * Mathf.Min(1,root.rect.height/760);
            if (IsOpen && !flying && !editing && deleting == null)
                for (int i=0; i<rows.Count; i++)
                    if (EventSystem.current.currentSelectedGameObject == rows[i].gameObject) selected = i;
            if (sky.Docked) return;
            sky.Draw(selected,0,1,PanelWidth,flying,
                IsOpen && !editing && !flying && deleting == null && GetComponent<CanvasGroup>().interactable);
        }
    }
}
