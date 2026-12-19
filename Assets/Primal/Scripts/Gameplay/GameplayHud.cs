using UnityEngine;
using UnityEngine.UI;
using Primal.UI;

namespace Primal.Gameplay
{
    public sealed class GameplayHud : MonoBehaviour
    {
        AnatomicalHealth health;
        PlayerStamina stamina;
        AnatomyGraphic anatomy;
        SurvivalGraphic food, water, warm, damp, breath; PlayerTemperature climate;
        RectTransform hotbar;
        readonly SlotPlate[] plates = new SlotPlate[Inventory.HotbarSize];
        Text itemName; PlayerSurvival survival;
        Text restStatus, reactions;
        float nextReactionRefresh;
        readonly System.Text.StringBuilder reactionText = new System.Text.StringBuilder();
        PlayerRest rest;
        DotGraphic crosshair; BloomGraphic bloom;
        public int SelectedSlot { get; private set; }
        public bool HandsStowed { get; private set; }
        public void EmptyHands(bool putDown = true)
        {
            if (putDown && interaction && interaction.CarryingLog) interaction.DropLog();
            if (putDown && PlayerButcher.Local) PlayerButcher.Local.DropCarcass();
            if (putDown && inventory && inventory.CarryingPlayer) inventory.GetComponent<PlayerCarry>().Ask(null);
            HandsStowed = true; if (body) body.Held = ItemId.None;
            if (interaction) interaction.StopEating();
        }
        public void SelectSlot(int slot) { if (slot < 0 || slot >= Inventory.HotbarSize || interaction && (interaction.PickingUp || interaction.Hauling)) return; if (interaction && slot != SelectedSlot) interaction.StopEating(); SelectedSlot = slot; HandsStowed = false; }
        Image fill;
        CanvasGroup staminaGroup;
        float shown = 1, breathShown;
        float deathTime;
        CanvasGroup deathGroup;
        MenuButton respawnButton;
        bool showingDeath;
        readonly float[] pulses = new float[6];
        readonly float[] displayedHealth = {1,1,1,1,1,1};
        public void Bind(AnatomicalHealth owner, PlayerStamina energy)
        {
            health = owner; stamina = energy; health.Damaged += OnDamaged;
            survival = owner.GetComponent<PlayerSurvival>();
            rest = owner.GetComponent<PlayerRest>(); climate = owner.GetComponent<PlayerTemperature>();
            if(!Primal.UI.Theme.Serif) Primal.UI.Theme.InitFonts(null,null);
            var canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 10;
            var scaler = gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            // vitals: bare silhouette with two dials beside it, no panel
            const float edge = 36, dial = 80;
            anatomy = Element<AnatomyGraphic>(transform, "Anatomical Health", new Vector2(edge, edge), new Vector2(92, 184));
            anatomy.DeriveSilhouette(owner.transform);
            StartCoroutine(RebakeSilhouette(owner.transform));
            float dialY = edge + (184 - dial) * .5f; // centred beside the figure
            food = Element<SurvivalGraphic>(transform, "Hunger", new Vector2(edge + 92 + 14, dialY), new Vector2(dial, dial));
            water = Element<SurvivalGraphic>(transform, "Thirst", new Vector2(edge + 92 + 14 + dial + 10, dialY), new Vector2(dial, dial)); water.water = true;
            // the survivor's climate: felt warmth, then the water on them
            warm = Element<SurvivalGraphic>(transform, "Warmth", new Vector2(edge + 92 + 14 + 2 * (dial + 10), dialY), new Vector2(dial, dial)); warm.warmth = true;
            damp = Element<SurvivalGraphic>(transform, "Wetness", new Vector2(edge + 92 + 14 + 3 * (dial + 10), dialY), new Vector2(dial, dial)); damp.wet = true;
            breath = Element<SurvivalGraphic>(transform, "Breath", new Vector2(edge + 92 + 14 + 4 * (dial + 10), dialY), new Vector2(dial, dial)); breath.breath = true; breath.canvasRenderer.SetAlpha(0); // shown only while it is short
            restStatus = UIFactory.Label(transform, "", Theme.Sans, 17, Theme.Text, TextAnchor.MiddleCenter);
            var restLabel = restStatus.rectTransform;
            restLabel.anchorMin = restLabel.anchorMax = new Vector2(.5f, .5f);
            restLabel.anchoredPosition = new Vector2(0, -62); restLabel.sizeDelta = new Vector2(620, 30);
            restStatus.raycastTarget = false;
            restStatus.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            restStatus.enabled = false;
            reactions = Element<Text>(transform, "Mushroom reactions", new Vector2(edge, 220), new Vector2(310, 260));
            reactions.font = Theme.Sans;
            reactions.fontSize = 16;
            reactions.alignment = TextAnchor.LowerLeft;
            reactions.color = Theme.Text;
            reactions.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .85f);
            reactions.enabled = false;
            hotbar = Primal.UI.UIFactory.Rect(transform, "Hotbar", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, edge), new Vector2(SlotPlate.Width(Inventory.HotbarSize), SlotPlate.Size)); // a belt will widen it: Width(n) keeps it centred
            for (int i = 0; i < Inventory.HotbarSize; i++)
            {
                plates[i] = Element<SlotPlate>(hotbar, "Slot " + (i + 1), new Vector2(i * SlotPlate.Stride, 0), Vector2.one * SlotPlate.Size); plates[i].scrap = true;
                var number = Element<Text>(plates[i].transform, "Key", new Vector2(7, SlotPlate.Size - 23), new Vector2(20, 18));
                number.font = Theme.Sans; number.fontSize = 13; number.text = (i + 1).ToString(); number.color = new Color(Theme.Text.r, Theme.Text.g, Theme.Text.b, .55f); number.alignment = TextAnchor.UpperLeft;
                number.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .8f);
            }
            itemName = Element<Text>(transform, "Selected item", Vector2.zero, new Vector2(500, 36));
            itemName.rectTransform.anchorMin = itemName.rectTransform.anchorMax = itemName.rectTransform.pivot = new Vector2(.5f, 0);
            itemName.rectTransform.anchoredPosition = new Vector2(0, edge + SlotPlate.Size + SlotPlate.Lift + 6);
            itemName.font = Theme.Navigation; itemName.fontSize = 21; itemName.alignment = TextAnchor.MiddleCenter; itemName.color = Theme.Text; itemName.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .85f);
            crosshair = Element<DotGraphic>(transform, "Crosshair", Vector2.zero, new Vector2(6, 6));
            crosshair.rectTransform.anchorMin = crosshair.rectTransform.anchorMax = crosshair.rectTransform.pivot = new Vector2(.5f, .5f);
            bloom = Element<BloomGraphic>(transform, "Bloom", Vector2.zero, new Vector2(40, 40)); bloom.enabled = false;
            bloom.rectTransform.anchorMin = bloom.rectTransform.anchorMax = bloom.rectTransform.pivot = new Vector2(.5f, .5f);
            var track = Element<Image>(transform, "Stamina", Vector2.zero, Vector2.zero); track.color = new Color(1, 1, 1, .1f);
            var r = track.rectTransform; r.anchorMin = r.anchorMax = new Vector2(.5f,0); r.pivot=new Vector2(.5f,0); r.anchoredPosition=new Vector2(0,edge+SlotPlate.Size+SlotPlate.Lift+46);r.sizeDelta=new Vector2(SlotPlate.Width(Inventory.HotbarSize)*.5f,4);
            staminaGroup = track.gameObject.AddComponent<CanvasGroup>(); staminaGroup.alpha = 0; staminaGroup.blocksRaycasts = false;
            fill = Element<Image>(track.transform, "Fill", Vector2.zero, Vector2.zero); fill.color = new Color(.94f, .92f, .86f, .9f);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = Vector2.one; fill.rectTransform.offsetMin = fill.rectTransform.offsetMax = Vector2.zero;
            var death=Element<Image>(transform,"Death veil",Vector2.zero,Vector2.zero);death.color=new Color(.035f,.025f,.02f,.85f);
            death.rectTransform.anchorMax=Vector2.one;death.rectTransform.offsetMin=death.rectTransform.offsetMax=Vector2.zero;
            deathGroup=death.gameObject.AddComponent<CanvasGroup>();deathGroup.alpha=0;deathGroup.blocksRaycasts=false;deathGroup.interactable=false;
            var message=Element<Text>(death.transform,"Death",Vector2.zero,new Vector2(600,100));message.rectTransform.anchorMin=message.rectTransform.anchorMax=message.rectTransform.pivot=new Vector2(.5f,.5f);
            message.font=Theme.Navigation;message.fontSize=46;message.alignment=TextAnchor.MiddleCenter;message.color=new Color(.91f,.88f,.79f);message.text="You have fallen";
            var buttonFace = Element<Image>(death.transform, "Respawn", Vector2.zero, new Vector2(260, 58));
            buttonFace.color = Theme.Control; buttonFace.raycastTarget = true;
            respawnButton = buttonFace.gameObject.AddComponent<MenuButton>(); respawnButton.targetGraphic = buttonFace;
            respawnButton.transition = Selectable.Transition.ColorTint;
            var colors = respawnButton.colors;
            colors.normalColor = Color.white; colors.highlightedColor = colors.selectedColor = new Color(1.7f, 1.45f, 1.15f);
            colors.pressedColor = new Color(.8f,.65f,.45f); respawnButton.colors = colors;
            respawnButton.Clicked += Respawn;
            buttonFace.gameObject.AddComponent<HoverSelect>();
            var buttonLabel = UIFactory.Label(buttonFace.transform, "Respawn", Theme.Navigation, 26, Theme.Text, TextAnchor.MiddleCenter);
            UIFactory.StretchLabel(buttonLabel.rectTransform);
            var border = UIFactory.Stretch(buttonFace.transform, "Frame").gameObject.AddComponent<ButtonFrame>();
            border.color = Theme.Amber; border.thickness = 1; border.fadeRight = false; border.raycastTarget = false;
            var buttonRect = (RectTransform)respawnButton.transform;
            buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(.5f,.5f);
            buttonRect.anchoredPosition = new Vector2(0,-92);
            death.gameObject.SetActive(false);
        }
        Inventory inventory; PlayerInteraction interaction; StatusPanel status;
        readonly SlotView[] hotbarViews = new SlotView[Inventory.HotbarSize];
        Text prompt; Image promptBacking; CharacterPresentation body;
        public void BindInventory(Inventory owner, PlayerInteraction gatherer, LocalPlayerInput input)
        {
            inventory = owner; interaction = gatherer;
            gameObject.AddComponent<PickupNotices>().Bind(owner);
            if (SaveSystem.Current != null) StartCoroutine(Welcome());
            for (int i = 0; i < Inventory.HotbarSize; i++)
            {
                hotbarViews[i] = new SlotView(plates[i].transform);
                plates[i].transform.Find("Key").SetAsLastSibling(); // key numbers stay above the item
            }
            inventory.Changed += ShowHotbar; ShowHotbar();
            inventory.Changed += Redress; shownWorn = CharacterOutfit.Of(inventory.slots);
            prompt = Element<Text>(transform, "Interaction prompt", new Vector2(0, 214), new Vector2(500, 30));
            prompt.rectTransform.anchorMin = prompt.rectTransform.anchorMax = prompt.rectTransform.pivot = new Vector2(.5f, 0);
            prompt.font = Theme.Sans; prompt.fontSize = 20; prompt.alignment = TextAnchor.MiddleCenter; prompt.color = Primal.UI.Theme.Text; prompt.gameObject.AddComponent<Shadow>();
            promptBacking=Element<Image>(transform,"Prompt backing",new Vector2(0,206),new Vector2(500,46));promptBacking.color=Theme.Charcoal;promptBacking.rectTransform.anchorMin=promptBacking.rectTransform.anchorMax=promptBacking.rectTransform.pivot=new Vector2(.5f,0);promptBacking.transform.SetSiblingIndex(prompt.transform.GetSiblingIndex());
            status = gameObject.AddComponent<StatusPanel>(); status.Bind(this, owner, input);
            gameObject.AddComponent<WorldMarkers>().Bind(gatherer, input); // before the windows, which cover its marks
            gameObject.AddComponent<InventoryPanel>().Bind(owner, input, this);
            hotbar.SetAsLastSibling(); itemName.transform.SetAsLastSibling(); // the hotbar stays bright and droppable over the inventory veil
            gameObject.AddComponent<MapPanel>().Bind(input);
            gameObject.AddComponent<EarlyAccessFrontier>().Bind(input);
            gameObject.AddComponent<PauseMenu>().Bind(input); // last, so it draws over the inventory
            gameObject.AddComponent<GameConsole>().Bind(input);
        }
        System.Collections.IEnumerator Welcome()
        {
            var message = Element<Text>(transform, "First steps", Vector2.zero, new Vector2(800, 100));
            message.rectTransform.anchorMin = message.rectTransform.anchorMax = message.rectTransform.pivot = new Vector2(.5f, 1);
            message.rectTransform.anchoredPosition = new Vector2(0, -65);
            message.font = Theme.Sans; message.fontSize = 24; message.alignment = TextAnchor.MiddleCenter;
            message.color = Theme.Text; message.raycastTarget = false;
            message.text = "THE WILDERNESS AWAITS\nExplore, gather resources, and find a way to survive.";
            message.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, .9f);
            yield return new WaitForSeconds(10);
            if (message) Destroy(message.gameObject);
        }
        void ShowHotbar() { for (int i = 0; i < Inventory.HotbarSize; i++) { hotbarViews[i].Show(inventory.slots[i]); } }
        Outfit shownWorn;
        // the injury figure draws the clothes, so a change of clothes redraws it
        void Redress()
        {
            var now = CharacterOutfit.Of(inventory.slots); if (now == shownWorn) return;
            shownWorn = now; if (anatomy) anatomy.DeriveSilhouette(inventory.transform);
        }
        public SlotPlate Plate(int i) => plates[i];
        /// <summary>Body figure and food/water dials; hidden while the inventory shows the survivor instead.</summary>
        public bool VitalsVisible { set { anatomy.enabled = food.enabled = water.enabled = warm.enabled = damp.enabled = breath.enabled = value; if (status) status.Visible = value; if (!value && reactions) reactions.enabled = false; } }
        public SlotView HotbarView(int i) => hotbarViews[i];
        void ShowPrompt()
        {
            if (!prompt) return;
            if (interaction && interaction.Hauling)
            {
                var key = KeyCode.Z; foreach (var binding in GameSettings.Data.bindings) if (binding.action == "Empty Hands") key = binding.key;
                prompt.enabled = true; promptBacking.gameObject.SetActive(true);
                prompt.text = $"<color=#e0aa53>{SettingsPage.KeyName(key)}</color>  " + (inventory.CarryingPlayer ? "Set them down · Both hands" : interaction.CarryingLog ? "Drop log    <color=#e0aa53>LMB</color>  Stand log upright" : "Put down the carcass · Both hands");
                return;
            }
            if (inventory && inventory.TryGetComponent(out PlayerMotor self) && self.Carried) { prompt.enabled = true; promptBacking.gameObject.SetActive(true); prompt.text = "You are being carried"; return; }
            // what can be collected is labelled in the world (WorldMarkers); this only offers to eat what is in hand
            bool eat = !HandsStowed && (!interaction || !interaction.PickingUp && !interaction.Hauling && !interaction.IsEating) && inventory && PlayerSurvival.Edible(inventory.slots[SelectedSlot]) && Cursor.lockState == CursorLockMode.Locked
                && !(interaction && (interaction.Looked != null || interaction.Arrow)) && !(PlayerButcher.Local && (PlayerButcher.Local.ClaimsInteract || PlayerButcher.Local.ClaimsMouse));
            bool drink = !eat && !HandsStowed && interaction && Cursor.lockState == CursorLockMode.Locked && (interaction.CanDrinkRiver(SelectedSlot) || interaction.CanDrinkSkin(SelectedSlot));
            bool dizzy = health && health.Dizziness > 0 && !eat && !drink;
            bool ill = (survival && survival.Sick && !eat && !drink) || dizzy;
            prompt.enabled = eat || drink || ill; promptBacking.gameObject.SetActive(eat || drink || ill);
            if (eat) prompt.text = $"<color=#e0aa53>RMB</color>  Eat {Items.Name(inventory.slots[SelectedSlot])}";
            else if (drink) prompt.text = $"<color=#e0aa53>RMB</color>  Drink";
            else if (ill) prompt.text = dizzy ? "Your head swims" : "Your stomach turns. You feel ill";
        }
        static T Element<T>(Transform parent, string label, Vector2 position, Vector2 size) where T : Graphic
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(CanvasRenderer)); go.transform.SetParent(parent, false);
            var graphic = go.AddComponent<T>(); graphic.raycastTarget = false;
            var r = graphic.rectTransform; r.anchorMin = r.anchorMax = r.pivot = Vector2.zero; r.anchoredPosition = position; r.sizeDelta = size; return graphic;
        }
        // Bind runs before CharacterPresentation poses the rig; re-bake once the standing pose has settled.
        System.Collections.IEnumerator RebakeSilhouette(Transform character)
        {
            yield return new WaitForSeconds(.5f); yield return new WaitForEndOfFrame();
            var motor = character ? character.GetComponent<PlayerMotor>() : null;
            while (motor && !motor.controlsReady) yield return null;
            yield return new WaitForEndOfFrame();
            if (character && anatomy) anatomy.DeriveSilhouette(character);
        }
        void ShowMushroomReactions()
        {
            if (Time.unscaledTime < nextReactionRefresh) return;
            nextReactionRefresh = Time.unscaledTime + .25f;
            reactionText.Clear();
            if (anatomy.enabled && !health.IsDead && survival)
            {
                var exposure = survival.MushroomDoses;
                for (int i = 1; i < MushroomProperties.Count; i++)
                {
                    var property = (MushroomProperty)i;
                    var phase = exposure.Phase(property, Time.timeAsDouble);
                    if (phase == MushroomPhase.Inactive || phase == MushroomPhase.Onset) continue;
                    if (reactionText.Length > 0) reactionText.AppendLine();
                    reactionText.Append(MushroomProperties.Get(property).Name).Append(" · ").Append(phase);
                }
            }
            reactions.enabled = reactionText.Length > 0;
            if (reactions.enabled) reactions.text = reactionText.ToString();
        }

        void OnDamaged(BodyPart part, float amount) { pulses[(int)part] = 1; }
        public void Respawn()
        {
            if (!health || !health.IsDead || deathTime < 1.5f) return;
            var session = FindObjectOfType<GameplaySession>();
            if (!session) return;
            foreach (var player in session.Players)
                if (player.Value && player.Value.gameObject == health.gameObject) { session.ResetPlayer(player.Key); break; }
        }
        void Update()
        {
            if (!health || !stamina || !anatomy) return;
            ShowMushroomReactions();
            deathTime=health.IsDead?deathTime+Time.deltaTime:0;deathGroup.alpha=Mathf.MoveTowards(deathGroup.alpha,deathTime>1.2f?1:0,Time.deltaTime*1.4f);
            bool deathReady = health.IsDead && deathTime > 1.5f;
            deathGroup.gameObject.SetActive(health.IsDead);
            deathGroup.blocksRaycasts = deathGroup.interactable = deathReady;
            respawnButton.interactable = deathReady;
            if (health.IsDead)
            {
                deathGroup.transform.SetAsLastSibling();
                Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
                if (deathReady && !showingDeath) { Nav.Select(respawnButton.gameObject); showingDeath = true; }
            }
            else if (showingDeath)
            {
                showingDeath = false; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            if (deathReady && Input.GetKeyDown(KeyCode.Return)) Respawn();
            bool resting = rest && rest.BlocksInput;
            if (!resting && Cursor.lockState == CursorLockMode.Locked && !health.IsIncapacitated)
            {
                if (LocalPlayerInput.Pressed("Empty Hands")) EmptyHands();
                for(int i=0;i<Mathf.Min(Inventory.HotbarSize,9);i++)if(Input.GetKeyDown((KeyCode)((int)KeyCode.Alpha1+i)))SelectSlot(i);
                float scroll=Input.GetAxis("Mouse ScrollWheel");if(Mathf.Abs(scroll)>.01f)SelectSlot((SelectedSlot+(scroll>0?Inventory.HotbarSize-1:1))%Inventory.HotbarSize);
            }
            if (!resting && !HandsStowed && interaction && Cursor.lockState == CursorLockMode.Locked && Input.GetMouseButtonDown(1)) interaction.StartEating(SelectedSlot);
            UpdateHotbar();
            crosshair.enabled=!resting&&Cursor.lockState==CursorLockMode.Locked&&!health.IsDead;
            restStatus.enabled = rest && rest.Refused && !health.IsDead;
            if (restStatus.enabled) restStatus.text = "Could not sleep here";
            ShowBloom();
            ShowPrompt();
            for (int i = 0; i < 6; i++) { pulses[i] = Mathf.MoveTowards(pulses[i], 0, Time.deltaTime * 1.8f); displayedHealth[i] = Mathf.Lerp(displayedHealth[i],health.GetNormalized((BodyPart)i),1-Mathf.Exp(-12*Time.deltaTime)); anatomy.colors[i] = Color.Lerp(Color.Lerp(HealthColor(displayedHealth[i]), new Color(.72f, .78f, .3f), health.Infection((BodyPart)i) * .6f), new Color(1, .88f, .7f), pulses[i] * .25f); } // infection shows as a sickly yellow-green // a light flash: constant drain (sprinting dry, thirst) keeps re-triggering it, so it must not wash out the health colour
            anatomy.SetVerticesDirty(); if (survival) { food.value = survival.hunger; water.value = survival.thirst; } food.SetVerticesDirty(); water.SetVerticesDirty();
            if (survival) { breath.value = survival.air; breathShown = Mathf.MoveTowards(breathShown, survival.air < .999f || survival.Submerged ? 1 : 0, Time.deltaTime * 3); breath.canvasRenderer.SetAlpha(breathShown); breath.SetVerticesDirty(); }
            ShowClimate();
            shown = Mathf.Lerp(shown, stamina.Normalized, 1 - Mathf.Exp(-14 * Time.deltaTime));
            fill.rectTransform.anchorMax = new Vector2(shown, 1);
            staminaGroup.alpha = Mathf.MoveTowards(staminaGroup.alpha, stamina.Normalized < .999f ? 1 : 0, Time.deltaTime * 3);
        }
        // felt temperature on the thermometer (-15..40 C), comfort left on the ring; the wet dial dims while dry
        void ShowClimate()
        {
            if (!climate) { warm.enabled = damp.enabled = false; return; }
            warm.temper = Mathf.Clamp(climate.Stress / PlayerTemperature.Extreme, -1, 1); warm.value = 1 - climate.Strain;
            warm.level = Mathf.InverseLerp(-15, 40, climate.Felt);
            damp.value = climate.wetness; damp.canvasRenderer.SetAlpha(climate.wetness > .01f ? 1 : .45f);
            warm.SetVerticesDirty(); damp.SetVerticesDirty();
        }
        // the ring is the spread cone drawn to scale; it closes onto the dot, turns gold when the aim is true, and reddens as the arms tire
        void ShowBloom()
        {
            bloom.enabled = crosshair.enabled && interaction && interaction.Aiming;
            if (!bloom.enabled) return;
            float fov = Camera.main ? Camera.main.fieldOfView : 60;
            float radius = Mathf.Tan(interaction.Bloom * Mathf.Deg2Rad) / Mathf.Tan(fov * .5f * Mathf.Deg2Rad) * ((RectTransform)transform).rect.height * .5f;
            bloom.rectTransform.sizeDelta = Vector2.one * (2 * radius + 14);
            bloom.color = interaction.Bloom > 0 ? new Color(1, 1, 1, .75f) : Color.Lerp(new Color(.88f, .67f, .33f, .95f), new Color(.85f, .25f, .18f, .95f), interaction.Wobble / 2);
        }
        void UpdateHotbar()
        {
            for (int i = 0; i < Inventory.HotbarSize; i++)
            {
                float e = Mathf.MoveTowards(plates[i].Emphasis, !HandsStowed && i == SelectedSlot ? 1 : 0, Time.unscaledDeltaTime * 8);
                plates[i].Emphasis = e;
                plates[i].rectTransform.anchoredPosition = new Vector2(i * SlotPlate.Stride, SlotPlate.Lift * e);
                if (hotbarViews[i] != null) hotbarViews[i].Scale = 1 + .06f * e;
            }
            var held = inventory && inventory.CarryingLog ? new ItemStack { item = ItemId.Log, count = 1 } : inventory && inventory.CarryingCarcass ? inventory.Carcass.Stack()
                : inventory && !HandsStowed ? inventory.slots[SelectedSlot] : default;
            itemName.text = held.Empty ? "" : Items.Name(held);
            if (!body && inventory) body = inventory.GetComponentInChildren<CharacterPresentation>();
            if (body) { body.Held = held.item; body.HeldFood = held.food; body.HeldMushroom = held.mushroom; }
            if (inventory) inventory.HeldSlot = HandsStowed || inventory.CarryingLog || inventory.CarryingCarcass ? -1 : SelectedSlot;
        }
        public static Color HealthColor(float value)
        {
            Color charcoal = new Color(.20f, .20f, .19f), dark = new Color(.35f, .055f, .045f), red = new Color(.77f, .15f, .10f), orange = new Color(.87f, .44f, .19f), yellow = new Color(.89f, .79f, .48f), white = Color.white; // healthy = white
            if (value <= .1f) return Color.Lerp(charcoal, dark, value / .1f);
            if (value <= .25f) return Color.Lerp(dark, red, (value - .1f) / .15f);
            if (value <= .5f) return Color.Lerp(red, orange, (value - .25f) * 4);
            if (value <= .75f) return Color.Lerp(orange, yellow, (value - .5f) * 4);
            return Color.Lerp(yellow, white, (value - .75f) * 4);
        }
        void OnDestroy() { if (health) health.Damaged -= OnDamaged; if (inventory) { inventory.Changed -= ShowHotbar; inventory.Changed -= Redress; } }
    }

}
