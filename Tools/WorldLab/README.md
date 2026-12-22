# World lab

Builds the world generator and the planet's ground outside Unity, to check and draw planets without the editor.
It compiles the game's own scripts from `Assets/Primal/Scripts`; nothing here ships.

    dotnet build -c Release -v q
    dotnet bin/Release/net10.0/WorldLab.dll <command> [key=value ...]

| Command | Does |
| --- | --- |
| `baseline` | Compares worlds made before the overhaul with `baseline.txt`. Must always pass. |
| `check seeds=1,2 size=16` | Rules every planet must keep. Any class named `Checks*` here with `public static void Run(WorldPlan, PlanetGround, Action<bool,string>)` joins in. |
| `stats seeds=1,2` | Shares of land, biomes, slopes and streams, and the time taken. |
| `map seeds=1 modes=Natural,Biomes,landform` | Mercator map per mode. |
| `globe ...` | Five views: longitudes 0, 120, 240, then the north and the south pole. |
| `plants seeds=1 cell=123 span=384 px=4 tag=x` | Ground and plants from above, plants per hectare, and times for a chunk and a ground tile. Without `cell` the arrival. Outcrops are dark, trees green, coral pink. |
| `view seeds=1 cell=123 looks=3 range=700` | What a person sees from a cell: ground, water and ice, without plants. Without `cell` it stands at the arrival. |
| `ground seeds=1 cells=12,34` | Ground textures, grass, slope and bedrock at cells, or without `cells` the mean of each biome. |
| `find seeds=1 landform=6 count=8` | Cells to look at, by region, landform, cover, coast, rock, river, lake, high. `next=14` keeps cells beside that region and gives the yaw to it. |

Modes: Natural, Elevation, Biomes, Temperature, or a plan field: rock, landform, cover, coast, wetness, canopy, moisture, rain, ice, water.
Settings: rev, size, sea, scale, mass, frag, rough, mountains, temp, moist, rivers, islands, veg. Pictures go to `out/` (`out=folder`, `tag=text`).
