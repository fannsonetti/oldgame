// Writes Temp/PlanetViews/request.json for PRIMAL/World/Take Planet Views.
// node views.js seed=1 size=16 rev=2 name:cell:yaw[:pitch[:eye[:hour]]] ...
const fs = require('fs'), path = require('path'); const o = { seed: 1, size: 16, rev: 2 }, shots = [], map = { temp: 'temperatureOffset', moist: 'moistureOffset', sea: 'sea', rough: 'roughness', mountains: 'mountains' };
const world = { mode: 2, generator: 2, environmentRevision: 2, sizeKm2: 16, sea: 48, continentScale: 33, continentSize: 42, fragmentation: 88, roughness: 45, mountains: 70, temperatureOffset: -3, moistureOffset: 0, vegetation: 65, continents: 50, temperature: 50, humidity: 50, rivers: 50, islands: 35, tide: 100 };
for (const a of process.argv.slice(2)) {
    const e = a.indexOf('=');
    if (e > 0) { const k = a.slice(0, e), v = +a.slice(e + 1); if (k in map) world[map[k]] = v; else o[k] = v; continue; }
    const [name, cell, yaw, pitch, eye, hour] = a.split(':'); shots.push({ name, cell: +(cell || -1), east: 0, north: 0, yaw: +(yaw || 0), pitch: +(pitch || 4), eye: +(eye || 1.7), hour: +(hour || 10), under: name.startsWith('under') });
}
world.sizeKm2 = o.size; world.environmentRevision = o.rev; const dir = path.join(__dirname, '../../Temp/PlanetViews'); fs.mkdirSync(dir, { recursive: true }); fs.rmSync(path.join(dir, 'done.txt'), { force: true });
fs.writeFileSync(path.join(dir, 'request.json'), JSON.stringify({ seed: o.seed, world, weather: 'clear', shots, stay: !!o.stay }));
console.log(shots.length + ' views asked');
