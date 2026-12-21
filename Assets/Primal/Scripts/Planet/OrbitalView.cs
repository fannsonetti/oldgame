using System.Text;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// PROTOTYPE. The planet seen from above, for the local player only, whatever carries them up. Everything follows the player's height
    /// above the ground (<see cref="OrbitalAltitude"/>, in diameters):
    /// <list type="bullet">
    /// <item>On the ground the game is drawn as it always was.</item>
    /// <item>From <see cref="OrbitalAltitude.GlobeStart"/> the <see cref="PlanetGlobe"/> replaces the far ground and the flat sea. Its middle is flat and
    /// lies exactly where the flat game puts that ground; past a radius it curves onto the sphere. The streamed tiles stay (and stay solid) up to
    /// <see cref="OrbitalAltitude.TilesEnd"/>, with the globe's land cut away under them.</item>
    /// <item>From <see cref="OrbitalAltitude.BlendStart"/> the flat middle shrinks; by <see cref="OrbitalAltitude.SpaceStart"/> it is gone, the globe has its
    /// true radius, and the sky is black with stars.</item>
    /// </list>
    /// F9 leaves the folded map at full curvature. The local motor then anchors a separate solar frame.
    /// </summary>
    [DefaultExecutionOrder(120)] // after PlanetWorld (50) has moved the origin, before WorldSky (200) reads the sun and the camera
    public sealed class OrbitalView : MonoBehaviour
    {
        [Header("Provisional, to be set by looking at it")]
        public OrbitalAltitude altitude = OrbitalAltitude.Default;
        public float minScale = .4f, maxScale = 1.6f;
        [Tooltip("Width of the band, in metres, where the globe goes to the sphere because two copies of a place lie close (round a fold point).")] public float foldBand = 96;
        public Color air = new Color(.32f, .52f, .95f);
        [Tooltip("Temporary debug flight of the player's own body.")] public KeyCode flightKey = KeyCode.F9;
        public bool showHud = true;

        PlanetWorld world; PlanetGlobe globe; Material airLook; Transform shell; Camera eye; ThirdPersonCamera follow;
        float farClip = -1, nearClip; PlanetRegion lastRegion;
        // the turn from the planet to local axes at the player: unity = (dot(rowE, p), dot(rowU, p), dot(rowN, p)); and last frame's
        Vector3 rowE = Vector3.right, rowU = Vector3.up, rowN = Vector3.forward, oldE, oldU, oldN;
        SolarOrbits solar;
        int originalMask;
        double scale = 1; Vector3 centre;
        bool flying; LocalPlayerInput input; Quaternion look; string note = ""; float noteUntil;

        /// <summary>Height above the ground under the player, smoothed, in metres.</summary>
        public float Height { get; private set; }
        /// <summary>0 on the ground, 1 in space: how far the flat middle has gone (and how much the flight follows the sphere).</summary>
        public float Blend { get; private set; }
        public float Space { get; private set; }
        public float Radius { get; private set; }
        public bool GlobeShown { get; private set; }
        public bool TilesShown { get; private set; }
        public bool Flying => flying;
        public PlanetGlobe Globe => globe;
        /// <summary>For checks: flight keys held (right, up, forward in -1..1) and the view's turn, in place of the player's.</summary>
        [System.NonSerialized] public Vector3 Autopilot;
        public Quaternion Look { get => look; set => look = value; }
        public void ToggleFlight() { if (flying) Land(false); else TakeOff(); }

        WorldClock clock;
        LunarTerrain lunar;
        readonly Vector4[] tide = new Vector4[3];
        Quaternion basis, previousMoonSpin;
        Vector3 position, previousMoon, anchor, lunarOffset;
        bool detached, returning;
        public bool InSolarFrame => detached;
        public Vector3 SolarPosition => position;
        public Vector3 ToMoon => Quaternion.Inverse(basis)*(-lunarOffset);
        public Vector3 ToHome => Quaternion.Inverse(basis)*(solar.Home-position)*Metres;
        float Metres => (float)world.Surface.Radius/solar.HomeRadius;
        float LunarFreedom => Mathf.SmoothStep(0,1,moonHeight/(MoonMetres*.45f));
        float MoonMetres => solar.MoonRadius*Metres;
        float moonHeight, attachment;
        public float LunarClearance => moonHeight;
        [Header("Debug traversal")]
        [Min(1)] public float cruise = 1800, minimumSpeed = 12, boost = 4;
        [Min(1)] public float rollRate = 85;
        [Tooltip("Height above the Moon in lunar radii where its moving frame starts to carry you.")]
        [Min(.5f)] public float captureRadii = 2;

        void ShiftAnchor(PlanetRegion region, Vector3 by)
        {
            if (detached && region==world.Local?.Region) anchor+=by;
        }

        void Depart(PlanetPlayer me)
        {
            detached=true;
            anchor=me.At;
            position=solar.Home+basis*(anchor-centre)/Metres;
            previousMoon=solar.Moon;
            previousMoonSpin=solar.MoonSpin;
            lunarOffset=(position-solar.Moon)*Metres;
            moonHeight=ToMoon.magnitude-MoonMetres;
            attachment=0;
        }

        // Advance in solar axes. Only inside the capture band do we inherit satellite translation and spin.
        void Traverse(PlanetPlayer me, Vector3 step)
        {
            var spin=Quaternion.Slerp(Quaternion.identity,solar.MoonSpin*Quaternion.Inverse(previousMoonSpin),attachment);
            basis=(spin*basis).normalized;
            var delta=basis*(step+(me.At-anchor));
            if (attachment>0)
            {
                // Retain the metre offset near the surface so millimetre steps survive solar rounding.
                lunarOffset=spin*lunarOffset+(previousMoon-solar.Moon)*(Metres*(1-attachment))+delta;
                position=solar.Moon+lunarOffset/Metres;
            }
            else
            {
                position+=delta/Metres;
                lunarOffset=(position-solar.Moon)*Metres;
            }
            previousMoon=solar.Moon;
            previousMoonSpin=solar.MoonSpin;
            anchor=me.At;
            var offset=position-solar.Home;
            float lift=offset.magnitude*Metres-(float)world.Surface.Radius;
            if (lift < altitude.SpaceStartMetres(world.Surface)*.97)
            {
                var d=SolarOrbits.Swap(Quaternion.Inverse(solar.Spin)*offset.normalized);
                var p=world.Surface.Locate(d.x,d.y,d.z);
                var next=me.Region.Frame.Local(new Place{x=p.x,z=p.z,y=(float)WorldPlan.SeaLevel+lift},anchor,out _);
                // PlanetWorld may shift its origin before LateUpdate. Resolve the new axes after that shift.
                me.Motor.Teleport(next,Quaternion.identity);
                look=basis*look;
                detached=false;
                returning=true;
                return;
            }

            var radial=lunarOffset;
            var direction=radial.normalized;
            float floor=MoonMetres*lunar.RadiusAt(Quaternion.Inverse(solar.MoonSpin)*direction);
            moonHeight=radial.magnitude-floor;
            if (flying && moonHeight<.35f)
            {
                lunarOffset=direction*(floor+.35f);
                position=solar.Moon+lunarOffset/Metres;
                moonHeight=.35f;
            }
            attachment=Mathf.SmoothStep(1,0,Mathf.InverseLerp(.25f,captureRadii,moonHeight/MoonMetres));
            if (attachment>0)
            {
                // Parallel transport local up. Counter-rotate the view so the change of basis is invisible.
                var align=Quaternion.FromToRotation(basis*Vector3.up,direction);
                var next=Quaternion.Slerp(Quaternion.identity,align,attachment)*basis;
                if (flying) look=Quaternion.Inverse(next)*basis*look;
                basis=next;
            }
            if (flying)
            {
                var f=look*Vector3.forward;
                var upright=Quaternion.Euler(0,Mathf.Atan2(f.x,f.z)*Mathf.Rad2Deg,0);
                me.Motor.Glide(anchor,Quaternion.Slerp(upright,look,LunarFreedom));
            }
        }

        void SolarFrame(Vector3 at)
        {
            Vector3 Row(Vector3 axis) => SolarOrbits.Swap(Quaternion.Inverse(solar.Spin)*(basis*axis));
            rowE=Row(Vector3.right);
            rowU=Row(Vector3.up);
            rowN=Row(Vector3.forward);
            Radius=(float)world.Surface.Radius;
            centre=at+ToHome;
            Height=ToHome.magnitude-Radius;
            Blend=Space=1;
        }

        void DrawMoon()
        {
            var sunlight=-solar.Moon.normalized;
            var parent=solar.Home-solar.Moon;
            float eclipse=Vector3.Dot(parent,sunlight)>0 ?
                Mathf.SmoothStep(0,1,Mathf.InverseLerp(.9f,1.1f,Vector3.Cross(parent,sunlight).magnitude/solar.HomeRadius)) : 1;
            if (detached)
            {
                var local=Quaternion.Inverse(basis);
                lunar.Draw(anchor+ToMoon, local*solar.MoonSpin, MoonMetres, 0, local*sunlight, eclipse);
                lunar.Stream(Quaternion.Inverse(solar.MoonSpin)*lunarOffset/MoonMetres);
            }
            else lunar.Draw(solar.SkyOrigin+solar.Moon,solar.MoonSpin,solar.MoonRadius,solar.SkyLayer,sunlight,eclipse);
            WorldSky.SolarVisibility=detached ? Mathf.Lerp(1,eclipse,attachment) : 1;
        }

        public void Open(PlanetWorld planet, OrbitalAltitude set, WorldClock time)
        {
            world = planet; var d = OrbitalAltitude.Default;
            // a scene saved before these heights existed holds zeros for them
            if (set.GlobeStart <= 0) set.GlobeStart = d.GlobeStart; if (set.TilesEnd <= 0) set.TilesEnd = d.TilesEnd; if (set.FlatRadius <= 0) set.FlatRadius = d.FlatRadius;
            if (set.SpaceStart <= 0) set.SpaceStart = d.SpaceStart; if (set.BlendStart <= 0) set.BlendStart = d.BlendStart;
            altitude = set;
            globe = new PlanetGlobe(world, transform);
            int seed = world.Plan.Seed;
            globe.Material.SetVector("_CloudSeed", new Vector4(
                (float)GenNoise.Unit(seed, 0, 0) * 31f,
                (float)GenNoise.Unit(seed, 1, 0) * 31f,
                (float)GenNoise.Unit(seed, 2, 0) * 31f, world.Plan.Settings.Overworld ? 6 : 0));
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere); ball.name = "Orbital Air"; Destroy(ball.GetComponent<Collider>()); ball.transform.SetParent(transform, false);
            airLook = new Material(Shader.Find("Primal/Orbital Atmosphere")) { name = "Orbital air" }; var r = ball.GetComponent<MeshRenderer>(); r.sharedMaterial = airLook; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            shell = ball.transform; ball.SetActive(false);
            SetOrbitalSun(RenderSettings.sun ? -RenderSettings.sun.transform.forward : Vector3.up);
            var save = SaveSystem.Current;
            if (save == null || !save.IsPlanet)
            {
                save = new SaveData { id = seed.ToString(), seed = seed.ToString(), world = world.Plan.Settings };
                save.sky = SolarOrbits.Single(save);
            }
            if (save.sky == null)
            {
                if (save.remote)
                {
                    // Older hosts have no catalogue. Use only the joined world.
                    save.sky = SolarOrbits.Single(save);
                }
                else SolarOrbits.Capture(save);
            }
            solar = new SolarOrbits(save.sky);
            clock=time;
            lunar=new LunarTerrain(transform,solar.MoonSeed);
            world.Shifted+=ShiftAnchor;
            WorldSky.LocalSun = SunHere;
        }

        void OnDestroy()
        {
            if (flying) Land(true);
            if (WorldSky.LocalSun == SunHere) WorldSky.LocalSun = null;
            if (eye && solar != null && farClip > 0) eye.cullingMask = originalMask;
            if (world) world.Shifted-=ShiftAnchor;
            lunar?.Close();
            WorldSky.SolarVisibility=1;
            Primal.SolarOptics.SolarProximity=1;
            solar?.Dispose();
            Shader.SetGlobalFloat("_PlanetFogLift",0);
            WorldSky.Space = 0; Shader.SetGlobalFloat("_PrimalSpace", 0); if (eye && farClip > 0) { eye.farClipPlane = farClip; eye.nearClipPlane = nearClip; }
            globe?.Close(); if (airLook) Destroy(airLook);
        }

        // ------------------------------------------------------------------ where the sphere is
        /// <summary>A direction of the planet in local axes.</summary>
        Vector3 ToLocal(Vector3 p) => new Vector3(Vector3.Dot(rowE, p), Vector3.Dot(rowU, p), Vector3.Dot(rowN, p));

        /// <summary>The planet's east, up and north at a plane position, as local axes (east and north turned with the frame).</summary>
        void Axes(PlanetFrame frame, (double x, double z) plane)
        {
            var s = world.Surface; const double e = 2; var up = Norm(s.Direction(plane.x, plane.z));
            var east = Norm(Sub(s.Direction(plane.x + e, plane.z), s.Direction(plane.x - e, plane.z))); var north = Sub(s.Direction(plane.x, plane.z + e), s.Direction(plane.x, plane.z - e));
            east = Norm(Sub(east, Mul(up, Dot(east, up)))); north = Norm(Sub(Sub(north, Mul(up, Dot(north, up))), Mul(east, Dot(north, east)))); // square, as the map is conformal
            float sign = frame.Turned ? -1 : 1; rowE = V(east) * sign; rowU = V(up); rowN = V(north) * sign;
            scale = System.Math.Min(maxScale, System.Math.Max(minScale, s.GroundScale(plane.x, plane.z)));
        }

        Vector3 SunHere(WorldClock clock)
        {
            if (!eye || Radius <= 0) return Vector3.up;
            var observer=detached ? position+basis*(eye.transform.position-anchor)/Metres :
                solar.Home+basis*(eye.transform.position-centre)*(solar.HomeRadius/Radius);
            var direction = solar.Observe(eye,observer,basis,Space);
            Primal.SolarOptics.SolarProximity = Mathf.Lerp(1, 2.5f, Mathf.Clamp01(6f / Mathf.Max(6f, observer.magnitude)));
            SetOrbitalSun(Quaternion.Inverse(basis)*(-solar.Home.normalized));
            return direction;
        }

        void SetOrbitalSun(Vector3 direction)
        {
            globe.Material.SetVector("_OrbitalSun", direction);
            airLook.SetVector("_OrbitalSun", direction);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (world == null || world.Local == null || world.Local.Motor == null) return;
            solar.Advance(clock);
            var day = Quaternion.Inverse(solar.Spin); // the moon and the sun over the turning planet, in its own axes
            world.Tides.Set(SolarOrbits.Swap(day*(solar.Moon-solar.Home)),SolarOrbits.Swap(day*(-solar.Home)),clock.Tide);
            world.Tides.Upload(tide,1);
            globe.Material.SetVectorArray("_Tide",tide);
            if (Input.GetKeyDown(flightKey)) ToggleFlight();
            if (flying) Fly(); else if (detached) Traverse(world.Local,Vector3.zero);
        }

        void LateUpdate()
        {
            if (world == null || world.Local == null) return;
            var me = world.Local; var frame = me.Region.Frame; var at = me.At; var plane = frame.Plane(at); var s = world.Surface;
            double R = s.Radius, D = 2 * R; float sea = (float)WorldPlan.SeaLevel;
            if (detached) SolarFrame(at);
            else
            {
                float above = at.y - (Mathf.Max(0, (float)world.Ground.Height(plane.x, plane.z, out _)) + sea);
                Height = returning || me.Region != lastRegion ? above : Mathf.Lerp(Height, above, 1 - Mathf.Exp(-Time.deltaTime / .5f));
                lastRegion = me.Region;
                Blend = altitude.BlendAt(Height, s); Space = altitude.SpaceAt(Height, s);
                oldE = rowE; oldU = rowU; oldN = rowN; Axes(frame, plane);
                basis=solar.Basis(rowU,rowN);
                if (returning) { look=Quaternion.Inverse(basis)*look; returning=false; }
                else if (flying && oldU != Vector3.zero) Transport();
                Radius = (float)(R * Mathf.Lerp((float)scale, 1, Blend));
                centre = new Vector3(at.x, sea - Radius, at.z);
                if (flying && Blend>=1 && at.y-sea>=altitude.SpaceStartMetres(s)) Depart(me);
            }
            solar.RestoreOrigin();
            clock.OnMoon = detached && attachment > .5f;
            if (clock.OnMoon)
                clock.SolarPhase = SolarOrbits.LocalPhase(Quaternion.Inverse(solar.MoonSpin)*lunarOffset,solar.MoonSpin,solar.Moon);
            else
            {
                var radial = detached ? Quaternion.Inverse(solar.Spin)*(position-solar.Home) : SolarOrbits.Swap(rowU);
                clock.SolarPhase = SolarOrbits.LocalPhase(radial,solar.Spin,solar.Home);
            }
            DrawMoon();
            world.SuppressExploration=detached || Height>=altitude.GlobeStart*D;

            // what is drawn: client-local, nothing here is sent or saved
            float flatOut = (float)(altitude.FlatRadius * D) * (1 - Blend), band = (float)(altitude.FlatRadius * D) * (1 - Blend) + 1;
            double high = Height / D; world.Streaming = high < altitude.TilesEnd * 1.6; // tiles come back before they are drawn
            TilesShown = high < altitude.TilesEnd && flatOut >= PlanetRegion.Reach + 64 && (TilesShown || me.Region.Solid(at, 120)); // once shown, a patch still on its way does not swap them out
            GlobeShown = globe.Ready && (high >= altitude.GlobeStart || !world.FarReady || !TilesShown);
            world.FarHidden = GlobeShown; world.TilesHidden = !TilesShown; globe.Shown = GlobeShown;
            var m = globe.Material;
            m.SetVector("_AxisE", rowE); m.SetVector("_AxisU", rowU); m.SetVector("_AxisN", rowN); m.SetVector("_Centre", centre);
            m.SetVector("_Radius", new Vector4(Radius, s.Period, frame.Turned ? -1 : 1, TilesShown ? 1 : 0));
            m.SetVector("_Anchor", new Vector4((float)plane.x, (float)plane.z, at.x, at.z));
            m.SetVector("_Flat", new Vector4(flatOut, flatOut + band, foldBand, sea));
            m.SetVector("_Look", new Vector4(GlobeShown ? Space : 0, TilesShown ? PlanetRegion.Reach - 16 : 0, 0, 0)); m.SetColor("_Atmo", air);
            float space = GlobeShown ? Space : 0;
            shell.gameObject.SetActive(space > .001f);
            if (space > .001f)
            {
                float top = Radius * 1.026f;
                shell.position = centre;
                shell.localScale = Vector3.one * (2 * top * 1.02f);
                airLook.SetVector("_Centre", centre);
                airLook.SetVector("_Radii", new Vector4(Radius, top, space, 0));
                airLook.SetColor("_Atmo", air);
            }
            // Start thinning well before the tile handoff, independently of
            // whether the replacement mesh has finished building.
            Shader.SetGlobalFloat("_PlanetFogLift",Mathf.SmoothStep(0,1,(float)high/altitude.SpaceStart));
            WorldSky.Space = space; Shader.SetGlobalFloat("_PrimalSpace", space);

            if (!eye || farClip < 0) { eye = Camera.main; if (eye) { originalMask = eye.cullingMask; if (solar != null) eye.cullingMask &= ~SolarOrbits.LayerMask; farClip = eye.farClipPlane; nearClip = eye.nearClipPlane; follow = eye.GetComponent<ThirdPersonCamera>(); } }
            if (!eye) return;
            if (flying) Frame(me);
            float lift = detached ? Mathf.Max(Height,ToMoon.magnitude+MoonMetres) : Mathf.Max(0, eye.transform.position.y - sea);
            eye.farClipPlane = GlobeShown ? Mathf.Max(farClip, (lift + 2.5f * Radius) * 1.1f) : farClip; // the player's camera sees a few hundred metres
            eye.nearClipPlane = !detached && GlobeShown && Height > 60 ? Mathf.Max(nearClip, Mathf.Min(.35f, Height * .002f)) : nearClip;
            globe.Update(eye.transform.position, centre, Radius, ToLocal, detailScale: 1.65f);
        }

        // ------------------------------------------------------------------ the debug flight
        void TakeOff()
        {
            var me = world.Local; eye = Camera.main; if (!eye || !me.Motor.controlsReady) return;
            follow = eye.GetComponent<ThirdPersonCamera>(); if (follow) follow.enabled = false;
            look = eye.transform.rotation; flying = true;
            // the body stops walking and falling; the flight moves it. Turning the input off frees the cursor, which the flight wants held.
            input = me.Motor.GetComponent<LocalPlayerInput>(); if (input) input.enabled = false; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            Say($"Flying. WASD, Space/Ctrl, Q/E roll, Shift boosts. {flightKey} lands near the ground.");
        }

        /// <summary>Back on foot: only within a few metres of ground that is loaded, unless the view is closing.</summary>
        void Land(bool anyway)
        {
            var me = world.Local; if (me == null || !me.Motor) { flying = false; return; }
            var at = me.At;
            if (!anyway && detached)
            {
                if (moonHeight>8 || !Physics.Raycast(at+Vector3.up*2,Vector3.down,12,1,QueryTriggerInteraction.Ignore))
                { Say("Descend within 8 m of solid lunar terrain."); return; }
            }
            else if (!anyway)
            {
                if (Height > 8) { Say("Come down within 8 m of the ground to land."); return; }
                if (!me.Region.Solid(at, 40)) { Say("The ground here is still loading."); return; }
            }
            if (Physics.Raycast(at + Vector3.up * 10, Vector3.down, out var hit, 40, 1, QueryTriggerInteraction.Ignore)) at.y = hit.point.y + .05f;
            var forward = look * Vector3.forward; float yaw = Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, pitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1, 1)) * Mathf.Rad2Deg;
            if (detached) { lunarOffset+=basis*(at-anchor); position=solar.Moon+lunarOffset/Metres; anchor=at; }
            if (input) input.enabled = true; me.Motor.Teleport(at, Quaternion.Euler(0, yaw, 0)); flying = false;
            if (follow) { follow.Face(yaw, pitch); follow.enabled = true; }
            Say("Landed.");
        }

        void Fly()
        {
            var me = world.Local; var frame = me.Region.Frame; float dt = Time.deltaTime; float c = detached ? LunarFreedom : Blend;
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                float turn = 2.5f * GameSettings.Data.mouseSensitivity;
                float yaw = Input.GetAxisRaw("Mouse X") * turn, pitch = Input.GetAxisRaw("Mouse Y") * turn * (GameSettings.Data.invertY ? -1 : 1);
                // near the ground the horizon stays level; out in space the view turns about its own axes
                look = Quaternion.AngleAxis(yaw, Vector3.Slerp(Vector3.up, look * Vector3.up, c)) * look * Quaternion.AngleAxis(-pitch, Vector3.right);
                float roll=(Input.GetKey(KeyCode.Q)?1:0)-(Input.GetKey(KeyCode.E)?1:0);
                look *= Quaternion.AngleAxis(roll*rollRate*c*dt,Vector3.forward);
                var f = look * Vector3.forward; if (Mathf.Abs(f.y) < .999f) look = Quaternion.RotateTowards(look,Quaternion.LookRotation(f,Vector3.up),180*dt*(1-c));
            }
            float x = Axis("Move Right", "Move Left"), z = Axis("Move Forward", "Move Back"), y = Axis("Jump", "Crouch");
            if (Autopilot != Vector3.zero) { x = Autopilot.x; y = Autopilot.y; z = Autopilot.z; }
            float clearance=detached ? Mathf.Min(Height,moonHeight) : Mathf.Max(0,Height);
            float speed=Mathf.Clamp(clearance*.8f,minimumSpeed,cruise)*(LocalPlayerInput.Held("Sprint") ? boost : 1);
            var vertical=Vector3.Slerp(Vector3.up,look*Vector3.up,c);
            var move=Vector3.ClampMagnitude(look*new Vector3(x,0,z)+vertical*y,1)*(speed*Mathf.Min(dt,.05f));
            if (detached) { Traverse(me,move); return; }
            var at = me.At; float sea = (float)WorldPlan.SeaLevel, lift = at.y - sea;
            // flat: straight on in local space. Round: a straight line past the sphere, then back to the ground under it (a metre on the globe is
            // GroundScale metres of the plan there, east and north being local x and z).
            var p = new Vector3(0, Radius + lift, 0) + move; float across = new Vector2(p.x, p.z).magnitude, angle = Mathf.Atan2(across, p.y);
            var round = across > 1e-6f ? new Vector2(p.x, p.z) / across * (angle * (float)(world.Surface.Radius * scale)) : Vector2.zero;
            var walk = Vector2.Lerp(new Vector2(move.x, move.z), round, c); float to = Mathf.Lerp(lift + move.y, p.magnitude - Radius, c);
            var next = new Vector3(at.x + walk.x, sea + to, at.z + walk.y);
            var plane = frame.Plane(next); float floor = Mathf.Max(0, (float)world.Ground.Height(plane.x, plane.z, out _)) + sea + .3f;
            if (next.y < floor) next.y = floor;
            var heading = look * Vector3.forward; me.Motor.Glide(next, Quaternion.Euler(0, Mathf.Atan2(heading.x, heading.z) * Mathf.Rad2Deg, 0));
        }

        /// <summary>The origin moved or the ground's axes turned under the player since last frame: high up, the view keeps its heading against the planet.</summary>
        void Transport()
        {
            Vector3 T(Vector3 v) => ToLocal(oldE * v.x + oldU * v.y + oldN * v.z);
            var turn = Quaternion.LookRotation(T(Vector3.forward), T(Vector3.up));
            look = Quaternion.Slerp(Quaternion.identity, turn, Blend) * look;
        }

        /// <summary>The flight's camera: behind and over the body, as far as the player's own camera keeps.</summary>
        void Frame(PlanetPlayer me)
        {
            float back = GameSettings.Data.cameraDistance * Mathf.Pow(me.Motor.BodySize, .4f);
            var pivot = me.At + Vector3.Slerp(Vector3.up,look*Vector3.up,detached ? LunarFreedom : Blend) * me.Motor.CameraHeight;
            var behind=look*Vector3.back;
            if (detached && moonHeight<10 && Physics.SphereCast(pivot,.15f,behind,out var hit,back,1,QueryTriggerInteraction.Ignore))
                back=Mathf.Max(.05f,hit.distance-.05f);
            eye.transform.SetPositionAndRotation(pivot + behind*back, look);
        }

        static float Axis(string plus, string minus) => (LocalPlayerInput.Held(plus) ? 1 : 0) - (LocalPlayerInput.Held(minus) ? 1 : 0);
        void Say(string text) { note = text; noteUntil = Time.unscaledTime + 4; Debug.Log("[Primal] Orbital view: " + text); }

        void OnGUI()
        {
            if (!showHud || world == null || world.Local == null || (!flying && !GlobeShown)) return;
            var s = world.Surface; var style = new GUIStyle(GUI.skin.label) { fontSize = 15, normal = { textColor = Color.yellow } };
            if (detached) GUI.Label(new Rect(12,8,1200,24),$"Solar flight   home {Height:0} m   Moon {moonHeight:0.0} m   F9 {(flying ? "land" : "launch")}",style);
            else GUI.Label(new Rect(12, 8, 1200, 24), $"height {Height:0} m = {Height / (2 * s.Radius):0.00} diameters   curve {Blend:0.00}   space {Space:0.00}   radius {Radius:0} m (scale {scale:0.00})   tiles {(TilesShown ? "on" : "off")}   streaming {(world.Streaming ? "on" : "off")}   globe detail {globe.Detail}, building {globe.Building}", style);
            if (Time.unscaledTime < noteUntil) GUI.Label(new Rect(12, 30, 1200, 24), note, style);
        }

        static (double x, double y, double z) Sub((double x, double y, double z) a, (double x, double y, double z) b) => (a.x - b.x, a.y - b.y, a.z - b.z);
        static (double x, double y, double z) Mul((double x, double y, double z) a, double k) => (a.x * k, a.y * k, a.z * k);
        static double Dot((double x, double y, double z) a, (double x, double y, double z) b) => a.x * b.x + a.y * b.y + a.z * b.z;
        static (double x, double y, double z) Norm((double x, double y, double z) a) { double l = System.Math.Sqrt(Dot(a, a)); return (a.x / l, a.y / l, a.z / l); }
        static Vector3 V((double x, double y, double z) a) => new Vector3((float)a.x, (float)a.y, (float)a.z);

        // ------------------------------------------------------------------ measuring the ground against the sphere
        /// <summary>How far the flat ground is from the sphere: the ground scale by latitude, and the walk along lines of the plane against the great circle it follows.</summary>
        public static string Measure(PlanetSurface surface)
        {
            var text = new StringBuilder($"Period {surface.Period} m, radius {surface.Radius:0.0} m, equator of the sphere {2 * System.Math.PI * surface.Radius:0} m, period / equator {surface.Period / (2 * System.Math.PI * surface.Radius):0.000}\n");
            const int bins = 9, n = 256; var low = new double[bins]; var high = new double[bins]; var sum = new double[bins]; var count = new int[bins];
            for (int b = 0; b < bins; b++) { low[b] = 1e9; high[b] = 0; }
            for (int j = 0; j < n / 2; j++)
                for (int i = 0; i < n; i++)
                {
                    double x = (i + .5) / n * surface.Period, z = (j + .5) / n * surface.Period, s = surface.GroundScale(x, z), lat = System.Math.Abs(System.Math.Asin(surface.Direction(x, z).z)) * 180 / System.Math.PI;
                    int b = System.Math.Min(bins - 1, (int)(lat / 10)); low[b] = System.Math.Min(low[b], s); high[b] = System.Math.Max(high[b], s); sum[b] += s; count[b]++;
                }
            for (int b = 0; b < bins; b++) text.AppendLine($"|latitude| {b * 10}-{b * 10 + 10}: ground scale min {low[b]:0.000} mean {sum[b] / System.Math.Max(1, count[b]):0.000} max {high[b]:0.000}");
            foreach (double f in new[] { .125, .25, .375, .5 })
            {
                double length = 0; var last = surface.Direction(0, f * surface.Period); const int m = 4096;
                for (int i = 1; i <= m; i++) { var d = surface.Direction(i / (double)m * surface.Period, f * surface.Period); double dot = System.Math.Max(-1, System.Math.Min(1, last.x * d.x + last.y * d.y + last.z * d.z)); length += System.Math.Acos(dot) * surface.Radius; last = d; }
                text.AppendLine($"walk along z = {f:0.000} of the period: flat {surface.Period} m, the same line on the sphere {length:0} m, ratio {surface.Period / length:0.000}");
            }
            return text.ToString();
        }
    }
}
