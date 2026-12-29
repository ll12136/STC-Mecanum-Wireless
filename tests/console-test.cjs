'use strict';
// No browser, serial hardware or external packages. Run: node tests/console-test.cjs
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const assert = require('node:assert/strict');
const html = fs.readFileSync(path.join(__dirname, '..', 'console.html'), 'utf8');
const js = html.match(/<script>([\s\S]*?)<\/script>/)[1];
const ids = [...html.matchAll(/ id="(.*?)"/g)].map(m => m[1]);
assert.equal(new Set(ids).size, ids.length, 'HTML contains duplicate ids');
for (const m of js.matchAll(/\$\('([^']+)'\)/g)) assert.ok(ids.includes(m[1]), m[1]);
const moves = [...html.matchAll(/<button data-move="(.)"/g)].map(m => m[1]);
assert.deepEqual(moves.slice().sort(), [...'ADEQSW']);
assert.ok(!/循迹|track|'T'|'H'/.test(html));
assert.match(html, /X 型/);
assert.match(html, /轮序/);

let t = 0, scheduler;
function el(move) {
  return {
    disabled: false, dataset: {move}, classList: {toggle() {}}, value: 35,
    addEventListener(key, fn) { this[key] = fn; },
    click() { if (!this.disabled) this.onclick(); },
    setPointerCapture() {}
  };
}
const E = Object.fromEntries(ids.map(id => [id, el()]));
const buttons = moves.map(el);
const window = el();
const document = Object.assign(el(), {
  body: el(), getElementById: id => E[id], querySelectorAll: () => buttons,
  hidden: false, hasFocus: () => true
});
const calls = [], resolves = [];
let blocked = false, releaseCount = 0;
const writer = {
  write(a) {
    calls.push([...a]);
    if (blocked) return new Promise(resolve => resolves.push(resolve));
    return Promise.resolve();
  },
  releaseLock() { releaseCount++; },
  abort() { return Promise.resolve(); }
};
const fake = {
  writable: {getWriter() { return writer; }},
  open: async opts => {
    assert.equal(opts.baudRate, 9600); assert.equal(opts.dataBits, 8);
    assert.equal(opts.stopBits, 1); assert.equal(opts.parity, 'none');
    assert.equal(opts.flowControl, 'none');
  },
  close: async () => {}
};
const serial = Object.assign(el(), {requestPort: async () => fake});
const ctx = vm.createContext({
  window, document, navigator: {serial},
  performance: {now: () => t}, Date: {now: () => t},
  setInterval(fn, ms) { assert.equal(ms, 50); scheduler = fn; }, setTimeout
});
const run = text => vm.runInContext(text, ctx);
run(js);
const tick = ms => { t += ms; scheduler(); };
const mode = m => assert.equal(run('mode'), m);
const key = code => window.keydown({code, preventDefault() {}});
const up = code => window.keyup({code});
const wait = () => new Promise(resolve => setImmediate(resolve));
const cmd = () => calls.map(a => String.fromCharCode(a[2])).join('');
// Compute CRC via polynomial division independently of the serial panel code.
function reference(a) {
  let v = a.slice(0, 4).reduce((s, b) => (s << 8n) + BigInt(b), 0n) << 8n;
  for (let i = 39n; i >= 8n; i--) if (v & (1n << i)) v ^= 0x107n << (i - 8n);
  return Number(v);
}

async function test() {
  mode('locked'); tick(50); key('KeyW'); assert.equal(calls.length, 0);
  E.demo.click(); assert.equal(run('link'), 'demo'); E.arm.click(); mode('manual');
  const labels = {W:'前进', S:'后退', A:'原地左转', D:'原地右转', Q:'向左横移', E:'向右横移'};
  for (const c of moves) {
    key('Key' + c);
    assert.equal(E.dir.textContent, labels[c]);
    assert.equal(E.pwm.textContent, 35);
    tick(50); up('Key' + c);
    assert.equal(E.pwm.textContent, 0);
    assert.equal(E.dir.textContent, '中立');
  }
  E.speed.value = 70; key('KeyA'); assert.equal(E.pwm.textContent, 70);
  tick(50); window.blur(); mode('locked'); tick(50); mode('locked');
  assert.equal(calls.length, 0); E.demo.click();
  console.log('PASS: six buttons, offline demo writes nothing, label/duty/release and blur lock.');

  await E.connect.onclick(); await wait(); mode('locked'); assert.equal(cmd(), 'X');
  E.arm.click(); await wait(); key('ArrowUp'); await wait(); tick(50); await wait();
  up('ArrowUp'); await wait(); tick(50); await wait(); key('Space'); await wait();
  assert.equal(cmd(), 'XMWWNNX'); assert.equal(calls[2][3], 70);
  assert.equal(calls[5][3], 0); assert.equal(calls[6][3], 0);
  E.arm.click(); await wait();
  for (const c of 'QEADSW') {
    key('Key' + c); await wait(); tick(50); await wait();
    assert.equal(calls.at(-1)[3], 70);
    up('Key' + c); await wait(); assert.ok(cmd().endsWith(c + c + 'N'));
  }
  for (const [code, c] of [['ArrowLeft', 'A'], ['ArrowRight', 'D'], ['ArrowDown', 'S']]) {
    key(code); await wait(); up(code); await wait(); assert.ok(cmd().endsWith(c + 'N'));
  }
  key('Space'); await wait();
  for (let i = 0; i < calls.length; i++) {
    const a = calls[i];
    assert.equal(a.length, 5); assert.equal(a[0], 165);
    assert.equal(a[1], i); assert.equal(a[4], reference(a));
  }
  console.log('PASS: 9600 8N1 mock serial ' + cmd());

  E.arm.click(); await wait(); key('KeyA'); await wait(); tick(210); await wait();
  mode('locked'); assert.ok(cmd().endsWith('MAX'));
  const stopped = calls.length;
  tick(50); key('KeyW'); tick(50); assert.equal(calls.length, stopped);
  E.arm.click(); await wait(); blocked = true;
  key('KeyS'); up('KeyS'); tick(50); tick(50); tick(50); tick(51);
  mode('locked'); assert.equal(resolves.length, 1); assert.ok(cmd().endsWith('MS'));
  blocked = false; resolves.shift()(); await wait();
  assert.ok(cmd().endsWith('MSX')); assert.equal(resolves.length, 0);
  console.log('PASS: long scheduling gap and stalled writes lock; priority X without motion backlog.');

  E.arm.click(); await wait();
  for (const b of buttons) {
    b.pointerdown({pointerId:7, isPrimary:true, button:0, preventDefault() {}});
    await wait(); b.pointercancel({pointerId:7}); await wait();
    assert.ok(cmd().endsWith(b.dataset.move + 'N'));
  }
  document.hidden = true; document.visibilitychange(); await wait();
  mode('locked'); assert.ok(cmd().endsWith('NX'));
  document.hidden = false; document.visibilitychange(); tick(50); mode('locked');
  await E.connect.onclick(); assert.equal(run('link'), 'none'); assert.equal(releaseCount, 1);
  console.log('PASS: six-way pointer cancel, background lock, no auto-resume, disconnect cleanup.');

  const encode = run('(n,c)=>frame(n,c,speed(c))');
  for (const c of 'XNMWSADQE') for (let i = 0; i < 256; i++) {
    const a = Array.from(encode(i, c));
    assert.equal(a[4], reference(a));
    assert.equal(a[3], 'XNM'.includes(c) ? 0 : 70);
  }
  console.log('PASS: all 2304 CRC8 vectors for nine commands at 256 sequence values.');
}
test().catch(e => { console.error(e); process.exitCode = 1; });
