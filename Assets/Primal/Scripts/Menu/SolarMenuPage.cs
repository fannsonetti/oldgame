using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Primal
{
    public sealed class SolarMenuPage : MenuPage
    {
        internal const int Limit = 8;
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
        MenuSlider area, temperature, ocean, ruggedness, tides;
        SoulStage destination;
        SaveData draft;
        WorldPreview preview;
        MenuTextAction form;
        WorldSettings requested;
        string requestedSeed;
        WorldPlan shownPlan;
        Task<Color32[][]> sampling;
        Color32[][] channels;
        PreviewMode viewMode;
        WorldPreview.Projection projection;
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
            ClosePreview(false);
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
            ClosePreview(false);
            saves = SolarOrbits.Catalogue();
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
            ClosePreview(false);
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
                RequestPreview();
            });
            area = Setting(248,"World area",0,Sizes.Length-1,x => Sizes[(int)x]+" km²",
                "Total surface area, including oceans.");
            temperature = Setting(325,"Temperature",-25,25,x => x.ToString("+0;-0;0")+" °C",
                "Warms or cools every region relative to its climate.");
            ocean = Setting(406,"Sea level",25,70,x => x.ToString("0")+" / 100",
                "Higher seas flood lowlands. Ocean coverage varies by seed.");
            ruggedness = Setting(486,"Ruggedness",0,100,x => x.ToString("0")+"%",
                "From gentle slopes to broken ridges and steep ground.");
            tides = Setting(566,"Tides",0,Planet.Tides.Most/10,x => (x*10).ToString("0")+"%",
                "How far the sea follows the moon. 100% is about a metre.");
            tides.SetValue(WorldSettings.ProceduralPlanet().tide/10,false);
            MenuTextAction projectionLink = null, modeLink = null;
            projectionLink = Link("Globe",635,() =>
            {
                projection = projection == WorldPreview.Projection.Globe
                    ? WorldPreview.Projection.Mercator : WorldPreview.Projection.Globe;
                projectionLink.GetComponentInChildren<Text>().text = projection.ToString().ToUpperInvariant();
                preview.Show(projection);
            });
            modeLink = Link("Natural",635,() =>
            {
                viewMode = (PreviewMode)(((int)viewMode+1)%4);
                modeLink.GetComponentInChildren<Text>().text = viewMode.ToString().ToUpperInvariant();
                preview.Show(viewMode);
                if (channels != null) sky.ShowDraftMode(channels,viewMode);
            });
            Place((RectTransform)projectionLink.transform,new Vector2(0,-635),new Vector2(203,44));
            Place((RectTransform)modeLink.transform,new Vector2(217,-635),new Vector2(203,44));
            form = Link("Form planet",675,CreatePlanet,true);
            Link("Cancel",730,Browse);

            projection = WorldPreview.Projection.Globe;
            viewMode = PreviewMode.Natural;
            preview = WorldPreview.Create(root,Vector2.zero,1);
            preview.UseSolarGlobe();
            preview.GlobeDragged += delta => sky.RotateDraft(delta);
            preview.Ready += plan => sampling = Task.Run(() => SolarOrbits.SampleDraft(plan));
            column.SetAsLastSibling();

            ApplyPreset();
            draft = new SaveData { id = Guid.NewGuid().ToString("N"), worldName = title.text, world = ReadSettings() };
            sky.BeginDraft(draft);
            foreach (var slider in new[] { area,temperature,ocean,ruggedness })
                slider.Changed += _ => RequestPreview();
            seed.onValueChanged.AddListener(_ => { UpdateClimate(false); ShowArea(); RequestPreview(); });
            RequestPreview(true);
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
            ShowArea();
        }

        /// <summary>A secret seed fixes the area: the slider shows the effective size and stops responding.</summary>
        void ShowArea()
        {
            bool secret = WorldGen.SecretSeeds.TryParse(seed.text.Trim(), out var entry, out _);
            area.interactable = !secret;
            if (secret) area.valueText.text = entry.SizeKm2 + " km²";
            else area.SetValue(area.value, false);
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

        WorldSettings ReadSettings()
        {
            int size = WorldGen.SecretSeeds.TryParse(seed.text.Trim(), out var entry, out _) ? entry.SizeKm2 : Sizes[(int)area.value];
            var settings = Settings(SaveSystem.SeedToInt(seed.text.Trim()),preset,size);
            settings.temperatureOffset = (int)temperature.value;
            settings.sea = (int)ocean.value;
            settings.roughness = (int)ruggedness.value;
            return settings.Clamped();
        }

        void RequestPreview(bool immediately = false)
        {
            string key = seed.text.Trim();
            var settings = ReadSettings();
            if (key == requestedSeed && settings.Same(requested)) return;
            requestedSeed = key;
            requested = settings;
            sampling = null;
            shownPlan = null;
            form.interactable = false;
            sky.AdjustDraft(settings);
            preview.Request(SaveSystem.SeedToInt(key),settings,immediately);
        }

        bool CanForm => !string.IsNullOrEmpty(requestedSeed) && shownPlan != null && !preview.Busy && preview.VisibleReady && sky.DraftSettled;

        void UpdatePreview()
        {
            var frame = (RectTransform)preview.transform;
            frame.anchorMin = new Vector2(PanelWidth,.05f);
            frame.anchorMax = new Vector2(.97f,.95f);
            frame.offsetMin = frame.offsetMax = Vector2.zero;
            if (sampling != null && sampling.IsCompleted && sky.CanBlend)
            {
                var done = sampling;
                sampling = null;
                if (done.IsFaulted) { Debug.LogException(done.Exception); menu.ShowStatus("Could not draw this planet."); }
                else
                {
                    shownPlan = preview.Plan;
                    channels = done.Result;
                    sky.ShowDraft(shownPlan,channels,viewMode);
                }
            }
            if (form.interactable != CanForm)
            {
                form.interactable = CanForm;
                RefreshNav();
            }
        }

        void ClosePreview(bool keep)
        {
            if (!preview) return;
            preview.gameObject.SetActive(false);
            Destroy(preview.gameObject);
            preview = null;
            var saved = draft;
            if (keep) sky.EndDraft(true,shownPlan,channels[0],() => Visit(saves.IndexOf(saved),false));
            else sky.EndDraft(false);
            requestedSeed = null;
            requested = null;
            sampling = null;
            shownPlan = null;
            channels = null;
            draft = null;
        }

        void CreatePlanet()
        {
            if (flying || !editing || !menu.CanManageWorlds) return;
            if (string.IsNullOrWhiteSpace(title.text)) { menu.ShowStatus("Name your planet."); return; }
            if (seed.text.Trim().Length == 0) { menu.ShowStatus("Enter a seed."); return; }
            RequestPreview();
            if (!CanForm) return;
            if (SaveSystem.ListSaves().FindAll(s => !s.remote).Count >= Limit)
            { menu.ShowStatus("All eight slots are in use."); Reload(); return; }
            try
            {
                long now = DateTime.UtcNow.Ticks;
                draft.worldName = title.text.Trim();
                draft.seed = requestedSeed;
                draft.world = shownPlan.Settings.Copy();
                draft.world.tide = (int)tides.value*10;
                draft.land = Planet.PlanetScene.LandOf(shownPlan);
                draft.difficulty = 1;
                draft.version = SaveData.CurrentVersion;
                draft.createdTicks = draft.lastPlayedTicks = now;
                SaveSystem.Write(draft);
                Planet.PlanetScene.ReusePreview(draft,shownPlan);
            }
            catch (Exception e) { menu.ShowStatus(e.Message); return; }

            saves.Add(draft);
            ClosePreview(true);
            editing = false;
            Visit(saves.Count-1,false);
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
            if (editing && preview) UpdatePreview();
            sky.Draw(selected,0,1,PanelWidth,flying,
                IsOpen && !editing && !flying && deleting == null && GetComponent<CanvasGroup>().interactable);
        }
    }
}
