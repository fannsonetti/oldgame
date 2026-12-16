// Minimal client for the MCP-for-Unity TCP bridge (127.0.0.1:6400).
// usage: node unity.js <command_type> '<json params>'   (or params from a file: @path.json)
const net = require('net'), fs = require('fs');
const [type, raw = '{}'] = process.argv.slice(2);
const params = JSON.parse(raw.startsWith('@') ? fs.readFileSync(raw.slice(1), 'utf8') : raw);
const s = net.connect(+(process.env.UNITY_PORT || 6400), '127.0.0.1');
let buf = Buffer.alloc(0), greeted = false;
const frame = b => { const h = Buffer.alloc(8); h.writeBigUInt64BE(BigInt(b.length)); return Buffer.concat([h, b]); };
s.on('data', d => {
  buf = Buffer.concat([buf, d]);
  if (!greeted) {
    const t = buf.toString();
    if (!t.includes('\n') && !t.includes('FRAMING')) return;
    greeted = true; buf = Buffer.alloc(0);
    s.write(frame(Buffer.from(JSON.stringify({ type, params }))));
    return;
  }
  if (buf.length < 8) return;
  const n = Number(buf.readBigUInt64BE(0));
  if (buf.length < 8 + n) return;
  console.log(buf.slice(8, 8 + n).toString()); s.end();
});
s.on('error', e => { console.error('ERR', e.message); process.exit(1); });
setTimeout(() => { console.error('timeout'); process.exit(2); }, +(process.env.UNITY_TIMEOUT || 120000));
